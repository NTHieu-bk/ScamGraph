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

        // Grab an imported report ID to verify cross-workspace isolation against Workspace B
        var reportsA = await sessionA.GetJsonAsync<PagedResponse<ReportListItemDto>>("/api/v1/reports?pageSize=20");
        Assert.Equal(15, reportsA.TotalCount);
        var firstReportIdA = reportsA.Items[0].ReportId;

        await sessionB.SwitchRoleAsync("analyst");
        var reportsB = await sessionB.GetJsonAsync<PagedResponse<ReportListItemDto>>("/api/v1/reports");
        Assert.Equal(0, reportsB.TotalCount);

        using var crossReportResp = await sessionB.GetAsync($"/api/v1/reports/{firstReportIdA}");
        Assert.Equal(HttpStatusCode.NotFound, crossReportResp.StatusCode);

        using var crossCandResp = await sessionB.GetAsync($"/api/v1/discovery/candidates/{esimCandidate.Id}");
        Assert.Equal(HttpStatusCode.NotFound, crossCandResp.StatusCode);
    }

    [Fact]
    public async Task M5ImageExtract_Enforces_Validation_Privacy_MetadataStrip_Cap_Flags_And_Secrets()
    {
        using var client = new ProductTestClient(_factory);
        await client.CreateWorkspaceAsync();

        var validPngLarge = CreateHighEntropyPng(240, 240);
        Assert.True(validPngLarge.Length > 65_536, $"Expected > 64 KB test PNG, got {validPngLarge.Length} bytes.");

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
        var validJpeg = CreateValidJpegWithApp1Exif(120, 90);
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
        var validationSvc = _factory.Services.GetRequiredService<InputValidationService>();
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
        var secretMock = _factory.Services.GetRequiredService<DeterministicMockAiServices>();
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
