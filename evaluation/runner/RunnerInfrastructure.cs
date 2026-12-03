using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Infrastructure.Ai;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;
using ScamGraph.Api.Infrastructure.Security;

namespace ScamGraph.EvalRunner;

public sealed record FrozenConfigSnapshot(
    string Provider,
    string BaseUrl,
    string ChatModel,
    string EmbeddingModel,
    int EmbeddingDimension,
    string PromptVersion,
    string DescriptorVersion,
    int TopK,
    double MinimumSimilarity,
    string ChatProtocol = "OpenAiChatCompletions",
    string EmbeddingBaseUrl = "",
    bool ModelIdentityUnverifiedViaGateway = false,
    int AnthropicMaxTokens = 4096,
    int TimeoutSeconds = 60,
    int MaxRetries = 1,
    int MinChatSpacingMs = 0,
    int MinEmbeddingSpacingMs = 0,
    double DiscoveryIntraClusterThreshold = 0.78,
    double DiscoveryCoverageThreshold = 0.65);

public sealed record CachedSupportReport(
    ExtractionSchemaDto Extraction,
    float[] Vector,
    int? EmbeddingTokens);

public sealed record CachedSupportCard(
    float[] Vector,
    int? EmbeddingTokens);

public sealed class SetupCheckpointState
{
    public int SetupChatHttpCalls { get; set; }
    public int SetupChatRetries { get; set; }
    public int SetupEmbedHttpCalls { get; set; }
    public int SetupEmbedRetries { get; set; }
    public Dictionary<string, CachedSupportReport> SupportReports { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, CachedSupportCard> SupportCards { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, SharedPipelineStageResult> SharedPairedStages { get; set; } = new(StringComparer.Ordinal);
}

public sealed record PersistedOutcomeRecord(
    string Baseline,
    string ReportId,
    string PredictedRisk,
    List<string> Top5Patterns,
    int EmittedQuotes,
    int GroundedQuotes,
    long LatencyMs,
    long? AssessmentOnlyLatencyMs,
    int PromptTokens,
    int CompletionTokens,
    int EmbeddingTokens,
    bool EmbeddingUsageReported,
    int ProviderCalls,
    int ActualProviderHttpCalls,
    int RetryCalls,
    bool Failed,
    string? ErrorCode)
{
    public static PersistedOutcomeRecord FromOutcome(SingleEvalOutcome o) => new(
        o.Baseline, o.Record.Id, o.PredictedRisk, o.Top5Patterns,
        o.TotalQuotesEmitted, o.GroundedQuotesVerified, o.LatencyMs, o.AssessmentOnlyLatencyMs,
        o.PromptTokens, o.CompletionTokens, o.EmbeddingTokens, o.EmbeddingUsageReported,
        o.ProviderCalls, o.ActualProviderHttpCalls, o.RetryCalls, o.Failed, o.ErrorCode);
}

public sealed record SharedPipelineStageResult(
    ExtractionSchemaDto ValidatedExtraction,
    float[] Embedding,
    int EmittedQuotes,
    int GroundedQuotes,
    int PromptTokens,
    int CompletionTokens,
    int EmbeddingTokens,
    bool EmbeddingUsageReported,
    long StageLatencyMs);

public sealed class VerifiedSupportCacheFile
{
    public string SchemaVersion { get; set; } = "support-cache-v1";
    public string ProvenanceKeySha256 { get; set; } = string.Empty;
    public string OriginRunId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public string ConfigSha256 { get; set; } = string.Empty;
    public string SupportCardsLfSha256 { get; set; } = string.Empty;
    public string SupportSplitContentSha256 { get; set; } = string.Empty;
    public string ChatModel { get; set; } = string.Empty;
    public string EmbeddingModel { get; set; } = string.Empty;
    public int EmbeddingDimension { get; set; }
    public string PromptVersion { get; set; } = string.Empty;
    public string DescriptorVersion { get; set; } = string.Empty;
    public int SetupChatHttpCalls { get; set; }
    public int SetupChatRetries { get; set; }
    public int SetupEmbedHttpCalls { get; set; }
    public int SetupEmbedRetries { get; set; }
    public Dictionary<string, CachedSupportReport> SupportReports { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, CachedSupportCard> SupportCards { get; set; } = new(StringComparer.Ordinal);
}

public sealed class QuotaExhaustedException(string message) : Exception(message);

public sealed class ProviderThrottleGuard(int chatDelayMs, int embedDelayMs, int maxRetries)
{
    private DateTimeOffset _lastChat = DateTimeOffset.MinValue;
    private DateTimeOffset _lastEmbed = DateTimeOffset.MinValue;
    private int _consecutive429s;
    private int _currentSampleHttpCalls;
    private int _currentSampleRetries;

    public void ResetSampleAttemptTracker()
    {
        _currentSampleHttpCalls = 0;
        _currentSampleRetries = 0;
    }

    public (int HttpCalls, int Retries) GetSampleAttemptTracker()
        => (_currentSampleHttpCalls, _currentSampleRetries);

    public Task<(T Result, int Calls, int Retries)> ExecuteChatAsync<T>(Func<Task<T>> action)
        => ExecuteAsync(action, isChat: true);

    public Task<(T Result, int Calls, int Retries)> ExecuteEmbedAsync<T>(Func<Task<T>> action)
        => ExecuteAsync(action, isChat: false);

    private async Task<(T Result, int Calls, int Retries)> ExecuteAsync<T>(Func<Task<T>> action, bool isChat)
    {
        var calls = 0;
        var retries = 0;
        var delayMs = isChat ? chatDelayMs : embedDelayMs;

        for (var attempt = 0; attempt <= maxRetries; attempt++)
        {
            if (delayMs > 0)
            {
                var last = isChat ? _lastChat : _lastEmbed;
                var elapsed = (DateTimeOffset.UtcNow - last).TotalMilliseconds;
                if (elapsed < delayMs)
                {
                    await Task.Delay((int)Math.Ceiling(delayMs - elapsed));
                }
            }

            calls++;
            _currentSampleHttpCalls++;
            try
            {
                var res = await action();
                if (isChat) _lastChat = DateTimeOffset.UtcNow;
                else _lastEmbed = DateTimeOffset.UtcNow;
                _consecutive429s = 0;
                return (res, calls, retries);
            }
            catch (ApiProblemException ex) when (ex.ErrorCode is "AI_UPSTREAM_429" or "AI_UPSTREAM_503" or "AI_PROVIDER_TIMEOUT" or "AI_TRUNCATED_OUTPUT" or "AI_NETWORK_ERROR")
            {
                if (isChat) _lastChat = DateTimeOffset.UtcNow;
                else _lastEmbed = DateTimeOffset.UtcNow;

                var is429 = ex.ErrorCode == "AI_UPSTREAM_429";
                if (is429) _consecutive429s++;

                if (attempt < maxRetries)
                {
                    retries++;
                    _currentSampleRetries++;
                    var backoffSec = Math.Min(30, (int)Math.Pow(2, attempt + 1) * 2);
                    Console.Error.WriteLine($"[Throttle] {ex.ErrorCode} on {(isChat ? "chat" : "embed")} (attempt {attempt + 1}/{maxRetries + 1}); backing off {backoffSec}s...");
                    await Task.Delay(TimeSpan.FromSeconds(backoffSec));
                    continue;
                }

                if (is429 && _consecutive429s >= Math.Max(3, maxRetries + 1))
                {
                    throw new QuotaExhaustedException($"Persistent HTTP 429 ({_consecutive429s} consecutive rate/quota rejections); stopping cleanly with checkpoint.");
                }

                throw;
            }
        }

        throw new InvalidOperationException("Unreachable retry loop exit.");
    }
}

public static class EvalConfigHelpers
{
    public static HttpClient CreateNoRedirectHttpClient()
        => new(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(15),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            PooledConnectionIdleTimeout = TimeSpan.FromSeconds(45),
            KeepAlivePingPolicy = HttpKeepAlivePingPolicy.WithActiveRequests,
            KeepAlivePingDelay = TimeSpan.FromSeconds(15),
            KeepAlivePingTimeout = TimeSpan.FromSeconds(10)
        })
        {
            Timeout = TimeSpan.FromSeconds(90)
        };

    public static Guid StableGuidFromSeed(string seed)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"scamgraph-v5-eval:{seed}"));
        var bytes = new byte[16];
        Array.Copy(hash, bytes, 16);
        // Set version 4 and RFC 4122 variant bits for clean canonical GUID formatting
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x40);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes);
    }

    public static string ComputeSupportCacheProvenanceSha256(
        string configSha256,
        string supportCardsLfSha256,
        string supportSplitContentSha256,
        FrozenConfigSnapshot cfg)
    {
        var raw = $"{configSha256}|{supportCardsLfSha256}|{supportSplitContentSha256}|{cfg.PromptVersion}|{cfg.DescriptorVersion}|{cfg.ChatModel}|{cfg.EmbeddingModel}|{cfg.EmbeddingDimension}";
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
    }

    public static bool IsLegacyV4Shape(FrozenConfigSnapshot cfg)
    {
        var normProto = string.IsNullOrWhiteSpace(cfg.ChatProtocol) ? "OpenAiChatCompletions" : cfg.ChatProtocol.Trim();
        var normEmbUrl = string.IsNullOrWhiteSpace(cfg.EmbeddingBaseUrl) ? cfg.BaseUrl : cfg.EmbeddingBaseUrl;
        return string.Equals(normProto, "OpenAiChatCompletions", StringComparison.OrdinalIgnoreCase)
               && string.Equals(normEmbUrl.TrimEnd('/'), cfg.BaseUrl.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
    }

    public static bool ConfigsMatch(FrozenConfigSnapshot a, FrozenConfigSnapshot b)
    {
        static string NormProto(string? p) => string.IsNullOrWhiteSpace(p) ? "OpenAiChatCompletions" : p.Trim();
        static string NormUrl(string? u) => string.IsNullOrWhiteSpace(u) ? string.Empty : u.Trim().TrimEnd('/');

        var protoA = NormProto(a.ChatProtocol);
        var protoB = NormProto(b.ChatProtocol);
        var effEmbA = string.IsNullOrWhiteSpace(a.EmbeddingBaseUrl) ? NormUrl(a.BaseUrl) : NormUrl(a.EmbeddingBaseUrl);
        var effEmbB = string.IsNullOrWhiteSpace(b.EmbeddingBaseUrl) ? NormUrl(b.BaseUrl) : NormUrl(b.EmbeddingBaseUrl);
        var hybridActive = !IsLegacyV4Shape(a) || !IsLegacyV4Shape(b);

        var coreMatch = string.Equals(a.Provider, b.Provider, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(a.ChatModel, b.ChatModel, StringComparison.Ordinal)
                        && string.Equals(a.EmbeddingModel, b.EmbeddingModel, StringComparison.Ordinal)
                        && a.EmbeddingDimension == b.EmbeddingDimension
                        && string.Equals(a.PromptVersion, b.PromptVersion, StringComparison.Ordinal)
                        && string.Equals(a.DescriptorVersion, b.DescriptorVersion, StringComparison.Ordinal)
                        && a.TopK == b.TopK
                        && Math.Abs(a.MinimumSimilarity - b.MinimumSimilarity) < 1e-9
                        && string.Equals(protoA, protoB, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(effEmbA, effEmbB, StringComparison.OrdinalIgnoreCase);

        if (!coreMatch) return false;
        if (!hybridActive) return true;

        return string.Equals(NormUrl(a.BaseUrl), NormUrl(b.BaseUrl), StringComparison.OrdinalIgnoreCase)
               && a.AnthropicMaxTokens == b.AnthropicMaxTokens
               && a.TimeoutSeconds == b.TimeoutSeconds
               && a.MaxRetries == b.MaxRetries
               && Math.Abs(a.DiscoveryIntraClusterThreshold - b.DiscoveryIntraClusterThreshold) < 1e-9
               && Math.Abs(a.DiscoveryCoverageThreshold - b.DiscoveryCoverageThreshold) < 1e-9;
    }

    public static string ComputeConfigSha256(FrozenConfigSnapshot cfg)
    {
        var normProto = string.IsNullOrWhiteSpace(cfg.ChatProtocol) ? "OpenAiChatCompletions" : cfg.ChatProtocol.Trim();
        var normEmbUrl = string.IsNullOrWhiteSpace(cfg.EmbeddingBaseUrl) ? cfg.BaseUrl : cfg.EmbeddingBaseUrl;

        // Keep exact V4 canonical string when OpenAI-compatible single-endpoint config is active so M1.4 frozen hashes stay invariant
        var canonical = IsLegacyV4Shape(cfg)
            ? string.Create(CultureInfo.InvariantCulture, $"{cfg.Provider}|{cfg.ChatModel}|{cfg.EmbeddingModel}|{cfg.EmbeddingDimension}|{cfg.PromptVersion}|{cfg.DescriptorVersion}|{cfg.TopK}|{cfg.MinimumSimilarity:0.####}")
            : string.Create(CultureInfo.InvariantCulture, $"{cfg.Provider}|{cfg.ChatModel}|{cfg.EmbeddingModel}|{cfg.EmbeddingDimension}|{cfg.PromptVersion}|{cfg.DescriptorVersion}|{cfg.TopK}|{cfg.MinimumSimilarity:0.####}|{normProto}|{cfg.BaseUrl.TrimEnd('/')}|{normEmbUrl.TrimEnd('/')}|{cfg.AnthropicMaxTokens}|{cfg.TimeoutSeconds}|{cfg.MaxRetries}|{cfg.DiscoveryIntraClusterThreshold:0.####}|{cfg.DiscoveryCoverageThreshold:0.####}");

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    public static AiOptions LoadAiOptionsFromEnv(string aiMode)
    {
        var timeoutRaw = int.TryParse(Environment.GetEnvironmentVariable("AI__TimeoutSeconds"), out var t) ? t : 60;
        var retriesRaw = int.TryParse(Environment.GetEnvironmentVariable("AI__MaxRetriesPerCall"), out var r) ? r : 1;
        var anthropicMaxTokens = int.TryParse(Environment.GetEnvironmentVariable("AI__AnthropicMaxTokens"), out var mt) ? mt : 4096;
        var minSpacing = int.TryParse(Environment.GetEnvironmentVariable("AI__MinRequestSpacingMs"), out var ms) ? ms : 0;
        var minChatSpacing = int.TryParse(Environment.GetEnvironmentVariable("AI__MinChatSpacingMs"), out var mcs) ? mcs : 0;
        var minEmbSpacing = int.TryParse(Environment.GetEnvironmentVariable("AI__MinEmbeddingSpacingMs"), out var mes) ? mes : 0;

        return new AiOptions
        {
            Provider = Environment.GetEnvironmentVariable("AI__Provider") ?? "OpenAI",
            ChatProtocol = Environment.GetEnvironmentVariable("AI__ChatProtocol") ?? "OpenAiChatCompletions",
            BaseUrl = Environment.GetEnvironmentVariable("AI__BaseUrl") ?? "https://api.openai.com/v1",
            ApiKey = Environment.GetEnvironmentVariable("AI__ApiKey") ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY") ?? string.Empty,
            EmbeddingBaseUrl = Environment.GetEnvironmentVariable("AI__EmbeddingBaseUrl") ?? string.Empty,
            EmbeddingApiKey = Environment.GetEnvironmentVariable("AI__EmbeddingApiKey") ?? string.Empty,
            ChatModel = Environment.GetEnvironmentVariable("AI__ChatModel") ?? "gpt-4o-mini",
            EmbeddingModel = Environment.GetEnvironmentVariable("AI__EmbeddingModel") ?? "text-embedding-3-small",
            EmbeddingDimension = int.TryParse(Environment.GetEnvironmentVariable("AI__EmbeddingDimension"), out var dim) ? dim : 1536,
            AnthropicMaxTokens = Math.Clamp(anthropicMaxTokens, 512, 8192),
            Mode = aiMode,
            TopK = int.TryParse(Environment.GetEnvironmentVariable("AI__TopK"), out var topK) ? topK : 5,
            MinimumSimilarity = double.TryParse(Environment.GetEnvironmentVariable("AI__MinimumSimilarity"), NumberStyles.Float, CultureInfo.InvariantCulture, out var minSim) ? minSim : 0.65,
            TimeoutSeconds = Math.Clamp(timeoutRaw, 5, 120),
            MaxRetriesPerCall = Math.Clamp(retriesRaw, 0, 2),
            MinRequestSpacingMs = Math.Clamp(minSpacing, 0, 15_000),
            MinChatSpacingMs = Math.Clamp(minChatSpacing, 0, 15_000),
            MinEmbeddingSpacingMs = Math.Clamp(minEmbSpacing, 0, 15_000),
            PromptVersion = Environment.GetEnvironmentVariable("AI__PromptVersion") ?? "v4.1",
            DescriptorVersion = Environment.GetEnvironmentVariable("AI__DescriptorVersion") ?? "desc-v1"
        };
    }

    public static AiOptions CreateRunnerClientOptions(AiOptions aiOpts) => new()
    {
        Provider = aiOpts.Provider,
        ChatProtocol = aiOpts.ChatProtocol,
        BaseUrl = aiOpts.BaseUrl,
        ApiKey = aiOpts.ApiKey,
        EmbeddingBaseUrl = aiOpts.EmbeddingBaseUrl,
        EmbeddingApiKey = aiOpts.EmbeddingApiKey,
        ChatModel = aiOpts.ChatModel,
        EmbeddingModel = aiOpts.EmbeddingModel,
        EmbeddingDimension = aiOpts.EmbeddingDimension,
        AnthropicMaxTokens = aiOpts.AnthropicMaxTokens,
        Mode = aiOpts.Mode,
        TopK = aiOpts.TopK,
        MinimumSimilarity = aiOpts.MinimumSimilarity,
        TimeoutSeconds = aiOpts.TimeoutSeconds,
        MaxResponseBytes = aiOpts.MaxResponseBytes,
        // Keep retries and spacing inside ProviderThrottleGuard so HTTP attempt accounting is 100% exact
        MaxRetriesPerCall = 0,
        MinRequestSpacingMs = 0,
        MinChatSpacingMs = 0,
        MinEmbeddingSpacingMs = 0,
        PromptVersion = aiOpts.PromptVersion,
        DescriptorVersion = aiOpts.DescriptorVersion
    };

    public static FrozenConfigSnapshot BuildSnapshot(
        AiOptions aiOpts,
        bool needsLlm,
        string aiMode,
        int maxRunnerRetries,
        int chatDelayMs,
        int embedDelayMs,
        double discoveryIntra = 0.78,
        double discoveryCoverage = 0.65)
    {
        var sanitizedBase = SanitizeEndpointUrl(aiOpts.BaseUrl);
        var sanitizedEmb = string.IsNullOrWhiteSpace(aiOpts.EmbeddingBaseUrl) ? string.Empty : SanitizeEndpointUrl(aiOpts.EmbeddingBaseUrl);
        var protocol = string.IsNullOrWhiteSpace(aiOpts.ChatProtocol) ? "OpenAiChatCompletions" : aiOpts.ChatProtocol;
        var identityUnverified = needsLlm && aiMode == "live" && !IsOfficialFirstPartyEndpoint(sanitizedBase);

        return new FrozenConfigSnapshot(
            Provider: needsLlm ? aiOpts.Provider : "none (deterministic rules)",
            BaseUrl: needsLlm ? sanitizedBase : "none",
            ChatModel: needsLlm ? (aiMode == "mock_smoke" ? "mock-structured-v4" : aiOpts.ChatModel) : "none",
            EmbeddingModel: needsLlm ? aiOpts.EmbeddingModel : "none",
            EmbeddingDimension: aiOpts.EmbeddingDimension,
            PromptVersion: aiOpts.PromptVersion,
            DescriptorVersion: aiOpts.DescriptorVersion,
            TopK: aiOpts.TopK,
            MinimumSimilarity: aiOpts.MinimumSimilarity,
            ChatProtocol: needsLlm ? protocol : "OpenAiChatCompletions",
            EmbeddingBaseUrl: needsLlm ? sanitizedEmb : string.Empty,
            ModelIdentityUnverifiedViaGateway: identityUnverified,
            AnthropicMaxTokens: aiOpts.AnthropicMaxTokens,
            TimeoutSeconds: aiOpts.TimeoutSeconds,
            MaxRetries: maxRunnerRetries,
            MinChatSpacingMs: chatDelayMs,
            MinEmbeddingSpacingMs: embedDelayMs,
            DiscoveryIntraClusterThreshold: discoveryIntra,
            DiscoveryCoverageThreshold: discoveryCoverage);
    }

    public static bool HasLiveCredentialGap(AiOptions aiOpts, out string reason)
    {
        if (string.IsNullOrWhiteSpace(aiOpts.ApiKey))
        {
            reason = "Requires AI__ApiKey when AI__Mode=live.";
            return true;
        }

        if (!string.IsNullOrWhiteSpace(aiOpts.EmbeddingBaseUrl))
        {
            var sameOrigin = Uri.TryCreate(aiOpts.BaseUrl, UriKind.Absolute, out var chatUri) &&
                             Uri.TryCreate(aiOpts.EmbeddingBaseUrl, UriKind.Absolute, out var embUri) &&
                             string.Equals(chatUri.Scheme, embUri.Scheme, StringComparison.OrdinalIgnoreCase) &&
                             string.Equals(chatUri.Host, embUri.Host, StringComparison.OrdinalIgnoreCase) &&
                             chatUri.Port == embUri.Port;
            if (!sameOrigin && string.IsNullOrWhiteSpace(aiOpts.EmbeddingApiKey))
            {
                reason = "Cross-origin AI__EmbeddingBaseUrl requires distinct AI__EmbeddingApiKey.";
                return true;
            }
        }

        reason = string.Empty;
        return false;
    }

    public static string SanitizeEndpointUrl(string url)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri))
        {
            return (url ?? string.Empty).Trim();
        }
        var b = new UriBuilder(uri) { UserName = string.Empty, Password = string.Empty, Query = string.Empty, Fragment = string.Empty };
        return b.Uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
    }

    public static bool IsOfficialFirstPartyEndpoint(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        return string.Equals(uri.Host, "generativelanguage.googleapis.com", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(uri.Host, "api.openai.com", StringComparison.OrdinalIgnoreCase);
    }

    public static void TryPopulateEnvFromDotEnv(string repoRoot)
    {
        var envPath = Path.Combine(repoRoot, ".env");
        if (!File.Exists(envPath)) return;
        foreach (var rawLine in File.ReadAllLines(envPath))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('#')) continue;
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim();
            var val = line[(eq + 1)..].Trim();
            if ((val.StartsWith('"') && val.EndsWith('"')) || (val.StartsWith('\'') && val.EndsWith('\'')))
            {
                val = val.Length >= 2 ? val[1..^1] : string.Empty;
            }
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
            {
                Environment.SetEnvironmentVariable(key, val);
            }
        }
    }

    public static string ResolveGitShortCommit(string repoRoot)
    {
        try
        {
            var psi = new ProcessStartInfo("git", "rev-parse --short HEAD")
            {
                WorkingDirectory = repoRoot,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            using var proc = Process.Start(psi);
            if (proc is null) return "unknown";
            var output = proc.StandardOutput.ReadToEnd().Trim();
            proc.WaitForExit(3000);
            return proc.ExitCode == 0 && !string.IsNullOrWhiteSpace(output) ? output : "unknown";
        }
        catch
        {
            return "unknown";
        }
    }
}
