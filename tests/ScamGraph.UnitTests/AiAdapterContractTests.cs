using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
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
