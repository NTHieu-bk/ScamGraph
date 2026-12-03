using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Features.Dashboard;
using ScamGraph.Api.Features.Discovery;
using ScamGraph.Api.Features.Evidence;
using ScamGraph.Api.Features.Inputs;
using ScamGraph.Api.Features.Patterns;
using ScamGraph.Api.Features.Reports;
using ScamGraph.Api.Features.Workspaces;
using ScamGraph.Api.Infrastructure.Ai;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;
using ScamGraph.Api.Infrastructure.Security;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(kestrel =>
{
    // Cap request payload size at 64 KB to prevent oversized body abuse
    kestrel.Limits.MaxRequestBodySize = 65_536;
});

builder.Services.Configure<DatabaseOptions>(builder.Configuration.GetSection(DatabaseOptions.SectionName));
builder.Services.Configure<AiOptions>(builder.Configuration.GetSection(AiOptions.SectionName));
builder.Services.Configure<DemoOptions>(builder.Configuration.GetSection(DemoOptions.SectionName));
builder.Services.Configure<SecurityOptions>(builder.Configuration.GetSection(SecurityOptions.SectionName));
builder.Services.Configure<FeatureFlagsOptions>(builder.Configuration.GetSection(FeatureFlagsOptions.SectionName));
builder.Services.AddOptions<DiscoveryOptions>()
    .Bind(builder.Configuration.GetSection(DiscoveryOptions.SectionName))
    .ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<DiscoveryOptions>, DiscoveryOptionsValidator>();

builder.Services.AddOptions<ForwardedHeadersOptions>()
    .Configure<IOptions<SecurityOptions>>((opts, secOpts) =>
    {
        opts.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        opts.ForwardLimit = 1;
        opts.KnownIPNetworks.Clear();
        opts.KnownProxies.Clear();
        opts.KnownProxies.Add(IPAddress.Loopback);
        opts.KnownProxies.Add(IPAddress.IPv6Loopback);

        if (string.Equals(secOpts.Value.ProxyTrustMode, "Render", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var net in ClientIpResolver.RenderInternalProxyNetworks)
            {
                opts.KnownIPNetworks.Add(net);
            }
        }
    });

builder.Services.AddDbContext<ScamGraphDbContext>((sp, options) =>
{
    var cfg = sp.GetRequiredService<IConfiguration>();
    var env = sp.GetRequiredService<IHostEnvironment>();
    var dbProvider = cfg[$"{DatabaseOptions.SectionName}:Provider"] ?? "Postgres";
    var configuredConn = cfg.GetConnectionString("DefaultConnection");

    if (string.Equals(dbProvider, "SqliteFallback", StringComparison.OrdinalIgnoreCase))
    {
        options.UseSqlite(configuredConn ?? "Data Source=scamgraph_fallback.db");
        return;
    }

    if (!env.IsDevelopment() && !env.IsEnvironment("Testing") &&
        (string.IsNullOrWhiteSpace(configuredConn) ||
         configuredConn.Contains("scamgraph_local_dev_only", StringComparison.Ordinal)))
    {
        throw new InvalidOperationException("A valid non-default ConnectionStrings__DefaultConnection is required for Postgres outside Development/Testing environments.");
    }

    var connStr = configuredConn
                  ?? "Host=localhost;Port=5432;Database=scamgraph;Username=app;Password=scamgraph_local_dev_only";

    options.UseNpgsql(connStr, npgsql => npgsql.UseVector());
});

builder.Services.AddSingleton<DeterministicMockAiServices>();
builder.Services.AddHttpClient<OpenAiProviderClient>()
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        ConnectTimeout = TimeSpan.FromSeconds(15),
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        PooledConnectionIdleTimeout = TimeSpan.FromSeconds(45)
    });

static bool UseMockAi(IServiceProvider sp)
{
    var ai = sp.GetRequiredService<IOptions<AiOptions>>().Value;
    var env = sp.GetRequiredService<IHostEnvironment>();
    if (!string.Equals(ai.Mode, "mock", StringComparison.OrdinalIgnoreCase))
    {
        return false;
    }

    if (!env.IsDevelopment() && !env.IsEnvironment("Testing"))
    {
        throw new InvalidOperationException("AI__Mode=mock is strictly forbidden outside Development/Testing environments.");
    }

    return true;
}

builder.Services.AddScoped<IExtractionService>(sp =>
    UseMockAi(sp) ? sp.GetRequiredService<DeterministicMockAiServices>() : sp.GetRequiredService<OpenAiProviderClient>());
builder.Services.AddScoped<IEmbeddingService>(sp =>
    UseMockAi(sp) ? sp.GetRequiredService<DeterministicMockAiServices>() : sp.GetRequiredService<OpenAiProviderClient>());
builder.Services.AddScoped<IAssessmentService>(sp =>
    UseMockAi(sp) ? sp.GetRequiredService<DeterministicMockAiServices>() : sp.GetRequiredService<OpenAiProviderClient>());
builder.Services.AddScoped<IPatternDraftService>(sp =>
    UseMockAi(sp) ? sp.GetRequiredService<DeterministicMockAiServices>() : sp.GetRequiredService<OpenAiProviderClient>());
builder.Services.AddScoped<IImageExtractionService>(sp =>
    UseMockAi(sp) ? sp.GetRequiredService<DeterministicMockAiServices>() : sp.GetRequiredService<OpenAiProviderClient>());

builder.Services.AddSingleton<RedactionAndEntityService>();
builder.Services.AddSingleton<InputValidationService>();
builder.Services.AddSingleton<QuotaAndConcurrencyGuard>();
builder.Services.AddScoped<WorkspaceSessionContext>();
builder.Services.AddScoped<VectorSearchService>();
builder.Services.AddScoped<WorkspaceDemoService>();
builder.Services.AddScoped<WorkspaceRetentionCleaner>();
builder.Services.AddHostedService<ExpiredWorkspaceCleanupHostedService>();
builder.Services.AddScoped<ReportAnalysisWorkflowService>();
builder.Services.AddScoped<SimilarityAndEvidenceService>();
builder.Services.AddScoped<PatternLifecycleService>();
builder.Services.AddSingleton<ReportClusteringService>();
builder.Services.AddScoped<EmergingPatternService>();
builder.Services.AddScoped<DiscoveryReviewService>();
builder.Services.AddScoped<DashboardQueryService>();
builder.Services.AddScoped<ImageInputService>();

var app = builder.Build();

// Initialize schema on startup when enabled:
// - PostgreSQL uses EF Core Migrations exclusively (never mixing EnsureCreated and Migrate).
// - SqliteFallback uses EnsureCreated exclusively on isolated ephemeral test/contingency DB files.
using (var scope = app.Services.CreateScope())
{
    var dbOpts = scope.ServiceProvider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
    if (dbOpts.AutoMigrateOnStartup)
    {
        var db = scope.ServiceProvider.GetRequiredService<ScamGraphDbContext>();
        var isPg = db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
        if (isPg)
        {
            await db.Database.MigrateAsync();
        }
        else
        {
            await db.Database.EnsureCreatedAsync();
        }
    }
}

app.UseMiddleware<RawPeerIpCaptureMiddleware>();
app.UseForwardedHeaders();
app.UseMiddleware<ApiExceptionProblemMiddleware>();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseMiddleware<DemoSessionAuthMiddleware>();

var v1 = app.MapGroup("/api/v1");

// Health endpoints (no secrets/config values leaked; does not spend AI quota)
v1.MapGet("/health/live", () => Results.Ok(new { status = "live", utc = DateTimeOffset.UtcNow }));

v1.MapGet("/health/ready", async (
    ScamGraphDbContext db,
    IOptions<AiOptions> aiOpts,
    IOptions<DemoOptions> demoOpts,
    IOptions<SecurityOptions> secOpts,
    IHostEnvironment env,
    CancellationToken ct) =>
{
    var dbOk = await db.Database.CanConnectAsync(ct);
    var isPg = db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
    var sqliteForbidden = !isPg && !env.IsDevelopment() && !env.IsEnvironment("Testing");
    var vectorReady = true;
    var migrationsReady = true;

    if (dbOk && isPg)
    {
        var extCount = await db.Database.SqlQueryRaw<int>("SELECT COUNT(*)::int AS \"Value\" FROM pg_extension WHERE extname = 'vector'").FirstOrDefaultAsync(ct);
        vectorReady = extCount > 0;
        var pending = await db.Database.GetPendingMigrationsAsync(ct);
        migrationsReady = !pending.Any();
    }

    var ai = aiOpts.Value;
    var demo = demoOpts.Value;
    var sec = secOpts.Value;

    var mockRejected = string.Equals(ai.Mode, "mock", StringComparison.OrdinalIgnoreCase) &&
                       !env.IsEnvironment("Testing");
    var aiReady = string.Equals(ai.Mode, "mock", StringComparison.OrdinalIgnoreCase)
        ? env.IsEnvironment("Testing")
        : !string.IsNullOrWhiteSpace(ai.ApiKey) &&
          !string.IsNullOrWhiteSpace(ai.ChatModel) &&
          !string.IsNullOrWhiteSpace(ai.EmbeddingModel) &&
          ai.EmbeddingDimension > 0;
    var hmacReady = env.IsEnvironment("Testing") || (!string.IsNullOrWhiteSpace(sec.EntityHmacSecret) && sec.EntityHmacSecret.Length >= 16);
    var budgetReady = demo.GlobalDailyRequestLimit > 0;

    if (!dbOk || sqliteForbidden || !vectorReady || !migrationsReady || mockRejected || !aiReady || !hmacReady || !budgetReady)
    {
        return Results.Json(
            new
            {
                status = "unready",
                databaseConnected = dbOk,
                vectorExtensionReady = vectorReady,
                migrationsApplied = migrationsReady,
                aiConfigurationReady = aiReady && !mockRejected,
                securitySecretReady = hmacReady,
                budgetConfigReady = budgetReady
            },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    return Results.Ok(new { status = "ready" });
});

// Workspace & Demo Session
v1.MapPost("/demo/workspaces", async (HttpContext http, WorkspaceDemoService svc, CancellationToken ct) =>
{
    var res = await svc.CreateWorkspaceAsync(http, ct);
    return Results.Created("/api/v1/session", res);
});

v1.MapGet("/session", async (HttpContext http, WorkspaceDemoService svc, CancellationToken ct) =>
    Results.Ok(await svc.GetCurrentSessionAsync(http, ct)));

v1.MapPost("/demo/role", async (HttpContext http, SwitchRoleRequest req, WorkspaceDemoService svc, CancellationToken ct) =>
    Results.Ok(await svc.SwitchRoleAsync(http, req, ct)));

v1.MapPost("/demo/reset", async (HttpContext http, ResetWorkspaceRequest req, WorkspaceDemoService svc, CancellationToken ct) =>
    Results.Ok(await svc.ResetWorkspaceAsync(http, req, ct)));

v1.MapPost("/demo/workspaces/current/load-sample-case", async (HttpContext http, LoadSampleCaseRequest? req, WorkspaceDemoService svc, CancellationToken ct) =>
    Results.Ok(await svc.LoadSampleCaseAsync(http, req, ct)));

// Reports & Analysis
v1.MapPost("/reports", async (HttpContext http, SubmitReportRequest req, ReportAnalysisWorkflowService svc, CancellationToken ct) =>
{
    var idemKey = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
    var (res, createdNew) = await svc.SubmitReportAsync(req, idemKey, ct);
    return createdNew
        ? Results.Created($"/api/v1/reports/{res.ReportId}", res)
        : Results.Ok(res);
});

v1.MapPost("/reports/{id:guid}/analyze", async (Guid id, ReportAnalysisWorkflowService svc, CancellationToken ct) =>
    Results.Ok(await svc.AnalyzeReportAsync(id, ct)));

v1.MapGet("/reports", async (string? status, int? page, int? pageSize, ReportAnalysisWorkflowService svc, CancellationToken ct) =>
    Results.Ok(await svc.ListReportsAsync(status, page ?? 1, pageSize ?? 20, ct)));

v1.MapGet("/reports/{id:guid}", async (Guid id, ReportAnalysisWorkflowService svc, CancellationToken ct) =>
    Results.Ok(await svc.GetReportDetailAsync(id, ct)));

// Pattern Similarity & Campaign Evidence (strictly separated endpoints)
v1.MapGet("/reports/{id:guid}/similar", async (Guid id, SimilarityAndEvidenceService svc, CancellationToken ct) =>
    Results.Ok(await svc.GetSimilarMatchesAsync(id, ct)));

v1.MapGet("/reports/{id:guid}/evidence", async (Guid id, SimilarityAndEvidenceService svc, CancellationToken ct) =>
    Results.Ok(await svc.GetReportEvidenceAsync(id, ct)));

v1.MapPost("/evidence/{id:guid}/review", async (Guid id, ReviewEvidenceRequest req, SimilarityAndEvidenceService svc, CancellationToken ct) =>
    Results.Ok(await svc.ReviewEvidenceAsync(id, req, ct)));

// Pattern Cards & Versioned Knowledge Base
v1.MapPost("/patterns/drafts", async (CreatePatternDraftRequest req, PatternLifecycleService svc, CancellationToken ct) =>
{
    var detail = await svc.CreateDraftAsync(req, ct);
    return Results.Created($"/api/v1/patterns/{detail.PatternId}", detail);
});

v1.MapGet("/patterns", async (string? status, string? search, int? page, int? pageSize, PatternLifecycleService svc, CancellationToken ct) =>
    Results.Ok(await svc.ListPatternsAsync(status, search, page ?? 1, pageSize ?? 20, ct)));

v1.MapGet("/patterns/{id:guid}", async (Guid id, PatternLifecycleService svc, CancellationToken ct) =>
    Results.Ok(await svc.GetPatternDetailAsync(id, ct)));

v1.MapPatch("/patterns/{id:guid}/versions/{vid:guid}", async (Guid id, Guid vid, UpdatePatternDraftRequest req, PatternLifecycleService svc, CancellationToken ct) =>
    Results.Ok(await svc.UpdateDraftAsync(id, vid, req, ct)));

v1.MapPost("/patterns/{id:guid}/versions/{vid:guid}/approve", async (Guid id, Guid vid, ApprovePatternVersionRequest req, PatternLifecycleService svc, CancellationToken ct) =>
    Results.Ok(await svc.ApproveDraftAsync(id, vid, req, ct)));

v1.MapPost("/patterns/{id:guid}/versions/{vid:guid}/reject", async (Guid id, Guid vid, RejectPatternVersionRequest req, PatternLifecycleService svc, CancellationToken ct) =>
    Results.Ok(await svc.RejectDraftAsync(id, vid, req, ct)));

v1.MapPost("/patterns/{id:guid}/revisions", async (Guid id, CreatePatternRevisionRequest req, PatternLifecycleService svc, CancellationToken ct) =>
{
    var detail = await svc.CreateRevisionDraftAsync(id, req, ct);
    return Results.Created($"/api/v1/patterns/{detail.PatternId}", detail);
});

v1.MapPost("/patterns/{id:guid}/revoke", async (Guid id, RevokePatternCardRequest req, PatternLifecycleService svc, CancellationToken ct) =>
    Results.Ok(await svc.RevokeCardAsync(id, req, ct)));

// Emerging Scam Discovery (M3, Analyst-only + Features:DiscoveryEnabled)
v1.MapPost("/discovery/scan", async (DiscoveryScanRequest? req, EmergingPatternService svc, CancellationToken ct) =>
    Results.Ok(await svc.ScanWorkspaceAsync(req, ct)));

v1.MapGet("/discovery/candidates", async (string? status, int? page, int? pageSize, DiscoveryReviewService svc, CancellationToken ct) =>
    Results.Ok(await svc.ListCandidatesAsync(status, page ?? 1, pageSize ?? 20, ct)));

v1.MapGet("/discovery/candidates/{id:guid}", async (Guid id, DiscoveryReviewService svc, CancellationToken ct) =>
    Results.Ok(await svc.GetCandidateDetailAsync(id, ct)));

v1.MapPost("/discovery/candidates/{id:guid}/dismiss", async (Guid id, DismissDiscoveryCandidateRequest req, DiscoveryReviewService svc, CancellationToken ct) =>
    Results.Ok(await svc.DismissCandidateAsync(id, req, ct)));

v1.MapPost("/discovery/candidates/{id:guid}/create-draft", async (Guid id, CreateDraftFromCandidateRequest req, DiscoveryReviewService svc, CancellationToken ct) =>
{
    var (res, createdNew) = await svc.CreateDraftFromCandidateAsync(id, req, ct);
    return createdNew
        ? Results.Created($"/api/v1/patterns/{res.PatternId}", res)
        : Results.Ok(res);
});

// Fraud Intelligence Workspace Dashboard (M4, Analyst-only + Features:DashboardEnabled, 0 LLM calls)
v1.MapGet("/dashboard/overview", async (int? days, DashboardQueryService svc, CancellationToken ct) =>
    Results.Ok(await svc.GetOverviewAsync(days, ct)));

// Unified Native Multimodal Protect Submit (Text-only, Image-only, Text+Image in ONE logical multipart request; keeps global 64 KB cap intact)
v1.MapPost("/protect/submit", async (HttpContext http, ReportAnalysisWorkflowService svc, CancellationToken ct) =>
    {
        var maxBodyFeature = http.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
        if (maxBodyFeature is { IsReadOnly: false })
        {
            maxBodyFeature.MaxRequestBodySize = InputValidationService.MaxRequestBodyBytes;
        }
        return Results.Ok(await svc.SubmitAndAnalyzeMultimodalAsync(http, ct));
    })
    .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(InputValidationService.MaxRequestBodyBytes));

// Optional Legacy Image Text Extraction (disabled by default; primary Protect path uses /protect/submit native multimodal)
v1.MapPost("/inputs/image/extract", async (HttpContext http, ImageInputService svc, IOptions<FeatureFlagsOptions> flagsOpts, CancellationToken ct) =>
    {
        var flags = flagsOpts.Value;
        if (flags.ImageInputEnabled && flags.LegacyImageOcrEndpointEnabled)
        {
            var maxBodyFeature = http.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
            if (maxBodyFeature is { IsReadOnly: false })
            {
                maxBodyFeature.MaxRequestBodySize = InputValidationService.MaxRequestBodyBytes;
            }
        }
        return Results.Ok(await svc.ExtractFromMultipartAsync(http, ct));
    })
    .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(InputValidationService.MaxRequestBodyBytes));

// SPA fallback for React Router routes (/report, /investigation, /patterns, /discovery, /workspace)
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program;
