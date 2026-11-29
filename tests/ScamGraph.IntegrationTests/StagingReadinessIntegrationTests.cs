using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Pgvector;
using ScamGraph.Api.Features.Workspaces;
using ScamGraph.Api.Infrastructure.Ai;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;
using ScamGraph.Api.Infrastructure.Security;
using Xunit;

namespace ScamGraph.IntegrationTests;

public sealed class StagingReadinessIntegrationTests
{
    private static WebApplicationFactory<Program> CreateFactory(string proxyTrustMode, string dbPath, int createsPerHourPerIp = 2)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Database:Provider"] = "SqliteFallback",
                    ["Database:AutoMigrateOnStartup"] = "true",
                    ["ConnectionStrings:DefaultConnection"] = $"Data Source={dbPath}",
                    ["AI:Mode"] = "mock",
                    ["AI:EmbeddingDimension"] = "64",
                    ["Security:EntityHmacSecret"] = "staging-readiness-test-secret-2026",
                    ["Security:RequireSecureCookies"] = "false",
                    ["Security:ProxyTrustMode"] = proxyTrustMode,
                    ["Demo:WorkspaceCreatesPerHourPerIp"] = createsPerHourPerIp.ToString(),
                    ["Demo:EnableExpiredWorkspaceCleanup"] = "false",
                    ["Demo:GlobalDailyRequestLimit"] = "100"
                });
            });
            builder.ConfigureServices(services =>
            {
                services.AddTransient<IStartupFilter, TestRemotePeerStartupFilter>();
            });
        });
    }

    [Fact]
    public async Task ProxyTrustBoundary_RenderVsLoopback_RejectsSpoofing_EnforcesHttpsCookies_And_IsolatesClientIps()
    {
        var dbRender = Path.Combine(Path.GetTempPath(), $"scamgraph_proxy_r_{Guid.NewGuid():N}.db");
        var dbLoopback = Path.Combine(Path.GetTempPath(), $"scamgraph_proxy_l_{Guid.NewGuid():N}.db");
        try
        {
            // 1. Render mode tests
            await using (var factory = CreateFactory("Render", dbRender, createsPerHourPerIp: 2))
            {
                using var client = factory.CreateClient();

                // 1a. Untrusted public TCP peer attempts to spoof Cloudflare / XFF / Proto headers -> ignored!
                for (var i = 0; i < 2; i++)
                {
                    using var spoofReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/demo/workspaces")
                    {
                        Content = JsonContent.Create(new { })
                    };
                    spoofReq.Headers.Add("X-Test-Peer-Ip", "203.0.113.55");
                    spoofReq.Headers.Add("CF-Connecting-IP", $"198.51.100.{10 + i}");
                    spoofReq.Headers.Add("X-Forwarded-For", $"198.51.100.{10 + i}");
                    spoofReq.Headers.Add("X-Forwarded-Proto", "https");
                    var resp = await client.SendAsync(spoofReq);
                    Assert.Equal(HttpStatusCode.Created, resp.StatusCode);

                    var setCookies = resp.Headers.GetValues("Set-Cookie").ToList();
                    var sessionCookie = setCookies.First(c => c.StartsWith("sg_session=", StringComparison.Ordinal));
                    Assert.DoesNotContain("; secure", sessionCookie, StringComparison.OrdinalIgnoreCase);
                }

                // 3rd request from same untrusted TCP peer 203.0.113.55 even with new spoofed CF-Connecting-IP hits rate limit!
                using (var thirdSpoof = new HttpRequestMessage(HttpMethod.Post, "/api/v1/demo/workspaces") { Content = JsonContent.Create(new { }) })
                {
                    thirdSpoof.Headers.Add("X-Test-Peer-Ip", "203.0.113.55");
                    thirdSpoof.Headers.Add("CF-Connecting-IP", "198.51.100.99");
                    thirdSpoof.Headers.Add("X-Forwarded-Proto", "https");
                    var resp = await client.SendAsync(thirdSpoof);
                    Assert.Equal(HttpStatusCode.TooManyRequests, resp.StatusCode);
                }

                // 1b. Trusted Render RFC1918 IPv4-mapped IPv6 peer (::ffff:10.20.30.40) + HTTPS + CF-Connecting-IP
                for (var i = 0; i < 2; i++)
                {
                    using var renderReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/demo/workspaces") { Content = JsonContent.Create(new { }) };
                    renderReq.Headers.Add("X-Test-Peer-Ip", "::ffff:10.20.30.40");
                    renderReq.Headers.Add("CF-Connecting-IP", "198.51.100.10");
                    renderReq.Headers.Add("X-Forwarded-For", "1.1.1.1, 198.51.100.10");
                    renderReq.Headers.Add("X-Forwarded-Proto", "https");
                    var resp = await client.SendAsync(renderReq);
                    Assert.Equal(HttpStatusCode.Created, resp.StatusCode);

                    var setCookies = resp.Headers.GetValues("Set-Cookie").ToList();
                    var sessionCookie = setCookies.First(c => c.StartsWith("sg_session=", StringComparison.Ordinal));
                    Assert.Contains("httponly", sessionCookie, StringComparison.OrdinalIgnoreCase);
                    Assert.Contains("secure", sessionCookie, StringComparison.OrdinalIgnoreCase);
                    Assert.Contains("samesite=lax", sessionCookie, StringComparison.OrdinalIgnoreCase);
                }

                // 3rd request from CF-Connecting-IP 198.51.100.10 hits limit (even if prepended XFF changes)
                using (var blockedClient = new HttpRequestMessage(HttpMethod.Post, "/api/v1/demo/workspaces") { Content = JsonContent.Create(new { }) })
                {
                    blockedClient.Headers.Add("X-Test-Peer-Ip", "::ffff:10.20.30.40");
                    blockedClient.Headers.Add("CF-Connecting-IP", "198.51.100.10");
                    blockedClient.Headers.Add("X-Forwarded-For", "2.2.2.2, 198.51.100.10");
                    blockedClient.Headers.Add("X-Forwarded-Proto", "https");
                    var resp = await client.SendAsync(blockedClient);
                    Assert.Equal(HttpStatusCode.TooManyRequests, resp.StatusCode);
                }

                // Different real client IP (198.51.100.11) behind the SAME Render proxy is NOT blocked!
                using (var otherClient = new HttpRequestMessage(HttpMethod.Post, "/api/v1/demo/workspaces") { Content = JsonContent.Create(new { }) })
                {
                    otherClient.Headers.Add("X-Test-Peer-Ip", "::ffff:10.20.30.40");
                    otherClient.Headers.Add("CF-Connecting-IP", "198.51.100.11");
                    otherClient.Headers.Add("X-Forwarded-Proto", "https");
                    var resp = await client.SendAsync(otherClient);
                    Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
                }
            }

            // 2. LoopbackOnly mode ignores private RFC1918 proxies
            await using (var factory = CreateFactory("LoopbackOnly", dbLoopback, createsPerHourPerIp: 1))
            {
                using var client = factory.CreateClient();
                using var r1 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/demo/workspaces") { Content = JsonContent.Create(new { }) };
                r1.Headers.Add("X-Test-Peer-Ip", "10.20.30.40");
                r1.Headers.Add("CF-Connecting-IP", "198.51.100.51");
                r1.Headers.Add("X-Forwarded-For", "198.51.100.51");
                r1.Headers.Add("X-Forwarded-Proto", "https");
                Assert.Equal(HttpStatusCode.Created, (await client.SendAsync(r1)).StatusCode);

                // Even with different forwarded IP, raw peer 10.20.30.40 is rate-limited because private proxy is not trusted in LoopbackOnly
                using var r2 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/demo/workspaces") { Content = JsonContent.Create(new { }) };
                r2.Headers.Add("X-Test-Peer-Ip", "10.20.30.40");
                r2.Headers.Add("CF-Connecting-IP", "198.51.100.52");
                r2.Headers.Add("X-Forwarded-For", "198.51.100.52");
                Assert.Equal(HttpStatusCode.TooManyRequests, (await client.SendAsync(r2)).StatusCode);
            }
        }
        finally
        {
            try { if (File.Exists(dbRender)) File.Delete(dbRender); } catch { /* Windows SQLite pool release */ }
            try { if (File.Exists(dbLoopback)) File.Delete(dbLoopback); } catch { /* Windows SQLite pool release */ }
        }
    }

    [Fact]
    public async Task ProviderAttemptBudget_CapsRetriesAndHttpCalls_WithoutFallingBackToMock()
    {
        var handler = new CountingStatusHandler(HttpStatusCode.TooManyRequests);
        using var httpClient = new HttpClient(handler);
        var aiOpts = Options.Create(new AiOptions
        {
            ApiKey = "test-live-key-placeholder",
            BaseUrl = "https://example.invalid/v1/",
            ChatModel = "gemini-3.5-flash-lite",
            EmbeddingModel = "gemini-embedding-001",
            EmbeddingDimension = 1536,
            Mode = "live",
            TimeoutSeconds = 5,
            MaxRetriesPerCall = 1,
            MinRequestSpacingMs = 0
        });
        var demoOpts = Options.Create(new DemoOptions
        {
            GlobalDailyRequestLimit = 30,
            GlobalDailyProviderAttemptLimit = 3,
            MaxConcurrentInferences = 1
        });
        var guard = new QuotaAndConcurrencyGuard(demoOpts);
        var client = new OpenAiProviderClient(httpClient, aiOpts, NullLogger<OpenAiProviderClient>.Instance, guard);

        // First call: 1 primary + 1 retry = 2 HTTP attempts, ends with AI_UPSTREAM_429 (503)
        var ex1 = await Assert.ThrowsAsync<ApiProblemException>(() => client.ExtractAsync("[DEMO] test report", CancellationToken.None));
        Assert.Equal("AI_UPSTREAM_429", ex1.ErrorCode);
        Assert.Equal(2, handler.Calls);

        // Second call: 1 primary attempt succeeds budget check (total=3), transient 429 triggers retry which is BLOCKED at attempt budget=3!
        var ex2 = await Assert.ThrowsAsync<ApiProblemException>(() => client.ExtractAsync("[DEMO] second report", CancellationToken.None));
        Assert.Equal(429, ex2.StatusCode);
        Assert.Equal("GLOBAL_DAILY_ATTEMPT_BUDGET_EXCEEDED", ex2.ErrorCode);
        Assert.Equal(3, handler.Calls);

        var snap = guard.GetProviderAttemptSnapshot();
        Assert.Equal(2, snap.ChatCalls);
        Assert.Equal(1, snap.ChatRetries);
        Assert.Equal(0, snap.EmbeddingCalls);
        Assert.Equal(3, snap.TotalHttpAttempts);
    }

    [Fact]
    public async Task ProductionGuards_RejectSqliteFallbackReadiness_And_LocalDevPostgresPassword()
    {
        var prodSqlitePath = Path.Combine(Path.GetTempPath(), $"scamgraph_prod_guard_{Guid.NewGuid():N}.db");
        try
        {
            // Even when AI key and HMAC secret ARE configured, Production /health/ready refuses SqliteFallback (503)
            await using var sqliteProdFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Production");
                builder.ConfigureAppConfiguration((_, cfg) =>
                {
                    cfg.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Database:Provider"] = "SqliteFallback",
                        ["Database:AutoMigrateOnStartup"] = "true",
                        ["ConnectionStrings:DefaultConnection"] = $"Data Source={prodSqlitePath}",
                        ["AI:Mode"] = "live",
                        ["AI:ApiKey"] = "dummy-live-placeholder",
                        ["Security:EntityHmacSecret"] = "prod-guard-secret-placeholder-32ch",
                        ["Demo:EnableExpiredWorkspaceCleanup"] = "false",
                        ["Demo:GlobalDailyRequestLimit"] = "30"
                    });
                });
            });

            using (var client = sqliteProdFactory.CreateClient())
            {
                var readyResp = await client.GetAsync("/api/v1/health/ready");
                Assert.Equal(HttpStatusCode.ServiceUnavailable, readyResp.StatusCode);
            }
        }
        finally
        {
            try { if (File.Exists(prodSqlitePath)) File.Delete(prodSqlitePath); } catch { /* Windows SQLite pool */ }
        }

        // Production Postgres with default local dev password fails fast before serving requests (no secret leak in exception)
        var ex = Assert.Throws<InvalidOperationException>(() =>
        {
            using var pgDefaultPwFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Production");
                builder.ConfigureAppConfiguration((_, cfg) =>
                {
                    cfg.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Database:Provider"] = "Postgres",
                        ["Database:AutoMigrateOnStartup"] = "true",
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=scamgraph;Username=app;Password=scamgraph_local_dev_only",
                        ["AI:Mode"] = "live",
                        ["AI:ApiKey"] = "dummy-live-placeholder",
                        ["Security:EntityHmacSecret"] = "prod-guard-secret-placeholder-32ch",
                        ["Demo:EnableExpiredWorkspaceCleanup"] = "false"
                    });
                });
            });
            _ = pgDefaultPwFactory.CreateClient();
        });
        Assert.DoesNotContain("Password=", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [PostgresFact]
    public async Task Postgres_ExpiredWorkspaceCleanup_PurgesExpiredRows_PreservesActiveWorkspaceAndGlobalQuota_And_ReadinessWorks()
    {
        var baseConn = Environment.GetEnvironmentVariable("TEST_POSTGRES_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(baseConn), "TEST_POSTGRES_CONNECTION missing.");

        var dbName = $"sg_ttl_{Guid.NewGuid():N}"[..28];
        var adminBuilder = new NpgsqlConnectionStringBuilder(baseConn) { Database = "postgres" };
        var testBuilder = new NpgsqlConnectionStringBuilder(baseConn) { Database = dbName };
        var testConn = testBuilder.ConnectionString;

        await using (var adminConn = new NpgsqlConnection(adminBuilder.ConnectionString))
        {
            await adminConn.OpenAsync();
            await using var cmd = new NpgsqlCommand($"CREATE DATABASE \"{dbName}\";", adminConn);
            await cmd.ExecuteNonQueryAsync();
        }

        try
        {
            await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration((_, cfg) =>
                {
                    cfg.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Database:Provider"] = "Postgres",
                        ["Database:AutoMigrateOnStartup"] = "true",
                        ["ConnectionStrings:DefaultConnection"] = testConn,
                        ["AI:Mode"] = "mock",
                        ["AI:EmbeddingDimension"] = "64",
                        ["Security:EntityHmacSecret"] = "pg-ttl-secret-2026-test-32bytes!",
                        ["Demo:EnableExpiredWorkspaceCleanup"] = "false",
                        ["Demo:ExpiredWorkspaceGraceMinutes"] = "15",
                        ["Demo:CleanupBatchSize"] = "20",
                        ["Demo:GlobalDailyRequestLimit"] = "100"
                    });
                });
            });

            // Verify real PG /api/v1/health/ready checks pgvector + migrations
            using var client = factory.CreateClient();
            var readyResp = await client.GetAsync("/api/v1/health/ready");
            Assert.Equal(HttpStatusCode.OK, readyResp.StatusCode);

            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ScamGraphDbContext>();
            var cleaner = scope.ServiceProvider.GetRequiredService<WorkspaceRetentionCleaner>();

            var now = DateTimeOffset.UtcNow;
            var expiredWsId = Guid.NewGuid();
            var activeWsId = Guid.NewGuid();
            var expRepId = Guid.NewGuid();
            var expAnaId = Guid.NewGuid();
            var actRepId = Guid.NewGuid();
            var expCardId = Guid.NewGuid();
            var expVerId = Guid.NewGuid();

            db.Workspaces.AddRange(
                new WorkspaceEntity
                {
                    Id = expiredWsId,
                    DisplayCode = "WS-EXP01",
                    Generation = 1,
                    CreatedAt = now.AddHours(-26),
                    ExpiresAt = now.AddHours(-2),
                    Status = DomainStates.Workspace.Active
                },
                new WorkspaceEntity
                {
                    Id = activeWsId,
                    DisplayCode = "WS-ACT01",
                    Generation = 1,
                    CreatedAt = now.AddHours(-1),
                    ExpiresAt = now.AddHours(23),
                    Status = DomainStates.Workspace.Active
                });

            var expReport = new ReportEntity
            {
                Id = expRepId,
                WorkspaceId = expiredWsId,
                ReporterSubjectId = Guid.NewGuid(),
                IdempotencyKey = "exp-1",
                SourceTextRedacted = "[DEMO] expired report",
                Status = DomainStates.Report.Analyzed,
                CreatedAt = now.AddHours(-26),
                UpdatedAt = now.AddHours(-26)
            };
            var actReport = new ReportEntity
            {
                Id = actRepId,
                WorkspaceId = activeWsId,
                ReporterSubjectId = Guid.NewGuid(),
                IdempotencyKey = "act-1",
                SourceTextRedacted = "[DEMO] active report",
                Status = DomainStates.Report.Pending,
                CreatedAt = now.AddHours(-1),
                UpdatedAt = now.AddHours(-1)
            };
            db.Reports.AddRange(expReport, actReport);

            var expAna = new AnalysisEntity
            {
                Id = expAnaId,
                WorkspaceId = expiredWsId,
                ReportId = expRepId,
                AttemptNo = 1,
                InFlight = false,
                RiskLevel = DomainStates.RiskLevel.Suspicious,
                RetrievalStatus = DomainStates.RetrievalStatus.NoMatch,
                StartedAt = now.AddHours(-26),
                CompletedAt = now.AddHours(-26)
            };
            db.Analyses.Add(expAna);

            var vec64 = new Vector(Enumerable.Repeat(0.125f, 64).ToArray());
            db.ReportVectors.Add(new ReportVectorEntity
            {
                WorkspaceId = expiredWsId,
                AnalysisId = expAnaId,
                ReportId = expRepId,
                IsLatestForReport = true,
                Model = "mock",
                Dimension = 64,
                Embedding = vec64,
                DescriptorVersion = "desc-v1",
                CreatedAt = now.AddHours(-26)
            });

            db.PatternCards.Add(new PatternCardEntity
            {
                Id = expCardId,
                WorkspaceId = expiredWsId,
                Code = "PAT-001",
                Title = "Expired Card",
                Status = DomainStates.CardStatus.DraftOnly,
                CreatedAt = now.AddHours(-25),
                UpdatedAt = now.AddHours(-25)
            });
            db.PatternVersions.Add(new PatternVersionEntity
            {
                Id = expVerId,
                WorkspaceId = expiredWsId,
                PatternId = expCardId,
                VersionNo = 1,
                State = DomainStates.VersionState.Draft,
                RevisionToken = "rev1",
                CreatedBy = Guid.NewGuid(),
                CreatedAt = now.AddHours(-25)
            });
            db.PatternSources.Add(new PatternSourceEntity
            {
                Id = Guid.NewGuid(),
                WorkspaceId = expiredWsId,
                VersionId = expVerId,
                ReportId = expRepId,
                AnalysisId = expAnaId,
                SourceNote = "exp note"
            });

            var quotaKey = now.UtcDateTime.ToString("yyyy-MM-dd");
            var existingQuota = await db.GlobalQuotaCounters.FirstOrDefaultAsync(q => q.QuotaDay == quotaKey);
            if (existingQuota is null)
            {
                db.GlobalQuotaCounters.Add(new GlobalQuotaCounterEntity { QuotaDay = quotaKey, RequestsUsed = 7, UpdatedAt = now });
            }
            else
            {
                existingQuota.RequestsUsed = 7;
            }

            await db.SaveChangesAsync();

            var purged = await cleaner.PurgeExpiredWorkspacesAsync(now, CancellationToken.None);
            Assert.Equal(1, purged);

            Assert.Equal(0, await db.Workspaces.CountAsync(w => w.Id == expiredWsId));
            Assert.Equal(0, await db.Reports.CountAsync(r => r.WorkspaceId == expiredWsId));
            Assert.Equal(0, await db.Analyses.CountAsync(a => a.WorkspaceId == expiredWsId));
            Assert.Equal(0, await db.ReportVectors.CountAsync(v => v.WorkspaceId == expiredWsId));
            Assert.Equal(0, await db.PatternCards.CountAsync(p => p.WorkspaceId == expiredWsId));
            Assert.Equal(0, await db.PatternSources.CountAsync(s => s.WorkspaceId == expiredWsId));

            // Active workspace and GlobalQuotaCounters strictly untouched
            Assert.Equal(1, await db.Workspaces.CountAsync(w => w.Id == activeWsId));
            Assert.Equal(1, await db.Reports.CountAsync(r => r.WorkspaceId == activeWsId));
            var quotaAfter = await db.GlobalQuotaCounters.AsNoTracking().SingleAsync(q => q.QuotaDay == quotaKey);
            Assert.Equal(7, quotaAfter.RequestsUsed);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var adminConn = new NpgsqlConnection(adminBuilder.ConnectionString);
            await adminConn.OpenAsync();
            await using var dropCmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{dbName}\" WITH (FORCE);", adminConn);
            await dropCmd.ExecuteNonQueryAsync();
        }
    }

    private sealed class TestRemotePeerStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return app =>
            {
                app.Use(async (ctx, nxt) =>
                {
                    if (ctx.Request.Headers.TryGetValue("X-Test-Peer-Ip", out var raw) &&
                        IPAddress.TryParse(raw.FirstOrDefault(), out var peerIp))
                    {
                        ctx.Connection.RemoteIpAddress = peerIp;
                    }
                    await nxt(ctx);
                });
                next(app);
            };
        }
    }

    private sealed class CountingStatusHandler(HttpStatusCode statusCode) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            var msg = new HttpResponseMessage(statusCode)
            {
                Content = new StringContent("{\"error\":{\"message\":\"rate limited\"}}", Encoding.UTF8, "application/json")
            };
            return Task.FromResult(msg);
        }
    }
}
