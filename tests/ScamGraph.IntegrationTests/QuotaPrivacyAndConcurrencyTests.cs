using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Features.Reports;
using ScamGraph.Api.Infrastructure.Ai;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;
using Xunit;

namespace ScamGraph.IntegrationTests;

public sealed class QuotaPrivacyAndConcurrencyTests
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    [Fact]
    public async Task R06_All_Billable_Routes_Including_ApproveDraft_Enforce_Persistent_Quota_Across_Restart_And_Reset()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"scamgraph_r06_{Guid.NewGuid():N}.db");
        var recorder1 = new RecordingBarrierAiProvider();
        var recorder2 = new RecordingBarrierAiProvider();

        try
        {
            // Boot Instance #1 with GlobalDailyRequestLimit = 3
            await using (var factory1 = CreateFactory(dbPath, recorder1, globalDailyLimit: 3))
            using (var client1 = new TestSessionClient(factory1))
            {
                await client1.CreateWorkspaceAsync();
                await client1.SwitchRoleAsync("analyst");

                // Billable Operation #1: Report Analyze (1 extract + 1 embed + 1 assess = 1 workflow quota unit)
                var r1 = await client1.SubmitAndAnalyzeAsync("Mô tả giả lập: thông báo hoàn tiền yêu cầu nộp phí trước vào DEMO_ACCOUNT_Q1.");
                Assert.Equal(1, recorder1.ExtractCalls);

                // Billable Operation #2: Create Pattern Draft
                var draft = await client1.PostJsonAsync<PatternCardDetailResponse>(
                    "/api/v1/patterns/drafts",
                    new CreatePatternDraftRequest([r1.ReportId]));
                Assert.Equal(1, recorder1.DraftCalls);

                // Billable Operation #3: Approve Draft (calls EmbedAsync -> MUST consume the 3rd & final daily unit!)
                var v1 = draft.Versions.Single();
                var approved = await client1.PostJsonAsync<PatternCardDetailResponse>(
                    $"/api/v1/patterns/{draft.PatternId}/versions/{v1.VersionId}/approve",
                    new ApprovePatternVersionRequest(v1.RevisionToken, true, "Kiểm chứng quota cho thao tác approve."));
                Assert.Equal("active", approved.Status);
                Assert.Equal(2, recorder1.EmbedCalls); // 1 report embed + 1 pattern approval embed

                // Workspace Reset does NOT clear global daily budget
                await client1.PostJsonAsync<SessionInfoResponse>("/api/v1/demo/reset", new ResetWorkspaceRequest(true, false));
            }

            // Simulate Process Restart: boot fresh Instance #2 against the SAME DB file
            await using (var factory2 = CreateFactory(dbPath, recorder2, globalDailyLimit: 3))
            using (var client2 = new TestSessionClient(factory2))
            {
                await client2.CreateWorkspaceAsync();
                await client2.SwitchRoleAsync("analyst");

                var sub = await client2.SubmitReportAsync("Mô tả giả lập: thông báo hoàn tiền sau khi restart vượt ngân sách ngày.");
                var blockedAnalyze = await client2.PostAsync($"/api/v1/reports/{sub.ReportId}/analyze", new { });

                Assert.Equal(HttpStatusCode.TooManyRequests, blockedAnalyze.StatusCode);
                // Provider MUST NOT be called when quota is denied!
                Assert.Equal(0, recorder2.TotalProviderCalls);
            }

            // Verify specifically that ApproveDraftAsync itself is blocked with 429 and 0 Embed calls when budget is exhausted right before approval
            var dbPathApprove = Path.Combine(Path.GetTempPath(), $"scamgraph_r06_app_{Guid.NewGuid():N}.db");
            var recApprove = new RecordingBarrierAiProvider();
            try
            {
                await using var factoryApp = CreateFactory(dbPathApprove, recApprove, globalDailyLimit: 2);
                using var clientApp = new TestSessionClient(factoryApp);
                await clientApp.CreateWorkspaceAsync();
                await clientApp.SwitchRoleAsync("analyst");

                var rep = await clientApp.SubmitAndAnalyzeAsync("Mô tả giả lập: hoàn tiền nộp phí trước vào DEMO_ACCOUNT_Q2."); // uses 1/2
                var draft = await clientApp.PostJsonAsync<PatternCardDetailResponse>(
                    "/api/v1/patterns/drafts", new CreatePatternDraftRequest([rep.ReportId])); // uses 2/2
                var ver = draft.Versions.Single();

                var embedBefore = recApprove.EmbedCalls;
                var approveDenied = await clientApp.PostAsync(
                    $"/api/v1/patterns/{draft.PatternId}/versions/{ver.VersionId}/approve",
                    new ApprovePatternVersionRequest(ver.RevisionToken, true, "Thử duyệt khi đã hết quota ngày."));

                Assert.Equal(HttpStatusCode.TooManyRequests, approveDenied.StatusCode);
                Assert.Equal(embedBefore, recApprove.EmbedCalls);
            }
            finally
            {
                TryDelete(dbPathApprove);
            }
        }
        finally
        {
            TryDelete(dbPath);
        }
    }

    [Fact]
    public async Task R08_Canary_Pii_Is_Redacted_Before_Ai_Descriptor_And_Audit_Trail()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"scamgraph_r08_{Guid.NewGuid():N}.db");
        var recorder = new RecordingBarrierAiProvider();
        const string phoneCanary = "0987654321";
        const string emailCanary = "canary.secret@private-domain-test.com";
        const string urlCanary = "https://private-domain-test.com/secret-token-xyz";

        try
        {
            await using var factory = CreateFactory(dbPath, recorder);
            using var client = new TestSessionClient(factory);
            await client.CreateWorkspaceAsync();
            await client.SwitchRoleAsync("analyst");

            var r1 = await client.SubmitAndAnalyzeAsync(
                $"Liên hệ {phoneCanary} hoặc {emailCanary} tại {urlCanary}, yêu cầu nộp phí trước hoàn tiền tới DEMO_ACCOUNT_CANARY_99.");

            Assert.All(recorder.CapturedTexts, t =>
            {
                Assert.DoesNotContain(phoneCanary, t);
                Assert.DoesNotContain(emailCanary, t);
                Assert.DoesNotContain("secret-token-xyz", t);
            });

            Assert.All(recorder.CapturedDescriptors, d =>
            {
                Assert.DoesNotContain("DEMO_ACCOUNT_CANARY_99", d);
                Assert.DoesNotContain(phoneCanary, d);
                Assert.DoesNotContain(emailCanary, d);
            });

            var draft = await client.PostJsonAsync<PatternCardDetailResponse>(
                "/api/v1/patterns/drafts", new CreatePatternDraftRequest([r1.ReportId]));
            var ver = draft.Versions.Single();

            var approved = await client.PostJsonAsync<PatternCardDetailResponse>(
                $"/api/v1/patterns/{draft.PatternId}/versions/{ver.VersionId}/approve",
                new ApprovePatternVersionRequest(ver.RevisionToken, true, $"Ghi chú có email {emailCanary} cần tự động che."));

            Assert.All(approved.AuditTrail, a => Assert.DoesNotContain(emailCanary, a.Reason ?? string.Empty));
        }
        finally
        {
            TryDelete(dbPath);
        }
    }

    [Fact]
    public async Task R09_R10_Barrier_Synchronized_Concurrent_Analyze_Idempotency_And_Approve()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"scamgraph_r09_{Guid.NewGuid():N}.db");
        var recorder = new RecordingBarrierAiProvider();

        try
        {
            await using var factory = CreateFactory(dbPath, recorder, maxConcurrentInferences: 4);
            using var client = new TestSessionClient(factory);
            await client.CreateWorkspaceAsync();
            await client.SwitchRoleAsync("analyst");

            // R09a: Two parallel SubmitReport with identical Idempotency-Key
            var tSub1 = client.SubmitReportAsync("Mô tả giả lập: hoàn tiền nộp phí trước DEMO_ACCOUNT_R09.", "idem-parallel-key");
            var tSub2 = client.SubmitReportAsync("Mô tả giả lập: hoàn tiền nộp phí trước DEMO_ACCOUNT_R09.", "idem-parallel-key");
            var subs = await Task.WhenAll(tSub1, tSub2);
            Assert.Equal(subs[0].ReportId, subs[1].ReportId);

            // R09b: Deterministic barrier inside ExtractAsync to test concurrent Analyze on same report
            var extractEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseExtract = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            recorder.OnExtractHook = async ct =>
            {
                extractEntered.TrySetResult();
                await releaseExtract.Task.WaitAsync(ct);
            };

            var analyze1Task = client.PostAsync($"/api/v1/reports/{subs[0].ReportId}/analyze", new { });
            await extractEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            // While Analyze #1 is deterministically paused mid-flight, Analyze #2 must fail with 409
            var analyze2Resp = await client.PostAsync($"/api/v1/reports/{subs[0].ReportId}/analyze", new { });
            Assert.Equal(HttpStatusCode.Conflict, analyze2Resp.StatusCode);

            recorder.OnExtractHook = null;
            releaseExtract.SetResult();
            var analyze1Resp = await analyze1Task;
            Assert.Equal(HttpStatusCode.OK, analyze1Resp.StatusCode);

            // R10: Deterministic barrier inside EmbedAsync during ApproveDraftAsync to test concurrent double-approve
            var draft = await client.PostJsonAsync<PatternCardDetailResponse>(
                "/api/v1/patterns/drafts", new CreatePatternDraftRequest([subs[0].ReportId]));
            var v1 = draft.Versions.Single();

            var embedEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseEmbed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            recorder.OnEmbedHook = async ct =>
            {
                embedEntered.TrySetResult();
                await releaseEmbed.Task.WaitAsync(ct);
            };

            var approveReq = new ApprovePatternVersionRequest(v1.RevisionToken, true, "Kiểm tra phê duyệt đồng thời có barrier.");
            var approve1Task = client.PostAsync($"/api/v1/patterns/{draft.PatternId}/versions/{v1.VersionId}/approve", approveReq);
            await embedEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var approve2Task = client.PostAsync($"/api/v1/patterns/{draft.PatternId}/versions/{v1.VersionId}/approve", approveReq);
            // Release barrier so both hit the commit transaction concurrently
            releaseEmbed.SetResult();

            var approveResults = await Task.WhenAll(approve1Task, approve2Task);
            recorder.OnEmbedHook = null;

            Assert.Contains(approveResults, r => r.StatusCode == HttpStatusCode.OK);
            Assert.Contains(approveResults, r => r.StatusCode == HttpStatusCode.Conflict);

            var finalCard = await client.GetJsonAsync<PatternCardDetailResponse>($"/api/v1/patterns/{draft.PatternId}");
            Assert.Equal(1, finalCard.Versions.Count(v => v.State == "approved"));
        }
        finally
        {
            TryDelete(dbPath);
        }
    }

    [Fact]
    public async Task R11_R12_R13_Reset_During_Inference_Revoke_During_Assessment_And_Cancellation_Recovery()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"scamgraph_r11_{Guid.NewGuid():N}.db");
        var recorder = new RecordingBarrierAiProvider();

        try
        {
            await using var factory = CreateFactory(dbPath, recorder, maxConcurrentInferences: 4);
            using var client = new TestSessionClient(factory);
            await client.CreateWorkspaceAsync();
            await client.SwitchRoleAsync("analyst");

            // R13: Client cancellation during in-flight Analyze cleans up InFlight=false & allows immediate retry
            var cancelSub = await client.SubmitReportAsync("Mô tả giả lập: hoàn tiền nộp phí trước kiểm tra cancel recovery.");
            var cancelEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            recorder.OnExtractHook = async ct =>
            {
                cancelEntered.TrySetResult();
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
            };

            // Invoke service directly in a scope with a cancellable token to verify server-side cancellation cleanup deterministically
            using (var cts = new CancellationTokenSource())
            {
                using var scope = factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ScamGraphDbContext>();
                var ws = await db.Workspaces.FirstAsync();
                var sess = await db.DemoSessions.FirstAsync(s => s.WorkspaceId == ws.Id && s.RevokedAt == null);
                var ctx = scope.ServiceProvider.GetRequiredService<ScamGraph.Api.Infrastructure.Security.WorkspaceSessionContext>();
                ctx.IsAuthenticated = true;
                ctx.SessionId = sess.Id;
                ctx.WorkspaceId = ws.Id;
                ctx.WorkspaceGeneration = ws.Generation;
                ctx.ReporterSubjectId = sess.ReporterSubjectId;
                ctx.Role = sess.Role;

                var wf = scope.ServiceProvider.GetRequiredService<ReportAnalysisWorkflowService>();
                var inFlightTask = wf.AnalyzeReportAsync(cancelSub.ReportId, cts.Token);
                await cancelEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                await cts.CancelAsync();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => inFlightTask);
            }

            recorder.OnExtractHook = null;

            // Verify zero stuck InFlight rows and immediate retry succeeds!
            var afterCancel = await client.GetJsonAsync<AnalystReportDetailResponse>($"/api/v1/reports/{cancelSub.ReportId}");
            Assert.Equal("failed", afterCancel.Status);

            var retryOk = await client.PostJsonAsync<AnalystReportDetailResponse>($"/api/v1/reports/{cancelSub.ReportId}/analyze", new { });
            Assert.Equal("analyzed", retryOk.Status);

            // R12: Active Pattern Card revoked mid-assessment -> reruns cleanly without citing revoked card, while historical citation stays intact
            var draft = await client.PostJsonAsync<PatternCardDetailResponse>(
                "/api/v1/patterns/drafts", new CreatePatternDraftRequest([retryOk.ReportId]));
            var v1 = draft.Versions.Single();
            var approved = await client.PostJsonAsync<PatternCardDetailResponse>(
                $"/api/v1/patterns/{draft.PatternId}/versions/{v1.VersionId}/approve",
                new ApprovePatternVersionRequest(v1.RevisionToken, true, "Duyệt thẻ cho kiểm thử R12."));

            var historicalRep = await client.SubmitAndAnalyzeAsync("Mô tả giả lập: hoàn tiền đơn hàng lỗi yêu cầu nộp phí trước DEMO_ACCOUNT_HIST.");
            Assert.Equal("matched", historicalRep.Assessment!.KnowledgeStatus);
            Assert.Single(historicalRep.Assessment.PatternCitations);

            var midRevokeSub = await client.SubmitReportAsync("Mô tả giả lập: hoàn tiền kiện hàng yêu cầu nộp phí kích hoạt DEMO_ACCOUNT_MID.");
            var assessEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseAssess = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var firstAssessPass = 0;

            recorder.OnAssessHook = async ct =>
            {
                if (Interlocked.Increment(ref firstAssessPass) == 1)
                {
                    assessEntered.TrySetResult();
                    await releaseAssess.Task.WaitAsync(ct);
                }
            };

            var midAnalyzeTask = client.PostJsonAsync<AnalystReportDetailResponse>($"/api/v1/reports/{midRevokeSub.ReportId}/analyze", new { });
            await assessEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            // Revoke card WHILE midAnalyzeTask is inside AssessAsync with PAT-001 in context!
            var revokedResp = await client.PostJsonAsync<PatternCardDetailResponse>(
                $"/api/v1/patterns/{draft.PatternId}/revoke",
                new RevokePatternCardRequest(approved.ActiveVersionId!.Value, "Thu hồi thẻ ngay giữa lúc đang chạy đánh giá RAG."));
            Assert.Equal("revoked", revokedResp.Status);

            releaseAssess.SetResult();
            var midResult = await midAnalyzeTask;
            recorder.OnAssessHook = null;

            Assert.Equal("no_match", midResult.Assessment!.KnowledgeStatus);
            Assert.Empty(midResult.Assessment.PatternCitations);

            // Historical report still preserves its v1 snapshot labeled revoked
            var histReloaded = await client.GetJsonAsync<AnalystReportDetailResponse>($"/api/v1/reports/{historicalRep.ReportId}");
            Assert.Single(histReloaded.Assessment!.PatternCitations);
            Assert.Equal("revoked", histReloaded.Assessment.PatternCitations[0].CardCurrentStatus);

            // R11: Reset Workspace while Analyze is mid-flight -> old generation fails to commit (409), Gen 2 stays clean!
            var preResetSub = await client.SubmitReportAsync("Mô tả giả lập: hoàn tiền nộp phí trước ngay trước khi reset.");
            var resetBarrierEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseResetBarrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            recorder.OnExtractHook = async ct =>
            {
                resetBarrierEntered.TrySetResult();
                await releaseResetBarrier.Task.WaitAsync(ct);
            };

            using var staleClientCopy = client.CloneSession();
            var inFlightBeforeReset = staleClientCopy.PostAsync($"/api/v1/reports/{preResetSub.ReportId}/analyze", new { });
            await resetBarrierEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var gen2 = await client.PostJsonAsync<SessionInfoResponse>("/api/v1/demo/reset", new ResetWorkspaceRequest(true, false));
            Assert.Equal(2, gen2.WorkspaceGeneration);

            releaseResetBarrier.SetResult();
            var staleAnalyzeResp = await inFlightBeforeReset;
            recorder.OnExtractHook = null;
            Assert.Equal(HttpStatusCode.Conflict, staleAnalyzeResp.StatusCode);

            // Old session token is now revoked (401), and Gen 2 workspace has 0 reports
            var oldSessionCheck = await staleClientCopy.GetAsync("/api/v1/session");
            Assert.Equal(HttpStatusCode.Unauthorized, oldSessionCheck.StatusCode);

            var gen2Reports = await client.GetJsonAsync<PagedResponse<ReportListItemDto>>("/api/v1/reports");
            Assert.Empty(gen2Reports.Items);

            // Native Multimodal Workspace Reset mid-inference: reset Gen 2 -> Gen 3 while ExtractMultimodalAsync is in-flight -> 409, Gen 3 has 0 reports!
            var mmBarrierEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseMmBarrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            recorder.OnExtractHook = async ct =>
            {
                mmBarrierEntered.TrySetResult();
                await releaseMmBarrier.Task.WaitAsync(ct);
            };

            byte[] pngBytes;
            using (var bmp = new SkiaSharp.SKBitmap(64, 64))
            {
                using var canvas = new SkiaSharp.SKCanvas(bmp);
                canvas.Clear(SkiaSharp.SKColors.White);
                using var img = SkiaSharp.SKImage.FromBitmap(bmp);
                using var data = img.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
                pngBytes = data.ToArray();
            }

            using var staleMmClient = client.CloneSession();
            var inFlightMm = staleMmClient.PostMultimodalProtectAsync("Ảnh này có lừa đảo không?", pngBytes, "reset-test.png", "image/png");
            await mmBarrierEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var gen3 = await client.PostJsonAsync<SessionInfoResponse>("/api/v1/demo/reset", new ResetWorkspaceRequest(true, false));
            Assert.Equal(3, gen3.WorkspaceGeneration);

            releaseMmBarrier.SetResult();
            var staleMmResp = await inFlightMm;
            recorder.OnExtractHook = null;
            Assert.Equal(HttpStatusCode.Conflict, staleMmResp.StatusCode);

            var gen3Reports = await client.GetJsonAsync<PagedResponse<ReportListItemDto>>("/api/v1/reports");
            Assert.Empty(gen3Reports.Items);
        }
        finally
        {
            TryDelete(dbPath);
        }
    }

    private static WebApplicationFactory<Program> CreateFactory(
        string dbPath,
        RecordingBarrierAiProvider aiProvider,
        int globalDailyLimit = 200,
        int maxConcurrentInferences = 2)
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
                    ["AI:MinimumSimilarity"] = "0.60",
                    ["Demo:GlobalDailyRequestLimit"] = globalDailyLimit.ToString(),
                    ["Demo:MaxAnalysesPer10Minutes"] = "100",
                    ["Demo:MaxConcurrentInferences"] = maxConcurrentInferences.ToString(),
                    ["Features:ImageInputEnabled"] = "true",
                    ["Security:EntityHmacSecret"] = "r06-r13-concurrency-hmac-secret-2026"
                });
            });
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IExtractionService>();
                services.RemoveAll<IEmbeddingService>();
                services.RemoveAll<IAssessmentService>();
                services.RemoveAll<IPatternDraftService>();

                services.AddSingleton<IExtractionService>(aiProvider);
                services.AddSingleton<IEmbeddingService>(aiProvider);
                services.AddSingleton<IAssessmentService>(aiProvider);
                services.AddSingleton<IPatternDraftService>(aiProvider);
            });
        });
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }

    private sealed class RecordingBarrierAiProvider
        : IExtractionService, IEmbeddingService, IAssessmentService, IPatternDraftService
    {
        private readonly DeterministicMockAiServices _inner = new(Options.Create(new AiOptions
        {
            EmbeddingDimension = 64,
            EmbeddingModel = "text-embedding-3-small",
            MinimumSimilarity = 0.60
        }));

        private int _extractCalls;
        private int _embedCalls;
        private int _assessCalls;
        private int _draftCalls;

        public int ExtractCalls => Volatile.Read(ref _extractCalls);
        public int EmbedCalls => Volatile.Read(ref _embedCalls);
        public int AssessCalls => Volatile.Read(ref _assessCalls);
        public int DraftCalls => Volatile.Read(ref _draftCalls);
        public int TotalProviderCalls => ExtractCalls + EmbedCalls + AssessCalls + DraftCalls;

        public List<string> CapturedTexts { get; } = [];
        public List<string> CapturedDescriptors { get; } = [];

        public Func<CancellationToken, Task>? OnExtractHook { get; set; }
        public Func<CancellationToken, Task>? OnEmbedHook { get; set; }
        public Func<CancellationToken, Task>? OnAssessHook { get; set; }

        public async Task<ExtractionAiResult> ExtractAsync(string redactedText, CancellationToken ct)
        {
            Interlocked.Increment(ref _extractCalls);
            lock (CapturedTexts) CapturedTexts.Add(redactedText);
            if (OnExtractHook is { } hook) await hook(ct);
            return await _inner.ExtractAsync(redactedText, ct);
        }

        public async Task<ExtractionAiResult> ExtractMultimodalAsync(MultimodalExtractionInput input, CancellationToken ct)
        {
            Interlocked.Increment(ref _extractCalls);
            if (!string.IsNullOrWhiteSpace(input.UserProvidedText))
            {
                lock (CapturedTexts) CapturedTexts.Add(input.UserProvidedText);
            }
            if (OnExtractHook is { } hook) await hook(ct);
            return await _inner.ExtractMultimodalAsync(input, ct);
        }

        public async Task<EmbeddingAiResult> EmbedAsync(string descriptor, CancellationToken ct)
        {
            Interlocked.Increment(ref _embedCalls);
            lock (CapturedDescriptors) CapturedDescriptors.Add(descriptor);
            if (OnEmbedHook is { } hook) await hook(ct);
            return await _inner.EmbedAsync(descriptor, ct);
        }

        public async Task<AssessmentAiResult> AssessAsync(AssessmentAiInput input, CancellationToken ct)
        {
            Interlocked.Increment(ref _assessCalls);
            lock (CapturedTexts) CapturedTexts.Add(input.RedactedReportText);
            if (OnAssessHook is { } hook) await hook(ct);
            return await _inner.AssessAsync(input, ct);
        }

        public async Task<PatternDraftAiResult> ProposeAsync(DraftAiInput input, CancellationToken ct)
        {
            Interlocked.Increment(ref _draftCalls);
            return await _inner.ProposeAsync(input, ct);
        }
    }

    private sealed class TestSessionClient : IDisposable
    {
        private readonly WebApplicationFactory<Program> _factory;
        private readonly HttpClient _http;
        private readonly Dictionary<string, string> _cookies;
        private string _csrf;

        public TestSessionClient(WebApplicationFactory<Program> factory)
            : this(factory, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), string.Empty)
        {
        }

        private TestSessionClient(WebApplicationFactory<Program> factory, Dictionary<string, string> cookies, string csrf)
        {
            _factory = factory;
            _cookies = new Dictionary<string, string>(cookies, StringComparer.OrdinalIgnoreCase);
            _csrf = csrf;
            _http = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = false
            });
        }

        public TestSessionClient CloneSession() => new(_factory, _cookies, _csrf);

        public async Task<SessionInfoResponse> CreateWorkspaceAsync()
        {
            using var resp = await SendAsync(HttpMethod.Post, "/api/v1/demo/workspaces", new { }, false);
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

        public async Task<AnalystReportDetailResponse> SubmitAndAnalyzeAsync(string text)
        {
            var sub = await SubmitReportAsync(text);
            return await PostJsonAsync<AnalystReportDetailResponse>($"/api/v1/reports/{sub.ReportId}/analyze", new { });
        }

        public async Task<HttpResponseMessage> PostMultimodalProtectAsync(
            string? text,
            byte[] imageBytes,
            string fileName,
            string mediaType)
        {
            using var form = new MultipartFormDataContent();
            if (!string.IsNullOrWhiteSpace(text))
            {
                form.Add(new StringContent(text), "text");
            }
            var fileContent = new ByteArrayContent(imageBytes);
            fileContent.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse(mediaType);
            form.Add(fileContent, "image", fileName);
            form.Add(new StringContent("true"), "syntheticConfirmed");

            using var req = BuildRequest(HttpMethod.Post, "/api/v1/protect/submit", null, true);
            req.Content = form;
            req.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            var resp = await _http.SendAsync(req);
            CaptureCookies(resp);
            return resp;
        }

        public Task<HttpResponseMessage> GetAsync(string path) => SendAsync(HttpMethod.Get, path, null, false);

        public async Task<T> GetJsonAsync<T>(string path)
        {
            using var resp = await GetAsync(path);
            resp.EnsureSuccessStatusCode();
            return (await resp.Content.ReadFromJsonAsync<T>(JsonOpts))!;
        }

        public Task<HttpResponseMessage> PostAsync(string path, object body) => SendAsync(HttpMethod.Post, path, body, true);

        public async Task<T> PostJsonAsync<T>(string path, object body)
        {
            using var resp = await PostAsync(path, body);
            resp.EnsureSuccessStatusCode();
            var data = (await resp.Content.ReadFromJsonAsync<T>(JsonOpts))!;
            if (data is SessionInfoResponse s && !string.IsNullOrEmpty(s.CsrfToken)) _csrf = s.CsrfToken;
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
                var first = raw.Split(';')[0];
                var eq = first.IndexOf('=');
                if (eq > 0)
                {
                    var name = first[..eq].Trim();
                    var val = first[(eq + 1)..].Trim();
                    _cookies[name] = val;
                    if (name == "sg_csrf") _csrf = Uri.UnescapeDataString(val);
                }
            }
        }

        public void Dispose() => _http.Dispose();
    }
}
