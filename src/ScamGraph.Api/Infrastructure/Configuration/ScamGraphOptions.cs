using Microsoft.Extensions.Options;

namespace ScamGraph.Api.Infrastructure.Configuration;

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";
    public string Provider { get; set; } = "Postgres"; // Postgres | SqliteFallback
    public bool AutoMigrateOnStartup { get; set; } = true;
}

public sealed class AiOptions
{
    public const string SectionName = "AI";
    public string Provider { get; set; } = "OpenAI";
    public string ChatProtocol { get; set; } = "OpenAiChatCompletions"; // OpenAiChatCompletions | AnthropicMessages
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";
    public string ApiKey { get; set; } = string.Empty;
    public string EmbeddingBaseUrl { get; set; } = string.Empty; // optional override; falls back to BaseUrl
    public string EmbeddingApiKey { get; set; } = string.Empty; // optional override; falls back to ApiKey
    public string VisionProtocol { get; set; } = string.Empty; // optional override (OpenAiChatCompletions | AnthropicMessages)
    public string VisionBaseUrl { get; set; } = string.Empty; // optional override; falls back to BaseUrl
    public string VisionApiKey { get; set; } = string.Empty; // optional override; required if VisionBaseUrl is cross-origin
    public string VisionModel { get; set; } = string.Empty; // optional override; falls back to ChatModel
    public string ChatModel { get; set; } = "gpt-4o-mini";
    public string EmbeddingModel { get; set; } = "text-embedding-3-small";
    public int EmbeddingDimension { get; set; } = 1536;
    public int AnthropicMaxTokens { get; set; } = 4096;
    public string Mode { get; set; } = "live"; // live | mock (mock strictly allowed in Testing/Development only)
    public int TopK { get; set; } = 5;
    public double MinimumSimilarity { get; set; } = 0.65;
    public int TimeoutSeconds { get; set; } = 20;
    public int MaxResponseBytes { get; set; } = 262_144;
    public int MaxRetriesPerCall { get; set; } = 1;
    public int MinRequestSpacingMs { get; set; } = 0;
    public int MinChatSpacingMs { get; set; } = 0; // 0 = fallback to MinRequestSpacingMs
    public int MinEmbeddingSpacingMs { get; set; } = 0; // 0 = fallback to MinRequestSpacingMs
    public string PromptVersion { get; set; } = "v4.1";
    public string DescriptorVersion { get; set; } = "desc-v1";
}

public sealed class DemoOptions
{
    public const string SectionName = "Demo";
    public int WorkspaceTtlHours { get; set; } = 24;
    public int MaxReportLength { get; set; } = 4000;
    public int MaxReportsPerDay { get; set; } = 30;
    public int MaxAnalysesPer10Minutes { get; set; } = 10;
    public int GlobalDailyRequestLimit { get; set; } = 500;
    public int GlobalDailyProviderAttemptLimit { get; set; } = 0; // 0 = unbounded locally; e.g. 180 on staging
    public int GlobalDailyChatAttemptLimit { get; set; } = 0; // 0 = unbounded unless > 0
    public int GlobalDailyEmbeddingAttemptLimit { get; set; } = 0; // 0 = unbounded unless > 0
    public int MaxConcurrentInferences { get; set; } = 2;
    public int WorkspaceCreatesPerHourPerIp { get; set; } = 20;
    public bool SeedFixturesOnWorkspaceCreate { get; set; } = false;
    public bool EnableExpiredWorkspaceCleanup { get; set; } = true;
    public int CleanupIntervalMinutes { get; set; } = 30;
    public int ExpiredWorkspaceGraceMinutes { get; set; } = 15;
    public int CleanupBatchSize { get; set; } = 20;
}

public sealed class SecurityOptions
{
    public const string SectionName = "Security";
    public string EntityHmacSecret { get; set; } = string.Empty;
    public bool RequireSecureCookies { get; set; } = false;
    public string ProxyTrustMode { get; set; } = "LoopbackOnly"; // LoopbackOnly | Render
}

public sealed class FeatureFlagsOptions
{
    public const string SectionName = "Features";
    public bool ProtectEnabled { get; set; } = true;
    public bool DiscoveryEnabled { get; set; } = true;
    public bool DashboardEnabled { get; set; } = true;
    public bool ImageInputEnabled { get; set; } = false;
    public bool LegacyImageOcrEndpointEnabled { get; set; } = false;
}

public sealed class DiscoveryOptions
{
    public const string SectionName = "Discovery";
    public int DefaultLookbackDays { get; set; } = 7;
    public int MaxLookbackDays { get; set; } = 30;
    public int MaxReports { get; set; } = 200;
    public int MinClusterSize { get; set; } = 3;
    public int MaxClusterSize { get; set; } = 10;
    public double IntraClusterThreshold { get; set; } = 0.78;
    public double PatternCoverageThreshold { get; set; } = 0.75;
    public int MinSuspiciousMembers { get; set; } = 2;
    public int MinGroundedMembers { get; set; } = 2;
    public int MaxCandidatesPerScan { get; set; } = 20;
    public int MaxScansPer10Minutes { get; set; } = 3;
    public int MaxActiveCardsForCoverage { get; set; } = 200;
    public string AlgorithmVersion { get; set; } = "complete-link-v2";
}

public sealed class DiscoveryOptionsValidator : IValidateOptions<DiscoveryOptions>
{
    public ValidateOptionsResult Validate(string? name, DiscoveryOptions opts)
    {
        if (opts.MaxLookbackDays is < 1 or > 30)
            return ValidateOptionsResult.Fail("Discovery:MaxLookbackDays must be between 1 and 30.");
        if (opts.DefaultLookbackDays < 1 || opts.DefaultLookbackDays > opts.MaxLookbackDays)
            return ValidateOptionsResult.Fail("Discovery:DefaultLookbackDays must be between 1 and MaxLookbackDays.");
        if (opts.MaxReports is < 20 or > 200)
            return ValidateOptionsResult.Fail("Discovery:MaxReports must be between 20 and 200.");
        if (opts.MinClusterSize < 3 || opts.MinClusterSize > opts.MaxClusterSize || opts.MaxClusterSize > 10)
            return ValidateOptionsResult.Fail("Discovery requires 3 <= MinClusterSize <= MaxClusterSize <= 10.");
        if (!double.IsFinite(opts.IntraClusterThreshold) || opts.IntraClusterThreshold is < 0.0 or > 1.0)
            return ValidateOptionsResult.Fail("Discovery:IntraClusterThreshold must be finite within [0, 1].");
        if (!double.IsFinite(opts.PatternCoverageThreshold) || opts.PatternCoverageThreshold is < 0.0 or > 1.0)
            return ValidateOptionsResult.Fail("Discovery:PatternCoverageThreshold must be finite within [0, 1].");
        if (opts.MinSuspiciousMembers < 1 || opts.MinSuspiciousMembers > opts.MinClusterSize)
            return ValidateOptionsResult.Fail("Discovery:MinSuspiciousMembers must be between 1 and MinClusterSize.");
        if (opts.MinGroundedMembers < 1 || opts.MinGroundedMembers > opts.MinClusterSize)
            return ValidateOptionsResult.Fail("Discovery:MinGroundedMembers must be between 1 and MinClusterSize.");
        if (opts.MaxCandidatesPerScan is < 1 or > 50)
            return ValidateOptionsResult.Fail("Discovery:MaxCandidatesPerScan must be between 1 and 50.");
        if (opts.MaxScansPer10Minutes is < 1 or > 60)
            return ValidateOptionsResult.Fail("Discovery:MaxScansPer10Minutes must be between 1 and 60.");
        if (opts.MaxActiveCardsForCoverage is < 10 or > 500)
            return ValidateOptionsResult.Fail("Discovery:MaxActiveCardsForCoverage must be between 10 and 500.");
        if (string.IsNullOrWhiteSpace(opts.AlgorithmVersion))
            return ValidateOptionsResult.Fail("Discovery:AlgorithmVersion is required.");

        return ValidateOptionsResult.Success;
    }
}
