using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pgvector;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Infrastructure.Ai;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;
using ScamGraph.Api.Infrastructure.Security;

namespace ScamGraph.Api.Features.Workspaces;

public sealed class WorkspaceDemoService(
    ScamGraphDbContext db,
    WorkspaceSessionContext sessionContext,
    QuotaAndConcurrencyGuard quotaGuard,
    RedactionAndEntityService redactionService,
    DeterministicMockAiServices mockAi,
    IOptions<DemoOptions> demoOptions,
    IOptions<AiOptions> aiOptions,
    IOptions<SecurityOptions> securityOptions,
    IOptions<FeatureFlagsOptions> featureFlagsOptions)
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private static readonly Lazy<GuidedDemoFixtureDocument> CachedV5Fixture = new(() =>
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Features", "Workspaces", "Data", "guided_demo_fixture_v5.json");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Không tìm thấy tệp dữ liệu vụ việc mẫu guided_demo_fixture_v5.json.", path);
        }

        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<GuidedDemoFixtureDocument>(json, JsonOpts)
               ?? throw new InvalidOperationException("Không thể giải mã guided_demo_fixture_v5.json.");
    });
    private readonly DemoOptions _demoOpts = demoOptions.Value;
    private readonly AiOptions _aiOpts = aiOptions.Value;
    private readonly SecurityOptions _secOpts = securityOptions.Value;
    private readonly FeatureFlagsOptions _featureOpts = featureFlagsOptions.Value;

    private FeatureCapabilitiesDto BuildFeatureCapabilities() => new(
        _featureOpts.ProtectEnabled,
        _featureOpts.DiscoveryEnabled,
        _featureOpts.DashboardEnabled,
        _featureOpts.ImageInputEnabled);

    public async Task<SessionInfoResponse> CreateWorkspaceAsync(HttpContext http, CancellationToken ct)
    {
        var ipKey = ClientIpResolver.ResolveClientIpKey(http, _secOpts);
        quotaGuard.CheckAndRecordWorkspaceCreation(ipKey);

        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddHours(Math.Clamp(_demoOpts.WorkspaceTtlHours, 1, 168));
        var workspaceId = Guid.NewGuid();
        var displayCode = GenerateWorkspaceCode();
        var reporterSubjectId = Guid.NewGuid();

        var rawSession = SessionCookieHelper.GenerateOpaqueToken();
        var rawCsrf = SessionCookieHelper.GenerateOpaqueToken();

        var workspace = new WorkspaceEntity
        {
            Id = workspaceId,
            DisplayCode = displayCode,
            Generation = 1,
            CreatedAt = now,
            ExpiresAt = expiresAt,
            Status = DomainStates.Workspace.Active
        };

        var session = new DemoSessionEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            ReporterSubjectId = reporterSubjectId,
            Role = DomainStates.Role.Reporter,
            AllowAnalystSwitch = true,
            TokenHash = SessionCookieHelper.Sha256Hex(rawSession),
            CsrfTokenHash = SessionCookieHelper.Sha256Hex(rawCsrf),
            CreatedAt = now,
            ExpiresAt = expiresAt
        };

        db.Workspaces.Add(workspace);
        db.DemoSessions.Add(session);
        db.AuditEvents.Add(new AuditEventEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            ActorSessionId = session.Id,
            ActorRole = session.Role,
            Action = "workspace_created",
            TargetType = "workspace",
            TargetId = workspaceId,
            CreatedAt = now
        });

        await db.SaveChangesAsync(ct);

        SessionCookieHelper.WriteSessionCookies(http, rawSession, rawCsrf, expiresAt, _secOpts.RequireSecureCookies);

        return new SessionInfoResponse(
            session.Id,
            workspace.Id,
            workspace.DisplayCode,
            workspace.Generation,
            session.Role,
            session.AllowAnalystSwitch,
            _aiOpts.Mode,
            session.ExpiresAt,
            rawCsrf,
            BuildFeatureCapabilities());
    }

    public async Task<SessionInfoResponse> GetCurrentSessionAsync(HttpContext http, CancellationToken ct)
    {
        sessionContext.EnsureAuthenticated();
        await Task.CompletedTask;

        // Re-emit existing readable CSRF cookie value or rotate if missing
        var existingCsrf = http.Request.Cookies[SessionCookieHelper.CsrfCookieName] ?? string.Empty;

        return new SessionInfoResponse(
            sessionContext.SessionId,
            sessionContext.WorkspaceId,
            sessionContext.WorkspaceDisplayCode,
            sessionContext.WorkspaceGeneration,
            sessionContext.Role,
            sessionContext.AllowAnalystSwitch,
            _aiOpts.Mode,
            sessionContext.ExpiresAt,
            existingCsrf,
            BuildFeatureCapabilities());
    }

    public async Task<SessionInfoResponse> SwitchRoleAsync(HttpContext http, SwitchRoleRequest request, CancellationToken ct)
    {
        sessionContext.EnsureAuthenticated();

        var targetRole = request.Role?.Trim().ToLowerInvariant() ?? string.Empty;
        if (targetRole != DomainStates.Role.Reporter && targetRole != DomainStates.Role.Analyst)
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "INVALID_ROLE",
                "Vai trò không hợp lệ",
                "Vai trò chỉ có thể là 'reporter' hoặc 'analyst'.");
        }

        if (targetRole == DomainStates.Role.Analyst && !sessionContext.AllowAnalystSwitch)
        {
            throw new ApiProblemException(
                StatusCodes.Status403Forbidden,
                "ROLE_SWITCH_FORBIDDEN",
                "Không có quyền chuyển sang Analyst",
                "Phiên demo này không được cấp quyền chuyển vai trò sang chuyên viên.");
        }

        var now = DateTimeOffset.UtcNow;
        var currentSession = await db.DemoSessions
            .FirstOrDefaultAsync(s => s.Id == sessionContext.SessionId && s.WorkspaceId == sessionContext.WorkspaceId, ct)
            ?? throw new ApiProblemException(401, "SESSION_NOT_FOUND", "Không tìm thấy phiên", "Phiên làm việc đã hết hạn.");

        currentSession.RevokedAt = now;

        var rawSession = SessionCookieHelper.GenerateOpaqueToken();
        var rawCsrf = SessionCookieHelper.GenerateOpaqueToken();

        // Preserve ReporterSubjectId across role switches in the same workspace
        var rotatedSession = new DemoSessionEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = sessionContext.WorkspaceId,
            ReporterSubjectId = sessionContext.ReporterSubjectId,
            Role = targetRole,
            AllowAnalystSwitch = sessionContext.AllowAnalystSwitch,
            TokenHash = SessionCookieHelper.Sha256Hex(rawSession),
            CsrfTokenHash = SessionCookieHelper.Sha256Hex(rawCsrf),
            CreatedAt = now,
            ExpiresAt = sessionContext.ExpiresAt
        };

        db.DemoSessions.Add(rotatedSession);
        db.AuditEvents.Add(new AuditEventEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = sessionContext.WorkspaceId,
            ActorSessionId = rotatedSession.Id,
            ActorRole = targetRole,
            Action = "role_switched",
            TargetType = "session",
            TargetId = rotatedSession.Id,
            Reason = $"Switched role to {targetRole}",
            CreatedAt = now
        });

        await db.SaveChangesAsync(ct);

        SessionCookieHelper.WriteSessionCookies(http, rawSession, rawCsrf, rotatedSession.ExpiresAt, _secOpts.RequireSecureCookies);

        return new SessionInfoResponse(
            rotatedSession.Id,
            sessionContext.WorkspaceId,
            sessionContext.WorkspaceDisplayCode,
            sessionContext.WorkspaceGeneration,
            rotatedSession.Role,
            rotatedSession.AllowAnalystSwitch,
            _aiOpts.Mode,
            rotatedSession.ExpiresAt,
            rawCsrf,
            BuildFeatureCapabilities());
    }

    public async Task<SessionInfoResponse> ResetWorkspaceAsync(HttpContext http, ResetWorkspaceRequest request, CancellationToken ct)
    {
        sessionContext.EnsureAnalyst();

        if (!request.Confirm)
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "RESET_CONFIRMATION_REQUIRED",
                "Chưa xác nhận đặt lại workspace",
                "Cần truyền confirm=true để xác nhận xóa dữ liệu workspace hiện tại và tạo thế hệ mới.");
        }

        var now = DateTimeOffset.UtcNow;
        var oldWorkspaceId = sessionContext.WorkspaceId;

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var isPg = db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
        var oldWorkspace = isPg
            ? await db.Workspaces
                .FromSqlInterpolated($"SELECT * FROM workspaces WHERE \"Id\" = {oldWorkspaceId} FOR UPDATE")
                .FirstOrDefaultAsync(ct)
            : await db.Workspaces.FirstOrDefaultAsync(w => w.Id == oldWorkspaceId, ct);
        if (oldWorkspace is null)
            throw new ApiProblemException(404, "WORKSPACE_NOT_FOUND", "Không tìm thấy workspace", "Workspace không tồn tại.");

        oldWorkspace.Status = DomainStates.Workspace.Revoked;

        var activeSessions = await db.DemoSessions
            .Where(s => s.WorkspaceId == oldWorkspaceId && s.RevokedAt == null)
            .ToListAsync(ct);
        foreach (var s in activeSessions)
        {
            s.RevokedAt = now;
        }

        // Delete mutable demo entities in old workspace in strict child-to-parent SQL order (avoids cascade/restrict FK conflicts)
        await db.DiscoveryCandidateReports.Where(x => x.WorkspaceId == oldWorkspaceId).ExecuteDeleteAsync(ct);
        await db.DiscoveryCandidates.Where(x => x.WorkspaceId == oldWorkspaceId).ExecuteDeleteAsync(ct);
        await db.EvidenceLinks.Where(x => x.WorkspaceId == oldWorkspaceId).ExecuteDeleteAsync(ct);
        await db.AnalysisPatternRefs.Where(x => x.WorkspaceId == oldWorkspaceId).ExecuteDeleteAsync(ct);
        await db.PatternSources.Where(x => x.WorkspaceId == oldWorkspaceId).ExecuteDeleteAsync(ct);
        await db.PatternVectors.Where(x => x.WorkspaceId == oldWorkspaceId).ExecuteDeleteAsync(ct);
        await db.PatternVersions.Where(x => x.WorkspaceId == oldWorkspaceId).ExecuteDeleteAsync(ct);
        await db.PatternCards.Where(x => x.WorkspaceId == oldWorkspaceId).ExecuteDeleteAsync(ct);
        await db.Entities.Where(x => x.WorkspaceId == oldWorkspaceId).ExecuteDeleteAsync(ct);
        await db.ReportVectors.Where(x => x.WorkspaceId == oldWorkspaceId).ExecuteDeleteAsync(ct);
        await db.Analyses.Where(x => x.WorkspaceId == oldWorkspaceId).ExecuteDeleteAsync(ct);
        await db.Reports.Where(x => x.WorkspaceId == oldWorkspaceId).ExecuteDeleteAsync(ct);

        var newWorkspaceId = Guid.NewGuid();
        var newGeneration = oldWorkspace.Generation + 1;
        var expiresAt = now.AddHours(Math.Clamp(_demoOpts.WorkspaceTtlHours, 1, 168));
        var newDisplayCode = GenerateWorkspaceCode();
        var newReporterSubject = Guid.NewGuid();

        var rawSession = SessionCookieHelper.GenerateOpaqueToken();
        var rawCsrf = SessionCookieHelper.GenerateOpaqueToken();

        var newWorkspace = new WorkspaceEntity
        {
            Id = newWorkspaceId,
            DisplayCode = newDisplayCode,
            Generation = newGeneration,
            CreatedAt = now,
            ExpiresAt = expiresAt,
            Status = DomainStates.Workspace.Active
        };

        var newSession = new DemoSessionEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = newWorkspaceId,
            ReporterSubjectId = newReporterSubject,
            Role = DomainStates.Role.Analyst,
            AllowAnalystSwitch = true,
            TokenHash = SessionCookieHelper.Sha256Hex(rawSession),
            CsrfTokenHash = SessionCookieHelper.Sha256Hex(rawCsrf),
            CreatedAt = now,
            ExpiresAt = expiresAt
        };

        db.Workspaces.Add(newWorkspace);
        db.DemoSessions.Add(newSession);

        if (request.SeedDemoFixtures)
        {
            SeedSyntheticFixtures(newWorkspaceId, newReporterSubject, now);
        }

        db.AuditEvents.Add(new AuditEventEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = newWorkspaceId,
            ActorSessionId = newSession.Id,
            ActorRole = newSession.Role,
            Action = "workspace_reset",
            TargetType = "workspace",
            TargetId = newWorkspaceId,
            Reason = $"Reset from generation {oldWorkspace.Generation} to {newGeneration}",
            CreatedAt = now
        });

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        SessionCookieHelper.WriteSessionCookies(http, rawSession, rawCsrf, expiresAt, _secOpts.RequireSecureCookies);

        return new SessionInfoResponse(
            newSession.Id,
            newWorkspace.Id,
            newWorkspace.DisplayCode,
            newWorkspace.Generation,
            newSession.Role,
            newSession.AllowAnalystSwitch,
            _aiOpts.Mode,
            newSession.ExpiresAt,
            rawCsrf,
            BuildFeatureCapabilities());
    }

    private void SeedSyntheticFixtures(Guid workspaceId, Guid reporterSubjectId, DateTimeOffset now)
    {
        var samples = new[]
        {
            "[DỮ LIỆU GIẢ LẬP] Người gửi tự xưng nhân viên hỗ trợ đơn hàng lỗi, thông báo hoàn tiền mua sắm và yêu cầu chuyển khoản phí xác minh tới DEMO_ACCOUNT_REFUND_01 hoặc truy cập cổng refund-check-01.invalid.",
            "[DỮ LIỆU GIẢ LẬP] Tài khoản lạ mạo danh bộ phận bồi hoàn sàn thương mại, đề nghị hoàn trả giá trị đơn hàng nhưng buộc nộp phí kích hoạt vào DEMO_ACCOUNT_REFUND_01 qua liên kết refund-check-01.invalid.",
            "[DỮ LIỆU GIẢ LẬP] Tin nhắn tự nhận chăm sóc khách hàng thông báo hoàn tiền giao dịch treo, yêu cầu chuyển khoản phí giải ngân tới DEMO_ACCOUNT_OTHER_99 (kịch bản tương tự nhưng khác định danh)."
        };

        for (var i = 0; i < samples.Length; i++)
        {
            var redacted = redactionService.ValidateAndRedact(samples[i], _demoOpts.MaxReportLength);
            db.Reports.Add(new ReportEntity
            {
                Id = Guid.NewGuid(),
                WorkspaceId = workspaceId,
                ReporterSubjectId = reporterSubjectId,
                IdempotencyKey = $"seed-fixture-{i + 1}",
                SourceTextRedacted = redacted.RedactedText,
                ContentFingerprint = redactionService.ComputeExactContentFingerprint(samples[i], workspaceId, _secOpts.EntityHmacSecret),
                RedactionSummaryJson = "{}",
                Status = DomainStates.Report.Pending,
                CreatedAt = now.AddSeconds(i),
                UpdatedAt = now.AddSeconds(i)
            });
        }
    }

    public async Task<LoadSampleCaseResponse> LoadSampleCaseAsync(
        HttpContext http,
        LoadSampleCaseRequest? request,
        CancellationToken ct)
    {
        sessionContext.EnsureAuthenticated();

        var requestedVersion = string.IsNullOrWhiteSpace(request?.FixtureVersion)
            ? "v5"
            : request!.FixtureVersion!.Trim().ToLowerInvariant();
        if (!string.Equals(requestedVersion, "v5", StringComparison.Ordinal))
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "INVALID_FIXTURE_VERSION",
                "Phiên bản vụ việc mẫu không được hỗ trợ",
                "Máy chủ chỉ cho phép nạp bộ vụ việc mẫu được phê duyệt ('v5').");
        }

        var fixture = CachedV5Fixture.Value;
        var isMock = string.Equals(_aiOpts.Mode, "mock", StringComparison.OrdinalIgnoreCase);
        if (!isMock &&
            (!string.Equals(_aiOpts.EmbeddingModel, fixture.Provenance.EmbeddingModel, StringComparison.Ordinal) ||
             _aiOpts.EmbeddingDimension != fixture.Provenance.EmbeddingDimension ||
             !string.Equals(_aiOpts.DescriptorVersion, fixture.Provenance.DescriptorVersion, StringComparison.Ordinal)))
        {
            throw new ApiProblemException(
                StatusCodes.Status409Conflict,
                "DEMO_FIXTURE_INCOMPATIBLE_CONFIG",
                "Cấu hình embedding hiện tại không khớp dữ liệu mẫu",
                $"Bộ vụ việc mẫu v5 yêu cầu {_aiOpts.EmbeddingModel} ({fixture.Provenance.EmbeddingDimension} chiều, {fixture.Provenance.DescriptorVersion}).");
        }

        var workspaceId = sessionContext.WorkspaceId;
        var generation = sessionContext.WorkspaceGeneration;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await WorkspaceLockHelper.LockActiveWorkspaceAsync(
            db,
            workspaceId,
            generation,
            ct,
            "Workspace đã thay đổi trong khi nạp vụ việc mẫu",
            "Không thể nạp dữ liệu mẫu vào thế hệ workspace cũ.");

        var currentSession = await GetCurrentSessionAsync(http, ct);
        var existingSampleReports = await db.Reports.AsNoTracking()
            .CountAsync(r => r.WorkspaceId == workspaceId && r.IdempotencyKey.StartsWith("guided-demo-v5-"), ct);

        if (existingSampleReports > 0)
        {
            var existingActiveCards = await db.PatternCards.AsNoTracking()
                .CountAsync(c => c.WorkspaceId == workspaceId && c.Status == DomainStates.CardStatus.Active, ct);
            var existingEvidenceCount = await db.EvidenceLinks.AsNoTracking()
                .CountAsync(e => e.WorkspaceId == workspaceId && e.State == DomainStates.EvidenceState.Candidate, ct);
            await tx.CommitAsync(ct);

            return new LoadSampleCaseResponse(
                true,
                requestedVersion,
                existingSampleReports,
                existingActiveCards,
                existingEvidenceCount,
                fixture.ProvenanceNotice,
                currentSession);
        }

        var existingTotalReports = await db.Reports.AsNoTracking()
            .CountAsync(r => r.WorkspaceId == workspaceId, ct);
        if (existingTotalReports + fixture.Reports.Count > 100)
        {
            throw new ApiProblemException(
                StatusCodes.Status409Conflict,
                "WORKSPACE_REPORT_CAPACITY_EXCEEDED",
                "Workspace hiện tại quá nhiều báo cáo",
                "Vui lòng đặt lại workspace trước khi nạp bộ 15 báo cáo mẫu.");
        }

        var now = DateTimeOffset.UtcNow;
        var isPg = WorkspaceLockHelper.IsPostgres(db);

        // Allocate next unique PatternCode (PAT-001, PAT-002, ...) inside workspace lock without overwriting user cards
        var existingCodes = await db.PatternCards.AsNoTracking()
            .Where(c => c.WorkspaceId == workspaceId)
            .Select(c => c.Code)
            .ToListAsync(ct);
        var nextPatternNo = 1;
        foreach (var c in existingCodes)
        {
            if (c.StartsWith("PAT-", StringComparison.OrdinalIgnoreCase) && int.TryParse(c[4..], out var parsed))
            {
                nextPatternNo = Math.Max(nextPatternNo, parsed + 1);
            }
        }
        var cardCode = $"PAT-{nextPatternNo:000}";
        var cardId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        var cardCreatedAt = now.AddHours(-44);

        var reportEntities = new List<(ReportEntity Report, AnalysisEntity Analysis, GuidedDemoReportItem Item)>(fixture.Reports.Count);
        var extractedEntities = new List<ExtractedEntityRecord>();

        foreach (var item in fixture.Reports)
        {
            var reportId = Guid.NewGuid();
            var analysisId = Guid.NewGuid();
            var createdAt = now.AddHours(-Math.Clamp(item.HoursAgo, 1, 72));

            var redacted = redactionService.ValidateAndRedact(item.RedactedText, _demoOpts.MaxReportLength);
            var safeRedactedText = redacted.IsRejectedSensitive ? item.RedactedText : redacted.RedactedText;
            var contentFingerprint = redactionService.ComputeExactContentFingerprint(
                item.RedactedText,
                workspaceId,
                _secOpts.EntityHmacSecret);

            var extractionJson = JsonSerializer.Serialize(item.Extraction, JsonOpts);
            var assessmentRecord = new StoredDemoAssessmentRecord(
                item.RiskLevel,
                item.AssessmentSummary,
                item.Extraction.Indicators,
                item.ExclusionChecks,
                item.Extraction.Unknowns,
                item.Advice);
            var assessmentJson = JsonSerializer.Serialize(assessmentRecord, JsonOpts);

            var reportEntity = new ReportEntity
            {
                Id = reportId,
                WorkspaceId = workspaceId,
                ReporterSubjectId = sessionContext.ReporterSubjectId,
                IdempotencyKey = item.FixtureKey,
                SourceTextRedacted = safeRedactedText,
                ContentFingerprint = contentFingerprint,
                RedactionSummaryJson = JsonSerializer.Serialize(redacted.PlaceholderCounts, JsonOpts),
                Status = DomainStates.Report.Analyzed,
                CreatedAt = createdAt,
                UpdatedAt = createdAt
            };

            var analysisEntity = new AnalysisEntity
            {
                Id = analysisId,
                WorkspaceId = workspaceId,
                ReportId = reportId,
                AttemptNo = 1,
                InFlight = false,
                SchemaVersion = item.Extraction.SchemaVersion,
                ExtractionJson = extractionJson,
                DescriptorText = item.DescriptorText,
                RiskLevel = item.RiskLevel,
                AssessmentJson = assessmentJson,
                LlmModel = isMock ? "mock-fixture-v5" : fixture.Provenance.ChatModelAlias,
                EmbeddingModel = _aiOpts.EmbeddingModel,
                PromptVersion = _aiOpts.PromptVersion,
                RetrievalStatus = item.CiteActivePattern
                    ? DomainStates.RetrievalStatus.Matched
                    : DomainStates.RetrievalStatus.NoMatch,
                StartedAt = createdAt,
                CompletedAt = createdAt.AddSeconds(2)
            };

            db.Reports.Add(reportEntity);
            db.Analyses.Add(analysisEntity);

            var vectorValues = isMock
                ? (await mockAi.EmbedAsync(item.DescriptorText, ct)).Vector
                : item.EmbeddingVector;
            var vectorDim = isMock ? vectorValues.Length : fixture.Provenance.EmbeddingDimension;

            db.ReportVectors.Add(new ReportVectorEntity
            {
                WorkspaceId = workspaceId,
                AnalysisId = analysisId,
                ReportId = reportId,
                IsLatestForReport = true,
                Model = _aiOpts.EmbeddingModel,
                Dimension = vectorDim,
                Embedding = isPg ? new Vector(vectorValues) : null,
                EmbeddingFallbackJson = JsonSerializer.Serialize(vectorValues),
                DescriptorVersion = _aiOpts.DescriptorVersion,
                CreatedAt = createdAt
            });

            var matchedEntities = redactionService.ExtractVerifiedDemoIdentifiers(
                safeRedactedText,
                workspaceId,
                _secOpts.EntityHmacSecret);
            foreach (var match in matchedEntities)
            {
                var entityRec = new ExtractedEntityRecord
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = workspaceId,
                    AnalysisId = analysisId,
                    ReportId = reportId,
                    Kind = match.Kind,
                    DisplayMasked = match.DisplayMasked,
                    NormalizedKeyHmac = match.NormalizedKeyHmac,
                    SourceSpanStart = match.SpanStart,
                    SourceSpanLength = match.SpanLength,
                    Verified = true,
                    IsGenericExcluded = match.IsGenericExcluded
                };
                db.Entities.Add(entityRec);
                extractedEntities.Add(entityRec);
            }

            reportEntities.Add((reportEntity, analysisEntity, item));
        }

        // Persist pre-approved active support Pattern Card PAT-001 linked strictly to its K01 source reports
        var sourceReportsForCard = reportEntities
            .Where(r => r.Item.IsPatternSourceForPat001)
            .ToList();
        var patSourceRefs = sourceReportsForCard
            .Select(s => new PatternSourceRefDto(
                s.Report.Id,
                s.Analysis.Id,
                "Báo cáo mẫu chuẩn bị trước thuộc nhóm tuyển CTV chốt đơn ảo"))
            .ToList();

        var cardContent = new PatternContentDto(
            fixture.ActivePatternCard.Title,
            fixture.ActivePatternCard.SuspectedType,
            fixture.ActivePatternCard.Objective,
            fixture.ActivePatternCard.BehaviorSteps,
            fixture.ActivePatternCard.Indicators,
            fixture.ActivePatternCard.ExclusionConditions,
            fixture.ActivePatternCard.Variants,
            fixture.ActivePatternCard.PreventionAdvice,
            patSourceRefs);

        db.PatternCards.Add(new PatternCardEntity
        {
            Id = cardId,
            WorkspaceId = workspaceId,
            Code = cardCode,
            Title = fixture.ActivePatternCard.Title,
            ActiveVersionId = versionId,
            Status = DomainStates.CardStatus.Active,
            CreatedAt = cardCreatedAt,
            UpdatedAt = cardCreatedAt
        });

        db.PatternVersions.Add(new PatternVersionEntity
        {
            Id = versionId,
            WorkspaceId = workspaceId,
            PatternId = cardId,
            VersionNo = 1,
            State = DomainStates.VersionState.Approved,
            ContentJson = JsonSerializer.Serialize(cardContent, JsonOpts),
            RevisionToken = SessionCookieHelper.GenerateOpaqueToken(),
            ReviewConfirmed = true,
            CreatedBy = sessionContext.SessionId,
            ReviewedBy = sessionContext.SessionId,
            ReviewReason = "Tri thức nền chuẩn bị trước (Guided Demo V5, không dùng held-out test).",
            ApprovedAt = cardCreatedAt,
            CreatedAt = cardCreatedAt
        });

        foreach (var src in sourceReportsForCard)
        {
            db.PatternSources.Add(new PatternSourceEntity
            {
                Id = Guid.NewGuid(),
                WorkspaceId = workspaceId,
                VersionId = versionId,
                ReportId = src.Report.Id,
                AnalysisId = src.Analysis.Id,
                SourceNote = "Nguồn mẫu Guided Demo V5"
            });
        }

        var cardVecValues = isMock
            ? (await mockAi.EmbedAsync(DescriptorBuilder.BuildPatternDescriptor(cardContent), ct)).Vector
            : fixture.ActivePatternCard.EmbeddingVector;

        db.PatternVectors.Add(new PatternVectorEntity
        {
            WorkspaceId = workspaceId,
            VersionId = versionId,
            PatternId = cardId,
            Model = _aiOpts.EmbeddingModel,
            Dimension = isMock ? cardVecValues.Length : fixture.Provenance.EmbeddingDimension,
            Embedding = isPg ? new Vector(cardVecValues) : null,
            EmbeddingFallbackJson = JsonSerializer.Serialize(cardVecValues),
            DescriptorVersion = _aiOpts.DescriptorVersion,
            CreatedAt = cardCreatedAt
        });

        // Attach historical citation snapshot for the known sample report marked CiteActivePattern
        foreach (var cited in reportEntities.Where(r => r.Item.CiteActivePattern))
        {
            var citationSnap = new StoredDemoCitationSnapshot(
                cardCode,
                fixture.ActivePatternCard.Title,
                1,
                "Khớp hành vi tuyển CTV làm nhiệm vụ và yêu cầu nộp phí tạm ứng trước.",
                fixture.ActivePatternCard.PreventionAdvice);

            db.AnalysisPatternRefs.Add(new AnalysisPatternRefEntity
            {
                Id = Guid.NewGuid(),
                WorkspaceId = workspaceId,
                AnalysisId = cited.Analysis.Id,
                PatternId = cardId,
                VersionId = versionId,
                VersionNo = 1,
                Rank = 1,
                Similarity = 0.85,
                Cited = true,
                SnapshotJson = JsonSerializer.Serialize(citationSnap, JsonOpts)
            });
        }

        // Create workspace-scoped candidate EvidenceLinks across shared non-generic synthetic identifiers
        var evidenceCreatedCount = 0;
        var existingLinks = await db.EvidenceLinks.AsNoTracking()
            .Where(e => e.WorkspaceId == workspaceId)
            .Select(e => new { e.LeftReportId, e.RightReportId, e.EntityKind, e.EvidenceKey })
            .ToListAsync(ct);
        var seenLinkKeys = existingLinks
            .Select(x => (x.LeftReportId, x.RightReportId, x.EntityKind, x.EvidenceKey))
            .ToHashSet();

        // Also match against any existing workspace entities
        var priorEntities = await db.Entities.AsNoTracking()
            .Where(e => e.WorkspaceId == workspaceId && e.Verified && !e.IsGenericExcluded)
            .ToListAsync(ct);

        var allEligibleEntities = priorEntities
            .Concat(extractedEntities.Where(e => e.Verified && !e.IsGenericExcluded))
            .GroupBy(e => (e.Kind, e.NormalizedKeyHmac));

        foreach (var group in allEligibleEntities)
        {
            var perReport = group.GroupBy(e => e.ReportId).Select(g => g.First()).ToList();
            for (var i = 0; i < perReport.Count; i++)
            {
                for (var j = i + 1; j < perReport.Count; j++)
                {
                    var a = perReport[i];
                    var b = perReport[j];
                    var (leftReport, rightReport) = RedactionAndEntityService.CanonicalPair(a.ReportId, b.ReportId);
                    var keyTuple = (leftReport, rightReport, a.Kind, a.NormalizedKeyHmac);
                    if (!seenLinkKeys.Add(keyTuple)) continue;

                    db.EvidenceLinks.Add(new EvidenceLinkEntity
                    {
                        Id = Guid.NewGuid(),
                        WorkspaceId = workspaceId,
                        LeftReportId = leftReport,
                        RightReportId = rightReport,
                        EntityKind = a.Kind,
                        EvidenceKey = a.NormalizedKeyHmac,
                        DisplayMasked = a.DisplayMasked,
                        Strength = "shared_identifier",
                        LeftEntityId = leftReport == a.ReportId ? a.Id : b.Id,
                        RightEntityId = rightReport == a.ReportId ? a.Id : b.Id,
                        State = DomainStates.EvidenceState.Candidate,
                        CreatedAt = now
                    });
                    evidenceCreatedCount++;
                }
            }
        }

        db.AuditEvents.Add(new AuditEventEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            ActorSessionId = sessionContext.SessionId,
            ActorRole = sessionContext.Role,
            Action = "guided_demo_loaded",
            TargetType = "workspace",
            TargetId = workspaceId,
            Reason = $"Loaded {reportEntities.Count} pre-analyzed synthetic reports and 1 active support Pattern Card ({cardCode}).",
            CreatedAt = now
        });

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var activeCardsTotal = await db.PatternCards.AsNoTracking()
            .CountAsync(c => c.WorkspaceId == workspaceId && c.Status == DomainStates.CardStatus.Active, ct);
        var evidenceTotal = await db.EvidenceLinks.AsNoTracking()
            .CountAsync(e => e.WorkspaceId == workspaceId && e.State == DomainStates.EvidenceState.Candidate, ct);

        return new LoadSampleCaseResponse(
            false,
            requestedVersion,
            reportEntities.Count,
            activeCardsTotal,
            evidenceTotal,
            fixture.ProvenanceNotice,
            currentSession);
    }

    private sealed record GuidedDemoFixtureDocument(
        string FixtureVersion,
        string ProvenanceNotice,
        GuidedDemoProvenance Provenance,
        GuidedDemoPatternCard ActivePatternCard,
        List<GuidedDemoReportItem> Reports);

    private sealed record GuidedDemoProvenance(
        string ChatModelAlias,
        bool ModelIdentityUnverifiedViaGateway,
        string EmbeddingModel,
        int EmbeddingDimension,
        string DescriptorVersion);

    private sealed record GuidedDemoPatternCard(
        string Code,
        string Title,
        string SuspectedType,
        string Objective,
        IReadOnlyList<string> BehaviorSteps,
        IReadOnlyList<string> Indicators,
        IReadOnlyList<string> ExclusionConditions,
        IReadOnlyList<string> Variants,
        IReadOnlyList<string> PreventionAdvice,
        float[] EmbeddingVector);

    private sealed record GuidedDemoReportItem(
        string FixtureKey,
        string SourceRecordId,
        string Group,
        bool CiteActivePattern,
        bool IsPatternSourceForPat001,
        int HoursAgo,
        string RedactedText,
        string DescriptorText,
        ExtractionSchemaDto Extraction,
        string RiskLevel,
        string AssessmentSummary,
        IReadOnlyList<ExclusionCheckDto> ExclusionChecks,
        IReadOnlyList<string> Advice,
        float[] EmbeddingVector);

    private sealed record StoredDemoAssessmentRecord(
        string RiskLevel,
        string Summary,
        IReadOnlyList<IndicatorEvidenceDto> MatchedIndicators,
        IReadOnlyList<ExclusionCheckDto> ExclusionChecks,
        IReadOnlyList<string> Unknowns,
        IReadOnlyList<string> Advice);

    private sealed record StoredDemoCitationSnapshot(
        string PatternCode,
        string Title,
        int VersionNo,
        string MatchReason,
        IReadOnlyList<string> PreventionAdvice);

    private static string GenerateWorkspaceCode()
    {
        var bytes = RandomNumberGenerator.GetBytes(3);
        return $"WS-{Convert.ToHexString(bytes)}";
    }
}
