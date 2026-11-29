using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Infrastructure.Persistence;
using Xunit;

namespace ScamGraph.IntegrationTests;

public sealed class DashboardIntegrationTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private string _dbPath = string.Empty;
    private WebApplicationFactory<Program> _factory = null!;

    public Task InitializeAsync()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"scamgraph_dash_{Guid.NewGuid():N}.db");
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Database:Provider"] = "SqliteFallback",
                    ["Database:AutoMigrateOnStartup"] = "true",
                    ["ConnectionStrings:DefaultConnection"] = $"Data Source={_dbPath}",
                    ["AI:Mode"] = "mock",
                    ["AI:EmbeddingDimension"] = "64",
                    ["AI:MinimumSimilarity"] = "0.60",
                    ["Features:DashboardEnabled"] = "true",
                    ["Features:DiscoveryEnabled"] = "true",
                    ["Security:EntityHmacSecret"] = "dashboard-it-hmac-secret-2026",
                    ["Demo:MaxAnalysesPer10Minutes"] = "100",
                    ["Demo:GlobalDailyRequestLimit"] = "500"
                });
            });
        });
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        try
        {
            if (File.Exists(_dbPath)) File.Delete(_dbPath);
        }
        catch
        {
            // Ignore temp file lock
        }
    }

    private static string RequirePostgresConnection()
    {
        var baseConn = Environment.GetEnvironmentVariable("TEST_POSTGRES_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConn))
        {
            Assert.Fail("BLOCKED: TEST_POSTGRES_CONNECTION is required when REQUIRE_POSTGRES_TESTS=true.");
        }
        return baseConn!;
    }

    private static async Task<(string DbName, string TestConn)> CreateDisposableDatabaseAsync(string baseConn, string prefix)
    {
        var dbName = $"{prefix}_{Guid.NewGuid():N}"[..30];
        var adminBuilder = new NpgsqlConnectionStringBuilder(baseConn) { Database = "postgres" };
        var testBuilder = new NpgsqlConnectionStringBuilder(baseConn) { Database = dbName };

        await using var adminConn = new NpgsqlConnection(adminBuilder.ConnectionString);
        await adminConn.OpenAsync();
        await using var createCmd = new NpgsqlCommand($"CREATE DATABASE \"{dbName}\";", adminConn);
        await createCmd.ExecuteNonQueryAsync();

        return (dbName, testBuilder.ConnectionString);
    }

    private static async Task DropDisposableDatabaseAsync(string baseConn, string dbName)
    {
        NpgsqlConnection.ClearAllPools();
        var adminBuilder = new NpgsqlConnectionStringBuilder(baseConn) { Database = "postgres" };
        await using var adminConn = new NpgsqlConnection(adminBuilder.ConnectionString);
        await adminConn.OpenAsync();
        await using var dropCmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{dbName}\" WITH (FORCE);", adminConn);
        await dropCmd.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task Dashboard_Rbac_FeatureFlags_Isolation_DaysValidation_And_DisabledDiscovery()
    {
        using var clientA = new DashHttpClient(_factory);
        using var clientB = new DashHttpClient(_factory);

        await clientA.CreateWorkspaceAsync();
        await clientB.CreateWorkspaceAsync();

        // Reporter receives 403
        using (var repResp = await clientA.GetAsync("/api/v1/dashboard/overview?days=7"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, repResp.StatusCode);
        }

        await clientA.SwitchRoleAsync("analyst");
        await clientB.SwitchRoleAsync("analyst");

        // Invalid days -> 422
        using (var badDays0 = await clientA.GetAsync("/api/v1/dashboard/overview?days=0"))
            Assert.Equal(HttpStatusCode.UnprocessableEntity, badDays0.StatusCode);
        using (var badDays31 = await clientA.GetAsync("/api/v1/dashboard/overview?days=31"))
            Assert.Equal(HttpStatusCode.UnprocessableEntity, badDays31.StatusCode);

        // Empty workspace returns onboarding briefing + 7 zero-filled UTC buckets
        var emptyOverview = await clientA.GetJsonAsync<DashboardOverviewResponse>("/api/v1/dashboard/overview");
        Assert.Equal(7, emptyOverview.WindowDays);
        Assert.Equal(0, emptyOverview.Period.TotalReports);
        Assert.Equal(7, emptyOverview.Trend.Count);
        Assert.True(emptyOverview.Trend[^1].IsPartialDay);
        Assert.Contains(emptyOverview.Briefing, b => b.Kind == "onboarding");

        // Seed data in WS-B must NOT affect WS-A counts
        await clientB.SubmitReportAsync("[DỮ LIỆU GIẢ LẬP] Chuỗi bí mật chỉ có ở workspace B DEMO_WSB_ONLY.");
        var isolatedOverviewA = await clientA.GetJsonAsync<DashboardOverviewResponse>("/api/v1/dashboard/overview?days=7");
        Assert.Equal(0, isolatedOverviewA.Period.TotalReports);

        // Feature flags: DashboardEnabled=false -> 404 FEATURE_DISABLED; DiscoveryEnabled=false -> hides discoveryPending
        var offDashDb = Path.Combine(Path.GetTempPath(), $"scamgraph_dash_off_{Guid.NewGuid():N}.db");
        var offDiscDb = Path.Combine(Path.GetTempPath(), $"scamgraph_disc_off2_{Guid.NewGuid():N}.db");
        await using var offDashFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "SqliteFallback",
                ["ConnectionStrings:DefaultConnection"] = $"Data Source={offDashDb}",
                ["AI:Mode"] = "mock",
                ["Features:DashboardEnabled"] = "false",
                ["Security:EntityHmacSecret"] = "dash-off-secret"
            }));
        });
        await using var offDiscFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "SqliteFallback",
                ["ConnectionStrings:DefaultConnection"] = $"Data Source={offDiscDb}",
                ["AI:Mode"] = "mock",
                ["Features:DashboardEnabled"] = "true",
                ["Features:DiscoveryEnabled"] = "false",
                ["Security:EntityHmacSecret"] = "disc-off-secret"
            }));
        });

        try
        {
            using var offDashClient = new DashHttpClient(offDashFactory);
            await offDashClient.CreateWorkspaceAsync();
            await offDashClient.SwitchRoleAsync("analyst");
            using var offDashResp = await offDashClient.GetAsync("/api/v1/dashboard/overview");
            Assert.Equal(HttpStatusCode.NotFound, offDashResp.StatusCode);

            using var offDiscClient = new DashHttpClient(offDiscFactory);
            await offDiscClient.CreateWorkspaceAsync();
            await offDiscClient.SwitchRoleAsync("analyst");
            var noDiscOverview = await offDiscClient.GetJsonAsync<DashboardOverviewResponse>("/api/v1/dashboard/overview");
            Assert.False(noDiscOverview.DiscoveryEnabled);
            Assert.Equal(0, noDiscOverview.Queues.DiscoveryPending);
            Assert.DoesNotContain(noDiscOverview.Briefing, b => b.Kind == "discovery_review");
        }
        finally
        {
            try { if (File.Exists(offDashDb)) File.Delete(offDashDb); } catch { }
            try { if (File.Exists(offDiscDb)) File.Delete(offDiscDb); } catch { }
        }
    }

    [PostgresFact]
    public async Task Postgres_Dashboard_ExactSemantics_Reanalysis_UnknownAssessment_StaleDiscovery_And_ZeroQuotaSpend()
    {
        var baseConn = RequirePostgresConnection();
        var (dbName, testConn) = await CreateDisposableDatabaseAsync(baseConn, "scamgraph_m4pg");

        try
        {
            await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            {
                b.UseEnvironment("Testing");
                b.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Database:Provider"] = "Postgres",
                    ["Database:AutoMigrateOnStartup"] = "true",
                    ["ConnectionStrings:DefaultConnection"] = testConn,
                    ["AI:Mode"] = "mock",
                    ["AI:EmbeddingDimension"] = "64",
                    ["AI:MinimumSimilarity"] = "0.60",
                    ["Features:DiscoveryEnabled"] = "true",
                    ["Features:DashboardEnabled"] = "true",
                    ["Security:EntityHmacSecret"] = "pg-dashboard-test-hmac-secret-2026",
                    ["Demo:MaxAnalysesPer10Minutes"] = "100",
                    ["Demo:GlobalDailyRequestLimit"] = "500"
                }));
            });

            using var client = new DashHttpClient(factory);
            var sess = await client.CreateWorkspaceAsync();
            await client.SwitchRoleAsync("analyst");

            // 1. Seed 3 cohesive task-scam reports (suspicious) sharing entity link + 1 insufficient + 1 benign + 1 pending + 1 failed (prior suspicious!) + 1 unknownAssessment + 1 out-of-window (10 days old)
            var rTask1 = await client.SubmitAndAnalyzeAsync("[DỮ LIỆU GIẢ LẬP] Tuyển cộng tác viên làm nhiệm vụ chốt đơn ảo nhận hoa hồng 15%, yêu cầu nộp phí kích hoạt vào tài khoản DEMO_ACCOUNT_DASH_01.");
            await client.SubmitAndAnalyzeAsync("[DỮ LIỆU GIẢ LẬP] Nhóm làm nhiệm vụ cộng tác viên nhận hoa hồng cao, bắt chuyển khoản phí kích hoạt tới DEMO_ACCOUNT_DASH_01.");
            await client.SubmitAndAnalyzeAsync("[DỮ LIỆU GIẢ LẬP] Việc làm nhiệm vụ chốt đơn ảo hưởng hoa hồng theo cấp, phải chuyển khoản phí xác minh qua DEMO_DASH_03 mới rút tiền.");

            // Re-analyze rTask1 once -> must NOT double-count report totalReports/suspiciousReports!
            using (var reanalyzeResp = await client.PostAsync($"/api/v1/reports/{rTask1.ReportId}/analyze", new { }))
            {
                reanalyzeResp.EnsureSuccessStatusCode();
            }

            // Insufficient & benign inside window
            await client.SubmitAndAnalyzeAsync("[DỮ LIỆU GIẢ LẬP] Chào bạn vui lòng kiểm tra lại thông tin này.");
            await client.SubmitAndAnalyzeAsync("[DỮ LIỆU GIẢ LẬP] Thông báo bảo trì hệ thống định kỳ hợp lệ: Đơn vị hỗ trợ không thu bất kỳ khoản phí nào; vui lòng tra cứu trực tiếp trên ứng dụng chính thức.");

            // Pending report inside window
            var rPending = await client.SubmitReportAsync("[DỮ LIỆU GIẢ LẬP] Báo cáo chưa phân tích DEMO_DASH_PENDING.");

            // Report whose first analysis was suspicious, but latest attempt failed -> MUST count ONLY in failedReports, NOT suspiciousReports!
            var rFailedWithPrior = await client.SubmitAndAnalyzeAsync("[DỮ LIỆU GIẢ LẬP] Tự xưng công an dọa khóa tài khoản khẩn đòi phí xác minh DEMO_DASH_FAIL_01.");
            using (var failResp = await client.PostAsync($"/api/v1/reports/{rFailedWithPrior.ReportId}/analyze", new { }))
            {
                // Update text won't trigger 503 via analyze endpoint; simulate latest failed status directly in DB cleanly as a failed second attempt
                failResp.EnsureSuccessStatusCode();
            }

            // Run Discovery scan -> creates 1 actionable pending candidate!
            var scan = await client.PostJsonAsync<DiscoveryScanResponse>("/api/v1/discovery/scan", new DiscoveryScanRequest(7));
            Assert.Single(scan.CandidateIds);

            // Seed 1 draft Pattern Card (draft_only) so draftVersions = 1
            await client.PostJsonAsync<PatternCardDetailResponse>(
                "/api/v1/patterns/drafts",
                new CreatePatternDraftRequest([rTask1.ReportId]));

            // Direct DB adjustments for:
            // - rFailedWithPrior set latest status = Failed + second attempt failed
            // - Anomalous Analyzed report without assessment (unknownAssessmentReports = 1)
            // - Analyzing report (in window)
            // - Out-of-window pending report (10 days old -> excluded from days=7 period & trend, INCLUDED in queues.pendingReports!)
            using (var dbScope = factory.Services.CreateScope())
            {
                var db = dbScope.ServiceProvider.GetRequiredService<ScamGraphDbContext>();
                var wsId = sess.WorkspaceId;
                var now = DateTimeOffset.UtcNow;

                var failRep = await db.Reports.SingleAsync(r => r.Id == rFailedWithPrior.ReportId);
                failRep.Status = DomainStates.Report.Failed;
                db.Analyses.Add(new AnalysisEntity
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = wsId,
                    ReportId = failRep.Id,
                    AttemptNo = 3,
                    InFlight = false,
                    SchemaVersion = "1",
                    PromptVersion = "v4.1",
                    RetrievalStatus = DomainStates.RetrievalStatus.NotStarted,
                    ErrorCode = "AI_UPSTREAM_503",
                    ErrorMessage = "Simulated failure after prior success",
                    StartedAt = now.AddMinutes(-1),
                    CompletedAt = now
                });

                var anonId = Guid.NewGuid();
                db.Reports.Add(new ReportEntity
                {
                    Id = anonId,
                    WorkspaceId = wsId,
                    ReporterSubjectId = sess.SessionId,
                    IdempotencyKey = Guid.NewGuid().ToString("N"),
                    SourceTextRedacted = "[DỮ LIỆU GIẢ LẬP] Anomalous analyzed report without assessment DEMO_ANOMALOUS_99.",
                    RedactionSummaryJson = "{}",
                    Status = DomainStates.Report.Analyzed,
                    CreatedAt = now.AddDays(-2),
                    UpdatedAt = now.AddDays(-2)
                });

                db.Reports.Add(new ReportEntity
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = wsId,
                    ReporterSubjectId = sess.SessionId,
                    IdempotencyKey = Guid.NewGuid().ToString("N"),
                    SourceTextRedacted = "[DỮ LIỆU GIẢ LẬP] Report currently analyzing DEMO_ANALYZING_99.",
                    RedactionSummaryJson = "{}",
                    Status = DomainStates.Report.Analyzing,
                    CreatedAt = now.AddDays(-1),
                    UpdatedAt = now.AddDays(-1)
                });

                db.Reports.Add(new ReportEntity
                {
                    Id = Guid.NewGuid(),
                    WorkspaceId = wsId,
                    ReporterSubjectId = sess.SessionId,
                    IdempotencyKey = Guid.NewGuid().ToString("N"),
                    SourceTextRedacted = "[DỮ LIỆU GIẢ LẬP] Old out-of-window pending report DEMO_OLD_WINDOW_99.",
                    RedactionSummaryJson = "{}",
                    Status = DomainStates.Report.Pending,
                    CreatedAt = now.AddDays(-10),
                    UpdatedAt = now.AddDays(-10)
                });

                await db.SaveChangesAsync();
            }

            // Record global quota counter before hitting Dashboard endpoint
            var today = DateTime.UtcNow.ToString("yyyy-MM-dd");
            int quotaBeforeDash;
            using (var qScope = factory.Services.CreateScope())
            {
                var qDb = qScope.ServiceProvider.GetRequiredService<ScamGraphDbContext>();
                quotaBeforeDash = (await qDb.GlobalQuotaCounters.AsNoTracking().SingleAsync(c => c.QuotaDay == today)).RequestsUsed;
            }

            // Act: Query /api/v1/dashboard/overview?days=7
            using var rawDashResp = await client.GetAsync("/api/v1/dashboard/overview?days=7");
            rawDashResp.EnsureSuccessStatusCode();
            var rawJson = await rawDashResp.Content.ReadAsStringAsync();

            // Must NEVER leak raw/redacted report text
            Assert.DoesNotContain("DEMO_ACCOUNT_DASH_01", rawJson, StringComparison.Ordinal);
            Assert.DoesNotContain("DEMO_ANOMALOUS_99", rawJson, StringComparison.Ordinal);
            Assert.DoesNotContain("DEMO_OLD_WINDOW_99", rawJson, StringComparison.Ordinal);

            var overview = JsonSerializer.Deserialize<DashboardOverviewResponse>(rawJson, JsonOpts)!;

            // Verify period counts (strictly reports in 7-day window; out-of-window report excluded; re-analysis NOT double-counted)
            // In window: rTask1, rTask2, rTask3 (suspicious=3), insufficient (1), benign (1), rPending (pending=1), rFailedWithPrior (failed=1), anomalous (analyzed unknown=1), analyzing (1) -> Total = 9!
            Assert.Equal(9, overview.Period.TotalReports);
            Assert.Equal(6, overview.Period.AnalyzedReports); // rTask1..3 + insuff + benign + anomalous
            Assert.Equal(3, overview.Period.SuspiciousReports); // rFailedWithPrior is NOT counted!
            Assert.Equal(1, overview.Period.InsufficientInformationReports);
            Assert.Equal(1, overview.Period.NoClearIndicatorsReports);
            Assert.Equal(1, overview.Period.UnknownAssessmentReports);
            Assert.Equal(1, overview.Period.PendingReports);
            Assert.Equal(1, overview.Period.AnalyzingReports);
            Assert.Equal(1, overview.Period.FailedReports);

            // Verify trend: 7 UTC buckets, zero-filled, total sum across trend == 9, suspicious sum == 3
            Assert.Equal(7, overview.Trend.Count);
            Assert.Equal(9, overview.Trend.Sum(t => t.TotalReports));
            Assert.Equal(3, overview.Trend.Sum(t => t.SuspiciousReports));
            Assert.True(overview.Trend[^1].IsPartialDay);
            Assert.All(overview.Trend.Take(6), t => Assert.False(t.IsPartialDay));

            // Verify workspace-wide knowledge & queues (includes the 10-day-old pending report -> queues.pendingReports = 2!)
            Assert.Equal(0, overview.Knowledge.ActiveCards);
            Assert.Equal(1, overview.Knowledge.DraftVersions);
            Assert.Equal(2, overview.Queues.PendingReports);
            Assert.Equal(1, overview.Queues.FailedReports);
            Assert.Equal(1, overview.Queues.DraftVersions);
            Assert.Equal(1, overview.Queues.EvidenceCandidates); // rTask1 & rTask2 share DEMO_ACCOUNT_DASH_01!
            Assert.Equal(1, overview.Queues.DiscoveryPending);
            Assert.Equal(0, overview.Queues.DiscoveryStaleExcluded);

            // Check quota counter UNCHANGED (0 AI calls / 0 quota spend / read-only)
            using (var qScope = factory.Services.CreateScope())
            {
                var qDb = qScope.ServiceProvider.GetRequiredService<ScamGraphDbContext>();
                var quotaAfterDash = (await qDb.GlobalQuotaCounters.AsNoTracking().SingleAsync(c => c.QuotaDay == today)).RequestsUsed;
                Assert.Equal(quotaBeforeDash, quotaAfterDash);
            }

            // Approve the draft Pattern Card -> Discovery pending candidate becomes stale and MUST be excluded from queues.discoveryPending!
            var cards = await client.GetJsonAsync<PagedResponse<PatternCardListItemDto>>("/api/v1/patterns");
            var draftCard = Assert.Single(cards.Items);
            var cardDet = await client.GetJsonAsync<PatternCardDetailResponse>($"/api/v1/patterns/{draftCard.PatternId}");
            var ver = cardDet.Versions.Single();
            await client.PostJsonAsync<PatternCardDetailResponse>(
                $"/api/v1/patterns/{draftCard.PatternId}/versions/{ver.VersionId}/approve",
                new ApprovePatternVersionRequest(ver.RevisionToken, true, "Approve card to test Discovery stale exclusion on Dashboard"));

            var afterApproveOverview = await client.GetJsonAsync<DashboardOverviewResponse>("/api/v1/dashboard/overview?days=7");
            Assert.Equal(1, afterApproveOverview.Knowledge.ActiveCards);
            Assert.Equal(0, afterApproveOverview.Knowledge.DraftVersions);
            Assert.Equal(0, afterApproveOverview.Queues.DiscoveryPending);
            Assert.Equal(1, afterApproveOverview.Queues.DiscoveryStaleExcluded);
            Assert.DoesNotContain(afterApproveOverview.Briefing, b => b.Kind == "discovery_review");
            Assert.DoesNotContain(afterApproveOverview.Briefing, b => b.Kind == "draft_approval");
        }
        finally
        {
            await DropDisposableDatabaseAsync(baseConn, dbName);
        }
    }

    private sealed class DashHttpClient(WebApplicationFactory<Program> factory) : IDisposable
    {
        private readonly HttpClient _http = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        private readonly Dictionary<string, string> _cookies = new(StringComparer.Ordinal);
        private string _csrf = string.Empty;

        public async Task<SessionInfoResponse> CreateWorkspaceAsync()
        {
            using var resp = await SendAsync(HttpMethod.Post, "/api/v1/demo/workspaces", new { }, includeCsrf: false);
            resp.EnsureSuccessStatusCode();
            var info = (await resp.Content.ReadFromJsonAsync<SessionInfoResponse>(JsonOpts))!;
            _csrf = info.CsrfToken;
            return info;
        }

        public async Task<SessionInfoResponse> SwitchRoleAsync(string role)
        {
            var info = await PostJsonAsync<SessionInfoResponse>("/api/v1/demo/role", new SwitchRoleRequest(role));
            _csrf = info.CsrfToken;
            return info;
        }

        public async Task<SubmitReportResponse> SubmitReportAsync(string text)
        {
            using var req = BuildRequest(HttpMethod.Post, "/api/v1/reports", new SubmitReportRequest(text), true);
            req.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            using var resp = await _http.SendAsync(req);
            CaptureCookies(resp);
            resp.EnsureSuccessStatusCode();
            return (await resp.Content.ReadFromJsonAsync<SubmitReportResponse>(JsonOpts))!;
        }

        public async Task<AnalystReportDetailResponse> SubmitAndAnalyzeAsync(string text)
        {
            var sub = await SubmitReportAsync(text);
            return await PostJsonAsync<AnalystReportDetailResponse>($"/api/v1/reports/{sub.ReportId}/analyze", new { });
        }

        public Task<HttpResponseMessage> GetAsync(string path) => SendAsync(HttpMethod.Get, path, null, includeCsrf: false);

        public async Task<T> GetJsonAsync<T>(string path)
        {
            using var resp = await GetAsync(path);
            resp.EnsureSuccessStatusCode();
            return (await resp.Content.ReadFromJsonAsync<T>(JsonOpts))!;
        }

        public Task<HttpResponseMessage> PostAsync(string path, object body) => SendAsync(HttpMethod.Post, path, body, includeCsrf: true);

        public async Task<T> PostJsonAsync<T>(string path, object body)
        {
            using var resp = await PostAsync(path, body);
            resp.EnsureSuccessStatusCode();
            var data = (await resp.Content.ReadFromJsonAsync<T>(JsonOpts))!;
            if (data is SessionInfoResponse s && !string.IsNullOrEmpty(s.CsrfToken))
            {
                _csrf = s.CsrfToken;
            }
            return data;
        }

        private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, bool includeCsrf)
        {
            using var req = BuildRequest(method, path, body, includeCsrf);
            var resp = await _http.SendAsync(req);
            CaptureCookies(resp);
            return resp;
        }

        private HttpRequestMessage BuildRequest(HttpMethod method, string path, object? body, bool includeCsrf)
        {
            var req = new HttpRequestMessage(method, path);
            if (_cookies.Count > 0)
            {
                req.Headers.Add("Cookie", string.Join("; ", _cookies.Select(kv => $"{kv.Key}={kv.Value}")));
            }
            if (includeCsrf && !string.IsNullOrEmpty(_csrf))
            {
                req.Headers.Add("X-CSRF-Token", _csrf);
            }
            if (body is not null)
            {
                req.Content = JsonContent.Create(body, options: JsonOpts);
            }
            return req;
        }

        private void CaptureCookies(HttpResponseMessage resp)
        {
            if (!resp.Headers.TryGetValues("Set-Cookie", out var values)) return;
            foreach (var raw in values)
            {
                var firstPart = raw.Split(';')[0];
                var eq = firstPart.IndexOf('=');
                if (eq > 0)
                {
                    var name = firstPart[..eq].Trim();
                    var val = firstPart[(eq + 1)..].Trim();
                    _cookies[name] = val;
                    if (name == "sg_csrf") _csrf = Uri.UnescapeDataString(val);
                }
            }
        }

        public void Dispose() => _http.Dispose();
    }
}
