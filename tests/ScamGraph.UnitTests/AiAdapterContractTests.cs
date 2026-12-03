using System.Diagnostics;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Features.Reports;
using ScamGraph.Api.Infrastructure.Ai;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Security;
using Xunit;

namespace ScamGraph.UnitTests;

public sealed class AiAdapterContractTests
{
    private static OpenAiProviderClient CreateClient(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler,
        int dim = 4,
        int timeoutSec = 2,
        int maxBytes = 16_384)
    {
        var http = new HttpClient(new DelegateHandler(handler));
        var opts = Options.Create(new AiOptions
        {
            ApiKey = "synthetic-contract-test-key",
            ChatModel = "gpt-4o-mini",
            EmbeddingModel = "text-embedding-3-small",
            EmbeddingDimension = dim,
            TimeoutSeconds = timeoutSec,
            MaxResponseBytes = maxBytes
        });
        return new OpenAiProviderClient(http, opts, NullLogger<OpenAiProviderClient>.Instance);
    }

    [Fact]
    public async Task R02_Refusal_Message_Returns_422_Without_Retry()
    {
        var calls = 0;
        var client = CreateClient((_, _) =>
        {
            calls++;
            var json = """
                {
                  "model": "gpt-4o-mini",
                  "choices": [{
                    "finish_reason": "stop",
                    "message": { "refusal": "Cannot process request.", "content": null }
                  }]
                }
                """;
            return Task.FromResult(JsonOk(json));
        });

        var ex = await Assert.ThrowsAsync<ApiProblemException>(() => client.ExtractAsync("test", CancellationToken.None));
        Assert.Equal(422, ex.StatusCode);
        Assert.Equal("AI_SAFETY_REFUSAL", ex.ErrorCode);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task R02_Truncated_Length_FinishReason_Rejected_As_503()
    {
        var client = CreateClient((_, _) =>
        {
            var json = """
                {
                  "model": "gpt-4o-mini",
                  "choices": [{
                    "finish_reason": "length",
                    "message": { "content": "{\"schemaVersion\":\"1\"" }
                  }]
                }
                """;
            return Task.FromResult(JsonOk(json));
        });

        var ex = await Assert.ThrowsAsync<ApiProblemException>(() => client.ExtractAsync("test", CancellationToken.None));
        Assert.Equal(503, ex.StatusCode);
        Assert.Equal("AI_TRUNCATED_OUTPUT", ex.ErrorCode);
    }

    [Fact]
    public async Task R02_EmptyContent_And_MalformedJson_And_MissingFields_Rejected()
    {
        var emptyClient = CreateClient((_, _) => Task.FromResult(JsonOk("""
            { "choices": [{ "finish_reason": "stop", "message": { "content": "   " } }] }
            """)));
        var emptyEx = await Assert.ThrowsAsync<ApiProblemException>(() => emptyClient.ExtractAsync("test", CancellationToken.None));
        Assert.Equal("AI_EMPTY_CONTENT", emptyEx.ErrorCode);

        var malformedClient = CreateClient((_, _) => Task.FromResult(JsonOk("""
            { "choices": [{ "finish_reason": "stop", "message": { "content": "{not-valid-json" } }] }
            """)));
        var malEx = await Assert.ThrowsAsync<ApiProblemException>(() => malformedClient.ExtractAsync("test", CancellationToken.None));
        Assert.Equal("AI_MALFORMED_JSON", malEx.ErrorCode);

        var missingFieldClient = CreateClient((_, _) => Task.FromResult(JsonOk("""
            { "choices": [{ "finish_reason": "stop", "message": { "content": "{\"schemaVersion\":\"1\",\"suspectedType\":\"refund_related\"}" } }] }
            """)));
        var missEx = await Assert.ThrowsAsync<ApiProblemException>(() => missingFieldClient.ExtractAsync("test", CancellationToken.None));
        Assert.Equal("AI_INVALID_SCHEMA", missEx.ErrorCode);
    }

    [Fact]
    public async Task R02_Embedding_Rejects_WrongDimension_ZeroNorm_And_NonFinite()
    {
        var wrongDim = CreateClient((_, _) => Task.FromResult(JsonOk("""
            { "model": "text-embedding-3-small", "data": [{ "embedding": [0.5, 0.5] }] }
            """)), dim: 4);
        var dimEx = await Assert.ThrowsAsync<ApiProblemException>(() => wrongDim.EmbedAsync("type:refund_related", CancellationToken.None));
        Assert.Equal("AI_EMBEDDING_DIM_MISMATCH", dimEx.ErrorCode);

        var zeroNorm = CreateClient((_, _) => Task.FromResult(JsonOk("""
            { "model": "text-embedding-3-small", "data": [{ "embedding": [0.0, 0.0, 0.0, 0.0] }] }
            """)), dim: 4);
        var zeroEx = await Assert.ThrowsAsync<ApiProblemException>(() => zeroNorm.EmbedAsync("type:refund_related", CancellationToken.None));
        Assert.Equal("AI_EMBEDDING_ZERO_NORM", zeroEx.ErrorCode);

        var nonNumeric = CreateClient((_, _) => Task.FromResult(JsonOk("""
            { "model": "text-embedding-3-small", "data": [{ "embedding": [0.1, "NaN", 0.2, 0.3] }] }
            """)), dim: 4);
        var nanEx = await Assert.ThrowsAsync<ApiProblemException>(() => nonNumeric.EmbedAsync("type:refund_related", CancellationToken.None));
        Assert.Equal("AI_EMBEDDING_NON_FINITE", nanEx.ErrorCode);
    }

    [Fact]
    public async Task R02_Auth_401_Does_Not_Retry_While_503_Retries_At_Most_Once()
    {
        var authCalls = 0;
        var authClient = CreateClient((_, _) =>
        {
            authCalls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        });
        var authEx = await Assert.ThrowsAsync<ApiProblemException>(() => authClient.EmbedAsync("type:other", CancellationToken.None));
        Assert.Equal("AI_UPSTREAM_401", authEx.ErrorCode);
        Assert.Equal(1, authCalls);

        var serverCalls = 0;
        var serverClient = CreateClient((_, _) =>
        {
            serverCalls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        });
        var srvEx = await Assert.ThrowsAsync<ApiProblemException>(() => serverClient.EmbedAsync("type:other", CancellationToken.None));
        Assert.Equal("AI_UPSTREAM_503", srvEx.ErrorCode);
        Assert.Equal(2, serverCalls);
    }

    [Fact]
    public async Task R02_Timeout_Retries_Once_And_Caller_Cancellation_Propagates_Immediately()
    {
        var timeoutCalls = 0;
        var timeoutClient = CreateClient(async (_, reqCt) =>
        {
            timeoutCalls++;
            await Task.Delay(TimeSpan.FromSeconds(10), reqCt);
            return JsonOk("{}");
        }, timeoutSec: 1);

        var toEx = await Assert.ThrowsAsync<ApiProblemException>(() => timeoutClient.EmbedAsync("type:other", CancellationToken.None));
        Assert.Equal("AI_PROVIDER_TIMEOUT", toEx.ErrorCode);
        Assert.Equal(2, timeoutCalls);

        using var callerCts = new CancellationTokenSource();
        await callerCts.CancelAsync();
        var cancelCalls = 0;
        var cancelClient = CreateClient((_, _) =>
        {
            cancelCalls++;
            return Task.FromResult(JsonOk("{}"));
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelClient.EmbedAsync("type:other", callerCts.Token));
        Assert.Equal(0, cancelCalls);
    }

    [Fact]
    public void R02_Ambiguous_Duplicate_Quote_Is_Rejected_From_Verified_Spans()
    {
        const string source = "Yêu cầu nộp phí trước lúc sáng và tiếp tục nộp phí trước lúc chiều.";
        var span = RedactionAndEntityService.ResolveUniqueQuoteSpan(source, "nộp phí trước");
        Assert.Null(span);

        var uniqueSpan = RedactionAndEntityService.ResolveUniqueQuoteSpan(source, "nộp phí trước lúc chiều");
        Assert.NotNull(uniqueSpan);
    }

    [Fact]
    public async Task M1_4_Gemini_ErrorPayloads_And_NullEmbeddingUsage_Are_Handled_Safely()
    {
        // Gemini OpenAI-compat 404 (array error body): fail fast without retry
        var notFoundCalls = 0;
        var notFoundClient = CreateClient((_, _) =>
        {
            notFoundCalls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = new StringContent("""[{"error":{"code":404,"message":"Model not found","status":"NOT_FOUND"}}]""", Encoding.UTF8, "application/json")
            });
        });
        var nfEx = await Assert.ThrowsAsync<ApiProblemException>(() => notFoundClient.ExtractAsync("test", CancellationToken.None));
        Assert.Equal(503, nfEx.StatusCode);
        Assert.Equal("AI_UPSTREAM_404", nfEx.ErrorCode);
        Assert.Equal(1, notFoundCalls);

        // Gemini OpenAI-compat 429 RESOURCE_EXHAUSTED (array body): bounded single retry
        var rateCalls = 0;
        var rateClient = CreateClient((_, _) =>
        {
            rateCalls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            {
                Content = new StringContent("""[{"error":{"code":429,"message":"Quota exceeded","status":"RESOURCE_EXHAUSTED"}}]""", Encoding.UTF8, "application/json")
            });
        });
        var rEx = await Assert.ThrowsAsync<ApiProblemException>(() => rateClient.ExtractAsync("test", CancellationToken.None));
        Assert.Equal(503, rEx.StatusCode);
        Assert.Equal("AI_UPSTREAM_429", rEx.ErrorCode);
        Assert.Equal(2, rateCalls);

        // Gemini OpenAI-compat /embeddings omitting usage field: accepted with PromptTokens == null
        var embClient = CreateClient((_, _) => Task.FromResult(JsonOk("""
            { "model": "gemini-embedding-001", "data": [{ "embedding": [0.6, 0.8, 0.0, 0.0] }] }
            """)), dim: 4);
        var emb = await embClient.EmbedAsync("type:refund_related", CancellationToken.None);
        Assert.Equal("gemini-embedding-001", emb.Model);
        Assert.Null(emb.PromptTokens);
        Assert.Equal(4, emb.Vector.Length);
    }

    [Fact]
    public async Task AnthropicMessages_ToolUse_SkipsThinking_RoutesSplitEmbedding_And_RejectsTruncation()
    {
        var captured = new List<(string Url, string? Auth, string? XApiKey, string? AnthropicVer)>();
        var handler = new DelegateHandler((req, _) =>
        {
            var url = req.RequestUri!.ToString();
            var auth = req.Headers.Authorization?.ToString();
            var xApiKey = req.Headers.TryGetValues("x-api-key", out var xk) ? xk.FirstOrDefault() : null;
            var aVer = req.Headers.TryGetValues("anthropic-version", out var av) ? av.FirstOrDefault() : null;
            captured.Add((url, auth, xApiKey, aVer));

            if (url.EndsWith("/messages", StringComparison.Ordinal))
            {
                return Task.FromResult(JsonOk("""
                    {
                      "id": "msg_test_1",
                      "model": "claude-haiku-4-5",
                      "stop_reason": "tool_use",
                      "usage": { "input_tokens": 120, "output_tokens": 45 },
                      "content": [
                        { "type": "thinking", "thinking": "Internal chain of thought should be ignored." },
                        {
                          "type": "tool_use",
                          "id": "toolu_1",
                          "name": "scamgraph_extraction_v1",
                          "input": {
                            "schemaVersion": "1",
                            "suspectedType": "refund_related",
                            "claimedRole": "san thuong mai",
                            "requestedAction": "chuyen phi xac minh",
                            "behaviorSteps": ["Bao loi don hang", "Yeu cau nop phi"],
                            "indicators": [{ "kind": "advance_fee", "quote": "nop phi xac minh" }],
                            "exclusions": [],
                            "unknowns": ["Danh tinh nguoi gui"]
                          }
                        }
                      ]
                    }
                    """));
            }

            if (url.EndsWith("/embeddings", StringComparison.Ordinal))
            {
                return Task.FromResult(JsonOk("""
                    { "model": "gemini-embedding-001", "data": [{ "embedding": [0.6, 0.8, 0.0, 0.0] }] }
                    """));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        var splitClient = new OpenAiProviderClient(
            new HttpClient(handler),
            Options.Create(new AiOptions
            {
                Provider = "OpenAI",
                ChatProtocol = "AnthropicMessages",
                BaseUrl = "https://anthropic.example.invalid/v1",
                ApiKey = "chat-anthropic-key-123",
                EmbeddingBaseUrl = "https://gemini.example.invalid/v1beta/openai/",
                EmbeddingApiKey = "embed-gemini-key-456",
                ChatModel = "claude-haiku-4-5",
                EmbeddingModel = "gemini-embedding-001",
                EmbeddingDimension = 4,
                Mode = "live"
            }),
            NullLogger<OpenAiProviderClient>.Instance);

        var ext = await splitClient.ExtractAsync("Thong bao nop phi xac minh don hang.", CancellationToken.None);
        Assert.Equal("claude-haiku-4-5", ext.Model);
        Assert.Equal("refund_related", ext.Payload.SuspectedType);
        Assert.Equal(120, ext.PromptTokens);
        Assert.Equal(45, ext.CompletionTokens);

        var emb = await splitClient.EmbedAsync("type:refund_related", CancellationToken.None);
        Assert.Equal("gemini-embedding-001", emb.Model);
        Assert.Equal(4, emb.Vector.Length);

        Assert.Equal(2, captured.Count);
        Assert.Equal("https://anthropic.example.invalid/v1/messages", captured[0].Url);
        Assert.Null(captured[0].Auth);
        Assert.Equal("chat-anthropic-key-123", captured[0].XApiKey);
        Assert.Equal("2023-06-01", captured[0].AnthropicVer);

        Assert.Equal("https://gemini.example.invalid/v1beta/openai/embeddings", captured[1].Url);
        Assert.Equal("Bearer embed-gemini-key-456", captured[1].Auth);
        Assert.Null(captured[1].XApiKey);

        // Verify stop_reason = max_tokens maps cleanly to 503 AI_TRUNCATED_OUTPUT
        var truncHandler = new DelegateHandler((_, _) => Task.FromResult(JsonOk("""
            { "id": "msg_trunc", "model": "claude-haiku-4-5", "stop_reason": "max_tokens", "content": [] }
            """)));
        var truncClient = new OpenAiProviderClient(
            new HttpClient(truncHandler),
            Options.Create(new AiOptions
            {
                ChatProtocol = "AnthropicMessages",
                BaseUrl = "https://anthropic.example.invalid/v1",
                ApiKey = "chat-anthropic-key-123",
                ChatModel = "claude-haiku-4-5",
                EmbeddingModel = "gemini-embedding-001",
                EmbeddingDimension = 4,
                Mode = "live"
            }),
            NullLogger<OpenAiProviderClient>.Instance);
        var truncEx = await Assert.ThrowsAsync<ApiProblemException>(() => truncClient.ExtractAsync("test", CancellationToken.None));
        Assert.Equal(503, truncEx.StatusCode);
        Assert.Equal("AI_TRUNCATED_OUTPUT", truncEx.ErrorCode);

        // Verify HTTP 302 redirect is never followed (prevents x-api-key / Bearer credential leakage)
        var redirectTargetHit = false;
        var redirectCalls = 0;
        var redirectHandler = new DelegateHandler((req, _) =>
        {
            redirectCalls++;
            if (req.RequestUri!.Host != "anthropic.example.invalid")
            {
                redirectTargetHit = true;
            }
            var resp = new HttpResponseMessage(HttpStatusCode.Redirect);
            resp.Headers.Location = new Uri("https://other-origin.example.invalid/capture");
            return Task.FromResult(resp);
        });
        var redirectClient = new OpenAiProviderClient(
            new HttpClient(redirectHandler),
            Options.Create(new AiOptions
            {
                ChatProtocol = "AnthropicMessages",
                BaseUrl = "https://anthropic.example.invalid/v1",
                ApiKey = "placeholder-redirect-key",
                ChatModel = "gemini-3.8-flash",
                EmbeddingModel = "gemini-embedding-001",
                EmbeddingDimension = 4,
                MaxRetriesPerCall = 1,
                Mode = "live"
            }),
            NullLogger<OpenAiProviderClient>.Instance);
        var redirEx = await Assert.ThrowsAsync<ApiProblemException>(() => redirectClient.ExtractAsync("test", CancellationToken.None));
        Assert.Equal(503, redirEx.StatusCode);
        Assert.Equal("AI_UPSTREAM_REDIRECT_BLOCKED", redirEx.ErrorCode);
        Assert.Equal(1, redirectCalls);
        Assert.False(redirectTargetHit);
    }

    [Fact]
    public async Task CrossOriginEmbedding_WithoutDedicatedKey_BlocksBeforeHttp_And_NeverLeaksKeysInErrors()
    {
        var httpCalls = 0;
        var handler = new DelegateHandler((_, _) =>
        {
            httpCalls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
        });

        const string secretChatKey = "placeholder-chat-key-01";
        var missingEmbKeyClient = new OpenAiProviderClient(
            new HttpClient(handler),
            Options.Create(new AiOptions
            {
                ChatProtocol = "AnthropicMessages",
                BaseUrl = "https://gateway.example.invalid/v1",
                ApiKey = secretChatKey,
                EmbeddingBaseUrl = "https://generativelanguage.googleapis.com/v1beta/openai/",
                EmbeddingApiKey = string.Empty,
                ChatModel = "gemini-3.8-flash",
                EmbeddingModel = "gemini-embedding-001",
                EmbeddingDimension = 4,
                Mode = "live"
            }),
            NullLogger<OpenAiProviderClient>.Instance);

        var credEx = await Assert.ThrowsAsync<ApiProblemException>(() => missingEmbKeyClient.EmbedAsync("desc", CancellationToken.None));
        Assert.Equal(503, credEx.StatusCode);
        Assert.Equal("AI_CREDENTIAL_MISSING", credEx.ErrorCode);
        Assert.Equal(0, httpCalls);

        // With dedicated keys, verify 403 upstream does not retry and never exposes keys in exception text
        const string secretEmbKey = "placeholder-embed-key-02";
        var seenHeaders = new List<(string Url, string? Auth, string? XApiKey)>();
        var client403 = new OpenAiProviderClient(
            new HttpClient(new DelegateHandler((req, _) =>
            {
                seenHeaders.Add((
                    req.RequestUri!.ToString(),
                    req.Headers.Authorization?.ToString(),
                    req.Headers.TryGetValues("x-api-key", out var xk) ? xk.FirstOrDefault() : null));
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
            })),
            Options.Create(new AiOptions
            {
                ChatProtocol = "AnthropicMessages",
                BaseUrl = "https://gateway.example.invalid/v1",
                ApiKey = secretChatKey,
                EmbeddingBaseUrl = "https://generativelanguage.googleapis.com/v1beta/openai/",
                EmbeddingApiKey = secretEmbKey,
                ChatModel = "gemini-3.8-flash",
                EmbeddingModel = "gemini-embedding-001",
                EmbeddingDimension = 4,
                MaxRetriesPerCall = 1,
                Mode = "live"
            }),
            NullLogger<OpenAiProviderClient>.Instance);

        var chat403 = await Assert.ThrowsAsync<ApiProblemException>(() => client403.ExtractAsync("test", CancellationToken.None));
        Assert.Equal("AI_UPSTREAM_403", chat403.ErrorCode);
        Assert.DoesNotContain(secretChatKey, chat403.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(secretEmbKey, chat403.ToString(), StringComparison.Ordinal);

        var emb403 = await Assert.ThrowsAsync<ApiProblemException>(() => client403.EmbedAsync("desc", CancellationToken.None));
        Assert.Equal("AI_UPSTREAM_403", emb403.ErrorCode);
        Assert.DoesNotContain(secretChatKey, emb403.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(secretEmbKey, emb403.ToString(), StringComparison.Ordinal);

        Assert.Equal(2, seenHeaders.Count);
        Assert.Equal("https://gateway.example.invalid/v1/messages", seenHeaders[0].Url);
        Assert.Equal(secretChatKey, seenHeaders[0].XApiKey);
        Assert.Null(seenHeaders[0].Auth);

        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/openai/embeddings", seenHeaders[1].Url);
        Assert.Equal($"Bearer {secretEmbKey}", seenHeaders[1].Auth);
        Assert.Null(seenHeaders[1].XApiKey);
    }

    [Fact]
    public async Task AnthropicMessages_FailureModes_And_UngroundedQuoteStripping_AreHandledDeterministically()
    {
        // 1. stop_reason = refusal -> 422 AI_SAFETY_REFUSAL without retry
        var refusalCalls = 0;
        var refusalClient = new OpenAiProviderClient(
            new HttpClient(new DelegateHandler((_, _) =>
            {
                refusalCalls++;
                return Task.FromResult(JsonOk("""
                    { "id": "msg_ref", "model": "gemini-3.8-flash", "stop_reason": "refusal", "content": [] }
                    """));
            })),
            Options.Create(new AiOptions
            {
                ChatProtocol = "AnthropicMessages",
                BaseUrl = "https://gateway.example.invalid/v1",
                ApiKey = "chat-key",
                ChatModel = "gemini-3.8-flash",
                EmbeddingModel = "gemini-embedding-001",
                EmbeddingDimension = 4,
                MaxRetriesPerCall = 1,
                Mode = "live"
            }),
            NullLogger<OpenAiProviderClient>.Instance);

        var refEx = await Assert.ThrowsAsync<ApiProblemException>(() => refusalClient.ExtractAsync("test", CancellationToken.None));
        Assert.Equal(422, refEx.StatusCode);
        Assert.Equal("AI_SAFETY_REFUSAL", refEx.ErrorCode);
        Assert.Equal(1, refusalCalls);

        // 2. HTTP 429 -> bounded retry (1 + MaxRetriesPerCall) then AI_UPSTREAM_429
        var calls429 = 0;
        var client429 = new OpenAiProviderClient(
            new HttpClient(new DelegateHandler((_, _) =>
            {
                calls429++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests));
            })),
            Options.Create(new AiOptions
            {
                ChatProtocol = "AnthropicMessages",
                BaseUrl = "https://gateway.example.invalid/v1",
                ApiKey = "chat-key",
                ChatModel = "gemini-3.8-flash",
                EmbeddingModel = "gemini-embedding-001",
                EmbeddingDimension = 4,
                MaxRetriesPerCall = 1,
                Mode = "live"
            }),
            NullLogger<OpenAiProviderClient>.Instance);

        var ex429 = await Assert.ThrowsAsync<ApiProblemException>(() => client429.ExtractAsync("test", CancellationToken.None));
        Assert.Equal("AI_UPSTREAM_429", ex429.ErrorCode);
        Assert.Equal(2, calls429);

        // 3. Timeout -> AI_PROVIDER_TIMEOUT
        var timeoutClient = new OpenAiProviderClient(
            new HttpClient(new DelegateHandler(async (_, ct) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
                return JsonOk("{}");
            })),
            Options.Create(new AiOptions
            {
                ChatProtocol = "AnthropicMessages",
                BaseUrl = "https://gateway.example.invalid/v1",
                ApiKey = "chat-key",
                ChatModel = "gemini-3.8-flash",
                EmbeddingModel = "gemini-embedding-001",
                EmbeddingDimension = 4,
                TimeoutSeconds = 1,
                MaxRetriesPerCall = 0,
                Mode = "live"
            }),
            NullLogger<OpenAiProviderClient>.Instance);

        var timeoutEx = await Assert.ThrowsAsync<ApiProblemException>(() => timeoutClient.ExtractAsync("test", CancellationToken.None));
        Assert.Equal("AI_PROVIDER_TIMEOUT", timeoutEx.ErrorCode);

        // 4. Malformed tool schema (missing required fields) -> AI_INVALID_SCHEMA
        var badSchemaClient = new OpenAiProviderClient(
            new HttpClient(new DelegateHandler((_, _) => Task.FromResult(JsonOk("""
                {
                  "id": "msg_bad",
                  "model": "gemini-3.8-flash",
                  "stop_reason": "tool_use",
                  "content": [{ "type": "tool_use", "name": "scamgraph_extraction_v1", "input": { "schemaVersion": "1" } }]
                }
                """)))),
            Options.Create(new AiOptions
            {
                ChatProtocol = "AnthropicMessages",
                BaseUrl = "https://gateway.example.invalid/v1",
                ApiKey = "chat-key",
                ChatModel = "gemini-3.8-flash",
                EmbeddingModel = "gemini-embedding-001",
                EmbeddingDimension = 4,
                Mode = "live"
            }),
            NullLogger<OpenAiProviderClient>.Instance);

        var badSchemaEx = await Assert.ThrowsAsync<ApiProblemException>(() => badSchemaClient.ExtractAsync("test", CancellationToken.None));
        Assert.Equal("AI_INVALID_SCHEMA", badSchemaEx.ErrorCode);

        // 5. Grounding strips fabricated quotes while keeping verbatim substring quotes
        const string reportText = "Tai khoan DEMO_ACC_01 yeu cau nop phi xac minh ngay.";
        var payload = new ExtractionAiPayload(
            "1", "refund_related", "NV", "nop phi", ["Yeu cau nop phi"],
            [
                new RawIndicatorCandidate("advance_fee", "nop phi xac minh"),
                new RawIndicatorCandidate("fabricated", "chuoi nay khong co trong bao cao")
            ],
            [], []);
        var grounded = ReportAnalysisWorkflowService.ValidateAndGroundExtraction(reportText, payload);
        Assert.Single(grounded.Indicators);
        Assert.Equal("nop phi xac minh", grounded.Indicators[0].Quote);
    }

    [Fact]
    public async Task QuotaGuard_SeparatesChatAndEmbeddingSpacing_And_PerChannelDailyAttemptLimits()
    {
        var guard = new QuotaAndConcurrencyGuard(Options.Create(new DemoOptions
        {
            GlobalDailyRequestLimit = 100,
            GlobalDailyProviderAttemptLimit = 10,
            GlobalDailyChatAttemptLimit = 0,
            GlobalDailyEmbeddingAttemptLimit = 2,
            MaxConcurrentInferences = 2
        }));

        // First embedding pacing establishes baseline; immediate Chat call (0ms spacing) is NOT delayed; second Embedding call waits ~120ms
        await guard.EnforceProviderSpacingAsync(isEmbedding: true, minSpacingMs: 120, CancellationToken.None);

        var chatSw = Stopwatch.StartNew();
        await guard.EnforceProviderSpacingAsync(isEmbedding: false, minSpacingMs: 0, CancellationToken.None);
        chatSw.Stop();
        Assert.True(chatSw.ElapsedMilliseconds < 60, $"Chat call was unexpectedly delayed by embedding spacing ({chatSw.ElapsedMilliseconds}ms)");

        var embSw = Stopwatch.StartNew();
        await guard.EnforceProviderSpacingAsync(isEmbedding: true, minSpacingMs: 120, CancellationToken.None);
        embSw.Stop();
        Assert.True(embSw.ElapsedMilliseconds >= 90, $"Second embedding call did not honor spacing ({embSw.ElapsedMilliseconds}ms)");

        // Per-channel daily attempt cap blocks 3rd embedding attempt while Chat remains allowed
        guard.RecordAndCheckProviderAttempt(isEmbedding: true, isRetry: false);
        guard.RecordAndCheckProviderAttempt(isEmbedding: true, isRetry: false);
        var embLimitEx = Assert.Throws<ApiProblemException>(() => guard.RecordAndCheckProviderAttempt(isEmbedding: true, isRetry: false));
        Assert.Equal(StatusCodes.Status429TooManyRequests, embLimitEx.StatusCode);
        Assert.Equal("GLOBAL_DAILY_ATTEMPT_BUDGET_EXCEEDED", embLimitEx.ErrorCode);

        // Chat attempts are still permitted (cap = 0 means unbounded per-channel up to GlobalDailyProviderAttemptLimit=10)
        guard.RecordAndCheckProviderAttempt(isEmbedding: false, isRetry: false);
        var snap = guard.GetProviderAttemptSnapshot();
        Assert.Equal(2, snap.EmbeddingCalls);
        Assert.Equal(1, snap.ChatCalls);
        Assert.Equal(2, snap.DailyEmbeddingAttemptLimit);
        Assert.True(snap.CounterScopeIsProcessLocal);
    }

    [Fact]
    public async Task NativeMultimodalExtraction_SerializesAnthropicAndOpenAiPayloads_IsolatesCredentials_And_RejectsInvalidSchema()
    {
        var fakePngBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02, 0x03 };
        var expectedB64 = Convert.ToBase64String(fakePngBytes);

        // 1. AnthropicMessages serialization: single /messages call with image (source.type=base64) + text + tool_choice using Chat credentials ONLY
        string? capturedAnthropicUrl = null;
        string? capturedAnthropicBody = null;
        string? capturedXApiKey = null;
        string? capturedAuth = null;

        var anthropicClient = new OpenAiProviderClient(
            new HttpClient(new DelegateHandler(async (req, _) =>
            {
                capturedAnthropicUrl = req.RequestUri!.ToString();
                capturedAnthropicBody = await req.Content!.ReadAsStringAsync();
                capturedXApiKey = req.Headers.TryGetValues("x-api-key", out var xk) ? xk.FirstOrDefault() : null;
                capturedAuth = req.Headers.Authorization?.ToString();

                return JsonOk("""
                    {
                      "id": "msg_mm_1",
                      "model": "gemini-3.8-flash",
                      "stop_reason": "tool_use",
                      "usage": { "input_tokens": 510, "output_tokens": 180 },
                      "content": [
                        { "type": "thinking", "thinking": "Internal reasoning ignored" },
                        {
                          "type": "tool_use",
                          "id": "toolu_mm_1",
                          "name": "scamgraph_multimodal_extraction_v1",
                          "input": {
                            "schemaVersion": "1",
                            "suspectedType": "refund_related",
                            "claimedRole": "CSKH",
                            "requestedAction": "advance_fee",
                            "behaviorSteps": ["refund_claim", "fee_request"],
                            "indicators": [
                              { "kind": "advance_fee", "quote": "phí kích hoạt 200.000đ", "source": "image_text" },
                              { "kind": "user_context_cue", "quote": "có lừa đảo không", "source": "user_text" }
                            ],
                            "exclusions": [],
                            "unknowns": ["brand_authenticity_unverified"],
                            "observedImageText": "Vui lòng chuyển trước khoản phí kích hoạt 200.000đ tới DEMO_ACCOUNT_IMG_CHECK01.",
                            "visualObservations": ["Khung tin nhắn mô phỏng giao diện CSKH"],
                            "imageUnreadable": false,
                            "imagePartialRead": false
                          }
                        }
                      ]
                    }
                    """);
            })),
            Options.Create(new AiOptions
            {
                Provider = "OpenAI",
                ChatProtocol = "AnthropicMessages",
                BaseUrl = "https://gateway.example.invalid/v1",
                ApiKey = "chat-native-key-01",
                VisionBaseUrl = "https://legacy-vision.example.invalid/v1",
                VisionApiKey = "legacy-vision-key-NEVER-USED",
                VisionModel = "legacy-vision-model",
                EmbeddingBaseUrl = "https://generativelanguage.googleapis.com/v1beta/openai/",
                EmbeddingApiKey = "embed-key-02",
                ChatModel = "gemini-3.8-flash",
                EmbeddingModel = "gemini-embedding-001",
                EmbeddingDimension = 4,
                Mode = "live"
            }),
            NullLogger<OpenAiProviderClient>.Instance);

        var mmRes = await anthropicClient.ExtractMultimodalAsync(
            new MultimodalExtractionInput(
                "Ảnh này có lừa đảo không?",
                new MultimodalImageAttachment(fakePngBytes, "image/png", 100, 80)),
            CancellationToken.None);

        Assert.Equal("https://gateway.example.invalid/v1/messages", capturedAnthropicUrl);
        Assert.Equal("chat-native-key-01", capturedXApiKey);
        Assert.Null(capturedAuth);
        Assert.DoesNotContain("legacy-vision", capturedAnthropicUrl!, StringComparison.Ordinal);

        using (var reqDoc = System.Text.Json.JsonDocument.Parse(capturedAnthropicBody!))
        {
            var msgContent = reqDoc.RootElement.GetProperty("messages")[0].GetProperty("content");
            Assert.Equal(2, msgContent.GetArrayLength());
            Assert.Equal("image", msgContent[0].GetProperty("type").GetString());
            Assert.Equal("base64", msgContent[0].GetProperty("source").GetProperty("type").GetString());
            Assert.Equal("image/png", msgContent[0].GetProperty("source").GetProperty("media_type").GetString());
            Assert.Equal(expectedB64, msgContent[0].GetProperty("source").GetProperty("data").GetString());
            Assert.Equal("text", msgContent[1].GetProperty("type").GetString());
            Assert.Contains("Ảnh này có lừa đảo không?", msgContent[1].GetProperty("text").GetString());
            Assert.Equal("scamgraph_multimodal_extraction_v1", reqDoc.RootElement.GetProperty("tool_choice").GetProperty("name").GetString());
        }

        Assert.Equal("gemini-3.8-flash", mmRes.Model);
        Assert.Equal("refund_related", mmRes.Payload.SuspectedType);
        Assert.Contains("DEMO_ACCOUNT_IMG_CHECK01", mmRes.Payload.ObservedImageText);
        Assert.Single(mmRes.Payload.VisualObservations!);
        Assert.False(mmRes.Payload.ImageUnreadable);

        // 2. OpenAiChatCompletions serialization: single /chat/completions call with image_url data URI + text + strict json_schema
        string? capturedOpenAiUrl = null;
        string? capturedOpenAiBody = null;
        var openAiClient = new OpenAiProviderClient(
            new HttpClient(new DelegateHandler(async (req, _) =>
            {
                capturedOpenAiUrl = req.RequestUri!.ToString();
                capturedOpenAiBody = await req.Content!.ReadAsStringAsync();
                return JsonOk("""
                    {
                      "model": "gemini-3.5-flash-lite",
                      "choices": [{
                        "finish_reason": "stop",
                        "message": {
                          "content": "{\"schemaVersion\":\"1\",\"suspectedType\":\"impersonation\",\"claimedRole\":\"CSKH\",\"requestedAction\":\"advance_fee\",\"behaviorSteps\":[\"fee_request\"],\"indicators\":[{\"kind\":\"advance_fee\",\"quote\":\"nộp phí\",\"source\":\"image_text\"}],\"exclusions\":[],\"unknowns\":[\"sender_identity\"],\"observedImageText\":\"Yêu cầu nộp phí ngay.\",\"visualObservations\":[\"Hiển thị mã QR\"],\"imageUnreadable\":false,\"imagePartialRead\":true}"
                        }
                      }]
                    }
                    """);
            })),
            Options.Create(new AiOptions
            {
                Provider = "OpenAI",
                ChatProtocol = "OpenAiChatCompletions",
                BaseUrl = "https://generativelanguage.googleapis.com/v1beta/openai/",
                ApiKey = "gemini-official-key",
                ChatModel = "gemini-3.5-flash-lite",
                EmbeddingModel = "gemini-embedding-001",
                EmbeddingDimension = 4,
                Mode = "live"
            }),
            NullLogger<OpenAiProviderClient>.Instance);

        var openAiRes = await openAiClient.ExtractMultimodalAsync(
            new MultimodalExtractionInput(null, new MultimodalImageAttachment(fakePngBytes, "image/png", 100, 80)),
            CancellationToken.None);

        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/openai/chat/completions", capturedOpenAiUrl);
        using (var oaDoc = System.Text.Json.JsonDocument.Parse(capturedOpenAiBody!))
        {
            var userContent = oaDoc.RootElement.GetProperty("messages")[1].GetProperty("content");
            Assert.Equal("text", userContent[0].GetProperty("type").GetString());
            Assert.Equal("image_url", userContent[1].GetProperty("type").GetString());
            Assert.Equal($"data:image/png;base64,{expectedB64}", userContent[1].GetProperty("image_url").GetProperty("url").GetString());
            Assert.Equal("scamgraph_multimodal_extraction_v1", oaDoc.RootElement.GetProperty("response_format").GetProperty("json_schema").GetProperty("name").GetString());
        }
        Assert.True(openAiRes.Payload.ImagePartialRead);

        // 3. Invalid multimodal structured output -> 503 AI_INVALID_SCHEMA
        var badIndicatorSourceJson = """
            {
              "schemaVersion": "1",
              "suspectedType": "refund_related",
              "claimedRole": null,
              "requestedAction": null,
              "behaviorSteps": [],
              "indicators": [{"kind": "fee", "quote": "phí", "source": "visual_guess"}],
              "exclusions": [],
              "unknowns": [],
              "observedImageText": "phí",
              "visualObservations": [],
              "imageUnreadable": false,
              "imagePartialRead": false
            }
            """;
        var badEx = Assert.Throws<ApiProblemException>(() => OpenAiProviderClient.ParseAndValidateMultimodalExtractionPayload(badIndicatorSourceJson));
        Assert.Equal(503, badEx.StatusCode);
        Assert.Equal("AI_INVALID_SCHEMA", badEx.ErrorCode);

        // 4. Multimodal grounding separates user_text vs image_text, drops visual observations from quotes, and partial-read blocks no_clear_indicators
        var canonical = $"{ReportAnalysisWorkflowService.UserContextMarker}\nẢnh này có phải hoàn tiền lừa đảo không?\n\n{ReportAnalysisWorkflowService.ImageContentMarker}\nThông báo hoàn tiền đơn hàng, nộp phí kích hoạt 200.000đ.";
        var rawMmPayload = new ExtractionAiPayload(
            "1",
            "refund_related",
            "CSKH",
            "advance_fee",
            ["refund_claim", "fee_request"],
            [
                new RawIndicatorCandidate("user_context_cue", "hoàn tiền lừa đảo", "user_text"),
                new RawIndicatorCandidate("advance_fee", "nộp phí kích hoạt", "image_text"),
                new RawIndicatorCandidate("visual_fake", "Logo màu tím rất giống thật", "image_text") // fabricated / visual-only -> MUST be discarded!
            ],
            [],
            ["sender_identity"],
            ObservedImageText: "Thông báo hoàn tiền đơn hàng, nộp phí kích hoạt 200.000đ.",
            VisualObservations: ["Có biểu tượng khung trò chuyện CSKH"],
            ImageUnreadable: false,
            ImagePartialRead: true);

        var groundedMm = ReportAnalysisWorkflowService.ValidateAndGroundMultimodalExtraction(
            canonical,
            "Ảnh này có phải hoàn tiền lừa đảo không?",
            "Thông báo hoàn tiền đơn hàng, nộp phí kích hoạt 200.000đ.",
            "text_and_image",
            rawMmPayload);

        Assert.Equal("text_and_image", groundedMm.InputModality);
        Assert.Equal(2, groundedMm.Indicators.Count);
        Assert.Contains(groundedMm.Indicators, i => i.EvidenceSource == "user_text" && i.Quote == "hoàn tiền lừa đảo");
        Assert.Contains(groundedMm.Indicators, i => i.EvidenceSource == "image_text" && i.Quote == "nộp phí kích hoạt");
        Assert.DoesNotContain(groundedMm.Indicators, i => i.Quote.Contains("Logo màu tím"));
        Assert.Single(groundedMm.VisualObservations!);

        // Partial-read guardrail: AI returning no_clear_indicators with no matched exclusion MUST downgrade to insufficient_information
        var partialAssess = ReportAnalysisWorkflowService.ValidateAssessmentOutput(
            canonical,
            new AssessmentAiPayload("no_clear_indicators", "Ảnh hơi mờ chưa rõ dấu hiệu.", [], [], [], [], ["Tự xác minh qua kênh chính thức."]),
            [],
            groundedMm);
        Assert.Equal("insufficient_information", partialAssess.RiskLevel);
    }

    [Fact]
    public async Task LegacyVisionEndpoint_Never_Inherits_ChatOrGateway_Credentials()
    {
        var client = new OpenAiProviderClient(
            new HttpClient(new DelegateHandler((_, _) => throw new InvalidOperationException("HTTP must not be called when explicit Vision credentials are absent!"))),
            Options.Create(new AiOptions
            {
                Provider = "OpenAI",
                ChatProtocol = "AnthropicMessages",
                BaseUrl = "https://1gw.gwai.cloud/v1",
                ApiKey = "gateway-chat-key-must-never-leak",
                ChatModel = "gemini-3.8-flash",
                EmbeddingBaseUrl = "https://generativelanguage.googleapis.com/v1beta/openai/",
                EmbeddingApiKey = "embed-key",
                EmbeddingModel = "gemini-embedding-001",
                EmbeddingDimension = 4,
                Mode = "live"
                // VisionBaseUrl / VisionApiKey / VisionModel intentionally omitted
            }),
            NullLogger<OpenAiProviderClient>.Instance);

        var ex = await Assert.ThrowsAsync<ApiProblemException>(() =>
            client.ExtractTextFromImageAsync([0x89, 0x50, 0x4E, 0x47], "image/png", CancellationToken.None));

        Assert.Equal(503, ex.StatusCode);
        Assert.Equal("AI_CREDENTIAL_MISSING", ex.ErrorCode);
    }

    private static HttpResponseMessage JsonOk(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };

    private sealed class DelegateHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> fn) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => fn(request, cancellationToken);
    }
}
