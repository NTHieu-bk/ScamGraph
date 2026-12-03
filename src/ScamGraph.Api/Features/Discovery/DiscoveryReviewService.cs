using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Features.Patterns;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;
using ScamGraph.Api.Infrastructure.Security;

namespace ScamGraph.Api.Features.Discovery;

public sealed class DiscoveryReviewService(
    ScamGraphDbContext db,
    WorkspaceSessionContext sessionContext,
    QuotaAndConcurrencyGuard quotaGuard,
    RedactionAndEntityService redactionService,
    PatternLifecycleService patternLifecycle,
    IOptions<AiOptions> aiOptions,
    IOptions<DiscoveryOptions> discoveryOptions,
    IOptions<FeatureFlagsOptions> featureFlagsOptions)
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private static readonly HashSet<string> AllowedStatuses =
    [
        DomainStates.DiscoveryCandidateStatus.PendingReview,
        DomainStates.DiscoveryCandidateStatus.Dismissed,
        DomainStates.DiscoveryCandidateStatus.DraftCreated,
        DomainStates.DiscoveryCandidateStatus.Stale
    ];

    private readonly AiOptions _aiOpts = aiOptions.Value;
    private readonly DiscoveryOptions _discOpts = discoveryOptions.Value;
    private readonly FeatureFlagsOptions _features = featureFlagsOptions.Value;

    // Internal test hooks for verifying rollback & concurrency against real PostgreSQL
    internal Func<Task>? BeforeDraftAiPersistenceForTesting { get; set; }
    internal Action? InjectTransactionFailureForTesting { get; set; }

    public async Task<PagedResponse<DiscoveryCandidateListItemDto>> ListCandidatesAsync(
        string? statusFilter,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        EnsureDiscoveryEnabledAndAnalyst();
        var workspaceId = sessionContext.WorkspaceId;
        var generation = sessionContext.WorkspaceGeneration;

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var query = db.DiscoveryCandidates.AsNoTracking()
            .Where(c => c.WorkspaceId == workspaceId && c.WorkspaceGeneration == generation);

        if (!string.IsNullOrWhiteSpace(statusFilter))
        {
            var normalizedStatus = statusFilter.Trim().ToLowerInvariant();
            if (!AllowedStatuses.Contains(normalizedStatus))
            {
                throw new ApiProblemException(
                    StatusCodes.Status422UnprocessableEntity,
                    "INVALID_DISCOVERY_FILTER",
                    "Bộ lọc trạng thái không hợp lệ",
                    "Trạng thái Discovery hợp lệ: pending_review, dismissed, draft_created, stale.");
            }
            query = query.Where(c => c.Status == normalizedStatus);
        }

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(c => c.CreatedAt)
            .ThenBy(c => c.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var memberCounts = await db.DiscoveryCandidateReports.AsNoTracking()
            .Where(m => m.WorkspaceId == workspaceId && rows.Select(r => r.Id).Contains(m.CandidateId))
            .GroupBy(m => m.CandidateId)
            .Select(g => new { CandidateId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.CandidateId, x => x.Count, ct);

        var liveActivePairs = await GetCurrentActiveCardPairsAsync(workspaceId, ct);

        var items = new List<DiscoveryCandidateListItemDto>(rows.Count);
        foreach (var row in rows)
        {
            var (isStale, staleReason) = await EvaluateLiveStalenessReadOnlyAsync(row, generation, liveActivePairs, ct);
            items.Add(new DiscoveryCandidateListItemDto(
                row.Id,
                row.Status,
                isStale,
                staleReason,
                row.Summary,
                memberCounts.GetValueOrDefault(row.Id, 0),
                row.Cohesion,
                row.MeanSimilarity,
                row.BestPatternSimilarity,
                row.NoveltyScore,
                row.CoverageStatus,
                row.CreatedAt,
                row.UpdatedAt,
                row.RevisionToken,
                row.DraftPatternId,
                row.DraftVersionId));
        }

        return new PagedResponse<DiscoveryCandidateListItemDto>(items, page, pageSize, total);
    }

    public async Task<DiscoveryCandidateDetailDto> GetCandidateDetailAsync(Guid candidateId, CancellationToken ct)
    {
        EnsureDiscoveryEnabledAndAnalyst();
        var workspaceId = sessionContext.WorkspaceId;
        var generation = sessionContext.WorkspaceGeneration;

        var candidate = await db.DiscoveryCandidates.AsNoTracking()
            .FirstOrDefaultAsync(c => c.WorkspaceId == workspaceId && c.Id == candidateId, ct);
        if (candidate is null)
        {
            throw new ApiProblemException(
                StatusCodes.Status404NotFound,
                "DISCOVERY_CANDIDATE_NOT_FOUND",
                "Không tìm thấy nhóm hành vi đề xuất",
                "Đề xuất không tồn tại trong workspace hiện tại.");
        }

        var memberLinks = await db.DiscoveryCandidateReports.AsNoTracking()
            .Where(m => m.WorkspaceId == workspaceId && m.CandidateId == candidateId)
            .OrderByDescending(m => m.IsRepresentative)
            .ThenByDescending(m => m.SimilarityToMedoid)
            .ThenBy(m => m.ReportId)
            .ToListAsync(ct);

        var reportIds = memberLinks.Select(m => m.ReportId).ToList();
        var analysisIds = memberLinks.Select(m => m.AnalysisId).ToList();

        var reports = await db.Reports.AsNoTracking()
            .Where(r => r.WorkspaceId == workspaceId && reportIds.Contains(r.Id))
            .ToDictionaryAsync(r => r.Id, ct);

        var analyses = await db.Analyses.AsNoTracking()
            .Where(a => a.WorkspaceId == workspaceId && analysisIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, ct);

        var members = new List<DiscoveryCandidateMemberDto>(memberLinks.Count);
        foreach (var link in memberLinks)
        {
            reports.TryGetValue(link.ReportId, out var r);
            analyses.TryGetValue(link.AnalysisId, out var a);

            var extraction = a?.ExtractionJson is not null
                ? JsonSerializer.Deserialize<ExtractionSchemaDto>(a.ExtractionJson, JsonOpts)
                : null;
            var assessment = a?.AssessmentJson is not null
                ? JsonSerializer.Deserialize<StoredAssessmentLight>(a.AssessmentJson, JsonOpts)
                : null;

            var groundedIndicators = (extraction?.Indicators ?? [])
                .Where(i => i.GroundedInSource)
                .ToList();
            var exclusions = assessment?.ExclusionChecks ?? [];
            var preview = r?.SourceTextRedacted ?? string.Empty;
            if (preview.Length > 160) preview = preview[..160] + "...";

            members.Add(new DiscoveryCandidateMemberDto(
                link.ReportId,
                link.AnalysisId,
                preview,
                extraction?.SuspectedType ?? DomainStates.SuspectedType.Unknown,
                a?.RiskLevel ?? DomainStates.RiskLevel.InsufficientInformation,
                link.SimilarityToMedoid,
                link.IsRepresentative,
                r?.CreatedAt ?? candidate.CreatedAt,
                groundedIndicators,
                exclusions));
        }

        DiscoveryBestPatternDto? bestPattern = null;
        if (candidate.BestPatternId.HasValue && candidate.BestPatternVersionId.HasValue && candidate.BestPatternSimilarity.HasValue)
        {
            var card = await db.PatternCards.AsNoTracking()
                .FirstOrDefaultAsync(p => p.WorkspaceId == workspaceId && p.Id == candidate.BestPatternId.Value, ct);
            var ver = await db.PatternVersions.AsNoTracking()
                .FirstOrDefaultAsync(v => v.WorkspaceId == workspaceId && v.Id == candidate.BestPatternVersionId.Value, ct);
            if (card is not null && ver is not null)
            {
                bestPattern = new DiscoveryBestPatternDto(
                    card.Id,
                    ver.Id,
                    card.Code,
                    card.Title,
                    ver.VersionNo,
                    candidate.BestPatternSimilarity.Value);
            }
        }

        var liveActivePairs = await GetCurrentActiveCardPairsAsync(workspaceId, ct);
        var (isStale, staleReason) = await EvaluateLiveStalenessReadOnlyAsync(candidate, generation, liveActivePairs, ct);

        return new DiscoveryCandidateDetailDto(
            candidate.Id,
            candidate.Status,
            isStale,
            staleReason,
            candidate.Summary,
            members.Count,
            candidate.Cohesion,
            candidate.MeanSimilarity,
            candidate.BestPatternSimilarity,
            candidate.NoveltyScore,
            candidate.CoverageStatus,
            candidate.AsOf,
            candidate.LookbackDays,
            candidate.AlgorithmVersion,
            candidate.Model,
            candidate.Dimension,
            candidate.DescriptorVersion,
            candidate.RevisionToken,
            candidate.CreatedAt,
            candidate.UpdatedAt,
            bestPattern,
            candidate.ReviewReason,
            candidate.ReviewedAt,
            candidate.DraftPatternId,
            candidate.DraftVersionId,
            members);
    }

    public async Task<DiscoveryCandidateDetailDto> DismissCandidateAsync(
        Guid candidateId,
        DismissDiscoveryCandidateRequest request,
        CancellationToken ct)
    {
        EnsureDiscoveryEnabledAndAnalyst();
        var workspaceId = sessionContext.WorkspaceId;
        var generation = sessionContext.WorkspaceGeneration;
        var reason = ValidateAndSanitizeReason(request.Reason);

        using var draftGuard = quotaGuard.AcquireDiscoveryDraftSingleFlight(candidateId);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var isPg = WorkspaceLockHelper.IsPostgres(db);
        await WorkspaceLockHelper.LockActiveWorkspaceAsync(
            db,
            workspaceId,
            generation,
            ct,
            "Workspace đã đặt lại",
            "Không thể cập nhật đề xuất của thế hệ workspace cũ.");

        var candidate = isPg
            ? await db.DiscoveryCandidates
                .FromSqlInterpolated($"SELECT * FROM discovery_candidates WHERE \"WorkspaceId\" = {workspaceId} AND \"Id\" = {candidateId} FOR UPDATE")
                .FirstOrDefaultAsync(ct)
            : await db.DiscoveryCandidates
                .FirstOrDefaultAsync(c => c.WorkspaceId == workspaceId && c.Id == candidateId, ct);

        if (candidate is null)
        {
            throw new ApiProblemException(StatusCodes.Status404NotFound, "DISCOVERY_CANDIDATE_NOT_FOUND", "Không tìm thấy nhóm đề xuất", "Đề xuất không tồn tại trong workspace hiện tại.");
        }

        EnsureRevisionToken(candidate.RevisionToken, request.RevisionToken);

        if (candidate.Status != DomainStates.DiscoveryCandidateStatus.PendingReview)
        {
            throw new ApiProblemException(
                StatusCodes.Status409Conflict,
                "DISCOVERY_NOT_PENDING",
                "Đề xuất không ở trạng thái chờ rà soát",
                $"Không thể bỏ qua đề xuất đang ở trạng thái '{candidate.Status}'.");
        }

        var now = DateTimeOffset.UtcNow;
        candidate.Status = DomainStates.DiscoveryCandidateStatus.Dismissed;
        candidate.ReviewReason = reason;
        candidate.ReviewedBySessionId = sessionContext.SessionId;
        candidate.ReviewedAt = now;
        candidate.UpdatedAt = now;
        candidate.RevisionToken = SessionCookieHelper.GenerateOpaqueToken();

        db.AuditEvents.Add(new AuditEventEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            ActorSessionId = sessionContext.SessionId,
            ActorRole = sessionContext.Role,
            Action = "discovery_candidate_dismissed",
            TargetType = "discovery_candidate",
            TargetId = candidateId,
            Reason = reason,
            CreatedAt = now
        });

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return await GetCandidateDetailAsync(candidateId, ct);
    }

    public async Task<(CreateDraftFromCandidateResponse Response, bool CreatedNew)> CreateDraftFromCandidateAsync(
        Guid candidateId,
        CreateDraftFromCandidateRequest request,
        CancellationToken ct)
    {
        EnsureDiscoveryEnabledAndAnalyst();
        var workspaceId = sessionContext.WorkspaceId;
        var initialGeneration = sessionContext.WorkspaceGeneration;

        if (!request.ReviewConfirmed)
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "REVIEW_CONFIRMATION_REQUIRED",
                "Chưa xác nhận rà soát báo cáo nguồn",
                "Chuyên viên cần xác nhận đã rà soát các báo cáo nguồn trong nhóm trước khi tạo Pattern Card nháp.");
        }

        var reason = ValidateAndSanitizeReason(request.Reason);
        var isPg = db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;

        using var singleFlight = quotaGuard.AcquireDiscoveryDraftSingleFlight(candidateId);

        // 1. Pre-check candidate status, revision & staleness outside DB lock and BEFORE charging AI quota
        var preCandidate = await db.DiscoveryCandidates.AsNoTracking()
            .FirstOrDefaultAsync(c => c.WorkspaceId == workspaceId && c.Id == candidateId, ct);
        if (preCandidate is null)
        {
            throw new ApiProblemException(StatusCodes.Status404NotFound, "DISCOVERY_CANDIDATE_NOT_FOUND", "Không tìm thấy nhóm đề xuất", "Đề xuất không tồn tại trong workspace hiện tại.");
        }

        if (preCandidate.Status == DomainStates.DiscoveryCandidateStatus.DraftCreated &&
            preCandidate.DraftPatternId.HasValue &&
            preCandidate.DraftVersionId.HasValue)
        {
            var livePatternStatus = await db.PatternCards.AsNoTracking()
                .Where(c => c.WorkspaceId == workspaceId && c.Id == preCandidate.DraftPatternId.Value)
                .Select(c => c.Status)
                .FirstOrDefaultAsync(ct) ?? DomainStates.CardStatus.DraftOnly;

            return (new CreateDraftFromCandidateResponse(
                candidateId,
                DomainStates.DiscoveryCandidateStatus.DraftCreated,
                preCandidate.DraftPatternId.Value,
                preCandidate.DraftVersionId.Value,
                livePatternStatus), false);
        }

        EnsureRevisionToken(preCandidate.RevisionToken, request.RevisionToken);

        if (preCandidate.Status == DomainStates.DiscoveryCandidateStatus.Stale)
        {
            throw new ApiProblemException(StatusCodes.Status409Conflict, "DISCOVERY_STALE", "Nhóm đề xuất đã lỗi thời", "Dữ liệu nguồn hoặc tri thức nền đã thay đổi. Vui lòng quét lại.");
        }

        if (preCandidate.Status != DomainStates.DiscoveryCandidateStatus.PendingReview)
        {
            throw new ApiProblemException(StatusCodes.Status409Conflict, "DISCOVERY_NOT_PENDING", "Đề xuất không ở trạng thái chờ rà soát", $"Đề xuất đang ở trạng thái '{preCandidate.Status}'.");
        }

        var preStaleness = await CheckTransactionStalenessOrCoverageAsync(preCandidate, workspaceId, initialGeneration, isPg, ct);
        if (preStaleness.IsStale)
        {
            await TryMarkPendingCandidateStaleAsync(workspaceId, candidateId, preStaleness.Reason!, ct);
            throw new ApiProblemException(
                StatusCodes.Status409Conflict,
                preStaleness.ErrorCode ?? "DISCOVERY_STALE",
                "Nhóm đề xuất đã hết hiệu lực",
                preStaleness.Reason!);
        }

        var memberLinks = await db.DiscoveryCandidateReports.AsNoTracking()
            .Where(m => m.WorkspaceId == workspaceId && m.CandidateId == candidateId)
            .OrderByDescending(m => m.IsRepresentative)
            .ThenBy(m => m.ReportId)
            .ToListAsync(ct);

        var sourceReportIds = memberLinks.Select(m => m.ReportId).ToList();

        // 2. Call AI Draft preparation strictly OUTSIDE database lock & transaction
        var prepared = await patternLifecycle.PrepareDraftInternalAsync(workspaceId, sourceReportIds, ct);

        if (BeforeDraftAiPersistenceForTesting is not null)
        {
            await BeforeDraftAiPersistenceForTesting();
        }

        // 3. Atomic commit in consistent lock order: workspaces -> discovery_candidates -> pattern_cards/versions/sources/audit
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await WorkspaceLockHelper.LockActiveWorkspaceAsync(
            db,
            workspaceId,
            initialGeneration,
            ct,
            "Workspace đã đặt lại trong khi đang tạo bản nháp",
            "Thao tác tạo bản nháp từ thế hệ workspace cũ đã bị hủy.");

        var candidate = isPg
            ? await db.DiscoveryCandidates
                .FromSqlInterpolated($"SELECT * FROM discovery_candidates WHERE \"WorkspaceId\" = {workspaceId} AND \"Id\" = {candidateId} FOR UPDATE")
                .FirstOrDefaultAsync(ct)
            : await db.DiscoveryCandidates
                .FirstOrDefaultAsync(c => c.WorkspaceId == workspaceId && c.Id == candidateId, ct);

        if (candidate is null)
        {
            throw new ApiProblemException(StatusCodes.Status404NotFound, "DISCOVERY_CANDIDATE_NOT_FOUND", "Không tìm thấy nhóm đề xuất", "Đề xuất không tồn tại.");
        }

        if (candidate.Status == DomainStates.DiscoveryCandidateStatus.DraftCreated &&
            candidate.DraftPatternId.HasValue &&
            candidate.DraftVersionId.HasValue)
        {
            var livePatternStatus = await db.PatternCards.AsNoTracking()
                .Where(c => c.WorkspaceId == workspaceId && c.Id == candidate.DraftPatternId.Value)
                .Select(c => c.Status)
                .FirstOrDefaultAsync(ct) ?? DomainStates.CardStatus.DraftOnly;

            await tx.RollbackAsync(ct);
            return (new CreateDraftFromCandidateResponse(
                candidateId,
                DomainStates.DiscoveryCandidateStatus.DraftCreated,
                candidate.DraftPatternId.Value,
                candidate.DraftVersionId.Value,
                livePatternStatus), false);
        }

        EnsureRevisionToken(candidate.RevisionToken, request.RevisionToken);

        if (candidate.Status != DomainStates.DiscoveryCandidateStatus.PendingReview)
        {
            throw new ApiProblemException(StatusCodes.Status409Conflict, "DISCOVERY_NOT_PENDING", "Đề xuất không còn chờ rà soát", $"Đề xuất đang ở trạng thái '{candidate.Status}'.");
        }

        var commitStaleness = await CheckTransactionStalenessOrCoverageAsync(candidate, workspaceId, initialGeneration, isPg, ct);
        if (commitStaleness.IsStale)
        {
            throw new ApiProblemException(
                StatusCodes.Status409Conflict,
                commitStaleness.ErrorCode ?? "DISCOVERY_STALE",
                "Nhóm đề xuất vừa thay đổi trong khi tạo bản nháp",
                commitStaleness.Reason!);
        }

        var persisted = await patternLifecycle.PersistPreparedDraftInTransactionAsync(
            workspaceId,
            initialGeneration,
            prepared,
            ct);

        InjectTransactionFailureForTesting?.Invoke();

        var now = DateTimeOffset.UtcNow;
        candidate.Status = DomainStates.DiscoveryCandidateStatus.DraftCreated;
        candidate.DraftPatternId = persisted.CardId;
        candidate.DraftVersionId = persisted.VersionId;
        candidate.ReviewReason = reason;
        candidate.ReviewedBySessionId = sessionContext.SessionId;
        candidate.ReviewedAt = now;
        candidate.UpdatedAt = now;
        candidate.RevisionToken = SessionCookieHelper.GenerateOpaqueToken();

        db.AuditEvents.Add(new AuditEventEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            ActorSessionId = sessionContext.SessionId,
            ActorRole = sessionContext.Role,
            Action = "discovery_draft_created",
            TargetType = "discovery_candidate",
            TargetId = candidateId,
            Reason = reason,
            CreatedAt = now
        });

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return (new CreateDraftFromCandidateResponse(
            candidateId,
            DomainStates.DiscoveryCandidateStatus.DraftCreated,
            persisted.CardId,
            persisted.VersionId,
            DomainStates.CardStatus.DraftOnly), true);
    }

    private void EnsureDiscoveryEnabledAndAnalyst()
    {
        if (!_features.DiscoveryEnabled)
        {
            throw new ApiProblemException(
                StatusCodes.Status404NotFound,
                "FEATURE_DISABLED",
                "Tính năng Discovery chưa được bật",
                "Tính năng Khám phá thủ đoạn mới hiện đang tắt theo cấu hình hệ thống.");
        }
        sessionContext.EnsureAnalyst();
    }

    private string ValidateAndSanitizeReason(string? reason)
    {
        var clean = redactionService.SanitizeAuditReason(reason ?? string.Empty);
        if (clean.Length is < 5 or > 1000)
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "REVIEW_REASON_REQUIRED",
                "Lý do rà soát không hợp lệ",
                "Cần nhập lý do rà soát tối thiểu 5 ký tự (tối đa 1000 ký tự).");
        }
        return clean;
    }

    private static void EnsureRevisionToken(string expected, string? provided)
    {
        if (string.IsNullOrWhiteSpace(provided) || !string.Equals(expected, provided.Trim(), StringComparison.Ordinal))
        {
            throw new ApiProblemException(
                StatusCodes.Status409Conflict,
                "REVISION_CONFLICT",
                "Xung đột phiên bản đề xuất",
                "Đề xuất này đã thay đổi từ một thao tác khác. Vui lòng tải lại danh sách mới nhất.");
        }
    }

    private async Task<List<(Guid PatternId, Guid VersionId)>> GetCurrentActiveCardPairsAsync(Guid workspaceId, CancellationToken ct)
    {
        var cards = await db.PatternCards.AsNoTracking()
            .Where(c => c.WorkspaceId == workspaceId && c.Status == DomainStates.CardStatus.Active && c.ActiveVersionId != null)
            .Select(c => new { c.Id, VersionId = c.ActiveVersionId!.Value })
            .ToListAsync(ct);

        return cards
            .Select(c => (c.Id, c.VersionId))
            .OrderBy(p => p.Id.ToString("D"), StringComparer.Ordinal)
            .ThenBy(p => p.VersionId.ToString("D"), StringComparer.Ordinal)
            .ToList();
    }

    private async Task<(bool IsStale, string? Reason)> EvaluateLiveStalenessReadOnlyAsync(
        DiscoveryCandidateEntity candidate,
        int currentGeneration,
        List<(Guid PatternId, Guid VersionId)> liveActivePairs,
        CancellationToken ct)
    {
        if (candidate.Status == DomainStates.DiscoveryCandidateStatus.Stale)
        {
            return (true, "Đề xuất đã được đánh dấu lỗi thời sau lần quét hoặc thay đổi dữ liệu.");
        }

        if (candidate.WorkspaceGeneration != currentGeneration)
        {
            return (true, "Workspace đã chuyển sang thế hệ mới.");
        }

        if (candidate.Status != DomainStates.DiscoveryCandidateStatus.PendingReview)
        {
            return (false, null);
        }

        if (!string.Equals(candidate.Model, _aiOpts.EmbeddingModel, StringComparison.Ordinal) ||
            candidate.Dimension != _aiOpts.EmbeddingDimension ||
            !string.Equals(candidate.DescriptorVersion, _aiOpts.DescriptorVersion, StringComparison.Ordinal) ||
            !string.Equals(candidate.AlgorithmVersion, _discOpts.AlgorithmVersion, StringComparison.Ordinal))
        {
            return (true, "Cấu hình embedding, descriptor hoặc thuật toán Discovery hiện tại đã thay đổi so với lúc quét.");
        }

        var snapshotCards = JsonSerializer.Deserialize<List<SnapshotCardRef>>(candidate.ActiveVersionsSnapshotJson, JsonOpts) ?? [];
        var snapshotPairs = snapshotCards
            .Select(s => (s.PatternId, s.VersionId))
            .OrderBy(p => p.PatternId.ToString("D"), StringComparer.Ordinal)
            .ThenBy(p => p.VersionId.ToString("D"), StringComparer.Ordinal)
            .ToList();

        if (!EmergingPatternService.AreVersionSetsEqual(snapshotPairs, liveActivePairs))
        {
            return (true, "Kho Pattern Card đã duyệt vừa cập nhật sau lần quét này.");
        }

        // Check whether any member report now has a different latest analysis or non-analyzed status
        var members = await db.DiscoveryCandidateReports.AsNoTracking()
            .Where(m => m.WorkspaceId == candidate.WorkspaceId && m.CandidateId == candidate.Id)
            .Select(m => new { m.ReportId, m.AnalysisId })
            .ToListAsync(ct);

        var memberReportIds = members.Select(m => m.ReportId).ToList();
        var latestVectors = await db.ReportVectors.AsNoTracking()
            .Where(rv => rv.WorkspaceId == candidate.WorkspaceId && rv.IsLatestForReport && memberReportIds.Contains(rv.ReportId))
            .Select(rv => new { rv.ReportId, rv.AnalysisId })
            .ToDictionaryAsync(rv => rv.ReportId, rv => rv.AnalysisId, ct);

        foreach (var m in members)
        {
            if (!latestVectors.TryGetValue(m.ReportId, out var currentAnalysisId) || currentAnalysisId != m.AnalysisId)
            {
                return (true, "Một báo cáo thành viên vừa được phân tích lại hoặc không còn hợp lệ.");
            }
        }

        return (false, null);
    }

    private async Task<(bool IsStale, string? ErrorCode, string? Reason)> CheckTransactionStalenessOrCoverageAsync(
        DiscoveryCandidateEntity candidate,
        Guid workspaceId,
        int currentGeneration,
        bool isPg,
        CancellationToken ct)
    {
        var coverage = await EmergingPatternService.LoadActiveCardsSnapshotAsync(
            db,
            workspaceId,
            _aiOpts.EmbeddingModel,
            _aiOpts.EmbeddingDimension,
            _aiOpts.DescriptorVersion,
            _discOpts.MaxActiveCardsForCoverage,
            isPg,
            ct);

        if (coverage.IsUnavailable)
        {
            return (true, "DISCOVERY_COVERAGE_UNAVAILABLE", coverage.UnavailableReason);
        }

        var (isStale, reason) = await EvaluateLiveStalenessReadOnlyAsync(candidate, currentGeneration, coverage.ActiveVersionPairs, ct);
        if (isStale)
        {
            return (true, "DISCOVERY_STALE", reason);
        }

        // Extra check: use exact shared cluster-level coverage policy so scan and draft validation always agree
        if (coverage.CompatibleCards.Count > 0)
        {
            var members = await db.DiscoveryCandidateReports.AsNoTracking()
                .Where(m => m.WorkspaceId == workspaceId && m.CandidateId == candidate.Id)
                .Select(m => m.AnalysisId)
                .ToListAsync(ct);

            var memberVectors = await db.ReportVectors.AsNoTracking()
                .Where(rv => rv.WorkspaceId == workspaceId && members.Contains(rv.AnalysisId))
                .ToListAsync(ct);

            var normalizedMembers = new List<float[]>(memberVectors.Count);
            foreach (var mv in memberVectors)
            {
                var raw = EmergingPatternService.ExtractVectorArray(mv.Embedding, mv.EmbeddingFallbackJson, isPg);
                if (!ReportClusteringService.TryValidateAndNormalize(raw, _aiOpts.EmbeddingDimension, out var normVec))
                {
                    return (true, "DISCOVERY_STALE", "Vector báo cáo thành viên không còn hợp lệ.");
                }
                normalizedMembers.Add(normVec);
            }

            var coverageEval = ReportClusteringService.EvaluateClusterCoverage(
                normalizedMembers,
                coverage.CompatibleCards,
                _discOpts.PatternCoverageThreshold);
            if (coverageEval.IsCovered && coverageEval.BestCard is not null)
            {
                return (true, "DISCOVERY_STALE", $"Nhóm hành vi này đã được bao phủ bởi Pattern Card ({coverageEval.BestCard.PatternCode}).");
            }
        }

        return (false, null, null);
    }

    private async Task TryMarkPendingCandidateStaleAsync(Guid workspaceId, Guid candidateId, string reason, CancellationToken ct)
    {
        var cand = await db.DiscoveryCandidates
            .FirstOrDefaultAsync(c => c.WorkspaceId == workspaceId && c.Id == candidateId && c.Status == DomainStates.DiscoveryCandidateStatus.PendingReview, ct);
        if (cand is null) return;

        var now = DateTimeOffset.UtcNow;
        cand.Status = DomainStates.DiscoveryCandidateStatus.Stale;
        cand.UpdatedAt = now;
        cand.RevisionToken = SessionCookieHelper.GenerateOpaqueToken();

        db.AuditEvents.Add(new AuditEventEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            ActorSessionId = sessionContext.SessionId,
            ActorRole = sessionContext.Role,
            Action = "discovery_candidate_stale",
            TargetType = "discovery_candidate",
            TargetId = candidateId,
            Reason = redactionService.SanitizeAuditReason(reason),
            CreatedAt = now
        });

        await db.SaveChangesAsync(ct);
    }

    private sealed record SnapshotCardRef(Guid PatternId, Guid VersionId);
    private sealed record StoredAssessmentLight(IReadOnlyList<ExclusionCheckDto>? ExclusionChecks);
}
