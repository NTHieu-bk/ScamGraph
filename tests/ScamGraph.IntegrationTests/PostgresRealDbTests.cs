using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Pgvector;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Infrastructure.Ai;
using ScamGraph.Api.Infrastructure.Persistence;
using Xunit;

namespace ScamGraph.IntegrationTests;

/// <summary>
/// Test gate attribute for real PostgreSQL + pgvector suites (M1.1).
/// Prevents missing TEST_POSTGRES_CONNECTION from silently reporting PASS:
/// - Default offline run: marks test as Skipped (BLOCKED) instead of Passed.
/// - Strict gate run (REQUIRE_POSTGRES_TESTS=true): runs and fails hard if missing.
/// </summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        var conn = Environment.GetEnvironmentVariable("TEST_POSTGRES_CONNECTION");
        var required = string.Equals(
            Environment.GetEnvironmentVariable("REQUIRE_POSTGRES_TESTS"),
            "true",
            StringComparison.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(conn) && !required)
        {
            Skip = "BLOCKED: TEST_POSTGRES_CONNECTION is not set (requires real PostgreSQL 17 + pgvector). Set REQUIRE_POSTGRES_TESTS=true to fail hard.";
        }
    }
}

/// <summary>
/// Dedicated real PostgreSQL + pgvector verification suite (R04, R05, M1.1).
/// Never silently falls back to SQLite: executes against a disposable PostgreSQL database
/// created and dropped per test.
/// </summary>
public sealed class PostgresRealDbTests
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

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

    [PostgresFact]
    public async Task R04_R05_Postgres_Migration_Constraints_And_Exact_Pgvector_Cosine_Parity()
    {
        var baseConn = RequirePostgresConnection();
        var (dbName, testConn) = await CreateDisposableDatabaseAsync(baseConn, "scamgraph_pgtest");

        try
        {
            var opts = new DbContextOptionsBuilder<ScamGraphDbContext>()
                .UseNpgsql(testConn, o => o.UseVector())
                .Options;

            await using var db = new ScamGraphDbContext(opts);
            await db.Database.MigrateAsync();

            // Verify pgvector extension is installed on PostgreSQL
            await using (var checkConn = new NpgsqlConnection(testConn))
            {
                await checkConn.OpenAsync();
                await using var extCmd = new NpgsqlCommand("SELECT extname FROM pg_extension WHERE extname = 'vector';", checkConn);
                var ext = await extCmd.ExecuteScalarAsync() as string;
                Assert.Equal("vector", ext);
            }

            var wsId = Guid.NewGuid();
            var now = DateTimeOffset.UtcNow;
            db.Workspaces.Add(new WorkspaceEntity
            {
                Id = wsId,
                DisplayCode = "WS-PGTEST",
                Generation = 1,
                CreatedAt = now,
                ExpiresAt = now.AddHours(24),
                Status = DomainStates.Workspace.Active
            });

            var r1 = Guid.NewGuid();
            var r2 = Guid.NewGuid();
            var a1 = Guid.NewGuid();
            var a2 = Guid.NewGuid();

            db.Reports.AddRange(
                new ReportEntity { Id = r1, WorkspaceId = wsId, ReporterSubjectId = wsId, IdempotencyKey = "k1", SourceTextRedacted = "R1", Status = DomainStates.Report.Analyzed, CreatedAt = now, UpdatedAt = now },
                new ReportEntity { Id = r2, WorkspaceId = wsId, ReporterSubjectId = wsId, IdempotencyKey = "k2", SourceTextRedacted = "R2", Status = DomainStates.Report.Analyzed, CreatedAt = now.AddSeconds(1), UpdatedAt = now });

            db.Analyses.AddRange(
                new AnalysisEntity { Id = a1, WorkspaceId = wsId, ReportId = r1, AttemptNo = 1, InFlight = false, RetrievalStatus = DomainStates.RetrievalStatus.NoMatch, StartedAt = now, CompletedAt = now },
                new AnalysisEntity { Id = a2, WorkspaceId = wsId, ReportId = r2, AttemptNo = 1, InFlight = false, RetrievalStatus = DomainStates.RetrievalStatus.NoMatch, StartedAt = now, CompletedAt = now });

            float[] vQuery = [0.6f, 0.8f, 0.0f, 0.0f];
            float[] vClose = [0.8f, 0.6f, 0.0f, 0.0f]; // dot = 0.96
            float[] vOrth = [0.0f, 0.0f, 1.0f, 0.0f];  // dot = 0.0

            db.ReportVectors.AddRange(
                new ReportVectorEntity { WorkspaceId = wsId, AnalysisId = a1, ReportId = r1, IsLatestForReport = true, Model = "m1", Dimension = 4, Embedding = new Vector(vClose), DescriptorVersion = "d1", CreatedAt = now },
                new ReportVectorEntity { WorkspaceId = wsId, AnalysisId = a2, ReportId = r2, IsLatestForReport = true, Model = "m1", Dimension = 4, Embedding = new Vector(vOrth), DescriptorVersion = "d1", CreatedAt = now });

            await db.SaveChangesAsync();

            var search = new VectorSearchService(db);
            var hits = await search.SearchSimilarReportsAsync(wsId, Guid.NewGuid(), "m1", "d1", vQuery, topK: 5, minimumSimilarity: 0.50, CancellationToken.None);

            Assert.Single(hits);
            Assert.Equal(r1, hits[0].ReportId);
            var expectedSim = VectorSearchService.ComputeCosineSimilarity(vQuery, vClose);
            Assert.InRange(Math.Abs(hits[0].Similarity - expectedSim), 0.0, 1e-5);
        }
        finally
        {
            await DropDisposableDatabaseAsync(baseConn, dbName);
        }
    }

    [PostgresFact]
    public async Task M1_1_RealPostgres_Full_Workflow_Isolation_Quota_Reset_Lifecycle_And_Concurrency()
    {
        var baseConn = RequirePostgresConnection();
        var (dbName, testConn) = await CreateDisposableDatabaseAsync(baseConn, "scamgraph_pgflow");

        try
        {
            // Instance #1: Full workflow, isolation, pgvector RAG lifecycle, concurrency, reset, quota accounting
            await using (var factory1 = CreatePostgresFactory(testConn, globalDailyLimit: 8))
            {
                using var sessionA = new PgStatefulClient(factory1);
                using var sessionB = new PgStatefulClient(factory1);

                var wsA = await sessionA.CreateWorkspaceAsync();
                var wsB = await sessionB.CreateWorkspaceAsync();
                Assert.NotEqual(wsA.WorkspaceId, wsB.WorkspaceId);

                // CSRF & role isolation on real PostgreSQL
                var noCsrf = await sessionA.RawPostWithoutCsrfAsync("/api/v1/reports", new { text = "Kiểm tra CSRF trên PostgreSQL." });
                Assert.Equal(HttpStatusCode.Forbidden, noCsrf.StatusCode);

                // Quota #1 & #2: Submit + analyze two related reports with shared demo account
                await sessionA.SwitchRoleAsync("analyst");
                var rep1 = await sessionA.SubmitAndAnalyzeAnalystAsync(
                    "Mô tả giả lập PG #1: đối tượng giả danh nhân viên hỗ trợ hoàn tiền yêu cầu chuyển phí xác minh vào DEMO_ACCOUNT_PG_01.");
                Assert.Equal("analyzed", rep1.Status);
                Assert.Equal("no_match", rep1.Assessment!.KnowledgeStatus);

                var rep2 = await sessionA.SubmitAndAnalyzeAnalystAsync(
                    "Mô tả giả lập PG #2: kẻ giả danh chăm sóc khách hàng báo hoàn tiền nhưng đòi nộp phí vào DEMO_ACCOUNT_PG_01.");
                Assert.Equal("analyzed", rep2.Status);

                // Cross-workspace isolation
                await sessionB.SwitchRoleAsync("analyst");
                var crossRead = await sessionB.GetAsync($"/api/v1/reports/{rep1.ReportId}");
                Assert.Equal(HttpStatusCode.NotFound, crossRead.StatusCode);

                // pgvector similarity search + separate exact HMAC evidence link
                var similar = await sessionA.GetJsonAsync<SimilarMatchesResponse>($"/api/v1/reports/{rep2.ReportId}/similar");
                Assert.Contains(similar.SimilarReports, s => s.ReportId == rep1.ReportId);

                var evidence = await sessionA.GetJsonAsync<ReportEvidenceResponse>($"/api/v1/reports/{rep2.ReportId}/evidence");
                Assert.Single(evidence.EvidenceLinks);
                Assert.Equal("candidate", evidence.EvidenceLinks[0].State);

                // Quota #3: Create Pattern Card draft
                var draft = await sessionA.PostJsonAsync<PatternCardDetailResponse>(
                    "/api/v1/patterns/drafts",
                    new CreatePatternDraftRequest([rep1.ReportId, rep2.ReportId]));
                Assert.Equal("draft_only", draft.Status);
                var v1 = draft.Versions.Single();

                // Concurrency on real PostgreSQL: two parallel approve calls -> strictly one 200 OK, one 409 Conflict
                // (Consumes Quota #4 for the winner; or #4/#5 if both pass pre-check before lock)
                var approveReq = new ApprovePatternVersionRequest(v1.RevisionToken, true, "Xác minh kiểm thử đồng thời trên PostgreSQL thật.");
                var approveTasks = await Task.WhenAll(
                    sessionA.PostAsync($"/api/v1/patterns/{draft.PatternId}/versions/{v1.VersionId}/approve", approveReq),
                    sessionA.PostAsync($"/api/v1/patterns/{draft.PatternId}/versions/{v1.VersionId}/approve", approveReq));
                var statuses = approveTasks.Select(r => r.StatusCode).OrderBy(c => (int)c).ToArray();
                Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], statuses);
                foreach (var r in approveTasks) r.Dispose();

                // Verify RAG retrieval matches approved Pattern Card on unseen variant (different demo account)
                var variant = await sessionA.SubmitAndAnalyzeAnalystAsync(
                    "Mô tả giả lập PG #3 biến thể mới: giả danh đơn vị vận chuyển thông báo hoàn tiền và yêu cầu đóng phí xác minh vào DEMO_ACCOUNT_PG_VAR88.");
                Assert.Equal("matched", variant.Assessment!.KnowledgeStatus);
                Assert.Contains(variant.Assessment.PatternCitations, c => c.PatternId == draft.PatternId && c.VersionNo == 1);

                // Revoke Pattern Card -> subsequent variant does not retrieve revoked card, historical snapshot preserved
                var revoked = await sessionA.PostJsonAsync<PatternCardDetailResponse>(
                    $"/api/v1/patterns/{draft.PatternId}/revoke",
                    new RevokePatternCardRequest(v1.VersionId, "Thu hồi để xác minh loại trừ khỏi pgvector RAG."));
                Assert.Equal("revoked", revoked.Status);

                var afterRevoke = await sessionA.SubmitAndAnalyzeAnalystAsync(
                    "Mô tả giả lập PG #4 sau thu hồi: giả danh hoàn tiền yêu cầu phí xác minh vào DEMO_ACCOUNT_PG_VAR99.");
                Assert.Equal("no_match", afterRevoke.Assessment!.KnowledgeStatus);

                var historicalVariant = await sessionA.GetJsonAsync<AnalystReportDetailResponse>($"/api/v1/reports/{variant.ReportId}");
                Assert.Contains(historicalVariant.Assessment!.PatternCitations, c => c.PatternId == draft.PatternId && c.CardCurrentStatus == "revoked");

                // Reset workspace -> old report returns 404, generation increments, global_quota_counters preserved
                var resetInfo = await sessionA.PostJsonAsync<SessionInfoResponse>(
                    "/api/v1/demo/reset",
                    new ResetWorkspaceRequest(true, false));
                Assert.Equal(2, resetInfo.WorkspaceGeneration);

                var oldAfterReset = await sessionA.GetAsync($"/api/v1/reports/{rep1.ReportId}");
                Assert.Equal(HttpStatusCode.NotFound, oldAfterReset.StatusCode);
            }

            // Instance #2 (simulated restart against SAME PostgreSQL DB): verify global_quota_counters persisted!
            var pgOpts = new DbContextOptionsBuilder<ScamGraphDbContext>()
                .UseNpgsql(testConn, o => o.UseVector())
                .Options;
            int usedBeforeRestart;
            await using (var verifyDb = new ScamGraphDbContext(pgOpts))
            {
                var today = DateTime.UtcNow.ToString("yyyy-MM-dd");
                var counter = await verifyDb.GlobalQuotaCounters.SingleOrDefaultAsync(c => c.QuotaDay == today);
                Assert.NotNull(counter);
                Assert.True(counter!.RequestsUsed >= 6, $"Expected >= 6 billable operations recorded in PostgreSQL, got {counter.RequestsUsed}");
                usedBeforeRestart = counter.RequestsUsed;
            }

            // Boot fresh instance with GlobalDailyRequestLimit == usedBeforeRestart -> next billable op MUST return 429!
            await using (var factory2 = CreatePostgresFactory(testConn, globalDailyLimit: usedBeforeRestart))
            {
                using var session2 = new PgStatefulClient(factory2);
                await session2.CreateWorkspaceAsync();
                var sub = await session2.SubmitReportAsync("Mô tả giả lập kiểm tra hạn mức bền vững sau restart trên PostgreSQL.");
                using var blocked = await session2.PostAsync($"/api/v1/reports/{sub.ReportId}/analyze", new { });
                Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
            }
        }
        finally
        {
            await DropDisposableDatabaseAsync(baseConn, dbName);
        }
    }

    [PostgresFact]
    public async Task M1_4_RealPostgres_V1_To_V2_Supersede_RAG_Isolation_And_Lifecycle_Races()
    {
        var baseConn = RequirePostgresConnection();
        var (dbName, testConn) = await CreateDisposableDatabaseAsync(baseConn, "scamgraph_pgrace");

        try
        {
            await using var factory = CreatePostgresFactory(testConn, globalDailyLimit: 50);
            using var client = new PgStatefulClient(factory);
            await client.CreateWorkspaceAsync();
            await client.SwitchRoleAsync("analyst");

            // 1. Create & approve V1
            var r1 = await client.SubmitAndAnalyzeAnalystAsync(
                "Mô tả giả lập PG-V2 #1: giả danh bộ phận hỗ trợ hoàn tiền yêu cầu chuyển phí xác minh vào DEMO_ACCOUNT_PGV2_01.");
            var cardV1Draft = await client.PostJsonAsync<PatternCardDetailResponse>(
                "/api/v1/patterns/drafts",
                new CreatePatternDraftRequest([r1.ReportId]));
            var v1 = cardV1Draft.Versions.Single();

            var cardV1Active = await client.PostJsonAsync<PatternCardDetailResponse>(
                $"/api/v1/patterns/{cardV1Draft.PatternId}/versions/{v1.VersionId}/approve",
                new ApprovePatternVersionRequest(v1.RevisionToken, true, "Duyệt v1 trên PostgreSQL thật."));
            Assert.Equal("active", cardV1Active.Status);
            Assert.Equal(v1.VersionId, cardV1Active.ActiveVersionId);

            // Variant A analyzed while V1 is active -> cites V1
            var variantA = await client.SubmitAndAnalyzeAnalystAsync(
                "Mô tả giả lập PG-V2 variant A: giả danh hỗ trợ hoàn tiền yêu cầu đóng phí xác minh vào DEMO_ACCOUNT_PGV2_VA.");
            Assert.Contains(variantA.Assessment!.PatternCitations, c => c.PatternId == cardV1Draft.PatternId && c.VersionNo == 1);

            // 2. Create Revision V2 -> test stale PATCH update conflict -> approve V2 (superseding V1)
            var revV2 = await client.PostJsonAsync<PatternCardDetailResponse>(
                $"/api/v1/patterns/{cardV1Draft.PatternId}/revisions",
                new CreatePatternRevisionRequest([r1.ReportId, variantA.ReportId]));
            var v2 = revV2.Versions.Single(v => v.VersionNo == 2);
            Assert.Equal("draft", v2.State);

            var cardV2Active = await client.PostJsonAsync<PatternCardDetailResponse>(
                $"/api/v1/patterns/{cardV1Draft.PatternId}/versions/{v2.VersionId}/approve",
                new ApprovePatternVersionRequest(v2.RevisionToken, true, "Duyệt v2 thay thế v1 trên PostgreSQL thật."));
            Assert.Equal("active", cardV2Active.Status);
            Assert.Equal(v2.VersionId, cardV2Active.ActiveVersionId);
            Assert.Equal("superseded", cardV2Active.Versions.Single(v => v.VersionNo == 1).State);
            Assert.Equal("approved", cardV2Active.Versions.Single(v => v.VersionNo == 2).State);

            // Stale PATCH update against already-approved V2 returns 409
            using var stalePatch = await client.PatchAsync(
                $"/api/v1/patterns/{cardV1Draft.PatternId}/versions/{v2.VersionId}",
                new UpdatePatternDraftRequest(v2.RevisionToken, v2.Content));
            Assert.Equal(HttpStatusCode.Conflict, stalePatch.StatusCode);

            // 3. Variant B analyzed while V2 is active -> RAG cites ONLY V2, never superseded V1!
            var variantB = await client.SubmitAndAnalyzeAnalystAsync(
                "Mô tả giả lập PG-V2 variant B: giả danh hỗ trợ hoàn tiền yêu cầu đóng phí xác minh vào DEMO_ACCOUNT_PGV2_VB.");
            Assert.Contains(variantB.Assessment!.PatternCitations, c => c.PatternId == cardV1Draft.PatternId && c.VersionNo == 2);
            Assert.DoesNotContain(variantB.Assessment.PatternCitations, c => c.PatternId == cardV1Draft.PatternId && c.VersionNo == 1);

            // Historical citation on Variant A still preserves V1 snapshot!
            var variantAHist = await client.GetJsonAsync<AnalystReportDetailResponse>($"/api/v1/reports/{variantA.ReportId}");
            Assert.Contains(variantAHist.Assessment!.PatternCitations, c => c.PatternId == cardV1Draft.PatternId && c.VersionNo == 1);

            // 4. Race: Approve V3 vs Revoke V2 in parallel on real PostgreSQL (no 500, single active invariant)
            var revV3 = await client.PostJsonAsync<PatternCardDetailResponse>(
                $"/api/v1/patterns/{cardV1Draft.PatternId}/revisions",
                new CreatePatternRevisionRequest([r1.ReportId, variantB.ReportId]));
            var v3 = revV3.Versions.Single(v => v.VersionNo == 3);

            var raceV3RevokeV2 = await Task.WhenAll(
                client.PostAsync(
                    $"/api/v1/patterns/{cardV1Draft.PatternId}/versions/{v3.VersionId}/approve",
                    new ApprovePatternVersionRequest(v3.RevisionToken, true, "Duyệt v3 đồng thời với revoke v2.")),
                client.PostAsync(
                    $"/api/v1/patterns/{cardV1Draft.PatternId}/revoke",
                    new RevokePatternCardRequest(v2.VersionId, "Thu hồi v2 đồng thời với approve v3.")));
            Assert.All(raceV3RevokeV2, r => Assert.NotEqual(HttpStatusCode.InternalServerError, r.StatusCode));
            Assert.Contains(raceV3RevokeV2, r => r.StatusCode == HttpStatusCode.OK);
            foreach (var r in raceV3RevokeV2) r.Dispose();

            var afterRaceCard = await client.GetJsonAsync<PatternCardDetailResponse>($"/api/v1/patterns/{cardV1Draft.PatternId}");
            Assert.True(afterRaceCard.Versions.Count(v => v.State == "approved") <= 1);

            // 5. Race: Approve draft vs Reject draft in parallel on real PostgreSQL -> strictly [OK, Conflict]
            var card2Draft = await client.PostJsonAsync<PatternCardDetailResponse>(
                "/api/v1/patterns/drafts",
                new CreatePatternDraftRequest([r1.ReportId]));
            var c2v1 = card2Draft.Versions.Single();
            var raceApproveReject = await Task.WhenAll(
                client.PostAsync(
                    $"/api/v1/patterns/{card2Draft.PatternId}/versions/{c2v1.VersionId}/approve",
                    new ApprovePatternVersionRequest(c2v1.RevisionToken, true, "Duyệt song song với từ chối.")),
                client.PostAsync(
                    $"/api/v1/patterns/{card2Draft.PatternId}/versions/{c2v1.VersionId}/reject",
                    new RejectPatternVersionRequest(c2v1.RevisionToken, "Từ chối song song với duyệt.")));
            var arStatuses = raceApproveReject.Select(r => r.StatusCode).OrderBy(c => (int)c).ToArray();
            Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], arStatuses);
            foreach (var r in raceApproveReject) r.Dispose();

            // 6. Reset workspace clears old cards cleanly (old card returns 404)
            var reset = await client.PostJsonAsync<SessionInfoResponse>("/api/v1/demo/reset", new ResetWorkspaceRequest(true, false));
            Assert.Equal(2, reset.WorkspaceGeneration);
            using var oldCardCheck = await client.GetAsync($"/api/v1/patterns/{cardV1Draft.PatternId}");
            Assert.Equal(HttpStatusCode.NotFound, oldCardCheck.StatusCode);
        }
        finally
        {
            await DropDisposableDatabaseAsync(baseConn, dbName);
        }
    }

    private static WebApplicationFactory<Program> CreatePostgresFactory(string postgresConn, int globalDailyLimit)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Database:Provider"] = "Postgres",
                    ["Database:AutoMigrateOnStartup"] = "true",
                    ["ConnectionStrings:DefaultConnection"] = postgresConn,
                    ["AI:Mode"] = "mock",
                    ["AI:EmbeddingDimension"] = "64",
                    ["AI:MinimumSimilarity"] = "0.60",
                    ["Security:EntityHmacSecret"] = "pg-integration-test-hmac-secret-key-2026",
                    ["Demo:MaxAnalysesPer10Minutes"] = "50",
                    ["Demo:GlobalDailyRequestLimit"] = globalDailyLimit.ToString(),
                    ["Demo:MaxConcurrentInferences"] = "4"
                });
            });
        });
    }

    private sealed class PgStatefulClient(WebApplicationFactory<Program> factory) : IDisposable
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

        public async Task<SubmitReportResponse> SubmitReportAsync(string text, string? idemKey = null)
        {
            using var req = BuildRequest(HttpMethod.Post, "/api/v1/reports", new SubmitReportRequest(text), true);
            req.Headers.Add("Idempotency-Key", idemKey ?? Guid.NewGuid().ToString("N"));
            using var resp = await _http.SendAsync(req);
            CaptureCookies(resp);
            resp.EnsureSuccessStatusCode();
            return (await resp.Content.ReadFromJsonAsync<SubmitReportResponse>(JsonOpts))!;
        }

        public async Task<AnalystReportDetailResponse> SubmitAndAnalyzeAnalystAsync(string text)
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

        public Task<HttpResponseMessage> PatchAsync(string path, object body) => SendAsync(HttpMethod.Patch, path, body, includeCsrf: true);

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
