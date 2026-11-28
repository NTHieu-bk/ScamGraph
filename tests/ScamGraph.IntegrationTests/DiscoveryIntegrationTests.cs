using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Features.Discovery;
using ScamGraph.Api.Infrastructure.Persistence;
using Xunit;

namespace ScamGraph.IntegrationTests;

public sealed class DiscoveryIntegrationTests : IAsyncLifetime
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
        _dbPath = Path.Combine(Path.GetTempPath(), $"scamgraph_disc_{Guid.NewGuid():N}.db");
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
                    ["Features:DiscoveryEnabled"] = "true",
                    ["Discovery:MaxScansPer10Minutes"] = "10",
                    ["Security:EntityHmacSecret"] = "discovery-it-hmac-secret-key-2026",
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

    private static WebApplicationFactory<Program> CreatePgAppFactory(string postgresConn, int maxScansPer10Min = 10)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Database:Provider"] = "Postgres",
                    ["Database:AutoMigrateOnStartup"] = "true",
                    ["ConnectionStrings:DefaultConnection"] = postgresConn,
                    ["AI:Mode"] = "mock",
                    ["AI:EmbeddingDimension"] = "64",
                    ["AI:MinimumSimilarity"] = "0.60",
                    ["Features:DiscoveryEnabled"] = "true",
                    ["Discovery:MaxScansPer10Minutes"] = maxScansPer10Min.ToString(),
                    ["Security:EntityHmacSecret"] = "pg-discovery-test-hmac-secret-2026",
                    ["Demo:MaxAnalysesPer10Minutes"] = "100",
                    ["Demo:GlobalDailyRequestLimit"] = "500",
                    ["Demo:MaxConcurrentInferences"] = "6"
                });
            });
        });
    }

    private static async Task SeedCohesiveNovelClusterAsync(DiscoveryHttpClient client)
    {
        string[] texts =
        [
            "[DỮ LIỆU GIẢ LẬP] Tuyển cộng tác viên làm nhiệm vụ chốt đơn ảo nhận hoa hồng 15%, yêu cầu nộp phí kích hoạt vào tài khoản DEMO_ACC_DISC_01.",
            "[DỮ LIỆU GIẢ LẬP] Nhóm làm nhiệm vụ cộng tác viên nhận hoa hồng cao, bắt chuyển khoản phí kích hoạt tới DEMO_ACC_DISC_02.",
            "[DỮ LIỆU GIẢ LẬP] Việc làm nhiệm vụ chốt đơn ảo hưởng hoa hồng theo cấp, phải chuyển khoản phí xác minh qua DEMO_ACC_DISC_03 mới rút tiền."
        ];

        foreach (var text in texts)
        {
            await client.SubmitAndAnalyzeAsync(text);
        }
    }

    [Fact]
    public async Task Discovery_Rbac_Csrf_CrossWorkspaceIsolation_And_FeatureFlagDisabled()
    {
        using var wsA = new DiscoveryHttpClient(_factory);
        using var wsB = new DiscoveryHttpClient(_factory);

        await wsA.CreateWorkspaceAsync();
        await wsB.CreateWorkspaceAsync();

        // 1. Reporter role gets 403 on all 5 Discovery endpoints
        foreach (var path in new[]
        {
            "/api/v1/discovery/scan",
            $"/api/v1/discovery/candidates/{Guid.NewGuid()}/dismiss",
            $"/api/v1/discovery/candidates/{Guid.NewGuid()}/create-draft"
        })
        {
            using var resp = await wsA.PostAsync(path, new { });
            Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
        }

        using (var listResp = await wsA.GetAsync("/api/v1/discovery/candidates"))
            Assert.Equal(HttpStatusCode.Forbidden, listResp.StatusCode);
        using (var detResp = await wsA.GetAsync($"/api/v1/discovery/candidates/{Guid.NewGuid()}"))
            Assert.Equal(HttpStatusCode.Forbidden, detResp.StatusCode);

        // 2. Analyst without CSRF token gets 403
        await wsA.SwitchRoleAsync("analyst");
        await wsB.SwitchRoleAsync("analyst");
        using (var noCsrf = await wsA.RawPostWithoutCsrfAsync("/api/v1/discovery/scan", new DiscoveryScanRequest()))
        {
            Assert.Equal(HttpStatusCode.Forbidden, noCsrf.StatusCode);
        }

        // 3. Seed & scan in WS-A -> produces candidate -> WS-B receives 404 (isolation)
        await SeedCohesiveNovelClusterAsync(wsA);
        var scanA = await wsA.PostJsonAsync<DiscoveryScanResponse>("/api/v1/discovery/scan", new DiscoveryScanRequest(7));
        Assert.NotEmpty(scanA.CandidateIds);
        var candId = scanA.CandidateIds[0];

        using (var crossDetail = await wsB.GetAsync($"/api/v1/discovery/candidates/{candId}"))
            Assert.Equal(HttpStatusCode.NotFound, crossDetail.StatusCode);
        using (var crossDismiss = await wsB.PostAsync($"/api/v1/discovery/candidates/{candId}/dismiss",
            new DismissDiscoveryCandidateRequest("any-rev", "cross-ws test")))
            Assert.Equal(HttpStatusCode.NotFound, crossDismiss.StatusCode);
        using (var crossDraft = await wsB.PostAsync($"/api/v1/discovery/candidates/{candId}/create-draft",
            new CreateDraftFromCandidateRequest("any-rev", true, "cross-ws test")))
            Assert.Equal(HttpStatusCode.NotFound, crossDraft.StatusCode);

        // 4. Discovery scan creates ZERO automatic EvidenceLinks
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ScamGraphDbContext>();
        Assert.Equal(0, await db.EvidenceLinks.CountAsync());

        // 5. Feature flag DiscoveryEnabled=false returns 404 FEATURE_DISABLED across endpoints
        var disabledDbPath = Path.Combine(Path.GetTempPath(), $"scamgraph_disc_off_{Guid.NewGuid():N}.db");
        await using var disabledFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "SqliteFallback",
                ["ConnectionStrings:DefaultConnection"] = $"Data Source={disabledDbPath}",
                ["AI:Mode"] = "mock",
                ["Features:DiscoveryEnabled"] = "false",
                ["Security:EntityHmacSecret"] = "disc-off-test-secret"
            }));
        });
        try
        {
            using var offClient = new DiscoveryHttpClient(disabledFactory);
            var sess = await offClient.CreateWorkspaceAsync();
            Assert.False(sess.Features!.DiscoveryEnabled);
            await offClient.SwitchRoleAsync("analyst");

            using var offScan = await offClient.PostAsync("/api/v1/discovery/scan", new DiscoveryScanRequest());
            Assert.Equal(HttpStatusCode.NotFound, offScan.StatusCode);
            var errBody = await offScan.Content.ReadAsStringAsync();
            Assert.Contains("FEATURE_DISABLED", errBody, StringComparison.Ordinal);

            using var offList = await offClient.GetAsync("/api/v1/discovery/candidates");
            Assert.Equal(HttpStatusCode.NotFound, offList.StatusCode);
        }
        finally
        {
            try { if (File.Exists(disabledDbPath)) File.Delete(disabledDbPath); } catch { }
        }
    }

    [Fact]
    public async Task Discovery_Dedup_DismissIdempotency_Staleness_And_CoverageUnavailable()
    {
        using var client = new DiscoveryHttpClient(_factory);
        var wsSession = await client.CreateWorkspaceAsync();
        await client.SwitchRoleAsync("analyst");

        await SeedCohesiveNovelClusterAsync(client);

        // Scan 1 -> 1 new candidate (no active cards yet -> no_active_cards)
        var scan1 = await client.PostJsonAsync<DiscoveryScanResponse>("/api/v1/discovery/scan", new DiscoveryScanRequest(7));
        Assert.Equal(1, scan1.NewCandidateCount);
        Assert.Equal(0, scan1.ExistingCandidateCount);
        Assert.Equal("no_active_cards", scan1.CoverageStatus);
        var candId = Assert.Single(scan1.CandidateIds);

        var detail1 = await client.GetJsonAsync<DiscoveryCandidateDetailDto>($"/api/v1/discovery/candidates/{candId}");
        Assert.Equal("pending_review", detail1.Status);
        Assert.False(detail1.IsStale);

        // Dismiss -> idempotent on rescan (stays dismissed, not reopened)
        var dismissed = await client.PostJsonAsync<DiscoveryCandidateDetailDto>(
            $"/api/v1/discovery/candidates/{candId}/dismiss",
            new DismissDiscoveryCandidateRequest(detail1.RevisionToken, "Đã biết cụm thử nghiệm này"));
        Assert.Equal("dismissed", dismissed.Status);

        var scan2 = await client.PostJsonAsync<DiscoveryScanResponse>("/api/v1/discovery/scan", new DiscoveryScanRequest(7));
        Assert.Equal(0, scan2.NewCandidateCount);
        Assert.Equal(1, scan2.ExistingCandidateCount);
        var afterRescan = await client.GetJsonAsync<DiscoveryCandidateDetailDto>($"/api/v1/discovery/candidates/{candId}");
        Assert.Equal("dismissed", afterRescan.Status);

        // Add another report -> fresh cluster fingerprint becomes pending_review, then corrupt active PatternVector to test DISCOVERY_COVERAGE_UNAVAILABLE and staleness
        await client.SubmitAndAnalyzeAsync("[DỮ LIỆU GIẢ LẬP] Tuyển cộng tác viên làm nhiệm vụ nhận hoa hồng, yêu cầu nộp phí kích hoạt vào DEMO_ACC_DISC_04.");
        var scan3 = await client.PostJsonAsync<DiscoveryScanResponse>("/api/v1/discovery/scan", new DiscoveryScanRequest(7));
        Assert.Equal(1, scan3.NewCandidateCount);
        var cand2Id = Assert.Single(scan3.CandidateIds);
        var detail2 = await client.GetJsonAsync<DiscoveryCandidateDetailDto>($"/api/v1/discovery/candidates/{cand2Id}");

        // Approve a Pattern Card manually via draft from cand2 first? No — test staleness by seeding an active pattern card directly in DB
        Guid badCardId;
        Guid badVersionId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ScamGraphDbContext>();
            var wsId = wsSession.WorkspaceId;
            badCardId = Guid.NewGuid();
            badVersionId = Guid.NewGuid();
            var now = DateTimeOffset.UtcNow;
            db.PatternCards.Add(new PatternCardEntity
            {
                Id = badCardId,
                WorkspaceId = wsId,
                Code = "PAT-900",
                Title = "Pattern không có vector",
                ActiveVersionId = badVersionId,
                Status = DomainStates.CardStatus.Active,
                CreatedAt = now,
                UpdatedAt = now
            });
            db.PatternVersions.Add(new PatternVersionEntity
            {
                Id = badVersionId,
                WorkspaceId = wsId,
                PatternId = badCardId,
                VersionNo = 1,
                State = DomainStates.VersionState.Approved,
                ContentJson = "{}",
                RevisionToken = "rev1",
                ReviewConfirmed = true,
                CreatedBy = wsSession.SessionId,
                CreatedAt = now
            });
            await db.SaveChangesAsync();
        }

        // Now cand2 must show IsStale = true because active pattern set changed!
        var staleDetail = await client.GetJsonAsync<DiscoveryCandidateDetailDto>($"/api/v1/discovery/candidates/{cand2Id}");
        Assert.True(staleDetail.IsStale);

        // Trying to dismiss or create-draft on stale candidate is rejected (409)
        using (var staleDraftResp = await client.PostAsync($"/api/v1/discovery/candidates/{cand2Id}/create-draft",
            new CreateDraftFromCandidateRequest(detail2.RevisionToken, true, "Attempt stale")))
        {
            Assert.Equal(HttpStatusCode.Conflict, staleDraftResp.StatusCode);
        }

        // Scanning when active approved Pattern Card lacks a compatible vector returns 409 DISCOVERY_COVERAGE_UNAVAILABLE
        using var unavailResp = await client.PostAsync("/api/v1/discovery/scan", new DiscoveryScanRequest(7));
        Assert.Equal(HttpStatusCode.Conflict, unavailResp.StatusCode);
        var unavailJson = await unavailResp.Content.ReadAsStringAsync();
        Assert.Contains("DISCOVERY_COVERAGE_UNAVAILABLE", unavailJson, StringComparison.Ordinal);
    }

    [PostgresFact]
    public async Task Postgres_V4_To_V5_Migration_Upgrade_Concurrency_Rollback_ResetRace_And_ClosedLoop()
    {
        var baseConn = RequirePostgresConnection();
        var (dbName, testConn) = await CreateDisposableDatabaseAsync(baseConn, "scamgraph_m3pg");

        try
        {
            // 1. Simulate V4 -> V5 migration upgrade on existing database: apply InitialPostgresSchema first, insert V4 workspace data, then MigrateAsync() to AddDiscoveryCandidates
            var dbOpts = new DbContextOptionsBuilder<ScamGraphDbContext>()
                .UseNpgsql(testConn, o => o.UseVector())
                .Options;
            await using (var v4Db = new ScamGraphDbContext(dbOpts))
            {
                var migrator = v4Db.Database.GetService<IMigrator>();
                await migrator.MigrateAsync("20261127173236_InitialPostgresSchema");

                var preWs = new WorkspaceEntity
                {
                    Id = Guid.NewGuid(),
                    DisplayCode = "WS-PREUPG",
                    Generation = 1,
                    CreatedAt = DateTimeOffset.UtcNow,
                    ExpiresAt = DateTimeOffset.UtcNow.AddDays(1),
                    Status = DomainStates.Workspace.Active
                };
                v4Db.Workspaces.Add(preWs);
                await v4Db.SaveChangesAsync();

                await v4Db.Database.MigrateAsync();
                Assert.True(await v4Db.Workspaces.AnyAsync(w => w.Id == preWs.Id));
            }

            await using var factory = CreatePgAppFactory(testConn, maxScansPer10Min: 20);
            using var client = new DiscoveryHttpClient(factory);
            var sess = await client.CreateWorkspaceAsync();
            await client.SwitchRoleAsync("analyst");

            // 2. Seed unseen scam cluster (task/commission scam not yet in KB) -> Scan
            await SeedCohesiveNovelClusterAsync(client);
            var scan = await client.PostJsonAsync<DiscoveryScanResponse>("/api/v1/discovery/scan", new DiscoveryScanRequest(7));
            var candId = Assert.Single(scan.CandidateIds);
            var candDetail = await client.GetJsonAsync<DiscoveryCandidateDetailDto>($"/api/v1/discovery/candidates/{candId}");
            Assert.Equal("no_active_cards", candDetail.CoverageStatus);
            Assert.Equal(3, candDetail.Members.Count);

            // 3. Real PG atomic transaction rollback check via InjectTransactionFailureForTesting (zero orphan Card/Version/Audit)
            using (var rollbackScope = factory.Services.CreateScope())
            {
                var ctx = rollbackScope.ServiceProvider.GetRequiredService<ScamGraph.Api.Infrastructure.Security.WorkspaceSessionContext>();
                ctx.IsAuthenticated = true;
                ctx.SessionId = sess.SessionId;
                ctx.WorkspaceId = sess.WorkspaceId;
                ctx.WorkspaceGeneration = sess.WorkspaceGeneration;
                ctx.Role = DomainStates.Role.Analyst;

                var reviewSvc = rollbackScope.ServiceProvider.GetRequiredService<DiscoveryReviewService>();
                reviewSvc.InjectTransactionFailureForTesting = () => throw new InvalidOperationException("Injected commit-phase failure");

                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    reviewSvc.CreateDraftFromCandidateAsync(
                        candId,
                        new CreateDraftFromCandidateRequest(candDetail.RevisionToken, true, "Test atomic rollback"),
                        CancellationToken.None));

                var verifyDb = rollbackScope.ServiceProvider.GetRequiredService<ScamGraphDbContext>();
                Assert.Equal(0, await verifyDb.PatternCards.CountAsync(c => c.WorkspaceId == sess.WorkspaceId));
                Assert.Equal(0, await verifyDb.PatternVersions.CountAsync(v => v.WorkspaceId == sess.WorkspaceId));
                Assert.Equal(0, await verifyDb.PatternSources.CountAsync(s => s.WorkspaceId == sess.WorkspaceId));
                Assert.Equal(0, await verifyDb.AuditEvents.CountAsync(a => a.WorkspaceId == sess.WorkspaceId && a.Action == "discovery_draft_created"));
                var intactCand = await verifyDb.DiscoveryCandidates.AsNoTracking().SingleAsync(c => c.Id == candId);
                Assert.Equal(DomainStates.DiscoveryCandidateStatus.PendingReview, intactCand.Status);
            }

            // 4. Real HTTP concurrency: two simultaneous create-draft requests on same candidate -> strictly 1 PatternCard created
            var task1 = client.PostAsync($"/api/v1/discovery/candidates/{candId}/create-draft",
                new CreateDraftFromCandidateRequest(candDetail.RevisionToken, true, "Parallel draft race 1"));
            var task2 = client.PostAsync($"/api/v1/discovery/candidates/{candId}/create-draft",
                new CreateDraftFromCandidateRequest(candDetail.RevisionToken, true, "Parallel draft race 2"));
            var raceResponses = await Task.WhenAll(task1, task2);

            var statusCodes = raceResponses.Select(r => (int)r.StatusCode).OrderBy(c => c).ToArray();
            Assert.Contains(201, statusCodes);
            Assert.All(statusCodes, c => Assert.True(c is 201 or 200 or 409, $"Unexpected concurrent status {c}"));

            // Only 1 Pattern Card created for candidate!
            var listCards = await client.GetJsonAsync<PagedResponse<PatternCardListItemDto>>("/api/v1/patterns");
            var createdCard = Assert.Single(listCards.Items);
            Assert.Equal("draft_only", createdCard.Status);

            var postDraftCand = await client.GetJsonAsync<DiscoveryCandidateDetailDto>($"/api/v1/discovery/candidates/{candId}");
            Assert.Equal("draft_created", postDraftCand.Status);
            Assert.Equal(createdCard.PatternId, postDraftCand.DraftPatternId);

            // 5. Draft_only card must STILL be excluded from Protect RAG!
            var variantDraftCheck = await client.SubmitAndAnalyzeAsync(
                "[DỮ LIỆU GIẢ LẬP] Tuyển cộng tác viên làm nhiệm vụ chốt đơn ảo, yêu cầu nộp phí kích hoạt trước mới rút được hoa hồng.");
            Assert.Empty(variantDraftCheck.Assessment!.PatternCitations);

            // 6. Approve Pattern Card -> Protect RAG immediately matches unseen variant!
            var cardDetail = await client.GetJsonAsync<PatternCardDetailResponse>($"/api/v1/patterns/{createdCard.PatternId}");
            var draftVer = cardDetail.Versions.Single();
            Assert.Equal(draftVer.VersionId, postDraftCand.DraftVersionId);
            using (var approveResp = await client.PostAsync(
                $"/api/v1/patterns/{createdCard.PatternId}/versions/{draftVer.VersionId}/approve",
                new ApprovePatternVersionRequest(draftVer.RevisionToken, true, "Approve discovered commission pattern")))
            {
                approveResp.EnsureSuccessStatusCode();
            }

            var variantApproved = await client.SubmitAndAnalyzeAsync(
                "[DỮ LIỆU GIẢ LẬP] Tuyển cộng tác viên làm nhiệm vụ chuyển khoản nhận hoa hồng 20%, bắt đóng phí kích hoạt tài khoản.");
            Assert.NotEmpty(variantApproved.Assessment!.PatternCitations);
            Assert.Contains(variantApproved.Assessment.PatternCitations, m => m.PatternId == createdCard.PatternId);

            // 6b. Concurrent dismiss vs create-draft race on a second novel cluster
            await client.SubmitAndAnalyzeAsync("[DỮ LIỆU GIẢ LẬP] Đối tượng tự xưng công an gọi dọa khóa tài khoản khẩn để định danh mức 2, yêu cầu nộp phí xác minh vào DEMO_BANK_LOCK_01.");
            await client.SubmitAndAnalyzeAsync("[DỮ LIỆU GIẢ LẬP] Giả danh công an cơ quan điều tra yêu cầu định danh mức 2 và chuyển khoản phí xác minh tới DEMO_BANK_LOCK_02.");
            await client.SubmitAndAnalyzeAsync("[DỮ LIỆU GIẢ LẬP] Cuộc gọi mạo danh công an ép định danh mức 2 khóa tài khoản khẩn, bắt chuyển khoản phí xác minh qua DEMO_BANK_LOCK_03.");
            var raceScan = await client.PostJsonAsync<DiscoveryScanResponse>("/api/v1/discovery/scan", new DiscoveryScanRequest(7));
            var raceCandId = raceScan.CandidateIds.Single(id => id != candId);
            var raceCandDetail = await client.GetJsonAsync<DiscoveryCandidateDetailDto>($"/api/v1/discovery/candidates/{raceCandId}");

            var raceDismiss = client.PostAsync($"/api/v1/discovery/candidates/{raceCandId}/dismiss",
                new DismissDiscoveryCandidateRequest(raceCandDetail.RevisionToken, "Race dismiss winner/loser"));
            var raceCreateDraft = client.PostAsync($"/api/v1/discovery/candidates/{raceCandId}/create-draft",
                new CreateDraftFromCandidateRequest(raceCandDetail.RevisionToken, true, "Race draft winner/loser"));
            var terminalRace = await Task.WhenAll(raceDismiss, raceCreateDraft);
            Assert.Equal(1, terminalRace.Count(r => r.IsSuccessStatusCode));
            Assert.Equal(1, terminalRace.Count(r => r.StatusCode == HttpStatusCode.Conflict));

            var finalRaceCand = await client.GetJsonAsync<DiscoveryCandidateDetailDto>($"/api/v1/discovery/candidates/{raceCandId}");
            var allCardsAfterRace = await client.GetJsonAsync<PagedResponse<PatternCardListItemDto>>("/api/v1/patterns");
            if (finalRaceCand.Status == DomainStates.DiscoveryCandidateStatus.Dismissed)
            {
                Assert.Equal(1, allCardsAfterRace.TotalCount);
            }
            else
            {
                Assert.Equal(DomainStates.DiscoveryCandidateStatus.DraftCreated, finalRaceCand.Status);
                Assert.Equal(2, allCardsAfterRace.TotalCount);
            }

            // 7. Scan vs Reset race on real PG: BeforeScanPersistenceForTesting triggers HTTP /demo/reset -> scan must reject cleanly with 409 without writing stale generation candidates
            using (var scanRaceScope = factory.Services.CreateScope())
            {
                var ctx = scanRaceScope.ServiceProvider.GetRequiredService<ScamGraph.Api.Infrastructure.Security.WorkspaceSessionContext>();
                ctx.IsAuthenticated = true;
                ctx.SessionId = sess.SessionId;
                ctx.WorkspaceId = sess.WorkspaceId;
                ctx.WorkspaceGeneration = sess.WorkspaceGeneration;
                ctx.Role = DomainStates.Role.Analyst;

                var scanSvc = scanRaceScope.ServiceProvider.GetRequiredService<EmergingPatternService>();
                scanSvc.BeforeScanPersistenceForTesting = async () =>
                {
                    using var resetResp = await client.PostAsync("/api/v1/demo/reset", new ResetWorkspaceRequest(true, false));
                    resetResp.EnsureSuccessStatusCode();
                };

                var raceEx = await Assert.ThrowsAsync<ScamGraph.Api.Infrastructure.Security.ApiProblemException>(() =>
                    scanSvc.ScanWorkspaceAsync(new DiscoveryScanRequest(7), CancellationToken.None));
                Assert.Equal(409, raceEx.StatusCode);

                var dbCheck = scanRaceScope.ServiceProvider.GetRequiredService<ScamGraphDbContext>();
                Assert.Equal(0, await dbCheck.DiscoveryCandidates.CountAsync(c => c.WorkspaceId == sess.WorkspaceId));
            }

            // 8. Refresh session after reset & verify list/detail reflect new clean generation
            _ = await client.GetJsonAsync<SessionInfoResponse>("/api/v1/session");
            var listAfterReset = await client.GetJsonAsync<PagedResponse<DiscoveryCandidateListItemDto>>("/api/v1/discovery/candidates");
            Assert.Equal(0, listAfterReset.TotalCount);
            using (var oldCandAfterReset = await client.GetAsync($"/api/v1/discovery/candidates/{candId}"))
            {
                Assert.Equal(HttpStatusCode.NotFound, oldCandAfterReset.StatusCode);
            }
        }
        finally
        {
            await DropDisposableDatabaseAsync(baseConn, dbName);
        }
    }

    [PostgresFact]
    public async Task M3_1_Postgres_SharedLocks_ResetDuringDraft_MemberReanalysis_ReplayStatus_And_ActiveKbCoverage()
    {
        var baseConn = RequirePostgresConnection();
        var (dbName, testConn) = await CreateDisposableDatabaseAsync(baseConn, "scamgraph_m31pg");

        try
        {
            await using var factory = CreatePgAppFactory(testConn, maxScansPer10Min: 20);
            using var client = new DiscoveryHttpClient(factory);
            var sess = await client.CreateWorkspaceAsync();
            await client.SwitchRoleAsync("analyst");

            // =========================================================================
            // TEST A: Workspace reset DURING AI draft preparation (BeforeDraftAiPersistenceForTesting barrier)
            // =========================================================================
            await SeedCohesiveNovelClusterAsync(client);
            var scanA = await client.PostJsonAsync<DiscoveryScanResponse>("/api/v1/discovery/scan", new DiscoveryScanRequest(7));
            var candA = Assert.Single(scanA.CandidateIds);
            var detailA = await client.GetJsonAsync<DiscoveryCandidateDetailDto>($"/api/v1/discovery/candidates/{candA}");

            var today = DateTime.UtcNow.ToString("yyyy-MM-dd");
            int quotaBeforeDraft;
            using (var qScope = factory.Services.CreateScope())
            {
                var qDb = qScope.ServiceProvider.GetRequiredService<ScamGraphDbContext>();
                quotaBeforeDraft = (await qDb.GlobalQuotaCounters.AsNoTracking().SingleAsync(c => c.QuotaDay == today)).RequestsUsed;
            }

            var barrierEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseBarrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            var draftTask = Task.Run(async () =>
            {
                using var scope = factory.Services.CreateScope();
                var ctx = scope.ServiceProvider.GetRequiredService<ScamGraph.Api.Infrastructure.Security.WorkspaceSessionContext>();
                ctx.IsAuthenticated = true;
                ctx.SessionId = sess.SessionId;
                ctx.WorkspaceId = sess.WorkspaceId;
                ctx.WorkspaceGeneration = sess.WorkspaceGeneration;
                ctx.Role = DomainStates.Role.Analyst;

                var reviewSvc = scope.ServiceProvider.GetRequiredService<DiscoveryReviewService>();
                reviewSvc.BeforeDraftAiPersistenceForTesting = async () =>
                {
                    barrierEntered.TrySetResult();
                    await releaseBarrier.Task;
                };

                return await Assert.ThrowsAsync<ScamGraph.Api.Infrastructure.Security.ApiProblemException>(() =>
                    reviewSvc.CreateDraftFromCandidateAsync(
                        candA,
                        new CreateDraftFromCandidateRequest(detailA.RevisionToken, true, "Race reset during AI draft prepare"),
                        CancellationToken.None));
            });

            await barrierEntered.Task.WaitAsync(TimeSpan.FromSeconds(15));

            // Reset workspace while PrepareDraftInternalAsync has finished AI call and waits before persistence
            var resetRespSession = await client.PostJsonAsync<SessionInfoResponse>(
                "/api/v1/demo/reset",
                new ResetWorkspaceRequest(true, false));
            Assert.Equal(2, resetRespSession.WorkspaceGeneration);

            releaseBarrier.TrySetResult();
            var draftEx = await draftTask.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.Equal(409, draftEx.StatusCode);
            Assert.Equal("WORKSPACE_GENERATION_CHANGED", draftEx.ErrorCode);

            using (var verifyScope = factory.Services.CreateScope())
            {
                var vDb = verifyScope.ServiceProvider.GetRequiredService<ScamGraphDbContext>();
                Assert.Equal(0, await vDb.PatternCards.CountAsync(c => c.WorkspaceId == sess.WorkspaceId));
                Assert.Equal(0, await vDb.PatternVersions.CountAsync(v => v.WorkspaceId == sess.WorkspaceId));
                Assert.Equal(0, await vDb.PatternSources.CountAsync(s => s.WorkspaceId == sess.WorkspaceId));
                Assert.Equal(0, await vDb.DiscoveryCandidates.CountAsync(c => c.WorkspaceId == sess.WorkspaceId));

                // Global quota counter preserved (reset must not erase billed draft AI prepare call)
                var quotaAfterReset = await vDb.GlobalQuotaCounters.AsNoTracking().SingleAsync(c => c.QuotaDay == today);
                Assert.Equal(quotaBeforeDraft + 1, quotaAfterReset.RequestsUsed);
            }

            // Old session cookie from generation 1 is rejected / cannot mutate new generation
            using (var staleSessionScope = factory.Services.CreateScope())
            {
                var staleCtx = staleSessionScope.ServiceProvider.GetRequiredService<ScamGraph.Api.Infrastructure.Security.WorkspaceSessionContext>();
                staleCtx.IsAuthenticated = true;
                staleCtx.SessionId = sess.SessionId;
                staleCtx.WorkspaceId = sess.WorkspaceId;
                staleCtx.WorkspaceGeneration = 1;
                staleCtx.Role = DomainStates.Role.Analyst;

                var staleScanSvc = staleSessionScope.ServiceProvider.GetRequiredService<EmergingPatternService>();
                var staleGenEx = await Assert.ThrowsAsync<ScamGraph.Api.Infrastructure.Security.ApiProblemException>(() =>
                    staleScanSvc.ScanWorkspaceAsync(new DiscoveryScanRequest(7), CancellationToken.None));
                Assert.Equal(409, staleGenEx.StatusCode);
                Assert.Equal("WORKSPACE_GENERATION_CHANGED", staleGenEx.ErrorCode);
            }

            // =========================================================================
            // TEST B: Re-analysis of member report DURING scan clustering -> 409 DISCOVERY_STALE
            // =========================================================================
            var r1 = await client.SubmitAndAnalyzeAsync("[DỮ LIỆU GIẢ LẬP] Tuyển cộng tác viên làm nhiệm vụ chốt đơn ảo nhận hoa hồng 15%, yêu cầu nộp phí kích hoạt vào tài khoản DEMO_REANA_01.");
            await client.SubmitAndAnalyzeAsync("[DỮ LIỆU GIẢ LẬP] Nhóm làm nhiệm vụ cộng tác viên nhận hoa hồng cao, bắt chuyển khoản phí kích hoạt tới DEMO_REANA_02.");
            await client.SubmitAndAnalyzeAsync("[DỮ LIỆU GIẢ LẬP] Việc làm nhiệm vụ chốt đơn ảo hưởng hoa hồng theo cấp, phải chuyển khoản phí xác minh qua DEMO_REANA_03 mới rút tiền.");

            using (var reanaScope = factory.Services.CreateScope())
            {
                var ctx = reanaScope.ServiceProvider.GetRequiredService<ScamGraph.Api.Infrastructure.Security.WorkspaceSessionContext>();
                ctx.IsAuthenticated = true;
                ctx.SessionId = resetRespSession.SessionId;
                ctx.WorkspaceId = resetRespSession.WorkspaceId;
                ctx.WorkspaceGeneration = resetRespSession.WorkspaceGeneration;
                ctx.Role = DomainStates.Role.Analyst;

                var scanSvc = reanaScope.ServiceProvider.GetRequiredService<EmergingPatternService>();
                scanSvc.BeforeScanPersistenceForTesting = async () =>
                {
                    using var reanaResp = await client.PostAsync($"/api/v1/reports/{r1.ReportId}/analyze", new { });
                    reanaResp.EnsureSuccessStatusCode();
                };

                var staleScanEx = await Assert.ThrowsAsync<ScamGraph.Api.Infrastructure.Security.ApiProblemException>(() =>
                    scanSvc.ScanWorkspaceAsync(new DiscoveryScanRequest(7), CancellationToken.None));
                Assert.Equal(409, staleScanEx.StatusCode);
                Assert.Equal("DISCOVERY_STALE", staleScanEx.ErrorCode);

                var dbCheck = reanaScope.ServiceProvider.GetRequiredService<ScamGraphDbContext>();
                Assert.Equal(0, await dbCheck.DiscoveryCandidates.CountAsync(c => c.WorkspaceId == resetRespSession.WorkspaceId));
            }

            // =========================================================================
            // TEST C & D: Active-KB Coverage Filtering + Shared-Lock Approval Race + Replay Status
            // =========================================================================
            // Start on a clean generation 3
            var gen3Sess = await client.PostJsonAsync<SessionInfoResponse>("/api/v1/demo/reset", new ResetWorkspaceRequest(true, false));
            Assert.Equal(3, gen3Sess.WorkspaceGeneration);

            // Seed 3 refund reports, create & approve PAT-001 covering refund cluster
            var ref1 = await client.SubmitAndAnalyzeAsync("[DỮ LIỆU GIẢ LẬP] Nhân viên sàn thông báo hoàn tiền đơn hàng lỗi, yêu cầu nộp phí xác minh vào DEMO_KB_REF_01.");
            await client.SubmitAndAnalyzeAsync("[DỮ LIỆU GIẢ LẬP] Bộ phận chăm sóc khách hàng báo hoàn tiền giao dịch, bắt chuyển khoản phí kích hoạt tới DEMO_KB_REF_02.");
            await client.SubmitAndAnalyzeAsync("[DỮ LIỆU GIẢ LẬP] Thông báo hoàn tiền đơn hàng, yêu cầu chuyển khoản phí xác minh qua DEMO_KB_REF_03 để nhận hoàn trả.");

            var pat001Draft = await client.PostJsonAsync<PatternCardDetailResponse>(
                "/api/v1/patterns/drafts",
                new CreatePatternDraftRequest([ref1.ReportId]));
            var pat001Ver = pat001Draft.Versions.Single();
            await client.PostJsonAsync<PatternCardDetailResponse>(
                $"/api/v1/patterns/{pat001Draft.PatternId}/versions/{pat001Ver.VersionId}/approve",
                new ApprovePatternVersionRequest(pat001Ver.RevisionToken, true, "Approve active refund baseline card PAT-001"));

            // Now add:
            // - 3 unseen task/commission scam reports (novel cluster NOT covered by PAT-001)
            // - 1 unrelated impersonation report
            // - 1 benign bank control report
            await client.SubmitAndAnalyzeAsync("[DỮ LIỆU GIẢ LẬP] Tuyển cộng tác viên làm nhiệm vụ chốt đơn ảo nhận hoa hồng 15%, yêu cầu nộp phí kích hoạt vào tài khoản DEMO_NOVEL_JOB_01.");
            await client.SubmitAndAnalyzeAsync("[DỮ LIỆU GIẢ LẬP] Nhóm làm nhiệm vụ cộng tác viên nhận hoa hồng cao, bắt chuyển khoản phí kích hoạt tới DEMO_NOVEL_JOB_02.");
            await client.SubmitAndAnalyzeAsync("[DỮ LIỆU GIẢ LẬP] Việc làm nhiệm vụ chốt đơn ảo hưởng hoa hồng theo cấp, phải chuyển khoản phí xác minh qua DEMO_NOVEL_JOB_03 mới rút tiền.");
            await client.SubmitAndAnalyzeAsync("[DỮ LIỆU GIẢ LẬP] Cuộc gọi tự xưng công an thông báo khóa tài khoản khẩn yêu cầu định danh mức 2 và chuyển khoản phí xác minh tới DEMO_SINGLE_IMP_01.");
            await client.SubmitAndAnalyzeAsync("[DỮ LIỆU GIẢ LẬP] Thông báo chính thức từ ngân hàng: giao dịch hợp lệ đã hoàn tất, không yêu cầu nộp phí hay gửi OTP.");

            // Scan with active PAT-001: refund cluster is covered/suppressed, novel commission cluster is surfaced as below_threshold!
            var covScan = await client.PostJsonAsync<DiscoveryScanResponse>("/api/v1/discovery/scan", new DiscoveryScanRequest(7));
            Assert.Equal(1, covScan.ActiveCardCount);
            Assert.Equal(1, covScan.CompatibleCardCount);
            Assert.Equal("available", covScan.CoverageStatus);
            var novelCandId = Assert.Single(covScan.CandidateIds);

            var novelDetail = await client.GetJsonAsync<DiscoveryCandidateDetailDto>($"/api/v1/discovery/candidates/{novelCandId}");
            Assert.Equal("below_threshold", novelDetail.CoverageStatus);
            Assert.NotNull(novelDetail.BestPatternSimilarity);
            Assert.True(novelDetail.BestPatternSimilarity < 0.65);
            Assert.NotNull(novelDetail.NoveltyScore);
            Assert.NotNull(novelDetail.BestPattern);
            Assert.Equal("PAT-001", novelDetail.BestPattern!.PatternCode);
            Assert.Equal(3, novelDetail.Members.Count);
            Assert.All(novelDetail.Members, m => Assert.Equal(DomainStates.SuspectedType.JobRelated, m.SuspectedType));

            // Create a separate manual draft PAT-RACE from one of the job reports, and test shared workspace lock blocking stale create-draft on novelCandId!
            var manualJobDraft = await client.PostJsonAsync<PatternCardDetailResponse>(
                "/api/v1/patterns/drafts",
                new CreatePatternDraftRequest([novelDetail.Members[0].ReportId]));
            var manualJobVer = manualJobDraft.Versions.Single();

            var approveRaceGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var approveRaceRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            // Pause ApproveDraftAsync right before its commit transaction? Better: pause CreateDraftFromCandidateAsync right before transaction while ApproveDraftAsync commits under workspace lock!
            var candDraftBarrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var candDraftRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            var staleDraftRaceTask = Task.Run(async () =>
            {
                using var scope = factory.Services.CreateScope();
                var ctx = scope.ServiceProvider.GetRequiredService<ScamGraph.Api.Infrastructure.Security.WorkspaceSessionContext>();
                ctx.IsAuthenticated = true;
                ctx.SessionId = gen3Sess.SessionId;
                ctx.WorkspaceId = gen3Sess.WorkspaceId;
                ctx.WorkspaceGeneration = gen3Sess.WorkspaceGeneration;
                ctx.Role = DomainStates.Role.Analyst;

                var reviewSvc = scope.ServiceProvider.GetRequiredService<DiscoveryReviewService>();
                reviewSvc.BeforeDraftAiPersistenceForTesting = async () =>
                {
                    candDraftBarrier.TrySetResult();
                    await candDraftRelease.Task;
                };

                return await Assert.ThrowsAsync<ScamGraph.Api.Infrastructure.Security.ApiProblemException>(() =>
                    reviewSvc.CreateDraftFromCandidateAsync(
                        novelCandId,
                        new CreateDraftFromCandidateRequest(novelDetail.RevisionToken, true, "Race against concurrent PatternCard approval"),
                        CancellationToken.None));
            });

            await candDraftBarrier.Task.WaitAsync(TimeSpan.FromSeconds(15));
            // Concurrently approve manualJobDraft (locks workspace + pattern_cards -> commits active card!)
            var approvedManualJob = await client.PostJsonAsync<PatternCardDetailResponse>(
                $"/api/v1/patterns/{manualJobDraft.PatternId}/versions/{manualJobVer.VersionId}/approve",
                new ApprovePatternVersionRequest(manualJobVer.RevisionToken, true, "Concurrent card approval covering same job behavior"));
            Assert.Equal("active", approvedManualJob.Status);

            candDraftRelease.TrySetResult();
            var candRaceEx = await staleDraftRaceTask.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.Equal(409, candRaceEx.StatusCode);
            Assert.Equal("DISCOVERY_STALE", candRaceEx.ErrorCode);

            // Reset to clean Gen 4 to verify authorized create-draft replay accuracy (draft_only -> active -> revoked) with ZERO extra AI calls
            var gen4Sess = await client.PostJsonAsync<SessionInfoResponse>("/api/v1/demo/reset", new ResetWorkspaceRequest(true, false));
            Assert.Equal(4, gen4Sess.WorkspaceGeneration);
            await SeedCohesiveNovelClusterAsync(client);
            var replayScan = await client.PostJsonAsync<DiscoveryScanResponse>("/api/v1/discovery/scan", new DiscoveryScanRequest(7));
            var replayCandId = Assert.Single(replayScan.CandidateIds);
            var replayCandDet = await client.GetJsonAsync<DiscoveryCandidateDetailDto>($"/api/v1/discovery/candidates/{replayCandId}");

            using var draftCreateResp = await client.PostAsync(
                $"/api/v1/discovery/candidates/{replayCandId}/create-draft",
                new CreateDraftFromCandidateRequest(replayCandDet.RevisionToken, true, "Initial draft create for replay status check"));
            Assert.Equal(HttpStatusCode.Created, draftCreateResp.StatusCode);
            var draftCreatedPayload = (await draftCreateResp.Content.ReadFromJsonAsync<CreateDraftFromCandidateResponse>(JsonOpts))!;
            Assert.Equal("draft_only", draftCreatedPayload.PatternStatus);

            int quotaAfterInitialDraft;
            using (var qScope = factory.Services.CreateScope())
            {
                var qDb = qScope.ServiceProvider.GetRequiredService<ScamGraphDbContext>();
                quotaAfterInitialDraft = (await qDb.GlobalQuotaCounters.AsNoTracking().SingleAsync(c => c.QuotaDay == today)).RequestsUsed;
            }

            // Replay #1 while still draft_only -> HTTP 200, draft_only, 0 AI calls
            using (var r1Resp = await client.PostAsync(
                $"/api/v1/discovery/candidates/{replayCandId}/create-draft",
                new CreateDraftFromCandidateRequest(replayCandDet.RevisionToken, true, "Replay while draft_only")))
            {
                Assert.Equal(HttpStatusCode.OK, r1Resp.StatusCode);
                var p1 = (await r1Resp.Content.ReadFromJsonAsync<CreateDraftFromCandidateResponse>(JsonOpts))!;
                Assert.Equal("draft_only", p1.PatternStatus);
                Assert.Equal(draftCreatedPayload.PatternId, p1.PatternId);
            }

            using (var qScope = factory.Services.CreateScope())
            {
                var qDb = qScope.ServiceProvider.GetRequiredService<ScamGraphDbContext>();
                Assert.Equal(quotaAfterInitialDraft, (await qDb.GlobalQuotaCounters.AsNoTracking().SingleAsync(c => c.QuotaDay == today)).RequestsUsed);
            }

            // Approve PAT -> Replay #2 must report patternStatus="active" with 0 extra AI calls!
            var patDet = await client.GetJsonAsync<PatternCardDetailResponse>($"/api/v1/patterns/{draftCreatedPayload.PatternId}");
            var patVer = patDet.Versions.Single();
            await client.PostJsonAsync<PatternCardDetailResponse>(
                $"/api/v1/patterns/{patDet.PatternId}/versions/{patVer.VersionId}/approve",
                new ApprovePatternVersionRequest(patVer.RevisionToken, true, "Approve to verify replay status = active"));

            int quotaAfterApprove;
            using (var qScope = factory.Services.CreateScope())
            {
                var qDb = qScope.ServiceProvider.GetRequiredService<ScamGraphDbContext>();
                quotaAfterApprove = (await qDb.GlobalQuotaCounters.AsNoTracking().SingleAsync(c => c.QuotaDay == today)).RequestsUsed;
            }

            using (var r2Resp = await client.PostAsync(
                $"/api/v1/discovery/candidates/{replayCandId}/create-draft",
                new CreateDraftFromCandidateRequest(replayCandDet.RevisionToken, true, "Replay while active")))
            {
                Assert.Equal(HttpStatusCode.OK, r2Resp.StatusCode);
                var p2 = (await r2Resp.Content.ReadFromJsonAsync<CreateDraftFromCandidateResponse>(JsonOpts))!;
                Assert.Equal("active", p2.PatternStatus);
            }

            // Revoke PAT -> Replay #3 must report patternStatus="revoked" with 0 extra AI calls!
            await client.PostJsonAsync<PatternCardDetailResponse>(
                $"/api/v1/patterns/{patDet.PatternId}/revoke",
                new RevokePatternCardRequest(patVer.VersionId, "Revoke to verify replay status = revoked"));

            using (var r3Resp = await client.PostAsync(
                $"/api/v1/discovery/candidates/{replayCandId}/create-draft",
                new CreateDraftFromCandidateRequest(replayCandDet.RevisionToken, true, "Replay while revoked")))
            {
                Assert.Equal(HttpStatusCode.OK, r3Resp.StatusCode);
                var p3 = (await r3Resp.Content.ReadFromJsonAsync<CreateDraftFromCandidateResponse>(JsonOpts))!;
                Assert.Equal("revoked", p3.PatternStatus);
            }

            using (var qScope = factory.Services.CreateScope())
            {
                var qDb = qScope.ServiceProvider.GetRequiredService<ScamGraphDbContext>();
                Assert.Equal(quotaAfterApprove, (await qDb.GlobalQuotaCounters.AsNoTracking().SingleAsync(c => c.QuotaDay == today)).RequestsUsed);
            }
        }
        finally
        {
            await DropDisposableDatabaseAsync(baseConn, dbName);
        }
    }

    private sealed class DiscoveryHttpClient(WebApplicationFactory<Program> factory) : IDisposable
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

        public async Task<AnalystReportDetailResponse> SubmitAndAnalyzeAsync(string text)
        {
            using var req = BuildRequest(HttpMethod.Post, "/api/v1/reports", new SubmitReportRequest(text), true);
            req.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            using var subResp = await _http.SendAsync(req);
            CaptureCookies(subResp);
            subResp.EnsureSuccessStatusCode();
            var sub = (await subResp.Content.ReadFromJsonAsync<SubmitReportResponse>(JsonOpts))!;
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
        public Task<HttpResponseMessage> RawPostWithoutCsrfAsync(string path, object body) => SendAsync(HttpMethod.Post, path, body, includeCsrf: false);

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
