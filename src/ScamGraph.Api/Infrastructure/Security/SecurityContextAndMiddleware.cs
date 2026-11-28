using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;

namespace ScamGraph.Api.Infrastructure.Security;

public sealed class ApiProblemException(
    int statusCode,
    string errorCode,
    string title,
    string detail) : Exception(detail)
{
    public int StatusCode { get; } = statusCode;
    public string ErrorCode { get; } = errorCode;
    public string Title { get; } = title;
    public string Detail { get; } = detail;
}

public sealed class WorkspaceSessionContext
{
    public bool IsAuthenticated { get; set; }
    public Guid SessionId { get; set; }
    public Guid WorkspaceId { get; set; }
    public string WorkspaceDisplayCode { get; set; } = string.Empty;
    public int WorkspaceGeneration { get; set; }
    public Guid ReporterSubjectId { get; set; }
    public string Role { get; set; } = string.Empty;
    public bool AllowAnalystSwitch { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public string CsrfTokenHash { get; set; } = string.Empty;

    public void EnsureAuthenticated()
    {
        if (!IsAuthenticated)
        {
            throw new ApiProblemException(
                StatusCodes.Status401Unauthorized,
                "UNAUTHENTICATED",
                "Phiên làm việc không hợp lệ",
                "Vui lòng khởi tạo hoặc làm mới workspace demo để tiếp tục.");
        }
    }

    public void EnsureAnalyst()
    {
        EnsureAuthenticated();
        if (!string.Equals(Role, DomainStates.Role.Analyst, StringComparison.Ordinal))
        {
            throw new ApiProblemException(
                StatusCodes.Status403Forbidden,
                "ANALYST_ROLE_REQUIRED",
                "Không đủ quyền truy cập",
                "Thao tác này chỉ dành cho vai trò Chuyên viên chống gian lận (Analyst).");
        }
    }
}

public static class SessionCookieHelper
{
    public const string SessionCookieName = "sg_session";
    public const string CsrfCookieName = "sg_csrf";
    public const string CsrfHeaderName = "X-CSRF-Token";

    public static string GenerateOpaqueToken()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    public static string Sha256Hex(string token)
    {
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    public static void WriteSessionCookies(
        HttpContext http,
        string rawSessionToken,
        string rawCsrfToken,
        DateTimeOffset expiresAt,
        bool requireSecure)
    {
        var secure = requireSecure || http.Request.IsHttps;
        http.Response.Cookies.Append(SessionCookieName, rawSessionToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = secure,
            SameSite = SameSiteMode.Lax,
            Expires = expiresAt,
            Path = "/"
        });

        http.Response.Cookies.Append(CsrfCookieName, rawCsrfToken, new CookieOptions
        {
            HttpOnly = false,
            Secure = secure,
            SameSite = SameSiteMode.Lax,
            Expires = expiresAt,
            Path = "/"
        });
    }
}

public sealed class QuotaAndConcurrencyGuard
{
    private readonly DemoOptions _options;
    private readonly SemaphoreSlim _inferenceSemaphore;
    private readonly ConcurrentDictionary<string, List<DateTimeOffset>> _ipWorkspaceCreates = new();
    private readonly ConcurrentDictionary<Guid, List<DateTimeOffset>> _workspaceAnalysisStarts = new();
    private readonly ConcurrentDictionary<Guid, List<DateTimeOffset>> _workspaceDiscoveryScans = new();
    private readonly ConcurrentDictionary<Guid, byte> _discoveryScanInFlight = new();
    private readonly ConcurrentDictionary<Guid, byte> _discoveryDraftInFlight = new();
    private readonly Lock _globalLock = new();
    private DateOnly _globalBudgetDay = DateOnly.FromDateTime(DateTime.UtcNow);
    private int _globalDailyRequestsUsed;

    public QuotaAndConcurrencyGuard(IOptions<DemoOptions> options)
    {
        _options = options.Value;
        var maxConcurrent = Math.Max(1, _options.MaxConcurrentInferences);
        _inferenceSemaphore = new SemaphoreSlim(maxConcurrent, maxConcurrent);
    }

    public int GlobalDailyRequestsUsed
    {
        get
        {
            lock (_globalLock)
            {
                RollDayIfNeeded();
                return _globalDailyRequestsUsed;
            }
        }
    }

    public void CheckAndRecordWorkspaceCreation(string clientIpKey)
    {
        var now = DateTimeOffset.UtcNow;
        var cutoff = now.AddHours(-1);
        var list = _ipWorkspaceCreates.GetOrAdd(clientIpKey, _ => []);
        lock (list)
        {
            list.RemoveAll(t => t < cutoff);
            if (list.Count >= _options.WorkspaceCreatesPerHourPerIp)
            {
                throw new ApiProblemException(
                    StatusCodes.Status429TooManyRequests,
                    "WORKSPACE_CREATE_RATE_LIMIT",
                    "Quá giới hạn tạo workspace",
                    "Bạn đã tạo quá nhiều workspace demo trong 1 giờ qua. Vui lòng thử lại sau.");
            }
            list.Add(now);
        }
    }

    public async Task CheckAndReserveBillableOperationAsync(
        ScamGraphDbContext db,
        Guid workspaceId,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var cutoff10m = now.AddMinutes(-10);

        var wsList = _workspaceAnalysisStarts.GetOrAdd(workspaceId, _ => []);
        lock (wsList)
        {
            wsList.RemoveAll(t => t < cutoff10m);
            if (wsList.Count >= _options.MaxAnalysesPer10Minutes)
            {
                throw new ApiProblemException(
                    StatusCodes.Status429TooManyRequests,
                    "WORKSPACE_ANALYSIS_RATE_LIMIT",
                    "Quá giới hạn thao tác AI trong 10 phút",
                    $"Workspace chỉ được khởi chạy tối đa {_options.MaxAnalysesPer10Minutes} lượt suy luận AI mỗi 10 phút.");
            }
        }

        if (_options.GlobalDailyRequestLimit <= 0)
        {
            throw new ApiProblemException(
                StatusCodes.Status429TooManyRequests,
                "GLOBAL_DAILY_BUDGET_EXCEEDED",
                "Đã đạt hạn mức suy luận AI trong ngày",
                "Hạn mức ngân sách lượt gọi AI toàn cục chưa được cấp hoặc bằng 0.");
        }

        var todayKey = now.UtcDateTime.ToString("yyyy-MM-dd");
        var exists = await db.GlobalQuotaCounters.AsNoTracking()
            .AnyAsync(x => x.QuotaDay == todayKey, ct);

        if (!exists)
        {
            try
            {
                db.GlobalQuotaCounters.Add(new GlobalQuotaCounterEntity
                {
                    QuotaDay = todayKey,
                    RequestsUsed = 0,
                    UpdatedAt = now
                });
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // Concurrent request inserted today's counter row first; clear tracker and proceed to atomic increment
                db.ChangeTracker.Clear();
            }
        }

        var affected = await db.GlobalQuotaCounters
            .Where(x => x.QuotaDay == todayKey && x.RequestsUsed < _options.GlobalDailyRequestLimit)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(x => x.RequestsUsed, x => x.RequestsUsed + 1)
                    .SetProperty(x => x.UpdatedAt, now),
                ct);

        if (affected == 0)
        {
            throw new ApiProblemException(
                StatusCodes.Status429TooManyRequests,
                "GLOBAL_DAILY_BUDGET_EXCEEDED",
                "Đã đạt hạn mức suy luận AI trong ngày",
                "Hệ thống demo đã đạt giới hạn ngân sách lượt gọi AI toàn cục trong ngày (bền vững qua restart & reset). Không chuyển sang mock ẩn.");
        }

        lock (_globalLock)
        {
            RollDayIfNeeded();
            _globalDailyRequestsUsed++;
        }

        lock (wsList)
        {
            wsList.Add(now);
        }
    }

    public async Task<IDisposable> AcquireInferenceSlotAsync(CancellationToken ct)
    {
        var acquired = await _inferenceSemaphore.WaitAsync(TimeSpan.FromSeconds(15), ct);
        if (!acquired)
        {
            throw new ApiProblemException(
                StatusCodes.Status429TooManyRequests,
                "CONCURRENT_INFERENCE_BUSY",
                "Hệ thống đang xử lý tối đa lượt phân tích đồng thời",
                "Vui lòng thử phân tích lại sau vài giây.");
        }

        return new ReleaseHandle(_inferenceSemaphore);
    }

    public IDisposable AcquireDiscoveryScanSlotAndCheckRateLimit(Guid workspaceId, int maxScansPer10Minutes)
    {
        if (!_discoveryScanInFlight.TryAdd(workspaceId, 0))
        {
            throw new ApiProblemException(
                StatusCodes.Status409Conflict,
                "DISCOVERY_SCAN_IN_FLIGHT",
                "Đang có lượt quét Discovery chạy trong workspace",
                "Vui lòng đợi lượt quét hiện tại hoàn tất trước khi bắt đầu lượt mới.");
        }

        try
        {
            var now = DateTimeOffset.UtcNow;
            var cutoff10m = now.AddMinutes(-10);
            var list = _workspaceDiscoveryScans.GetOrAdd(workspaceId, _ => []);
            lock (list)
            {
                list.RemoveAll(t => t < cutoff10m);
                if (list.Count >= maxScansPer10Minutes)
                {
                    throw new ApiProblemException(
                        StatusCodes.Status429TooManyRequests,
                        "DISCOVERY_SCAN_RATE_LIMIT",
                        "Vượt giới hạn tần suất quét Discovery",
                        $"Workspace chỉ được quét tối đa {maxScansPer10Minutes} lần mỗi 10 phút.");
                }
                list.Add(now);
            }

            return new KeyReleaseHandle<Guid>(_discoveryScanInFlight, workspaceId);
        }
        catch
        {
            _discoveryScanInFlight.TryRemove(workspaceId, out _);
            throw;
        }
    }

    public IDisposable AcquireDiscoveryDraftSingleFlight(Guid candidateId)
    {
        if (!_discoveryDraftInFlight.TryAdd(candidateId, 0))
        {
            throw new ApiProblemException(
                StatusCodes.Status409Conflict,
                "DISCOVERY_DRAFT_IN_FLIGHT",
                "Đang xử lý tạo bản nháp cho nhóm đề xuất này",
                "Vui lòng đợi yêu cầu hiện tại hoàn tất.");
        }

        return new KeyReleaseHandle<Guid>(_discoveryDraftInFlight, candidateId);
    }

    private void RollDayIfNeeded()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (today != _globalBudgetDay)
        {
            _globalBudgetDay = today;
            _globalDailyRequestsUsed = 0;
        }
    }

    private sealed class KeyReleaseHandle<TKey>(ConcurrentDictionary<TKey, byte> map, TKey key) : IDisposable
        where TKey : notnull
    {
        private int _disposed;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                map.TryRemove(key, out _);
            }
        }
    }

    private sealed class ReleaseHandle(SemaphoreSlim sem) : IDisposable
    {
        private int _disposed;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                sem.Release();
            }
        }
    }
}

public sealed class ApiExceptionProblemMiddleware(
    RequestDelegate next,
    ILogger<ApiExceptionProblemMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (ApiProblemException ex)
        {
            await WriteProblemAsync(context, ex.StatusCode, ex.ErrorCode, ex.Title, ex.Detail);
        }
        catch (DbUpdateConcurrencyException)
        {
            await WriteProblemAsync(
                context,
                StatusCodes.Status409Conflict,
                "CONCURRENCY_CONFLICT",
                "Xung đột phiên bản dữ liệu",
                "Bản ghi đã bị thay đổi bởi một thao tác khác. Vui lòng tải lại dữ liệu mới nhất.");
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // Client disconnected; nothing to write
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled API error on {Method} {Path} TraceId={TraceId}",
                context.Request.Method, context.Request.Path, context.TraceIdentifier);
            await WriteProblemAsync(
                context,
                StatusCodes.Status500InternalServerError,
                "INTERNAL_ERROR",
                "Lỗi hệ thống nội bộ",
                "Đã xảy ra lỗi không mong muốn. Hệ thống không tiết lộ chi tiết ngoại lệ nội bộ.");
        }
    }

    private static async Task WriteProblemAsync(
        HttpContext context,
        int status,
        string code,
        string title,
        string detail)
    {
        if (context.Response.HasStarted) return;
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/problem+json";

        var payload = new
        {
            type = $"https://scamgraph.invalid/problems/{code.ToLowerInvariant()}",
            title,
            status,
            detail,
            code,
            traceId = context.TraceIdentifier
        };
        await context.Response.WriteAsync(JsonSerializer.Serialize(payload));
    }
}

public sealed class DemoSessionAuthMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        ScamGraphDbContext db,
        WorkspaceSessionContext sessionContext)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        if (path.StartsWith("/api/v1", StringComparison.OrdinalIgnoreCase))
        {
            // Add baseline security headers
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers["X-Frame-Options"] = "DENY";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";

            if (context.Request.Cookies.TryGetValue(SessionCookieHelper.SessionCookieName, out var rawToken) &&
                !string.IsNullOrWhiteSpace(rawToken))
            {
                var hash = SessionCookieHelper.Sha256Hex(rawToken);
                var now = DateTimeOffset.UtcNow;

                var joined = await (
                    from s in db.DemoSessions.AsNoTracking()
                    join w in db.Workspaces.AsNoTracking() on s.WorkspaceId equals w.Id
                    where s.TokenHash == hash
                    select new { Session = s, Workspace = w }
                ).FirstOrDefaultAsync(context.RequestAborted);

                if (joined is not null &&
                    joined.Session.RevokedAt is null &&
                    joined.Session.ExpiresAt > now &&
                    joined.Workspace.Status == DomainStates.Workspace.Active &&
                    joined.Workspace.ExpiresAt > now)
                {
                    sessionContext.IsAuthenticated = true;
                    sessionContext.SessionId = joined.Session.Id;
                    sessionContext.WorkspaceId = joined.Workspace.Id;
                    sessionContext.WorkspaceDisplayCode = joined.Workspace.DisplayCode;
                    sessionContext.WorkspaceGeneration = joined.Workspace.Generation;
                    sessionContext.ReporterSubjectId = joined.Session.ReporterSubjectId;
                    sessionContext.Role = joined.Session.Role;
                    sessionContext.AllowAnalystSwitch = joined.Session.AllowAnalystSwitch;
                    sessionContext.ExpiresAt = joined.Session.ExpiresAt;
                    sessionContext.CsrfTokenHash = joined.Session.CsrfTokenHash;
                }
            }

            var isMutating = HttpMethods.IsPost(context.Request.Method) ||
                             HttpMethods.IsPatch(context.Request.Method) ||
                             HttpMethods.IsPut(context.Request.Method) ||
                             HttpMethods.IsDelete(context.Request.Method);

            var isPublicCreateWorkspace = path.Equals("/api/v1/demo/workspaces", StringComparison.OrdinalIgnoreCase) &&
                                          HttpMethods.IsPost(context.Request.Method);

            if (isMutating && !isPublicCreateWorkspace && sessionContext.IsAuthenticated)
            {
                var headerCsrf = context.Request.Headers[SessionCookieHelper.CsrfHeaderName].ToString();
                if (string.IsNullOrWhiteSpace(headerCsrf) ||
                    !CryptographicOperations.FixedTimeEquals(
                        Encoding.UTF8.GetBytes(SessionCookieHelper.Sha256Hex(headerCsrf)),
                        Encoding.UTF8.GetBytes(sessionContext.CsrfTokenHash)))
                {
                    throw new ApiProblemException(
                        StatusCodes.Status403Forbidden,
                        "CSRF_VALIDATION_FAILED",
                        "Xác thực CSRF thất bại",
                        "Thiếu hoặc sai mã X-CSRF-Token cho yêu cầu thay đổi trạng thái.");
                }
            }
        }

        await next(context);
    }
}
