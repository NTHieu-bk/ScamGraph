using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;
using ScamGraph.Api.Infrastructure.Security;

namespace ScamGraph.Api.Features.Workspaces;

public sealed class WorkspaceDemoService(
    ScamGraphDbContext db,
    WorkspaceSessionContext sessionContext,
    QuotaAndConcurrencyGuard quotaGuard,
    RedactionAndEntityService redactionService,
    IOptions<DemoOptions> demoOptions,
    IOptions<AiOptions> aiOptions,
    IOptions<SecurityOptions> securityOptions,
    IOptions<FeatureFlagsOptions> featureFlagsOptions)
{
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

    private static string GenerateWorkspaceCode()
    {
        var bytes = RandomNumberGenerator.GetBytes(3);
        return $"WS-{Convert.ToHexString(bytes)}";
    }
}
