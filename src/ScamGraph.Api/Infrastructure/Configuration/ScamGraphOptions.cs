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
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";
    public string ApiKey { get; set; } = string.Empty;
    public string ChatModel { get; set; } = "gpt-4o-mini";
    public string EmbeddingModel { get; set; } = "text-embedding-3-small";
    public int EmbeddingDimension { get; set; } = 1536;
    public string Mode { get; set; } = "live"; // live | mock (mock strictly allowed in Testing/Development only)
    public int TopK { get; set; } = 5;
    public double MinimumSimilarity { get; set; } = 0.65;
    public int TimeoutSeconds { get; set; } = 20;
    public int MaxResponseBytes { get; set; } = 262_144;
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
    public int MaxConcurrentInferences { get; set; } = 2;
    public int WorkspaceCreatesPerHourPerIp { get; set; } = 20;
    public bool SeedFixturesOnWorkspaceCreate { get; set; } = false;
}

public sealed class SecurityOptions
{
    public const string SectionName = "Security";
    public string EntityHmacSecret { get; set; } = string.Empty;
    public bool RequireSecureCookies { get; set; } = false;
}

public sealed class FeatureFlagsOptions
{
    public const string SectionName = "Features";
    public bool ProtectEnabled { get; set; } = true;
    public bool DiscoveryEnabled { get; set; } = false;
    public bool DashboardEnabled { get; set; } = false;
    public bool ImageInputEnabled { get; set; } = false;
}
