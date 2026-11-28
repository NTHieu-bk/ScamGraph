using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pgvector;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Infrastructure.Ai;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;
using ScamGraph.Api.Infrastructure.Security;

namespace ScamGraph.Api.Features.Reports;

public sealed class ReportAnalysisWorkflowService(
    ScamGraphDbContext db,
    WorkspaceSessionContext sessionContext,
    RedactionAndEntityService redactionService,
    QuotaAndConcurrencyGuard quotaGuard,
    IExtractionService extractionService,
    IEmbeddingService embeddingService,
    IAssessmentService assessmentService,
    VectorSearchService vectorSearch,
    IOptions<DemoOptions> demoOptions,
    IOptions<AiOptions> aiOptions,
    IOptions<SecurityOptions> securityOptions)
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly DemoOptions _demoOpts = demoOptions.Value;
    private readonly AiOptions _aiOpts = aiOptions.Value;
    private readonly SecurityOptions _secOpts = securityOptions.Value;

    public async Task<(SubmitReportResponse Response, bool CreatedNew)> SubmitReportAsync(
        SubmitReportRequest request,
        string? idempotencyKeyHeader,
        CancellationToken ct)
    {
        sessionContext.EnsureAuthenticated();

        var idempotencyKey = string.IsNullOrWhiteSpace(idempotencyKeyHeader)
            ? Guid.NewGuid().ToString("N")
            : idempotencyKeyHeader.Trim();

        if (idempotencyKey.Length > 128)
        {
            throw new ApiProblemException(422, "INVALID_IDEMPOTENCY_KEY", "Idempotency-Key quá dài", "Idempotency-Key không được vượt quá 128 ký tự.");
        }

        var existing = await db.Reports.AsNoTracking()
            .FirstOrDefaultAsync(r =>
                r.WorkspaceId == sessionContext.WorkspaceId &&
                r.ReporterSubjectId == sessionContext.ReporterSubjectId &&
                r.IdempotencyKey == idempotencyKey, ct);

        if (existing is not null)
        {
            var existingPlaceholders = JsonSerializer.Deserialize<Dictionary<string, int>>(existing.RedactionSummaryJson, JsonOpts) ?? [];
            return (new SubmitReportResponse(
                existing.Id,
                existing.Status,
                existing.SourceTextRedacted,
                existingPlaceholders,
                existing.CreatedAt), false);
        }

        var now = DateTimeOffset.UtcNow;
        var dayStart = now.AddHours(-24);
        var dailyCount = await db.Reports.CountAsync(
            r => r.WorkspaceId == sessionContext.WorkspaceId && r.CreatedAt >= dayStart,
            ct);

        if (dailyCount >= _demoOpts.MaxReportsPerDay)
        {
            throw new ApiProblemException(
                StatusCodes.Status429TooManyRequests,
                "WORKSPACE_DAILY_REPORT_LIMIT",
                "Đạt giới hạn báo cáo trong ngày",
                $"Workspace demo chỉ cho phép tối đa {_demoOpts.MaxReportsPerDay} báo cáo trong 24 giờ.");
        }

        var redaction = redactionService.ValidateAndRedact(request.Text, _demoOpts.MaxReportLength);
        if (redaction.IsRejectedSensitive)
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                redaction.RejectionCode ?? "INVALID_REPORT_INPUT",
                "Nội dung báo cáo không hợp lệ hoặc chứa dữ liệu nhạy cảm",
                redaction.RejectionMessage ?? "Vui lòng kiểm tra lại nội dung.");
        }

        var report = new ReportEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = sessionContext.WorkspaceId,
            ReporterSubjectId = sessionContext.ReporterSubjectId,
            IdempotencyKey = idempotencyKey,
            SourceTextRedacted = redaction.RedactedText,
            RedactionSummaryJson = JsonSerializer.Serialize(redaction.PlaceholderCounts, JsonOpts),
            Status = DomainStates.Report.Pending,
            CreatedAt = now,
            UpdatedAt = now
        };

        db.Reports.Add(report);
        db.AuditEvents.Add(new AuditEventEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = sessionContext.WorkspaceId,
            ActorSessionId = sessionContext.SessionId,
            ActorRole = sessionContext.Role,
            Action = "report_submitted",
            TargetType = "report",
            TargetId = report.Id,
            CreatedAt = now
        });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Concurrent duplicate submit with same Idempotency-Key
            db.ChangeTracker.Clear();
            var concurrent = await db.Reports.AsNoTracking()
                .FirstOrDefaultAsync(r =>
                    r.WorkspaceId == sessionContext.WorkspaceId &&
                    r.ReporterSubjectId == sessionContext.ReporterSubjectId &&
                    r.IdempotencyKey == idempotencyKey, ct);
            if (concurrent is not null)
            {
                var ph = JsonSerializer.Deserialize<Dictionary<string, int>>(concurrent.RedactionSummaryJson, JsonOpts) ?? [];
                return (new SubmitReportResponse(concurrent.Id, concurrent.Status, concurrent.SourceTextRedacted, ph, concurrent.CreatedAt), false);
            }
            throw;
        }

        return (new SubmitReportResponse(
            report.Id,
            report.Status,
            report.SourceTextRedacted,
            redaction.PlaceholderCounts,
            report.CreatedAt), true);
    }

    public async Task<object> AnalyzeReportAsync(Guid reportId, CancellationToken ct)
    {
        sessionContext.EnsureAuthenticated();

        var workspaceId = sessionContext.WorkspaceId;
        var initialGeneration = sessionContext.WorkspaceGeneration;
        var isAnalyst = sessionContext.Role == DomainStates.Role.Analyst;

        var report = await db.Reports
            .FirstOrDefaultAsync(r => r.WorkspaceId == workspaceId && r.Id == reportId, ct);

        if (report is null || (!isAnalyst && report.ReporterSubjectId != sessionContext.ReporterSubjectId))
        {
            throw new ApiProblemException(404, "REPORT_NOT_FOUND", "Không tìm thấy báo cáo", "Báo cáo không tồn tại hoặc không thuộc quyền truy cập của bạn.");
        }

        // Recover stale in-flight attempts if any exceeded 2x provider timeout
        var staleThreshold = DateTimeOffset.UtcNow.AddSeconds(-Math.Max(30, _aiOpts.TimeoutSeconds * 2 + 10));
        var activeInFlight = await db.Analyses
            .FirstOrDefaultAsync(a => a.WorkspaceId == workspaceId && a.ReportId == reportId && a.InFlight, ct);

        if (activeInFlight is not null)
        {
            if (activeInFlight.StartedAt < staleThreshold)
            {
                activeInFlight.InFlight = false;
                activeInFlight.ErrorCode = "STALE_ATTEMPT_RECOVERED";
                activeInFlight.ErrorMessage = "Lượt phân tích trước bị gián đoạn quá thời gian cho phép.";
                activeInFlight.CompletedAt = DateTimeOffset.UtcNow;
                report.Status = DomainStates.Report.Failed;
                await db.SaveChangesAsync(ct);
            }
            else
            {
                throw new ApiProblemException(
                    StatusCodes.Status409Conflict,
                    "ANALYSIS_ALREADY_IN_FLIGHT",
                    "Đang có lượt phân tích chạy cho báo cáo này",
                    "Vui lòng đợi lượt phân tích hiện tại hoàn tất.");
            }
        }

        await quotaGuard.CheckAndReserveBillableOperationAsync(db, workspaceId, ct);
        using var slot = await quotaGuard.AcquireInferenceSlotAsync(ct);

        var prevMaxAttempt = await db.Analyses
            .Where(a => a.WorkspaceId == workspaceId && a.ReportId == reportId)
            .Select(a => (int?)a.AttemptNo)
            .MaxAsync(ct) ?? 0;

        var startedAt = DateTimeOffset.UtcNow;
        var attempt = new AnalysisEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            ReportId = reportId,
            AttemptNo = prevMaxAttempt + 1,
            InFlight = true,
            SchemaVersion = "1",
            PromptVersion = _aiOpts.PromptVersion,
            RetrievalStatus = DomainStates.RetrievalStatus.NotStarted,
            StartedAt = startedAt
        };

        report.Status = DomainStates.Report.Analyzing;
        report.UpdatedAt = startedAt;
        db.Analyses.Add(attempt);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new ApiProblemException(409, "ANALYSIS_ALREADY_IN_FLIGHT", "Đang phân tích", "Một yêu cầu phân tích song song khác vừa được khởi tạo.");
        }

        var swTotal = Stopwatch.StartNew();
        var sourceText = report.SourceTextRedacted;
        var observedRetrievalStatus = DomainStates.RetrievalStatus.NotStarted;

        try
        {
            // Step 1: Structured Extraction & Source Quote Grounding (outside DB transaction)
            var extractionRaw = await extractionService.ExtractAsync(sourceText, ct);
            var validatedExtraction = ValidateAndGroundExtraction(sourceText, extractionRaw.Payload);
            var verifiedEntities = redactionService.ExtractVerifiedDemoIdentifiers(
                sourceText,
                workspaceId,
                _secOpts.EntityHmacSecret);

            // Step 2: Deterministic Descriptor & Embedding
            var descriptor = DescriptorBuilder.BuildReportDescriptor(validatedExtraction);
            EmbeddingAiResult? embeddingResult = null;
            IReadOnlyList<PatternVectorHit> patternHits = [];

            try
            {
                embeddingResult = await embeddingService.EmbedAsync(descriptor, ct);
                patternHits = await vectorSearch.SearchActiveApprovedPatternsAsync(
                    workspaceId,
                    embeddingResult.Model,
                    _aiOpts.DescriptorVersion,
                    embeddingResult.Vector,
                    _aiOpts.TopK,
                    _aiOpts.MinimumSimilarity,
                    ct);
                observedRetrievalStatus = patternHits.Count > 0
                    ? DomainStates.RetrievalStatus.Matched
                    : DomainStates.RetrievalStatus.NoMatch;
            }
            catch (ApiProblemException)
            {
                observedRetrievalStatus = DomainStates.RetrievalStatus.Unavailable;
                throw;
            }

            // Build retrieved context for RAG Assessment
            var retrievedContexts = BuildRetrievedCardContexts(patternHits);

            // Step 3: RAG Assessment & Strict Citation / Quote Verification
            var assessmentRaw = await assessmentService.AssessAsync(
                new AssessmentAiInput(sourceText, validatedExtraction, retrievedContexts),
                ct);

            var validatedAssessment = ValidateAssessmentOutput(
                sourceText,
                assessmentRaw.Payload,
                retrievedContexts);

            // R12 / IMPLEMENT.md §7.3: If any retrieved active card was revoked or superseded during inference,
            // rerun retrieval + assessment ONCE against the fresh active knowledge base.
            if (retrievedContexts.Count > 0 && !await AreAllRetrievedVersionsStillActiveAsync(workspaceId, retrievedContexts, ct))
            {
                patternHits = await vectorSearch.SearchActiveApprovedPatternsAsync(
                    workspaceId,
                    embeddingResult.Model,
                    _aiOpts.DescriptorVersion,
                    embeddingResult.Vector,
                    _aiOpts.TopK,
                    _aiOpts.MinimumSimilarity,
                    ct);
                observedRetrievalStatus = patternHits.Count > 0
                    ? DomainStates.RetrievalStatus.Matched
                    : DomainStates.RetrievalStatus.NoMatch;
                retrievedContexts = BuildRetrievedCardContexts(patternHits);

                assessmentRaw = await assessmentService.AssessAsync(
                    new AssessmentAiInput(sourceText, validatedExtraction, retrievedContexts),
                    ct);
                validatedAssessment = ValidateAssessmentOutput(
                    sourceText,
                    assessmentRaw.Payload,
                    retrievedContexts);
            }

            swTotal.Stop();

            // Step 4: Verify workspace generation, in-flight ownership, & active card validity, then commit atomically
            await using var tx = await db.Database.BeginTransactionAsync(ct);

            var currentWs = await db.Workspaces.AsNoTracking()
                .FirstOrDefaultAsync(w => w.Id == workspaceId, ct);
            if (currentWs is null ||
                currentWs.Status != DomainStates.Workspace.Active ||
                currentWs.Generation != initialGeneration)
            {
                throw new ApiProblemException(
                    StatusCodes.Status409Conflict,
                    "WORKSPACE_GENERATION_CHANGED",
                    "Workspace đã được đặt lại trong khi đang phân tích",
                    "Kết quả từ thế hệ workspace cũ đã bị hủy để đảm bảo cách ly dữ liệu.");
            }

            if (retrievedContexts.Count > 0 && !await AreAllRetrievedVersionsStillActiveAsync(workspaceId, retrievedContexts, ct))
            {
                throw new ApiProblemException(
                    StatusCodes.Status409Conflict,
                    "STALE_PATTERN_VERSION_DURING_COMMIT",
                    "Tri thức Pattern Card vừa thay đổi trạng thái",
                    "Một Pattern Card được truy xuất vừa bị thu hồi hoặc thay thế đồng thời. Vui lòng chạy phân tích lại.");
            }

            var trackedReport = await db.Reports.FirstAsync(r => r.WorkspaceId == workspaceId && r.Id == reportId, ct);
            var trackedAttempt = await db.Analyses.FirstAsync(a => a.WorkspaceId == workspaceId && a.Id == attempt.Id, ct);

            // R13: Never allow a recovered/cancelled stale attempt to overwrite a newer attempt
            var latestAttemptNo = await db.Analyses
                .Where(a => a.WorkspaceId == workspaceId && a.ReportId == reportId)
                .MaxAsync(a => a.AttemptNo, ct);
            if (!trackedAttempt.InFlight || trackedAttempt.AttemptNo != latestAttemptNo)
            {
                throw new ApiProblemException(
                    StatusCodes.Status409Conflict,
                    "STALE_ATTEMPT_SUPERSEDED",
                    "Lượt phân tích đã hết hiệu lực",
                    "Lượt phân tích này đã bị thu hồi hoặc thay thế bởi một lượt mới hơn.");
            }

            var storedAssessment = new StoredAssessmentRecord(
                validatedAssessment.RiskLevel,
                validatedAssessment.Summary,
                validatedAssessment.MatchedIndicators,
                validatedAssessment.ExclusionChecks,
                validatedAssessment.Unknowns,
                validatedAssessment.Advice);

            trackedAttempt.InFlight = false;
            trackedAttempt.ExtractionJson = JsonSerializer.Serialize(validatedExtraction, JsonOpts);
            trackedAttempt.DescriptorText = descriptor;
            trackedAttempt.RiskLevel = validatedAssessment.RiskLevel;
            trackedAttempt.AssessmentJson = JsonSerializer.Serialize(storedAssessment, JsonOpts);
            trackedAttempt.LlmModel = assessmentRaw.Model;
            trackedAttempt.EmbeddingModel = embeddingResult.Model;
            trackedAttempt.RetrievalStatus = observedRetrievalStatus;
            trackedAttempt.PromptTokens = SumNullable(extractionRaw.PromptTokens, embeddingResult.PromptTokens, assessmentRaw.PromptTokens);
            trackedAttempt.CompletionTokens = SumNullable(extractionRaw.CompletionTokens, assessmentRaw.CompletionTokens);
            trackedAttempt.DurationMs = swTotal.ElapsedMilliseconds;
            trackedAttempt.CompletedAt = DateTimeOffset.UtcNow;

            var oldVectors = await db.ReportVectors
                .Where(rv => rv.WorkspaceId == workspaceId && rv.ReportId == reportId && rv.IsLatestForReport)
                .ToListAsync(ct);
            foreach (var ov in oldVectors) ov.IsLatestForReport = false;

            var isPg = db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
            db.ReportVectors.Add(new ReportVectorEntity
            {
                WorkspaceId = workspaceId,
                AnalysisId = trackedAttempt.Id,
                ReportId = reportId,
                IsLatestForReport = true,
                Model = embeddingResult.Model,
                Dimension = embeddingResult.Vector.Length,
                Embedding = isPg ? new Vector(embeddingResult.Vector) : null,
                EmbeddingFallbackJson = JsonSerializer.Serialize(embeddingResult.Vector),
                DescriptorVersion = _aiOpts.DescriptorVersion,
                CreatedAt = DateTimeOffset.UtcNow
            });

            // Persist verified entities & deduplicated candidate evidence links (independent of semantic similarity!)
            var entityRecords = new List<ExtractedEntityRecord>();
            foreach (var match in verifiedEntities)
            {
                var entityRec = new ExtractedEntityRecord
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = workspaceId,
                    AnalysisId = trackedAttempt.Id,
                    ReportId = reportId,
                    Kind = match.Kind,
                    DisplayMasked = match.DisplayMasked,
                    NormalizedKeyHmac = match.NormalizedKeyHmac,
                    SourceSpanStart = match.SpanStart,
                    SourceSpanLength = match.SpanLength,
                    Verified = true,
                    IsGenericExcluded = match.IsGenericExcluded
                };
                entityRecords.Add(entityRec);
                db.Entities.Add(entityRec);
            }

            await CreateCandidateEvidenceLinksAsync(workspaceId, reportId, entityRecords, ct);

            // Persist candidate & cited Pattern Card references with immutable historical snapshot
            for (var i = 0; i < retrievedContexts.Count; i++)
            {
                var rc = retrievedContexts[i];
                var citedClaim = validatedAssessment.CitedCards.FirstOrDefault(c => c.Card.VersionId == rc.VersionId);
                var snapshot = new StoredCitationSnapshot(
                    rc.PatternCode,
                    rc.Content.Title,
                    rc.VersionNo,
                    citedClaim?.MatchReason ?? "Ứng viên ngữ nghĩa trong top-K.",
                    rc.Content.PreventionAdvice);

                db.AnalysisPatternRefs.Add(new AnalysisPatternRefEntity
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = workspaceId,
                    AnalysisId = trackedAttempt.Id,
                    PatternId = rc.PatternId,
                    VersionId = rc.VersionId,
                    VersionNo = rc.VersionNo,
                    Rank = i + 1,
                    Similarity = rc.Similarity,
                    Cited = citedClaim is not null,
                    SnapshotJson = JsonSerializer.Serialize(snapshot, JsonOpts)
                });
            }

            trackedReport.Status = DomainStates.Report.Analyzed;
            trackedReport.UpdatedAt = DateTimeOffset.UtcNow;

            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // R13: Clean up cancelled in-flight attempt immediately so report is never left orphaned in 'analyzing'
            await CleanupFailedOrCancelledAttemptAsync(
                workspaceId,
                initialGeneration,
                reportId,
                attempt.Id,
                observedRetrievalStatus,
                "ANALYSIS_CANCELLED",
                "Yêu cầu phân tích đã bị hủy bởi phía gọi; có thể chạy phân tích lại.");
            throw;
        }
        catch (Exception ex)
        {
            var errCode = ex is ApiProblemException ape ? ape.ErrorCode : "ANALYSIS_FAILED";
            var errMsg = ex is ApiProblemException apeMsg
                ? apeMsg.Detail
                : "Phân tích AI không thành công. Không trả kết luận an toàn giả; bạn có thể thử lại.";

            await CleanupFailedOrCancelledAttemptAsync(
                workspaceId,
                initialGeneration,
                reportId,
                attempt.Id,
                observedRetrievalStatus,
                errCode,
                errMsg);

            if (ex is ApiProblemException) throw;
            throw new ApiProblemException(
                StatusCodes.Status503ServiceUnavailable,
                "ANALYSIS_EXECUTION_FAILED",
                "Phân tích báo cáo thất bại",
                "Không thể hoàn tất phân tích AI cho báo cáo này. Trạng thái đã được ghi nhận là failed để thử lại.");
        }

        return await GetReportDetailAsync(reportId, ct);
    }

    public async Task<PagedResponse<ReportListItemDto>> ListReportsAsync(
        string? statusFilter,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        sessionContext.EnsureAuthenticated();
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var query = db.Reports.AsNoTracking()
            .Where(r => r.WorkspaceId == sessionContext.WorkspaceId);

        if (sessionContext.Role != DomainStates.Role.Analyst)
        {
            query = query.Where(r => r.ReporterSubjectId == sessionContext.ReporterSubjectId);
        }

        if (!string.IsNullOrWhiteSpace(statusFilter))
        {
            var normStatus = statusFilter.Trim().ToLowerInvariant();
            query = query.Where(r => r.Status == normStatus);
        }

        var total = await query.CountAsync(ct);
        var reports = await query
            .OrderByDescending(r => r.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var reportIds = reports.Select(r => r.Id).ToList();
        var latestAnalyses = await db.Analyses.AsNoTracking()
            .Where(a => a.WorkspaceId == sessionContext.WorkspaceId && reportIds.Contains(a.ReportId) && !a.InFlight && a.RiskLevel != null)
            .ToListAsync(ct);

        var latestByReport = latestAnalyses
            .GroupBy(a => a.ReportId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.AttemptNo).First());

        var items = reports.Select(r =>
        {
            latestByReport.TryGetValue(r.Id, out var latest);
            string? suspectedType = null;
            if (latest?.ExtractionJson is not null)
            {
                var ext = JsonSerializer.Deserialize<ExtractionSchemaDto>(latest.ExtractionJson, JsonOpts);
                suspectedType = ext?.SuspectedType;
            }

            var preview = r.SourceTextRedacted.Length <= 140
                ? r.SourceTextRedacted
                : r.SourceTextRedacted[..140] + "…";

            return new ReportListItemDto(
                r.Id,
                r.Status,
                preview,
                latest?.RiskLevel,
                suspectedType,
                latest?.RetrievalStatus,
                r.CreatedAt);
        }).ToList();

        return new PagedResponse<ReportListItemDto>(items, page, pageSize, total);
    }

    public async Task<object> GetReportDetailAsync(Guid reportId, CancellationToken ct)
    {
        sessionContext.EnsureAuthenticated();
        var workspaceId = sessionContext.WorkspaceId;
        var isAnalyst = sessionContext.Role == DomainStates.Role.Analyst;

        var report = await db.Reports.AsNoTracking()
            .FirstOrDefaultAsync(r => r.WorkspaceId == workspaceId && r.Id == reportId, ct);

        if (report is null || (!isAnalyst && report.ReporterSubjectId != sessionContext.ReporterSubjectId))
        {
            throw new ApiProblemException(404, "REPORT_NOT_FOUND", "Không tìm thấy báo cáo", "Báo cáo không tồn tại hoặc không thuộc quyền truy cập.");
        }

        var attempts = await db.Analyses.AsNoTracking()
            .Where(a => a.WorkspaceId == workspaceId && a.ReportId == reportId)
            .OrderByDescending(a => a.AttemptNo)
            .ToListAsync(ct);

        var latestAttempt = attempts.FirstOrDefault();
        var latestCompleted = attempts.FirstOrDefault(a => !a.InFlight && a.AssessmentJson != null);

        StoredAssessmentRecord? storedAssessment = null;
        ExtractionSchemaDto? extraction = null;
        List<AnalysisPatternRefEntity> patternRefs = [];
        Dictionary<Guid, PatternCardEntity> cardStatusLookup = [];

        if (latestCompleted is not null)
        {
            storedAssessment = JsonSerializer.Deserialize<StoredAssessmentRecord>(latestCompleted.AssessmentJson!, JsonOpts);
            if (latestCompleted.ExtractionJson is not null)
            {
                extraction = JsonSerializer.Deserialize<ExtractionSchemaDto>(latestCompleted.ExtractionJson, JsonOpts);
            }

            patternRefs = await db.AnalysisPatternRefs.AsNoTracking()
                .Where(p => p.WorkspaceId == workspaceId && p.AnalysisId == latestCompleted.Id && p.Cited)
                .OrderBy(p => p.Rank)
                .ToListAsync(ct);

            var cardIds = patternRefs.Select(p => p.PatternId).Distinct().ToList();
            if (cardIds.Count > 0)
            {
                cardStatusLookup = await db.PatternCards.AsNoTracking()
                    .Where(c => c.WorkspaceId == workspaceId && cardIds.Contains(c.Id))
                    .ToDictionaryAsync(c => c.Id, ct);
            }
        }

        if (!isAnalyst)
        {
            ReporterAssessmentDto? repAssessment = null;
            if (latestCompleted is not null && storedAssessment is not null)
            {
                var pubCitations = patternRefs.Select(pr =>
                {
                    var snap = JsonSerializer.Deserialize<StoredCitationSnapshot>(pr.SnapshotJson, JsonOpts)!;
                    var cardState = ResolveHistoricalCardState(cardStatusLookup, pr.PatternId, pr.VersionId);
                    return new PatternCitationPublicDto(
                        snap.PatternCode,
                        snap.Title,
                        pr.VersionNo,
                        cardState,
                        snap.MatchReason,
                        snap.PreventionAdvice);
                }).ToList();

                repAssessment = new ReporterAssessmentDto(
                    storedAssessment.RiskLevel,
                    storedAssessment.Summary,
                    storedAssessment.MatchedIndicators,
                    storedAssessment.ExclusionChecks,
                    storedAssessment.Unknowns,
                    latestCompleted.RetrievalStatus,
                    pubCitations,
                    storedAssessment.Advice);
            }

            return new ReporterReportDetailResponse(
                report.Id,
                report.Status,
                report.SourceTextRedacted,
                report.CreatedAt,
                latestAttempt?.ErrorCode,
                latestAttempt?.ErrorMessage,
                repAssessment);
        }

        var entities = latestCompleted is null
            ? []
            : await db.Entities.AsNoTracking()
                .Where(e => e.WorkspaceId == workspaceId && e.AnalysisId == latestCompleted.Id)
                .OrderBy(e => e.SourceSpanStart)
                .Select(e => new VerifiedEntityDto(
                    e.Id,
                    e.Kind,
                    e.DisplayMasked,
                    e.SourceSpanStart,
                    e.SourceSpanLength,
                    e.IsGenericExcluded))
                .ToListAsync(ct);

        AnalystAssessmentDto? analystAssessment = null;
        if (latestCompleted is not null && storedAssessment is not null)
        {
            var citations = patternRefs.Select(pr =>
            {
                var snap = JsonSerializer.Deserialize<StoredCitationSnapshot>(pr.SnapshotJson, JsonOpts)!;
                var cardState = ResolveHistoricalCardState(cardStatusLookup, pr.PatternId, pr.VersionId);
                return new PatternCitationAnalystDto(
                    pr.PatternId,
                    pr.VersionId,
                    snap.PatternCode,
                    snap.Title,
                    pr.VersionNo,
                    Math.Round(pr.Similarity, 3),
                    cardState,
                    snap.MatchReason,
                    snap.PreventionAdvice);
            }).ToList();

            analystAssessment = new AnalystAssessmentDto(
                latestCompleted.Id,
                latestCompleted.AttemptNo,
                storedAssessment.RiskLevel,
                storedAssessment.Summary,
                storedAssessment.MatchedIndicators,
                storedAssessment.ExclusionChecks,
                storedAssessment.Unknowns,
                latestCompleted.RetrievalStatus,
                citations,
                storedAssessment.Advice,
                latestCompleted.LlmModel,
                latestCompleted.EmbeddingModel,
                latestCompleted.DurationMs,
                latestCompleted.CompletedAt ?? latestCompleted.StartedAt);
        }

        var placeholders = JsonSerializer.Deserialize<Dictionary<string, int>>(report.RedactionSummaryJson, JsonOpts) ?? [];
        return new AnalystReportDetailResponse(
            report.Id,
            report.Status,
            report.SourceTextRedacted,
            placeholders,
            report.CreatedAt,
            latestAttempt?.ErrorCode,
            latestAttempt?.ErrorMessage,
            extraction,
            entities,
            analystAssessment);
    }

    internal static ExtractionSchemaDto ValidateAndGroundExtraction(string sourceText, ExtractionAiPayload raw)
    {
        var suspectedType = DomainStates.SuspectedType.All.Contains(raw.SuspectedType)
            ? raw.SuspectedType
            : DomainStates.SuspectedType.Unknown;

        var groundedIndicators = new List<IndicatorEvidenceDto>();
        foreach (var ind in (raw.Indicators ?? []).Take(10))
        {
            if (string.IsNullOrWhiteSpace(ind.Kind)) continue;
            var span = RedactionAndEntityService.ResolveUniqueQuoteSpan(sourceText, ind.Quote);
            if (span is { } validSpan)
            {
                groundedIndicators.Add(new IndicatorEvidenceDto(
                    ind.Kind.Trim(),
                    sourceText.Substring(validSpan.Start, validSpan.Length),
                    validSpan.Start,
                    validSpan.Length,
                    true));
            }
            // Ungrounded quotes are explicitly discarded from verified evidence per Invariant 5 & T03
        }

        return new ExtractionSchemaDto(
            "1",
            suspectedType,
            TrimBound(raw.ClaimedRole, 80),
            TrimBound(raw.RequestedAction, 80),
            SanitizeList(raw.BehaviorSteps, 10, 64),
            groundedIndicators,
            SanitizeList(raw.Exclusions, 8, 120),
            SanitizeList(raw.Unknowns, 8, 120));
    }

    internal static ValidatedAssessmentBundle ValidateAssessmentOutput(
        string sourceText,
        AssessmentAiPayload raw,
        IReadOnlyList<RetrievedCardContext> retrievedWhitelist)
    {
        if (!DomainStates.RiskLevel.All.Contains(raw.RiskLevel))
        {
            throw new ApiProblemException(503, "AI_INVALID_RISK_LEVEL", "Nhãn mức rủi ro không hợp lệ", "Mô hình trả về nhãn rủi ro ngoài danh mục cho phép.");
        }

        if (string.IsNullOrWhiteSpace(raw.Summary))
        {
            throw new ApiProblemException(503, "AI_EMPTY_SUMMARY", "Thiếu tóm tắt đánh giá", "Mô hình không cung cấp tóm tắt đánh giá.");
        }

        var whitelistMap = retrievedWhitelist.ToDictionary(c => (c.PatternId, c.VersionNo));
        var validatedCitations = new List<CitedCardClaim>();

        foreach (var claim in raw.CitedPatterns ?? [])
        {
            if (!whitelistMap.TryGetValue((claim.PatternId, claim.VersionNo), out var matchedCard))
            {
                // Invariant 5 & T14: Reject fabricated or non-active card references!
                throw new ApiProblemException(
                    StatusCodes.Status503ServiceUnavailable,
                    "AI_BOGUS_CITATION_REJECTED",
                    "Từ chối trích dẫn Pattern Card không tồn tại",
                    "Mô hình tham chiếu tới một Pattern Card không nằm trong tập tri thức đã duyệt hợp lệ.");
            }

            if (validatedCitations.All(x => x.Card.VersionId != matchedCard.VersionId))
            {
                validatedCitations.Add(new CitedCardClaim(matchedCard, TrimBound(claim.MatchReason, 300) ?? "Tương đồng cấu trúc hành vi đã kiểm chứng."));
            }
        }

        var verifiedIndicators = new List<IndicatorEvidenceDto>();
        foreach (var ind in (raw.MatchedIndicators ?? []).Take(10))
        {
            var span = RedactionAndEntityService.ResolveUniqueQuoteSpan(sourceText, ind.Quote);
            if (span is { } validSpan)
            {
                verifiedIndicators.Add(new IndicatorEvidenceDto(
                    ind.Kind.Trim(),
                    sourceText.Substring(validSpan.Start, validSpan.Length),
                    validSpan.Start,
                    validSpan.Length,
                    true));
            }
        }

        var advice = SanitizeList(raw.Advice, 6, 240);
        if (advice.Count == 0)
        {
            advice = ["Xác minh thông tin trực tiếp qua kênh chính thức độc lập trước khi thực hiện giao dịch."];
        }

        var exclusionChecks = (raw.ExclusionChecks ?? [])
            .Take(8)
            .Select(e => new ExclusionCheckDto(
                TrimBound(e.Condition, 160) ?? "Điều kiện loại trừ",
                e.Status is "matched" or "not_matched" or "unknown" ? e.Status : "unknown",
                TrimBound(e.Rationale, 300) ?? string.Empty))
            .ToList();

        return new ValidatedAssessmentBundle(
            raw.RiskLevel,
            TrimBound(raw.Summary, 600)!,
            verifiedIndicators,
            exclusionChecks,
            SanitizeList(raw.Unknowns, 8, 140),
            validatedCitations,
            advice);
    }

    private async Task CreateCandidateEvidenceLinksAsync(
        Guid workspaceId,
        Guid currentReportId,
        List<ExtractedEntityRecord> currentEntities,
        CancellationToken ct)
    {
        var eligible = currentEntities.Where(e => e.Verified && !e.IsGenericExcluded).ToList();
        if (eligible.Count == 0) return;

        var hmacKeys = eligible.Select(e => e.NormalizedKeyHmac).Distinct().ToList();

        // Find latest completed analysis per peer report in the same workspace
        var peerEntities = await (
            from pe in db.Entities.AsNoTracking()
            join r in db.Reports.AsNoTracking() on new { pe.WorkspaceId, Id = pe.ReportId } equals new { r.WorkspaceId, r.Id }
            where pe.WorkspaceId == workspaceId
                  && pe.ReportId != currentReportId
                  && pe.Verified
                  && !pe.IsGenericExcluded
                  && hmacKeys.Contains(pe.NormalizedKeyHmac)
                  && r.Status == DomainStates.Report.Analyzed
            select pe
        ).ToListAsync(ct);

        if (peerEntities.Count == 0) return;

        var existingLinks = await db.EvidenceLinks.AsNoTracking()
            .Where(l => l.WorkspaceId == workspaceId &&
                        (l.LeftReportId == currentReportId || l.RightReportId == currentReportId))
            .Select(l => new { l.LeftReportId, l.RightReportId, l.EntityKind, l.EvidenceKey })
            .ToListAsync(ct);

        var existingSet = existingLinks
            .Select(x => (x.LeftReportId, x.RightReportId, x.EntityKind, x.EvidenceKey))
            .ToHashSet();

        foreach (var curr in eligible)
        {
            var matchingPeers = peerEntities
                .Where(p => p.Kind == curr.Kind && p.NormalizedKeyHmac == curr.NormalizedKeyHmac)
                .GroupBy(p => p.ReportId)
                .Select(g => g.First());

            foreach (var peer in matchingPeers)
            {
                var (leftReport, rightReport) = RedactionAndEntityService.CanonicalPair(currentReportId, peer.ReportId);
                var tupleKey = (leftReport, rightReport, curr.Kind, curr.NormalizedKeyHmac);
                if (!existingSet.Add(tupleKey)) continue;

                var leftEntityId = leftReport == currentReportId ? curr.Id : peer.Id;
                var rightEntityId = rightReport == currentReportId ? curr.Id : peer.Id;

                db.EvidenceLinks.Add(new EvidenceLinkEntity
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = workspaceId,
                    LeftReportId = leftReport,
                    RightReportId = rightReport,
                    EntityKind = curr.Kind,
                    EvidenceKey = curr.NormalizedKeyHmac,
                    DisplayMasked = curr.DisplayMasked,
                    Strength = "shared_identifier",
                    LeftEntityId = leftEntityId,
                    RightEntityId = rightEntityId,
                    State = DomainStates.EvidenceState.Candidate,
                    CreatedAt = DateTimeOffset.UtcNow
                });
            }
        }
    }

    private async Task<bool> AreAllRetrievedVersionsStillActiveAsync(
        Guid workspaceId,
        IReadOnlyList<RetrievedCardContext> contexts,
        CancellationToken ct)
    {
        var versionIds = contexts.Select(c => c.VersionId).Distinct().ToList();
        var activeCount = await (
            from v in db.PatternVersions.AsNoTracking()
            join c in db.PatternCards.AsNoTracking() on new { v.WorkspaceId, Id = v.PatternId } equals new { c.WorkspaceId, c.Id }
            where v.WorkspaceId == workspaceId
                  && versionIds.Contains(v.Id)
                  && v.State == DomainStates.VersionState.Approved
                  && c.Status == DomainStates.CardStatus.Active
                  && c.ActiveVersionId == v.Id
            select v.Id
        ).CountAsync(ct);

        return activeCount == versionIds.Count;
    }

    private async Task CleanupFailedOrCancelledAttemptAsync(
        Guid workspaceId,
        int expectedGeneration,
        Guid reportId,
        Guid attemptId,
        string retrievalStatus,
        string errorCode,
        string errorMessage)
    {
        db.ChangeTracker.Clear();
        var ws = await db.Workspaces.AsNoTracking().FirstOrDefaultAsync(w => w.Id == workspaceId, CancellationToken.None);
        if (ws is null || ws.Status != DomainStates.Workspace.Active || ws.Generation != expectedGeneration)
        {
            return;
        }

        var trackedAttempt = await db.Analyses
            .FirstOrDefaultAsync(a => a.WorkspaceId == workspaceId && a.Id == attemptId, CancellationToken.None);
        var trackedReport = await db.Reports
            .FirstOrDefaultAsync(r => r.WorkspaceId == workspaceId && r.Id == reportId, CancellationToken.None);

        if (trackedAttempt is null || trackedReport is null) return;

        var latestAttemptNo = await db.Analyses
            .Where(a => a.WorkspaceId == workspaceId && a.ReportId == reportId)
            .MaxAsync(a => a.AttemptNo, CancellationToken.None);

        if (trackedAttempt.InFlight)
        {
            trackedAttempt.InFlight = false;
            trackedAttempt.RetrievalStatus = retrievalStatus;
            trackedAttempt.ErrorCode = errorCode;
            trackedAttempt.ErrorMessage = TrimBound(errorMessage, 512);
            trackedAttempt.CompletedAt = DateTimeOffset.UtcNow;
        }

        // Only update report status if this attempt is still the latest attempt on the report
        if (trackedAttempt.AttemptNo == latestAttemptNo && trackedReport.Status == DomainStates.Report.Analyzing)
        {
            trackedReport.Status = DomainStates.Report.Failed;
            trackedReport.UpdatedAt = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(CancellationToken.None);
    }

    private static List<RetrievedCardContext> BuildRetrievedCardContexts(IReadOnlyList<PatternVectorHit> hits)
    {
        var list = new List<RetrievedCardContext>();
        foreach (var h in hits)
        {
            var content = JsonSerializer.Deserialize<PatternContentDto>(h.ContentJson, JsonOpts);
            if (content is null) continue;
            list.Add(new RetrievedCardContext(
                h.PatternId,
                h.VersionId,
                h.PatternCode,
                h.VersionNo,
                h.Similarity,
                content));
        }
        return list;
    }

    private static string ResolveHistoricalCardState(
        Dictionary<Guid, PatternCardEntity> lookup,
        Guid patternId,
        Guid citedVersionId)
    {
        if (!lookup.TryGetValue(patternId, out var card)) return "revoked";
        if (card.Status == DomainStates.CardStatus.Revoked) return "revoked";
        if (card.ActiveVersionId == citedVersionId) return "active";
        return "superseded";
    }

    private static string? TrimBound(string? input, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var t = input.Trim();
        return t.Length <= maxLen ? t : t[..maxLen];
    }

    private static List<string> SanitizeList(IReadOnlyList<string>? items, int maxItems, int maxLen)
    {
        if (items is null) return [];
        return items
            .Select(x => TrimBound(x, maxLen))
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x!)
            .Distinct(StringComparer.Ordinal)
            .Take(maxItems)
            .ToList();
    }

    private static int? SumNullable(params int?[] values)
    {
        var present = values.Where(v => v.HasValue).Select(v => v!.Value).ToList();
        return present.Count == 0 ? null : present.Sum();
    }

    internal sealed record CitedCardClaim(
        RetrievedCardContext Card,
        string MatchReason);

    internal sealed record ValidatedAssessmentBundle(
        string RiskLevel,
        string Summary,
        IReadOnlyList<IndicatorEvidenceDto> MatchedIndicators,
        IReadOnlyList<ExclusionCheckDto> ExclusionChecks,
        IReadOnlyList<string> Unknowns,
        IReadOnlyList<CitedCardClaim> CitedCards,
        IReadOnlyList<string> Advice);

    private sealed record StoredAssessmentRecord(
        string RiskLevel,
        string Summary,
        IReadOnlyList<IndicatorEvidenceDto> MatchedIndicators,
        IReadOnlyList<ExclusionCheckDto> ExclusionChecks,
        IReadOnlyList<string> Unknowns,
        IReadOnlyList<string> Advice);

    private sealed record StoredCitationSnapshot(
        string PatternCode,
        string Title,
        int VersionNo,
        string MatchReason,
        IReadOnlyList<string> PreventionAdvice);
}
