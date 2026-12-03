using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Features.Inputs;
using ScamGraph.Api.Infrastructure.Ai;
using ScamGraph.Api.Infrastructure.Persistence;
using ScamGraph.Api.Infrastructure.Security;
using SkiaSharp;
using Xunit;

namespace ScamGraph.IntegrationTests;

public sealed class ProductCompletionIntegrationTests : IAsyncLifetime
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
        _dbPath = Path.Combine(Path.GetTempPath(), $"scamgraph_pc_{Guid.NewGuid():N}.db");
        _factory = CreateFactory(new Dictionary<string, string?>
        {
            ["Database:Provider"] = "SqliteFallback",
            ["Database:AutoMigrateOnStartup"] = "true",
            ["ConnectionStrings:DefaultConnection"] = $"Data Source={_dbPath}",
            ["AI:Mode"] = "mock",
            ["AI:EmbeddingDimension"] = "64",
            ["AI:MinimumSimilarity"] = "0.65",
            ["Discovery:PatternCoverageThreshold"] = "0.75",
            ["Discovery:AlgorithmVersion"] = "complete-link-v2",
            ["Features:DiscoveryEnabled"] = "true",
            ["Features:DashboardEnabled"] = "true",
            ["Features:ImageInputEnabled"] = "true",
            ["Security:EntityHmacSecret"] = "product-completion-hmac-secret-2026",
            ["Demo:MaxAnalysesPer10Minutes"] = "100",
            ["Demo:GlobalDailyRequestLimit"] = "500"
        });
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        TryDeleteFile(_dbPath);
    }

    [Fact]
    public async Task GuidedDemo_LoadSampleCase_IsIdempotent_Isolated_ZeroAi_And_Surfaces_Novel_Esim_With_Active_Pat001()
    {
        using var sessionA = new ProductTestClient(_factory);
        using var sessionB = new ProductTestClient(_factory);

        var wsA = await sessionA.CreateWorkspaceAsync();
        await sessionB.CreateWorkspaceAsync();
        Assert.NotEqual(wsA.WorkspaceId, (await sessionB.GetJsonAsync<SessionInfoResponse>("/api/v1/session")).WorkspaceId);

        var quotaGuard = _factory.Services.GetRequiredService<QuotaAndConcurrencyGuard>();
        var quotaBefore = quotaGuard.GlobalDailyRequestsUsed;

        // Missing CSRF must be rejected on mutating load-sample-case endpoint
        using var noCsrfResp = await sessionA.RawPostWithoutCsrfAsync("/api/v1/demo/workspaces/current/load-sample-case", new LoadSampleCaseRequest("v5"));
        Assert.Equal(HttpStatusCode.Forbidden, noCsrfResp.StatusCode);

        // First load imports 15 real synthetic Validation reports + active PAT-001 with 0 AI calls
        var load1 = await sessionA.PostJsonAsync<LoadSampleCaseResponse>(
            "/api/v1/demo/workspaces/current/load-sample-case",
            new LoadSampleCaseRequest("v5"));

        Assert.False(load1.AlreadyLoaded);
        Assert.Equal("v5", load1.FixtureVersion);
        Assert.Equal(15, load1.ImportedReportCount);
        Assert.Equal(1, load1.ActivePatternCardCount);
        Assert.True(load1.CandidateEvidenceLinkCount > 0);
        Assert.Equal(quotaBefore, quotaGuard.GlobalDailyRequestsUsed);

        // Second call is strictly idempotent and adds zero duplicate reports
        var load2 = await sessionA.PostJsonAsync<LoadSampleCaseResponse>(
            "/api/v1/demo/workspaces/current/load-sample-case",
            new LoadSampleCaseRequest("v5"));

        Assert.True(load2.AlreadyLoaded);
        Assert.Equal(15, load2.ImportedReportCount);
        Assert.Equal(quotaBefore, quotaGuard.GlobalDailyRequestsUsed);

        // Switch session A to analyst and check Workspace Overview + active PAT-001
        await sessionA.SwitchRoleAsync("analyst");
        var overview = await sessionA.GetJsonAsync<DashboardOverviewResponse>("/api/v1/dashboard/overview?days=7");
        Assert.Equal(15, overview.Period.TotalReports);
        Assert.Equal(1, overview.Knowledge.ActiveCards);

        var patterns = await sessionA.GetJsonAsync<PagedResponse<PatternCardListItemDto>>("/api/v1/patterns?status=active");
        var pat001 = Assert.Single(patterns.Items, p => p.Code == "PAT-001");
        Assert.Contains("nhiệm vụ", pat001.Title, StringComparison.OrdinalIgnoreCase);

        // Run Discovery Scan (0 LLM calls) -> novel eSIM cluster surfaces even though PAT-001 is active
        var scan = await sessionA.PostJsonAsync<DiscoveryScanResponse>("/api/v1/discovery/scan", new DiscoveryScanRequest(7));
        Assert.True(scan.NewCandidateCount >= 1);
        Assert.Equal(quotaBefore, quotaGuard.GlobalDailyRequestsUsed);

        var candidates = await sessionA.GetJsonAsync<PagedResponse<DiscoveryCandidateListItemDto>>("/api/v1/discovery/candidates?status=pending_review");
        Assert.NotEmpty(candidates.Items);

        var detailTasks = candidates.Items.Select(c => sessionA.GetJsonAsync<DiscoveryCandidateDetailDto>($"/api/v1/discovery/candidates/{c.Id}"));
        var details = await Task.WhenAll(detailTasks);
        var esimCandidate = details.FirstOrDefault(d =>
            d.Members.Any(m => m.PreviewText.Contains("eSIM", StringComparison.OrdinalIgnoreCase)));
        Assert.NotNull(esimCandidate);
        Assert.NotEqual(DomainStates.DiscoveryCoverageStatus.CoveredByExistingKnowledge, esimCandidate!.CoverageStatus);
        Assert.True(esimCandidate.MemberCount >= 3);

        // Grab an imported report ID to verify zero fabricated PatternRefs, clear summary provenance, and cross-workspace isolation
        var reportsA = await sessionA.GetJsonAsync<PagedResponse<ReportListItemDto>>("/api/v1/reports?pageSize=20");
        Assert.Equal(15, reportsA.TotalCount);
        var firstReportIdA = reportsA.Items[0].ReportId;
        var firstDetailA = await sessionA.GetJsonAsync<AnalystReportDetailResponse>($"/api/v1/reports/{firstReportIdA}");
        Assert.StartsWith("[Tóm tắt biên soạn cho vụ việc mẫu", firstDetailA.Assessment?.Summary ?? string.Empty, StringComparison.Ordinal);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ScamGraphDbContext>();
            var fabricatedRefs = await db.AnalysisPatternRefs.CountAsync(r => r.WorkspaceId == wsA.WorkspaceId);
            Assert.Equal(0, fabricatedRefs);
            var llmModels = await db.Analyses.Where(a => a.WorkspaceId == wsA.WorkspaceId).Select(a => a.LlmModel).Distinct().ToListAsync();
            Assert.All(llmModels, m => Assert.Contains("guided-fixture", m ?? string.Empty, StringComparison.OrdinalIgnoreCase));
        }

        await sessionB.SwitchRoleAsync("analyst");
        var reportsB = await sessionB.GetJsonAsync<PagedResponse<ReportListItemDto>>("/api/v1/reports");
        Assert.Equal(0, reportsB.TotalCount);

        using var crossReportResp = await sessionB.GetAsync($"/api/v1/reports/{firstReportIdA}");
        Assert.Equal(HttpStatusCode.NotFound, crossReportResp.StatusCode);

        using var crossCandResp = await sessionB.GetAsync($"/api/v1/discovery/candidates/{esimCandidate.Id}");
        Assert.Equal(HttpStatusCode.NotFound, crossCandResp.StatusCode);
    }

    [Fact]
    public async Task M5ImageExtract_LegacyEndpoint_DisabledByDefault_And_EnforcesGuardsWhenExplicitlyEnabled()
    {
        var validPngLarge = CreateHighEntropyPng(240, 240);
        Assert.True(validPngLarge.Length > 65_536, $"Expected > 64 KB test PNG, got {validPngLarge.Length} bytes.");
        var validJpeg = CreateValidJpegWithApp1Exif(120, 90);

        // 0. By default (Features:ImageInputEnabled=true, LegacyImageOcrEndpointEnabled=false), legacy /inputs/image/extract returns 404 FEATURE_DISABLED
        using (var defaultClient = new ProductTestClient(_factory))
        {
            await defaultClient.CreateWorkspaceAsync();
            using var defaultLegacyResp = await defaultClient.PostImageMultipartAsync(
                "/api/v1/inputs/image/extract", validJpeg, "blocked.jpg", "image/jpeg", syntheticConfirmed: true);
            Assert.Equal(HttpStatusCode.NotFound, defaultLegacyResp.StatusCode);
            Assert.Contains("FEATURE_DISABLED", await defaultLegacyResp.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        // Spin up explicit opt-in legacy factory to verify rollback safety guards when explicitly enabled
        var legacyDbPath = Path.Combine(Path.GetTempPath(), $"scamgraph_legacy_img_{Guid.NewGuid():N}.db");
        try
        {
            await using var legacyFactory = CreateFactory(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "SqliteFallback",
                ["Database:AutoMigrateOnStartup"] = "true",
                ["ConnectionStrings:DefaultConnection"] = $"Data Source={legacyDbPath}",
                ["AI:Mode"] = "mock",
                ["AI:EmbeddingDimension"] = "64",
                ["Features:ImageInputEnabled"] = "true",
                ["Features:LegacyImageOcrEndpointEnabled"] = "true",
                ["Security:EntityHmacSecret"] = "product-completion-legacy-hmac-2026"
            });
            using var client = new ProductTestClient(legacyFactory);
            await client.CreateWorkspaceAsync();

        // 1. Missing CSRF -> 403 Forbidden
        using (var noCsrf = await client.PostImageMultipartAsync("/api/v1/inputs/image/extract", validPngLarge, "sample.png", "image/png", syntheticConfirmed: true, includeCsrf: false))
        {
            Assert.Equal(HttpStatusCode.Forbidden, noCsrf.StatusCode);
        }

        // 2. Missing syntheticConfirmed -> 422 SYNTHETIC_CONFIRMATION_REQUIRED
        using (var unconfirmed = await client.PostImageMultipartAsync("/api/v1/inputs/image/extract", validPngLarge, "sample.png", "image/png", syntheticConfirmed: false))
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, unconfirmed.StatusCode);
            Assert.Contains("SYNTHETIC_CONFIRMATION_REQUIRED", await unconfirmed.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        // 3. External imageUrl form field rejected -> 422 REMOTE_IMAGE_URL_FORBIDDEN
        using (var urlRejected = await client.PostImageMultipartAsync("/api/v1/inputs/image/extract", validPngLarge, "sample.png", "image/png", syntheticConfirmed: true, extraField: ("imageUrl", "https://example.invalid/test.png")))
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, urlRejected.StatusCode);
            Assert.Contains("REMOTE_IMAGE_URL_FORBIDDEN", await urlRejected.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        // 4. Renamed non-image text file -> 415 UNSUPPORTED_IMAGE_TYPE
        using (var fakePng = await client.PostImageMultipartAsync("/api/v1/inputs/image/extract", Encoding.UTF8.GetBytes("not a real png"), "fake.png", "image/png", syntheticConfirmed: true))
        {
            Assert.Equal(HttpStatusCode.UnsupportedMediaType, fakePng.StatusCode);
            Assert.Contains("UNSUPPORTED_IMAGE_TYPE", await fakePng.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        // 5. Declared image/png containing JPEG bytes -> 422 INVALID_IMAGE
        using (var mismatchMime = await client.PostImageMultipartAsync("/api/v1/inputs/image/extract", validJpeg, "spoof.png", "image/png", syntheticConfirmed: true))
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, mismatchMime.StatusCode);
            Assert.Contains("INVALID_IMAGE", await mismatchMime.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        // 6. Patched 5000x5000 PNG IHDR dimension bomb -> 422 before full pixel allocation
        var bombPng = CreateHighEntropyPng(32, 32);
        PatchPngDimensions(bombPng, 5000, 5000);
        using (var dimBomb = await client.PostImageMultipartAsync("/api/v1/inputs/image/extract", bombPng, "bomb.png", "image/png", syntheticConfirmed: true))
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, dimBomb.StatusCode);
            var bombBody = await dimBomb.Content.ReadAsStringAsync();
            Assert.Contains("INVALID_IMAGE", bombBody, StringComparison.Ordinal);
            Assert.Contains("4096", bombBody, StringComparison.Ordinal);
        }

        // 7. Oversized > 2 MiB payload -> 413 INPUT_IMAGE_TOO_LARGE
        var oversized = new byte[InputValidationService.MaxImageFileBytes + 2048];
        Buffer.BlockCopy(validPngLarge, 0, oversized, 0, Math.Min(validPngLarge.Length, 1024));
        using (var tooLarge = await client.PostImageMultipartAsync("/api/v1/inputs/image/extract", oversized, "huge.png", "image/png", syntheticConfirmed: true))
        {
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, tooLarge.StatusCode);
            Assert.Contains("INPUT_IMAGE_TOO_LARGE", await tooLarge.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        // 8. Verify EXIF/APP1 metadata stripping directly via InputValidationService
        Assert.True(ContainsJpegMarker(validJpeg, 0xFF, 0xE1), "Fixture JPEG must carry APP1 EXIF marker before stripping.");
        var validationSvc = legacyFactory.Services.GetRequiredService<InputValidationService>();
        var cleanedJpeg = validationSvc.ValidateAndStripMetadata(validJpeg, "image/jpeg");
        Assert.Equal("image/jpeg", cleanedJpeg.MimeType);
        Assert.False(ContainsJpegMarker(cleanedJpeg.CleanBytes, 0xFF, 0xE1), "Re-encoded JPEG must strip APP1 EXIF metadata.");

        // 9. Valid > 64 KB PNG succeeds (200 OK), requires review, and creates ZERO reports
        using (var okPng = await client.PostImageMultipartAsync("/api/v1/inputs/image/extract", validPngLarge, "chat_mock.png", "image/png", syntheticConfirmed: true))
        {
            Assert.Equal(HttpStatusCode.OK, okPng.StatusCode);
            var dto = await okPng.Content.ReadFromJsonAsync<ImageExtractResponse>(JsonOpts);
            Assert.NotNull(dto);
            Assert.Equal("image", dto!.SourceType);
            Assert.True(dto.RequiresUserReview);
            Assert.NotEmpty(dto.ExtractedText);
        }

        // Valid EXIF-bearing JPEG also returns 200 OK
        using (var okJpeg = await client.PostImageMultipartAsync("/api/v1/inputs/image/extract", validJpeg, "chat_mock.jpg", "image/jpeg", syntheticConfirmed: true))
        {
            Assert.Equal(HttpStatusCode.OK, okJpeg.StatusCode);
        }

        var reportList = await client.GetJsonAsync<PagedResponse<ReportListItemDto>>("/api/v1/reports");
        Assert.Equal(0, reportList.TotalCount);

        // 10. Prohibited secret returned by Vision OCR must be rejected without echoing the OTP/PIN
        var secretMock = legacyFactory.Services.GetRequiredService<DeterministicMockAiServices>();
        secretMock.CustomImageHandlerForTesting = (_, _) => Task.FromResult(new ImageExtractionAiResult(
            new ImageExtractionAiPayload("Tin nhắn giả: Mã OTP: 482910 để xác thực chuyển tiền.", false, false),
            "mock-vision-v5",
            100,
            30,
            10));
        try
        {
            using var secretResp = await client.PostImageMultipartAsync("/api/v1/inputs/image/extract", validJpeg, "otp.jpg", "image/jpeg", syntheticConfirmed: true);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, secretResp.StatusCode);
            var body = await secretResp.Content.ReadAsStringAsync();
            Assert.DoesNotContain("482910", body, StringComparison.Ordinal);
        }
        finally
        {
            secretMock.CustomImageHandlerForTesting = null;
        }
        }
        finally
        {
            TryDeleteFile(legacyDbPath);
        }

        // 11. Feature flag disabled -> 404 FEATURE_DISABLED
        var disabledDbPath = Path.Combine(Path.GetTempPath(), $"scamgraph_img_off_{Guid.NewGuid():N}.db");
        try
        {
            await using var disabledFactory = CreateFactory(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "SqliteFallback",
                ["Database:AutoMigrateOnStartup"] = "true",
                ["ConnectionStrings:DefaultConnection"] = $"Data Source={disabledDbPath}",
                ["AI:Mode"] = "mock",
                ["Features:ImageInputEnabled"] = "false",
                ["Features:LegacyImageOcrEndpointEnabled"] = "true",
                ["Security:EntityHmacSecret"] = "product-completion-hmac-off-2026"
            });
            using var disabledClient = new ProductTestClient(disabledFactory);
            await disabledClient.CreateWorkspaceAsync();
            using var disabledResp = await disabledClient.PostImageMultipartAsync("/api/v1/inputs/image/extract", validJpeg, "disabled.jpg", "image/jpeg", syntheticConfirmed: true);
            Assert.Equal(HttpStatusCode.NotFound, disabledResp.StatusCode);
            Assert.Contains("FEATURE_DISABLED", await disabledResp.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }
        finally
        {
            TryDeleteFile(disabledDbPath);
        }
    }

    [Fact]
    public async Task NativeMultimodalProtectSubmit_CoversTextOnly_ImageOnly_TextAndImage_Validation_Unreadable_Secret_Idempotency_Rag_And_FeatureFlag()
    {
        using var client = new ProductTestClient(_factory);
        await client.CreateWorkspaceAsync();

        var validPng = CreateHighEntropyPng(220, 220);
        var validJpeg = CreateValidJpegWithApp1Exif(120, 90);
        var mockAi = _factory.Services.GetRequiredService<DeterministicMockAiServices>();
        var legacyVisionCalls = 0;
        mockAi.CustomImageHandlerForTesting = (_, _) =>
        {
            Interlocked.Increment(ref legacyVisionCalls);
            throw new InvalidOperationException("Primary native multimodal pipeline must NEVER invoke legacy Vision OCR!");
        };

        try
        {
            // 1. Multipart validation: missing CSRF -> 403, unconfirmed -> 422, remote URL -> 422, empty -> 422, bad MIME -> 415, truncated PNG -> 422, >2MiB -> 413
            using (var noCsrf = await client.PostProtectMultimodalAsync(text: "test", imageBytes: validPng, fileName: "a.png", mediaType: "image/png", syntheticConfirmed: true, includeCsrf: false))
                Assert.Equal(HttpStatusCode.Forbidden, noCsrf.StatusCode);

            using (var unconf = await client.PostProtectMultimodalAsync(text: "test", imageBytes: null, fileName: null, mediaType: null, syntheticConfirmed: false))
                Assert.Equal(HttpStatusCode.UnprocessableEntity, unconf.StatusCode);

            using (var urlRej = await client.PostProtectMultimodalAsync(text: "test", imageBytes: validPng, fileName: "a.png", mediaType: "image/png", syntheticConfirmed: true, extraField: ("imageUrl", "https://evil.invalid/x.png")))
            {
                Assert.Equal(HttpStatusCode.UnprocessableEntity, urlRej.StatusCode);
                Assert.Contains("REMOTE_IMAGE_URL_FORBIDDEN", await urlRej.Content.ReadAsStringAsync(), StringComparison.Ordinal);
            }

            using (var emptyBoth = await client.PostProtectMultimodalAsync(text: "   ", imageBytes: null, fileName: null, mediaType: null, syntheticConfirmed: true))
                Assert.Equal(HttpStatusCode.UnprocessableEntity, emptyBoth.StatusCode);

            using (var fakePng = await client.PostProtectMultimodalAsync(text: null, imageBytes: Encoding.UTF8.GetBytes("not-png"), fileName: "x.png", mediaType: "image/png", syntheticConfirmed: true))
                Assert.Equal(HttpStatusCode.UnsupportedMediaType, fakePng.StatusCode);

            // Truncated PNG (complete decode validation rejects IncompleteInput!)
            var truncatedPng = validPng[..(validPng.Length / 2)];
            using (var truncResp = await client.PostProtectMultimodalAsync(text: null, imageBytes: truncatedPng, fileName: "trunc.png", mediaType: "image/png", syntheticConfirmed: true))
                Assert.Equal(HttpStatusCode.UnprocessableEntity, truncResp.StatusCode);

            var oversized = new byte[InputValidationService.MaxImageFileBytes + 1024];
            Buffer.BlockCopy(validPng, 0, oversized, 0, Math.Min(validPng.Length, 1024));
            using (var tooLarge = await client.PostProtectMultimodalAsync(text: null, imageBytes: oversized, fileName: "big.png", mediaType: "image/png", syntheticConfirmed: true))
                Assert.Equal(HttpStatusCode.RequestEntityTooLarge, tooLarge.StatusCode);

            // 2. Text-only via /api/v1/protect/submit -> succeeds cleanly
            using (var textOnlyResp = await client.PostProtectMultimodalAsync(
                text: "[DỮ LIỆU GIẢ LẬP] Người gửi tự xưng CSKH thông báo hoàn tiền đơn hàng lỗi, yêu cầu nộp phí xác minh tới DEMO_ACCOUNT_TXT_01.",
                imageBytes: null, fileName: null, mediaType: null, syntheticConfirmed: true, idempotencyKey: "mm-text-only-1"))
            {
                Assert.Equal(HttpStatusCode.OK, textOnlyResp.StatusCode);
                var detail = await textOnlyResp.Content.ReadFromJsonAsync<ReporterReportDetailResponse>(JsonOpts);
                Assert.NotNull(detail);
                Assert.Equal("analyzed", detail!.Status);
                Assert.Equal("suspicious", detail.Assessment?.RiskLevel);
            }

            // 3. Image-only via /api/v1/protect/submit -> native multimodal extraction, visualObservations, image_text provenance, 0 legacy Vision calls, 0 base64 stored
            ReporterReportDetailResponse imgOnlyDetail;
            using (var imgOnlyResp = await client.PostProtectMultimodalAsync(
                text: null, imageBytes: validPng, fileName: "shot.png", mediaType: "image/png", syntheticConfirmed: true, idempotencyKey: "mm-img-only-1"))
            {
                Assert.Equal(HttpStatusCode.OK, imgOnlyResp.StatusCode);
                imgOnlyDetail = (await imgOnlyResp.Content.ReadFromJsonAsync<ReporterReportDetailResponse>(JsonOpts))!;
                Assert.Equal("analyzed", imgOnlyDetail.Status);
                Assert.Equal("suspicious", imgOnlyDetail.Assessment?.RiskLevel);
                Assert.Equal("image_only", imgOnlyDetail.Assessment?.InputModality);
                Assert.NotEmpty(imgOnlyDetail.Assessment!.VisualObservations!);
                Assert.Contains(imgOnlyDetail.Assessment.MatchedIndicators, i => i.EvidenceSource == "image_text");
                Assert.DoesNotContain("iVBOR", imgOnlyDetail.SourceTextRedacted, StringComparison.Ordinal);
                Assert.DoesNotContain("data:image/", imgOnlyDetail.SourceTextRedacted, StringComparison.Ordinal);
            }

            // 4. Duplicate submit with same Idempotency-Key -> returns same reportId without creating a duplicate report
            var quotaGuard = _factory.Services.GetRequiredService<QuotaAndConcurrencyGuard>();
            var quotaBeforeDup = quotaGuard.GlobalDailyRequestsUsed;
            using (var dupResp = await client.PostProtectMultimodalAsync(
                text: null, imageBytes: validPng, fileName: "shot.png", mediaType: "image/png", syntheticConfirmed: true, idempotencyKey: "mm-img-only-1"))
            {
                Assert.Equal(HttpStatusCode.OK, dupResp.StatusCode);
                var dupDetail = (await dupResp.Content.ReadFromJsonAsync<ReporterReportDetailResponse>(JsonOpts))!;
                Assert.Equal(imgOnlyDetail.ReportId, dupDetail.ReportId);
                Assert.Equal(quotaBeforeDup, quotaGuard.GlobalDailyRequestsUsed);
            }

            // 5. Approve Pattern Card from imgOnlyDetail (as Analyst) -> submit Text + Image variant -> RAG cites active Pattern Card!
            await client.SwitchRoleAsync("analyst");
            var draft = await client.PostJsonAsync<PatternCardDetailResponse>("/api/v1/patterns/drafts", new CreatePatternDraftRequest([imgOnlyDetail.ReportId]));
            var draftVer = draft.Versions[0];
            await client.PostJsonAsync<PatternCardDetailResponse>(
                $"/api/v1/patterns/{draft.PatternId}/versions/{draftVer.VersionId}/approve",
                new ApprovePatternVersionRequest(draftVer.RevisionToken, true, "Duyệt mẫu hoàn tiền từ ảnh để kiểm thử RAG đa phương thức."));
            await client.SwitchRoleAsync("reporter");

            using (var combinedResp = await client.PostProtectMultimodalAsync(
                text: "Ảnh chụp CSKH yêu cầu hoàn tiền này có lừa đảo không?",
                imageBytes: validJpeg, fileName: "combined.jpg", mediaType: "image/jpeg", syntheticConfirmed: true, idempotencyKey: "mm-combined-1"))
            {
                Assert.Equal(HttpStatusCode.OK, combinedResp.StatusCode);
                var comb = (await combinedResp.Content.ReadFromJsonAsync<ReporterReportDetailResponse>(JsonOpts))!;
                Assert.Equal("analyzed", comb.Status);
                Assert.Equal("text_and_image", comb.Assessment?.InputModality);
                Assert.Equal("matched", comb.Assessment?.KnowledgeStatus);
                Assert.NotEmpty(comb.Assessment!.PatternCitations);
            }

            var countBeforeErrorCases = (await client.GetJsonAsync<PagedResponse<ReportListItemDto>>("/api/v1/reports?pageSize=50")).TotalCount;

            // 6. Unreadable image -> 422 IMAGE_UNREADABLE, ZERO report persisted
            mockAi.CustomMultimodalExtractionHandlerForTesting = _ => Task.FromResult(new ExtractionAiResult(
                new ExtractionAiPayload("1", "unknown", null, null, [], [], [], ["image_blurry"], ObservedImageText: "", VisualObservations: [], ImageUnreadable: true, ImagePartialRead: false),
                "mock-multimodal-v5", 100, 40, 10));
            try
            {
                using var unreadableResp = await client.PostProtectMultimodalAsync(
                    text: "Xem giúp ảnh này", imageBytes: validPng, fileName: "blur.png", mediaType: "image/png", syntheticConfirmed: true, idempotencyKey: "mm-unreadable-1");
                Assert.Equal(HttpStatusCode.UnprocessableEntity, unreadableResp.StatusCode);
                Assert.Contains("IMAGE_UNREADABLE", await unreadableResp.Content.ReadAsStringAsync(), StringComparison.Ordinal);
            }
            finally
            {
                mockAi.CustomMultimodalExtractionHandlerForTesting = null;
            }

            // 7. Prohibited secret inside AI-observed image text -> 422 without echoing OTP digits, ZERO report persisted
            mockAi.CustomMultimodalExtractionHandlerForTesting = _ => Task.FromResult(new ExtractionAiResult(
                new ExtractionAiPayload("1", "impersonation", "CSKH", "otp_request", [], [], [], [], ObservedImageText: "Tin nhắn giả: Mã OTP: 739204 để mở khóa.", VisualObservations: [], ImageUnreadable: false, ImagePartialRead: false),
                "mock-multimodal-v5", 100, 40, 10));
            try
            {
                using var secretImgResp = await client.PostProtectMultimodalAsync(
                    text: null, imageBytes: validPng, fileName: "otp.png", mediaType: "image/png", syntheticConfirmed: true, idempotencyKey: "mm-secret-img-1");
                Assert.Equal(HttpStatusCode.UnprocessableEntity, secretImgResp.StatusCode);
                var body = await secretImgResp.Content.ReadAsStringAsync();
                Assert.Contains("SENSITIVE_SECRET_DETECTED", body, StringComparison.Ordinal);
                Assert.DoesNotContain("739204", body, StringComparison.Ordinal);
            }
            finally
            {
                mockAi.CustomMultimodalExtractionHandlerForTesting = null;
            }

            // 8. Prohibited secret in user text with image attached -> rejected BEFORE AI call, ZERO report persisted
            var quotaBeforeUserSecret = quotaGuard.GlobalDailyRequestsUsed;
            using (var secretUserResp = await client.PostProtectMultimodalAsync(
                text: "Mã OTP: 819203 nhờ kiểm tra ảnh này", imageBytes: validPng, fileName: "u.png", mediaType: "image/png", syntheticConfirmed: true, idempotencyKey: "mm-secret-user-1"))
            {
                Assert.Equal(HttpStatusCode.UnprocessableEntity, secretUserResp.StatusCode);
                Assert.Equal(quotaBeforeUserSecret, quotaGuard.GlobalDailyRequestsUsed);
            }

            var countAfterErrorCases = (await client.GetJsonAsync<PagedResponse<ReportListItemDto>>("/api/v1/reports?pageSize=50")).TotalCount;
            Assert.Equal(countBeforeErrorCases, countAfterErrorCases);

            // 8b. Prohibited secret inside AI-generated visualObservations -> 422 SENSITIVE_SECRET_DETECTED, ZERO echo, ZERO persisted reports
            const string visSecret = "951753";
            mockAi.CustomMultimodalExtractionHandlerForTesting = _ => Task.FromResult(new ExtractionAiResult(
                new ExtractionAiPayload(
                    "1",
                    DomainStates.SuspectedType.Impersonation,
                    "CSKH",
                    "advance_fee",
                    ["fee_request"],
                    [new RawIndicatorCandidate("fee_request", "nộp phí", "image_text")],
                    [],
                    [],
                    ObservedImageText: "Yêu cầu nộp phí kích hoạt tại DEMO_ACCOUNT_VIS_SEC.",
                    VisualObservations: [$"Màn hình hiển thị mã OTP: {visSecret}"],
                    ImageUnreadable: false,
                    ImagePartialRead: false),
                "mock-multimodal-v5",
                100,
                50,
                10));
            try
            {
                using var visSecretResp = await client.PostProtectMultimodalAsync(
                    text: null, imageBytes: validPng, fileName: "vis-otp.png", mediaType: "image/png", syntheticConfirmed: true, idempotencyKey: "mm-secret-vis-1");
                Assert.Equal(HttpStatusCode.UnprocessableEntity, visSecretResp.StatusCode);
                var visBody = await visSecretResp.Content.ReadAsStringAsync();
                Assert.Contains("SENSITIVE_SECRET_DETECTED", visBody, StringComparison.Ordinal);
                Assert.DoesNotContain(visSecret, visBody, StringComparison.Ordinal);
            }
            finally
            {
                mockAi.CustomMultimodalExtractionHandlerForTesting = null;
            }

            var countAfterVisSecret = (await client.GetJsonAsync<PagedResponse<ReportListItemDto>>("/api/v1/reports?pageSize=50")).TotalCount;
            Assert.Equal(countBeforeErrorCases, countAfterVisSecret);
            Assert.Equal(0, legacyVisionCalls);
        }
        finally
        {
            mockAi.CustomImageHandlerForTesting = null;
            mockAi.CustomMultimodalExtractionHandlerForTesting = null;
        }

        // 9. Feature flag ImageInputEnabled=false -> image rejected 404 FEATURE_DISABLED while text-only via /api/v1/protect/submit still works
        var flagDbPath = Path.Combine(Path.GetTempPath(), $"scamgraph_mm_flag_{Guid.NewGuid():N}.db");
        try
        {
            await using var flagFactory = CreateFactory(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "SqliteFallback",
                ["Database:AutoMigrateOnStartup"] = "true",
                ["ConnectionStrings:DefaultConnection"] = $"Data Source={flagDbPath}",
                ["AI:Mode"] = "mock",
                ["Features:ProtectEnabled"] = "true",
                ["Features:ImageInputEnabled"] = "false",
                ["Security:EntityHmacSecret"] = "mm-feature-flag-hmac-secret-2026"
            });
            using var flagClient = new ProductTestClient(flagFactory);
            await flagClient.CreateWorkspaceAsync();

            using var imgOff = await flagClient.PostProtectMultimodalAsync(
                text: "Kèm ảnh", imageBytes: validJpeg, fileName: "off.jpg", mediaType: "image/jpeg", syntheticConfirmed: true);
            Assert.Equal(HttpStatusCode.NotFound, imgOff.StatusCode);
            Assert.Contains("FEATURE_DISABLED", await imgOff.Content.ReadAsStringAsync(), StringComparison.Ordinal);

            using var textStillOk = await flagClient.PostProtectMultimodalAsync(
                text: "[DỮ LIỆU GIẢ LẬP] Thông báo hoàn tiền yêu cầu chuyển phí xác minh.",
                imageBytes: null, fileName: null, mediaType: null, syntheticConfirmed: true);
            Assert.Equal(HttpStatusCode.OK, textStillOk.StatusCode);
        }
        finally
        {
            TryDeleteFile(flagDbPath);
        }
    }

    [Fact]
    public async Task Postgres_Migration_GuidedDemo_And_NativeMultimodal_Persistence_Works()
    {
        var baseConn = Environment.GetEnvironmentVariable("TEST_POSTGRES_CONNECTION");
        var requirePg = string.Equals(Environment.GetEnvironmentVariable("REQUIRE_POSTGRES_TESTS"), "true", StringComparison.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(baseConn))
        {
            if (requirePg)
            {
                Assert.Fail("BLOCKED: TEST_POSTGRES_CONNECTION is required when REQUIRE_POSTGRES_TESTS=true.");
            }
            return;
        }

        var dbName = $"scamgraph_pc_{Guid.NewGuid():N}"[..28];
        var adminBuilder = new NpgsqlConnectionStringBuilder(baseConn) { Database = "postgres" };
        var testBuilder = new NpgsqlConnectionStringBuilder(baseConn) { Database = dbName };
        await using (var adminConn = new NpgsqlConnection(adminBuilder.ConnectionString))
        {
            await adminConn.OpenAsync();
            await using var cmd = new NpgsqlCommand($"CREATE DATABASE \"{dbName}\";", adminConn);
            await cmd.ExecuteNonQueryAsync();
        }

        try
        {
            await using var pgFactory = CreateFactory(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "Postgres",
                ["Database:AutoMigrateOnStartup"] = "true",
                ["ConnectionStrings:DefaultConnection"] = testBuilder.ConnectionString,
                ["AI:Mode"] = "mock",
                ["AI:EmbeddingDimension"] = "64",
                ["AI:MinimumSimilarity"] = "0.60",
                ["Discovery:PatternCoverageThreshold"] = "0.75",
                ["Discovery:AlgorithmVersion"] = "complete-link-v2",
                ["Features:DiscoveryEnabled"] = "true",
                ["Features:DashboardEnabled"] = "true",
                ["Features:ImageInputEnabled"] = "true",
                ["Security:EntityHmacSecret"] = "pg-product-completion-hmac-2026",
                ["Demo:MaxAnalysesPer10Minutes"] = "100",
                ["Demo:GlobalDailyRequestLimit"] = "500"
            });

            using (var scope = pgFactory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ScamGraphDbContext>();
                var pending = await db.Database.GetPendingMigrationsAsync();
                Assert.Empty(pending);
                var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
                Assert.Contains(applied, m => m.Contains("AddReportContentFingerprint", StringComparison.Ordinal));
            }

            using var client = new ProductTestClient(pgFactory);
            using var readyResp = await client.GetAsync("/api/v1/health/ready");
            Assert.Equal(HttpStatusCode.OK, readyResp.StatusCode);

            var ws = await client.CreateWorkspaceAsync();
            var load = await client.PostJsonAsync<LoadSampleCaseResponse>(
                "/api/v1/demo/workspaces/current/load-sample-case",
                new LoadSampleCaseRequest("v5"));
            Assert.Equal(15, load.ImportedReportCount);
            Assert.Equal(1, load.ActivePatternCardCount);

            await client.SwitchRoleAsync("analyst");
            var scan = await client.PostJsonAsync<DiscoveryScanResponse>("/api/v1/discovery/scan", new DiscoveryScanRequest(7));
            Assert.True(scan.NewCandidateCount >= 1);

            await client.SwitchRoleAsync("reporter");
            var png = CreateHighEntropyPng(120, 90);
            using var mmResp = await client.PostProtectMultimodalAsync(
                text: "[DỮ LIỆU GIẢ LẬP] Người này gửi ảnh hoàn tiền và giục chuyển khoản gấp.",
                imageBytes: png,
                fileName: "pg-mm.png",
                mediaType: "image/png",
                syntheticConfirmed: true,
                idempotencyKey: "pg-mm-1");
            Assert.Equal(HttpStatusCode.OK, mmResp.StatusCode);
            var mmDetail = await mmResp.Content.ReadFromJsonAsync<ReporterReportDetailResponse>(JsonOpts);
            Assert.NotNull(mmDetail);
            Assert.Equal("text_and_image", mmDetail!.Assessment?.InputModality);

            using (var verifyScope = pgFactory.Services.CreateScope())
            {
                var db = verifyScope.ServiceProvider.GetRequiredService<ScamGraphDbContext>();
                Assert.Equal(0, await db.AnalysisPatternRefs.CountAsync(r => r.WorkspaceId == ws.WorkspaceId));
                var mmReport = await db.Reports.AsNoTracking().FirstAsync(r => r.Id == mmDetail.ReportId);
                Assert.False(string.IsNullOrWhiteSpace(mmReport.ContentFingerprint));
                var mmVec = await db.ReportVectors.AsNoTracking().FirstAsync(v => v.ReportId == mmDetail.ReportId);
                Assert.NotNull(mmVec.Embedding);
                Assert.Equal(64, mmVec.Dimension);
            }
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

    private static WebApplicationFactory<Program> CreateFactory(Dictionary<string, string?> config)
        => new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(config));
        });

    private static byte[] CreateHighEntropyPng(int width, int height)
    {
        using var bmp = new SKBitmap(width, height);
        var rng = new Random(1337);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                bmp.SetPixel(x, y, new SKColor((byte)rng.Next(256), (byte)rng.Next(256), (byte)rng.Next(256), 255));
            }
        }
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static byte[] CreateValidJpegWithApp1Exif(int width, int height)
    {
        using var bmp = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(new SKColor(245, 243, 255));
        }
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Jpeg, 85);
        var jpeg = data.ToArray();

        // Inject synthetic APP1 EXIF segment right after SOI (FF D8)
        byte[] app1Payload = [0xFF, 0xE1, 0x00, 0x10, .. Encoding.ASCII.GetBytes("Exif\0\0GPS_TEST_TAG")];
        var result = new byte[jpeg.Length + app1Payload.Length];
        result[0] = jpeg[0];
        result[1] = jpeg[1];
        Buffer.BlockCopy(app1Payload, 0, result, 2, app1Payload.Length);
        Buffer.BlockCopy(jpeg, 2, result, 2 + app1Payload.Length, jpeg.Length - 2);
        return result;
    }

    private static void PatchPngDimensions(byte[] png, int width, int height)
    {
        // Standard PNG places IHDR ("IHDR" at 12..15, 13-byte payload at 16..28) and CRC32 at 29..32 (big endian)
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20, 4), height);
        var crc = ComputeCrc32(png.AsSpan(12, 17));
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(29, 4), crc);
    }

    private static uint ComputeCrc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (var b in data)
        {
            crc ^= b;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }
        return ~crc;
    }

    private static bool ContainsJpegMarker(byte[] bytes, byte markerPrefix, byte markerId)
    {
        for (var i = 0; i < bytes.Length - 1; i++)
        {
            if (bytes[i] == markerPrefix && bytes[i + 1] == markerId) return true;
        }
        return false;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // Ignore temp file lock on Windows
        }
    }

    private sealed class ProductTestClient(WebApplicationFactory<Program> factory) : IDisposable
    {
        private readonly HttpClient _http = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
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

        public Task<HttpResponseMessage> GetAsync(string path) => SendAsync(HttpMethod.Get, path, null, includeCsrf: false);

        public async Task<T> GetJsonAsync<T>(string path)
        {
            using var resp = await GetAsync(path);
            resp.EnsureSuccessStatusCode();
            return (await resp.Content.ReadFromJsonAsync<T>(JsonOpts))!;
        }

        public Task<HttpResponseMessage> RawPostWithoutCsrfAsync(string path, object body)
            => SendAsync(HttpMethod.Post, path, body, includeCsrf: false);

        public async Task<T> PostJsonAsync<T>(string path, object body)
        {
            using var resp = await SendAsync(HttpMethod.Post, path, body, includeCsrf: true);
            resp.EnsureSuccessStatusCode();
            var data = (await resp.Content.ReadFromJsonAsync<T>(JsonOpts))!;
            if (data is SessionInfoResponse s && !string.IsNullOrEmpty(s.CsrfToken))
            {
                _csrf = s.CsrfToken;
            }
            return data;
        }

        public async Task<HttpResponseMessage> PostImageMultipartAsync(
            string path,
            byte[] fileBytes,
            string fileName,
            string mediaType,
            bool syntheticConfirmed,
            bool includeCsrf = true,
            (string Key, string Value)? extraField = null)
        {
            using var form = new MultipartFormDataContent();
            var fileContent = new ByteArrayContent(fileBytes);
            fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse(mediaType);
            form.Add(fileContent, "image", fileName);
            form.Add(new StringContent(syntheticConfirmed ? "true" : "false"), "syntheticConfirmed");
            if (extraField is not null)
            {
                form.Add(new StringContent(extraField.Value.Value), extraField.Value.Key);
            }

            using var req = new HttpRequestMessage(HttpMethod.Post, path) { Content = form };
            AttachSessionHeaders(req, includeCsrf);
            var resp = await _http.SendAsync(req);
            CaptureCookies(resp);
            return resp;
        }

        public async Task<HttpResponseMessage> PostProtectMultimodalAsync(
            string? text,
            byte[]? imageBytes,
            string? fileName,
            string? mediaType,
            bool syntheticConfirmed,
            bool includeCsrf = true,
            string? idempotencyKey = null,
            (string Key, string Value)? extraField = null)
        {
            using var form = new MultipartFormDataContent();
            if (text is not null)
            {
                form.Add(new StringContent(text), "text");
            }
            if (imageBytes is not null && fileName is not null && mediaType is not null)
            {
                var fileContent = new ByteArrayContent(imageBytes);
                fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse(mediaType);
                form.Add(fileContent, "image", fileName);
            }
            form.Add(new StringContent(syntheticConfirmed ? "true" : "false"), "syntheticConfirmed");
            if (extraField is not null)
            {
                form.Add(new StringContent(extraField.Value.Value), extraField.Value.Key);
            }

            using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/protect/submit") { Content = form };
            AttachSessionHeaders(req, includeCsrf);
            if (!string.IsNullOrWhiteSpace(idempotencyKey))
            {
                req.Headers.Add("Idempotency-Key", idempotencyKey);
            }
            var resp = await _http.SendAsync(req);
            CaptureCookies(resp);
            return resp;
        }

        private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, bool includeCsrf)
        {
            using var req = new HttpRequestMessage(method, path);
            AttachSessionHeaders(req, includeCsrf);
            if (body is not null)
            {
                req.Content = JsonContent.Create(body, options: JsonOpts);
            }
            var resp = await _http.SendAsync(req);
            CaptureCookies(resp);
            return resp;
        }

        private void AttachSessionHeaders(HttpRequestMessage req, bool includeCsrf)
        {
            if (_cookies.Count > 0)
            {
                req.Headers.Add("Cookie", string.Join("; ", _cookies.Select(kv => $"{kv.Key}={kv.Value}")));
            }
            if (includeCsrf && !string.IsNullOrEmpty(_csrf))
            {
                req.Headers.Add("X-CSRF-Token", _csrf);
            }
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
