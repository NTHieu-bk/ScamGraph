using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Features.Reports;
using ScamGraph.Api.Infrastructure.Ai;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;
using ScamGraph.Api.Infrastructure.Security;
using ScamGraph.EvalRunner;

var jsonOpts = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    WriteIndented = true
};

var jsonLineOpts = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase
};

var repoRoot = FindRepoRoot();
if (args.Contains("--load-dotenv", StringComparer.OrdinalIgnoreCase) ||
    (!args.Contains("--no-dotenv", StringComparer.OrdinalIgnoreCase) &&
     string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("AI__ApiKey"))))
{
    TryPopulateEnvFromDotEnv(repoRoot);
}

var argsMap = ParseArgs(args);

if (args.Contains("--live-smoke", StringComparer.OrdinalIgnoreCase))
{
    return await RunLiveSmokeAsync(argsMap, jsonOpts, repoRoot);
}

var requestedBaseline = (argsMap.GetValueOrDefault("baseline") ?? "A").ToUpperInvariant();
var targetSplit = (argsMap.GetValueOrDefault("split") ?? "test").ToLowerInvariant();
var datasetVariant = (argsMap.GetValueOrDefault("dataset") ?? "v1").ToLowerInvariant();
var aiMode = (argsMap.GetValueOrDefault("ai-mode") ?? Environment.GetEnvironmentVariable("AI__Mode") ?? "live").ToLowerInvariant();

var aiOpts = LoadAiOptionsFromEnv(aiMode);

// Opt-in Free Tier throttling & checkpoint/resume flags (respects AI__MinChatSpacingMs / AI__MinEmbeddingSpacingMs when CLI flags omitted)
var hasDelayArg = int.TryParse(argsMap.GetValueOrDefault("delay-ms"), out var dAll) && dAll >= 0;
var defaultDelayMs = hasDelayArg ? dAll : 0;
var chatDelayMs = int.TryParse(argsMap.GetValueOrDefault("chat-delay-ms"), out var dChat) && dChat >= 0
    ? dChat
    : (hasDelayArg ? defaultDelayMs : (aiOpts.MinChatSpacingMs > 0 ? aiOpts.MinChatSpacingMs : aiOpts.MinRequestSpacingMs));
var embedDelayMs = int.TryParse(argsMap.GetValueOrDefault("embed-delay-ms"), out var dEmb) && dEmb >= 0
    ? dEmb
    : (hasDelayArg ? defaultDelayMs : (aiOpts.MinEmbeddingSpacingMs > 0 ? aiOpts.MinEmbeddingSpacingMs : aiOpts.MinRequestSpacingMs));
var maxRunnerRetries = int.TryParse(argsMap.GetValueOrDefault("max-retries"), out var mr) && mr >= 0 ? Math.Min(mr, 5) : 0;
var resumeDirArg = argsMap.GetValueOrDefault("resume-dir");
var frozenConfigPathArg = argsMap.GetValueOrDefault("frozen-config");

var allowedBaselines = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "A", "B", "C", "D_NO_CARDS", "D", "ALL" };
if (!allowedBaselines.Contains(requestedBaseline))
{
    Console.Error.WriteLine($"INVALID_ARGUMENT: Unknown --baseline '{requestedBaseline}'. Allowed: A, B, C, D_NO_CARDS, D, ALL.");
    return 1;
}

if (targetSplit is not ("validation" or "test"))
{
    Console.Error.WriteLine($"INVALID_ARGUMENT: --split must be 'validation' or 'test' (got '{targetSplit}').");
    return 1;
}

if (aiMode is not ("live" or "mock_smoke"))
{
    Console.Error.WriteLine($"INVALID_ARGUMENT: --ai-mode must be 'live' or 'mock_smoke' (got '{aiMode}').");
    return 1;
}

var dataDir = argsMap.TryGetValue("data-dir", out var dd) ? Path.GetFullPath(dd) : Path.Combine(repoRoot, "evaluation", "data");
var outRoot = argsMap.TryGetValue("out-dir", out var od) ? Path.GetFullPath(od) : Path.Combine(repoRoot, "evaluation", "results");

var (jsonlFile, cardsFile) = datasetVariant == "v2"
    ? ("challenge_hard_v2.jsonl", "support_pattern_cards_v2.json")
    : ("synthetic_reports_100.jsonl", "support_pattern_cards.json");

var jsonlPath = Path.Combine(dataDir, jsonlFile);
var cardsPath = Path.Combine(dataDir, cardsFile);

if (!File.Exists(jsonlPath) || !File.Exists(cardsPath))
{
    Console.Error.WriteLine($"DATASET_MISSING: Expected '{jsonlPath}' and '{cardsPath}'.");
    return 1;
}

var allRecords = File.ReadAllLines(jsonlPath)
    .Where(l => !string.IsNullOrWhiteSpace(l))
    .Select(l => JsonSerializer.Deserialize<EvalReportItem>(l, jsonOpts)!)
    .ToList();

var supportCards = JsonSerializer.Deserialize<List<SupportCardItem>>(File.ReadAllText(cardsPath), jsonOpts)!;

// Validate dataset integrity before executing any evaluation
var integrityErrors = DatasetIntegrityValidator.ValidateDatasetAndCards(allRecords, supportCards);
if (integrityErrors.Count > 0)
{
    Console.Error.WriteLine("DATASET_INTEGRITY_FAILED:");
    foreach (var err in integrityErrors) Console.Error.WriteLine("  - " + err);
    return 1;
}

var supportRecords = allRecords.Where(r => r.Split == "support").ToList();
var evalRecords = allRecords.Where(r => r.Split == targetSplit).ToList();
var evalRecordMap = evalRecords.ToDictionary(r => r.Id, StringComparer.Ordinal);
var knownSupportPatternIds = supportCards.Select(c => c.PatternId).ToHashSet(StringComparer.Ordinal);

var datasetSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(jsonlPath)));
var datasetLfSha256 = DatasetIntegrityValidator.ComputeNormalizedLfSha256(jsonlPath);
var cardsSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(cardsPath)));
var cardsLfSha256 = DatasetIntegrityValidator.ComputeNormalizedLfSha256(cardsPath);
var splitContentSha256 = DatasetIntegrityValidator.ComputeSplitSha256(evalRecords);

var verifiedPricing = TryLoadVerifiedPricingFromEnv();

var baselinesToRun = requestedBaseline switch
{
    "ALL" => new[] { "A", "B", "C", "D_NO_CARDS", "D" },
    "D" => new[] { "D_NO_CARDS", "D" },
    _ => new[] { requestedBaseline }
};

var needsLlm = baselinesToRun.Any(b => b != "A");

var sanitizedBaseUrl = SanitizeEndpointUrl(aiOpts.BaseUrl);
var sanitizedEmbeddingBaseUrl = string.IsNullOrWhiteSpace(aiOpts.EmbeddingBaseUrl)
    ? string.Empty
    : SanitizeEndpointUrl(aiOpts.EmbeddingBaseUrl);
var sanitizedProtocol = string.IsNullOrWhiteSpace(aiOpts.ChatProtocol) ? "OpenAiChatCompletions" : aiOpts.ChatProtocol;
var modelIdentityUnverified = needsLlm && aiMode == "live" && !IsOfficialFirstPartyEndpoint(sanitizedBaseUrl);

// Build non-secret frozen config snapshot BEFORE any provider request
var currentConfig = new FrozenConfigSnapshot(
    Provider: needsLlm ? aiOpts.Provider : "none (deterministic rules)",
    BaseUrl: needsLlm ? sanitizedBaseUrl : "none",
    ChatModel: needsLlm ? (aiMode == "mock_smoke" ? "mock-structured-v4" : aiOpts.ChatModel) : "none",
    EmbeddingModel: needsLlm ? aiOpts.EmbeddingModel : "none",
    EmbeddingDimension: aiOpts.EmbeddingDimension,
    PromptVersion: aiOpts.PromptVersion,
    DescriptorVersion: aiOpts.DescriptorVersion,
    TopK: aiOpts.TopK,
    MinimumSimilarity: aiOpts.MinimumSimilarity,
    ChatProtocol: needsLlm ? sanitizedProtocol : "OpenAiChatCompletions",
    EmbeddingBaseUrl: needsLlm ? sanitizedEmbeddingBaseUrl : string.Empty,
    ModelIdentityUnverifiedViaGateway: modelIdentityUnverified);
var currentConfigSha256 = ComputeConfigSha256(currentConfig);

// Strict --frozen-config enforcement before first provider request (M1.4 Task 5 / IMPLEMENT_V5 §11.1)
if (!string.IsNullOrWhiteSpace(frozenConfigPathArg))
{
    var fullFrozenPath = Path.GetFullPath(frozenConfigPathArg);
    if (!File.Exists(fullFrozenPath))
    {
        Console.Error.WriteLine($"FROZEN_CONFIG_MISSING: '{fullFrozenPath}' does not exist.");
        return 1;
    }

    var expectedFrozen = JsonSerializer.Deserialize<FrozenConfigSnapshot>(File.ReadAllText(fullFrozenPath), jsonOpts);
    if (expectedFrozen is null || !ConfigsMatch(expectedFrozen, currentConfig))
    {
        Console.Error.WriteLine("FROZEN_CONFIG_MISMATCH: Current runtime config does not match --frozen-config.");
        Console.Error.WriteLine($"  Expected: {JsonSerializer.Serialize(expectedFrozen, jsonLineOpts)}");
        Console.Error.WriteLine($"  Actual:   {JsonSerializer.Serialize(currentConfig, jsonLineOpts)}");
        return 1;
    }
}

if (needsLlm && aiMode == "live" && HasLiveCredentialGap(aiOpts, out var credReason))
{
    Console.Error.WriteLine($"BLOCKED: {credReason} Refusing to fabricate LLM benchmark scores.");
    return 2;
}

string runId;
string runDir;
if (!string.IsNullOrWhiteSpace(resumeDirArg))
{
    runDir = Path.GetFullPath(resumeDirArg);
    if (!Directory.Exists(runDir))
    {
        Console.Error.WriteLine($"RESUME_DIR_NOT_FOUND: '{runDir}' does not exist.");
        return 1;
    }
    runId = Path.GetFileName(runDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

    var prevConfigPath = Path.Combine(runDir, "frozen_config.json");
    var prevManifestPath = Path.Combine(runDir, "run_manifest.json");
    if (!File.Exists(prevConfigPath) || !File.Exists(prevManifestPath))
    {
        Console.Error.WriteLine("RESUME_METADATA_MISSING: frozen_config.json or run_manifest.json missing in resume directory.");
        return 1;
    }

    var prevCfg = JsonSerializer.Deserialize<FrozenConfigSnapshot>(File.ReadAllText(prevConfigPath), jsonOpts);
    using var prevManifestDoc = JsonDocument.Parse(File.ReadAllText(prevManifestPath));
    var prevRoot = prevManifestDoc.RootElement;
    var prevDatasetSha = prevRoot.GetProperty("datasetSha256").GetString();
    var prevDatasetLfSha = prevRoot.TryGetProperty("datasetLfSha256", out var dlf) ? dlf.GetString() : null;
    var prevCardsSha = prevRoot.GetProperty("supportCardsSha256").GetString();
    var prevCardsLfSha = prevRoot.TryGetProperty("supportCardsLfSha256", out var clf) ? clf.GetString() : null;
    var prevSplit = prevRoot.GetProperty("split").GetString();
    var prevAiMode = prevRoot.TryGetProperty("aiMode", out var amProp) ? amProp.GetString() : null;
    var prevBaselines = prevRoot.TryGetProperty("baselinesExecuted", out var blProp) && blProp.ValueKind == JsonValueKind.Array
        ? blProp.EnumerateArray().Select(x => x.GetString() ?? string.Empty).ToArray()
        : Array.Empty<string>();

    var datasetMatches = prevDatasetSha == datasetSha256 ||
                         prevDatasetSha == datasetLfSha256 ||
                         (!string.IsNullOrEmpty(prevDatasetLfSha) && prevDatasetLfSha == datasetLfSha256);
    var cardsMatches = prevCardsSha == cardsSha256 ||
                       prevCardsSha == cardsLfSha256 ||
                       (!string.IsNullOrEmpty(prevCardsLfSha) && prevCardsLfSha == cardsLfSha256);

    if (prevCfg is null || !ConfigsMatch(prevCfg, currentConfig) ||
        !datasetMatches || !cardsMatches || prevSplit != targetSplit ||
        !string.Equals(prevAiMode, aiMode, StringComparison.OrdinalIgnoreCase) ||
        !prevBaselines.SequenceEqual(baselinesToRun, StringComparer.Ordinal))
    {
        Console.Error.WriteLine("RESUME_INTEGRITY_MISMATCH: Cannot resume because model, config, aiMode, baselines, dataset hash, or split differs from checkpoint.");
        return 1;
    }
    Console.WriteLine($"Resuming verified checkpoint: {runDir}");
}
else
{
    var modeSuffix = aiMode == "mock_smoke" ? "-MOCK-SMOKE" : "-live";
    runId = $"run-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{datasetVariant}-{requestedBaseline.ToLowerInvariant()}-{targetSplit}{modeSuffix}";
    runDir = Path.Combine(outRoot, runId);
    Directory.CreateDirectory(runDir);
}

var checkpointSetupPath = Path.Combine(runDir, "checkpoint_setup.json");
var checkpointOutcomesPath = Path.Combine(runDir, "checkpoint_outcomes.jsonl");

// Load checkpoint state early so manifest & resume preserve setup and prior failed-attempt history
var setupState = File.Exists(checkpointSetupPath)
    ? JsonSerializer.Deserialize<SetupCheckpointState>(File.ReadAllText(checkpointSetupPath), jsonOpts) ?? new SetupCheckpointState()
    : new SetupCheckpointState();

var completedOutcomes = new Dictionary<string, PersistedOutcomeRecord>(StringComparer.Ordinal);
var priorFailedCheckpointRecords = 0;
var priorFailedCheckpointHttpCalls = 0;
var priorFailedCheckpointRetries = 0;
if (File.Exists(checkpointOutcomesPath))
{
    foreach (var line in File.ReadAllLines(checkpointOutcomesPath).Where(l => !string.IsNullOrWhiteSpace(l)))
    {
        var item = JsonSerializer.Deserialize<PersistedOutcomeRecord>(line, jsonOpts);
        if (item is null) continue;
        if (item.Failed)
        {
            priorFailedCheckpointRecords++;
            priorFailedCheckpointHttpCalls += item.ActualProviderHttpCalls;
            priorFailedCheckpointRetries += item.RetryCalls;
        }
        else
        {
            completedOutcomes[$"{item.Baseline}:{item.ReportId}"] = item;
        }
    }
}

string ResolveSetupEmbeddingUsageStatus()
{
    var totalReportsCached = setupState.SupportReports.Count;
    var totalCardsCached = setupState.SupportCards.Count;
    var totalSetupEmb = totalReportsCached + totalCardsCached;
    if (totalSetupEmb == 0) return "not_applicable";
    var reportedCount = setupState.SupportReports.Values.Count(v => v.EmbeddingTokens.HasValue)
                        + setupState.SupportCards.Values.Count(v => v.EmbeddingTokens.HasValue);
    if (reportedCount == totalSetupEmb) return "reported";
    if (reportedCount == 0) return "not_reported";
    return "partial";
}

// Write non-secret config & initial manifest snapshot BEFORE first provider call
var startedAtUtc = DateTimeOffset.UtcNow;
File.WriteAllText(Path.Combine(runDir, "frozen_config.json"), JsonSerializer.Serialize(currentConfig, jsonOpts), Encoding.UTF8);

void WriteManifest(string status, string? stopReason = null)
{
    var manifest = new
    {
        runId,
        executedAtUtc = startedAtUtc,
        updatedAtUtc = DateTimeOffset.UtcNow,
        status,
        stopReason,
        datasetVariant,
        datasetFile = jsonlFile,
        datasetSha256,
        datasetLfSha256,
        supportCardsFile = cardsFile,
        supportCardsSha256 = cardsSha256,
        supportCardsLfSha256 = cardsLfSha256,
        split = targetSplit,
        splitContentSha256,
        aiMode,
        configSha256 = currentConfigSha256,
        baselinesExecuted = baselinesToRun,
        throttling = new { chatDelayMs, embedDelayMs, maxRunnerRetries },
        isMockSmokeNotLiveBenchmark = aiMode != "live",
        pairedAblationReusedExtractionAndEmbedding = baselinesToRun.Contains("D_NO_CARDS") && baselinesToRun.Contains("D") && needsLlm,
        pricingRatesConfigured = verifiedPricing is not null,
        priorFailedAttemptsFromCheckpoint = new
        {
            failedRecordsCount = priorFailedCheckpointRecords,
            failedHttpCalls = priorFailedCheckpointHttpCalls,
            failedRetries = priorFailedCheckpointRetries
        },
        setupAccounting = new
        {
            chatHttpCalls = setupState.SetupChatHttpCalls,
            chatRetries = setupState.SetupChatRetries,
            embedHttpCalls = setupState.SetupEmbedHttpCalls,
            embedRetries = setupState.SetupEmbedRetries,
            setupEmbeddingUsageStatus = ResolveSetupEmbeddingUsageStatus()
        }
    };
    File.WriteAllText(Path.Combine(runDir, "run_manifest.json"), JsonSerializer.Serialize(manifest, jsonOpts), Encoding.UTF8);
}

WriteManifest("in_progress");

IExtractionService? extractor = null;
IEmbeddingService? embedder = null;
IAssessmentService? assessor = null;
using var httpClient = new HttpClient();

if (needsLlm)
{
    if (aiMode == "mock_smoke")
    {
        var mock = new DeterministicMockAiServices(Options.Create(aiOpts));
        extractor = mock;
        embedder = mock;
        assessor = mock;
    }
    else
    {
        // Spacing is enforced once by ProviderThrottleGuard in EvalRunner
        var runnerClientOpts = new AiOptions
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
            MaxRetriesPerCall = aiOpts.MaxRetriesPerCall,
            MinRequestSpacingMs = 0,
            MinChatSpacingMs = 0,
            MinEmbeddingSpacingMs = 0,
            PromptVersion = aiOpts.PromptVersion,
            DescriptorVersion = aiOpts.DescriptorVersion
        };
        var live = new OpenAiProviderClient(httpClient, Options.Create(runnerClientOpts), NullLogger<OpenAiProviderClient>.Instance);
        extractor = live;
        embedder = live;
        assessor = live;
    }
}

var throttle = new ProviderThrottleGuard(chatDelayMs, embedDelayMs, maxRunnerRetries);
var redactionService = new RedactionAndEntityService();
var evalWorkspaceId = Guid.Parse("11111111-2222-3333-4444-555555555555");
const string evalHmacSecret = "EVAL_SYNTHETIC_WORKSPACE_HMAC_KEY";

void SaveSetupCheckpoint()
    => File.WriteAllText(checkpointSetupPath, JsonSerializer.Serialize(setupState, jsonOpts), Encoding.UTF8);

void AppendOutcomeCheckpoint(PersistedOutcomeRecord rec)
    => File.AppendAllText(checkpointOutcomesPath, JsonSerializer.Serialize(rec, jsonLineOpts) + Environment.NewLine, Encoding.UTF8);

var supportKnownHmacs = supportRecords
    .Where(r => r.IsScam)
    .SelectMany(r => redactionService.ExtractVerifiedDemoIdentifiers(r.Text, evalWorkspaceId, evalHmacSecret))
    .Where(e => !e.IsGenericExcluded)
    .Select(e => $"{e.Kind}:{e.NormalizedKeyHmac}")
    .ToHashSet(StringComparer.Ordinal);

var supportReportEmbeddings = new List<(EvalReportItem Item, ExtractionSchemaDto Ext, float[] Vec)>();
var supportCardEmbeddings = new List<(Guid CardGuid, SupportCardItem Card, PatternContentDto Dto, float[] Vec)>();
var setupSupportReportEmbedTokens = 0;
var setupSupportCardEmbedTokens = 0;
var quotaStoppedEarly = false;
string? quotaStopReason = null;

try
{
    if (needsLlm && embedder is not null && extractor is not null)
    {
        if (baselinesToRun.Contains("C"))
        {
            foreach (var sr in supportRecords)
            {
                if (setupState.SupportReports.TryGetValue(sr.Id, out var cachedSr))
                {
                    setupSupportReportEmbedTokens += cachedSr.EmbeddingTokens ?? 0;
                    supportReportEmbeddings.Add((sr, cachedSr.Extraction, cachedSr.Vector));
                    continue;
                }

                var red = redactionService.ValidateAndRedact(sr.Text, 4000);
                var (extRaw, srChatCalls, srChatRetries) = await throttle.ExecuteChatAsync(() => extractor.ExtractAsync(red.RedactedText, CancellationToken.None));
                setupState.SetupChatHttpCalls += srChatCalls;
                setupState.SetupChatRetries += srChatRetries;
                var extVal = ReportAnalysisWorkflowService.ValidateAndGroundExtraction(red.RedactedText, extRaw.Payload);
                var desc = DescriptorBuilder.BuildReportDescriptor(extVal);
                var (emb, srEmbCalls, srEmbRetries) = await throttle.ExecuteEmbedAsync(() => embedder.EmbedAsync(desc, CancellationToken.None));
                setupState.SetupEmbedHttpCalls += srEmbCalls;
                setupState.SetupEmbedRetries += srEmbRetries;
                setupSupportReportEmbedTokens += emb.PromptTokens ?? 0;
                setupState.SupportReports[sr.Id] = new CachedSupportReport(extVal, emb.Vector, emb.PromptTokens);
                SaveSetupCheckpoint();
                supportReportEmbeddings.Add((sr, extVal, emb.Vector));
            }
        }

        if (baselinesToRun.Contains("D"))
        {
            var idx = 1;
            foreach (var sc in supportCards)
            {
                var cardGuid = Guid.Parse($"00000000-0000-0000-0000-{idx:D12}");
                idx++;
                var dto = new PatternContentDto(
                    sc.Title,
                    sc.SuspectedType,
                    sc.Objective,
                    sc.BehaviorSteps,
                    sc.Indicators,
                    sc.ExclusionConditions,
                    sc.Variants,
                    sc.PreventionAdvice,
                    []);

                if (setupState.SupportCards.TryGetValue(sc.PatternId, out var cachedCard))
                {
                    setupSupportCardEmbedTokens += cachedCard.EmbeddingTokens ?? 0;
                    supportCardEmbeddings.Add((cardGuid, sc, dto, cachedCard.Vector));
                    continue;
                }

                var desc = DescriptorBuilder.BuildPatternDescriptor(dto);
                var (emb, scEmbCalls, scEmbRetries) = await throttle.ExecuteEmbedAsync(() => embedder.EmbedAsync(desc, CancellationToken.None));
                setupState.SetupEmbedHttpCalls += scEmbCalls;
                setupState.SetupEmbedRetries += scEmbRetries;
                setupSupportCardEmbedTokens += emb.PromptTokens ?? 0;
                setupState.SupportCards[sc.PatternId] = new CachedSupportCard(emb.Vector, emb.PromptTokens);
                SaveSetupCheckpoint();
                supportCardEmbeddings.Add((cardGuid, sc, dto, emb.Vector));
            }
        }
    }

    // Paired ablation cache so D_NO_CARDS and D share identical extraction + report embedding per report
    var pairedAblationSharedStage = setupState.SharedPairedStages.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
    var isPairedAblation = baselinesToRun.Contains("D_NO_CARDS") && baselinesToRun.Contains("D");

    var allMetrics = new Dictionary<string, BaselineMetricsSummary>();
    var resultLines = new List<string>();

    foreach (var baseline in baselinesToRun)
    {
        var outcomes = new List<SingleEvalOutcome>();
        var extractedHmacsByReport = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var emitsCandidatePairs = baseline is "A" or "C" or "D_NO_CARDS" or "D";
        var performsPatternRetrieval = baseline is "C" or "D";
        var setupTokens = baseline == "C" ? setupSupportReportEmbedTokens : baseline == "D" ? setupSupportCardEmbedTokens : 0;

        foreach (var rec in evalRecords)
        {
            var redacted = redactionService.ValidateAndRedact(rec.Text, 4000).RedactedText;
            var entities = redactionService.ExtractVerifiedDemoIdentifiers(redacted, evalWorkspaceId, evalHmacSecret);
            extractedHmacsByReport[rec.Id] = entities
                .Where(e => !e.IsGenericExcluded)
                .Select(e => $"{e.Kind}:{e.NormalizedKeyHmac}")
                .ToHashSet(StringComparer.Ordinal);

            var outcomeKey = $"{baseline}:{rec.Id}";
            if (completedOutcomes.TryGetValue(outcomeKey, out var cachedOutcome))
            {
                outcomes.Add(new SingleEvalOutcome(
                    cachedOutcome.Baseline,
                    rec,
                    cachedOutcome.PredictedRisk,
                    cachedOutcome.Top5Patterns,
                    cachedOutcome.EmittedQuotes,
                    cachedOutcome.GroundedQuotes,
                    cachedOutcome.LatencyMs,
                    cachedOutcome.AssessmentOnlyLatencyMs,
                    cachedOutcome.PromptTokens,
                    cachedOutcome.CompletionTokens,
                    cachedOutcome.EmbeddingTokens,
                    cachedOutcome.ProviderCalls,
                    cachedOutcome.Failed,
                    cachedOutcome.ErrorCode,
                    cachedOutcome.EmbeddingUsageReported,
                    cachedOutcome.ActualProviderHttpCalls,
                    cachedOutcome.RetryCalls));
                continue;
            }

            var swTotal = Stopwatch.StartNew();
            try
            {
                SingleEvalOutcome outcome;
                if (baseline == "A")
                {
                    var (risk, quotes) = RunRuleBaselineA(redacted, extractedHmacsByReport[rec.Id], supportKnownHmacs);
                    swTotal.Stop();
                    var groundedCount = quotes.Count(q => RedactionAndEntityService.ResolveUniqueQuoteSpan(redacted, q) is not null);
                    outcome = new SingleEvalOutcome(
                        baseline, rec, risk, [], quotes.Count, groundedCount,
                        swTotal.ElapsedMilliseconds, null, 0, 0, 0, 0, false, null,
                        EmbeddingUsageReported: true, ActualProviderHttpCalls: 0, RetryCalls: 0);
                }
                else if (baseline == "B")
                {
                    var (extRaw, extCalls, extRetries) = await throttle.ExecuteChatAsync(() => extractor!.ExtractAsync(redacted, CancellationToken.None));
                    var extVal = ReportAnalysisWorkflowService.ValidateAndGroundExtraction(redacted, extRaw.Payload);

                    var swAssess = Stopwatch.StartNew();
                    var (assessRaw, assCalls, assRetries) = await throttle.ExecuteChatAsync(() => assessor!.AssessAsync(
                        new AssessmentAiInput(redacted, extVal, [], null),
                        CancellationToken.None));
                    swAssess.Stop();

                    var assessVal = ReportAnalysisWorkflowService.ValidateAssessmentOutput(redacted, assessRaw.Payload, []);
                    swTotal.Stop();

                    outcome = new SingleEvalOutcome(
                        baseline,
                        rec,
                        assessVal.RiskLevel,
                        [],
                        (extRaw.Payload.Indicators?.Count ?? 0) + (assessRaw.Payload.MatchedIndicators?.Count ?? 0),
                        extVal.Indicators.Count + assessVal.MatchedIndicators.Count,
                        swTotal.ElapsedMilliseconds,
                        swAssess.ElapsedMilliseconds,
                        (extRaw.PromptTokens ?? 0) + (assessRaw.PromptTokens ?? 0),
                        (extRaw.CompletionTokens ?? 0) + (assessRaw.CompletionTokens ?? 0),
                        0,
                        2,
                        false,
                        null,
                        EmbeddingUsageReported: true,
                        ActualProviderHttpCalls: extCalls + assCalls,
                        RetryCalls: extRetries + assRetries);
                }
                else
                {
                    SharedPipelineStageResult stage;
                    int stageActualHttp = 0, stageRetries = 0;
                    if (isPairedAblation && baseline is "D_NO_CARDS" or "D" && pairedAblationSharedStage.TryGetValue(rec.Id, out var cachedStage))
                    {
                        stage = cachedStage;
                    }
                    else
                    {
                        var swStage = Stopwatch.StartNew();
                        var (extRaw, extCalls, extRetries) = await throttle.ExecuteChatAsync(() => extractor!.ExtractAsync(redacted, CancellationToken.None));
                        var extVal = ReportAnalysisWorkflowService.ValidateAndGroundExtraction(redacted, extRaw.Payload);
                        var desc = DescriptorBuilder.BuildReportDescriptor(extVal);
                        var (emb, embCalls, embRetries) = await throttle.ExecuteEmbedAsync(() => embedder!.EmbedAsync(desc, CancellationToken.None));
                        swStage.Stop();

                        stageActualHttp = extCalls + embCalls;
                        stageRetries = extRetries + embRetries;

                        stage = new SharedPipelineStageResult(
                            extVal,
                            emb.Vector,
                            extRaw.Payload.Indicators?.Count ?? 0,
                            extVal.Indicators.Count,
                            extRaw.PromptTokens ?? 0,
                            extRaw.CompletionTokens ?? 0,
                            emb.PromptTokens ?? 0,
                            emb.PromptTokens.HasValue,
                            swStage.ElapsedMilliseconds);

                        if (isPairedAblation && baseline is "D_NO_CARDS" or "D")
                        {
                            pairedAblationSharedStage[rec.Id] = stage;
                            setupState.SharedPairedStages[rec.Id] = stage;
                            SaveSetupCheckpoint();
                        }
                    }

                    var retrievedCards = new List<RetrievedCardContext>();
                    List<RetrievedReportContext>? retrievedReports = null;
                    var top5Patterns = new List<string>();

                    if (baseline == "C")
                    {
                        var rankedReports = supportReportEmbeddings
                            .Select(s => (s.Item, s.Ext, Sim: VectorSearchService.ComputeCosineSimilarity(stage.Embedding, s.Vec)))
                            .Where(x => x.Sim >= aiOpts.MinimumSimilarity)
                            .OrderByDescending(x => x.Sim)
                            .Take(aiOpts.TopK)
                            .ToList();

                        retrievedReports = rankedReports
                            .Select(x => new RetrievedReportContext(
                                Guid.Empty,
                                Math.Round(x.Sim, 3),
                                x.Ext.SuspectedType,
                                x.Ext.BehaviorSteps,
                                x.Item.Text[..Math.Min(140, x.Item.Text.Length)]))
                            .ToList();

                        top5Patterns = rankedReports
                            .Where(x => x.Item.PatternId is not null)
                            .Select(x => x.Item.PatternId!)
                            .Distinct(StringComparer.Ordinal)
                            .Take(5)
                            .ToList();
                    }
                    else if (baseline == "D")
                    {
                        var rankedCards = supportCardEmbeddings
                            .Select(c => (c.CardGuid, c.Card, c.Dto, Sim: VectorSearchService.ComputeCosineSimilarity(stage.Embedding, c.Vec)))
                            .Where(x => x.Sim >= aiOpts.MinimumSimilarity)
                            .OrderByDescending(x => x.Sim)
                            .Take(aiOpts.TopK)
                            .ToList();

                        top5Patterns = rankedCards.Select(x => x.Card.PatternId).ToList();
                        retrievedCards = rankedCards
                            .Select(x => new RetrievedCardContext(x.CardGuid, x.CardGuid, x.Card.PatternId, 1, x.Sim, x.Dto))
                            .ToList();
                    }

                    var swAssess = Stopwatch.StartNew();
                    var (assessRaw, assCalls, assRetries) = await throttle.ExecuteChatAsync(() => assessor!.AssessAsync(
                        new AssessmentAiInput(redacted, stage.ValidatedExtraction, retrievedCards, retrievedReports),
                        CancellationToken.None));
                    swAssess.Stop();

                    var assessVal = ReportAnalysisWorkflowService.ValidateAssessmentOutput(redacted, assessRaw.Payload, retrievedCards);
                    swTotal.Stop();

                    outcome = new SingleEvalOutcome(
                        baseline,
                        rec,
                        assessVal.RiskLevel,
                        top5Patterns,
                        stage.EmittedQuotes + (assessRaw.Payload.MatchedIndicators?.Count ?? 0),
                        stage.GroundedQuotes + assessVal.MatchedIndicators.Count,
                        stage.StageLatencyMs + swAssess.ElapsedMilliseconds,
                        swAssess.ElapsedMilliseconds,
                        stage.PromptTokens + (assessRaw.PromptTokens ?? 0),
                        stage.CompletionTokens + (assessRaw.CompletionTokens ?? 0),
                        stage.EmbeddingTokens,
                        3,
                        false,
                        null,
                        EmbeddingUsageReported: stage.EmbeddingUsageReported,
                        ActualProviderHttpCalls: stageActualHttp + assCalls,
                        RetryCalls: stageRetries + assRetries);
                }

                outcomes.Add(outcome);
                var persisted = PersistedOutcomeRecord.FromOutcome(outcome);
                completedOutcomes[outcomeKey] = persisted;
                AppendOutcomeCheckpoint(persisted);
            }
            catch (QuotaExhaustedException qex)
            {
                swTotal.Stop();
                quotaStoppedEarly = true;
                quotaStopReason = qex.Message;
                Console.Error.WriteLine($"QUOTA_STOP: {qex.Message}. Checkpoint saved in: {runDir}");
                break;
            }
            catch (Exception ex)
            {
                swTotal.Stop();
                var sanitizedErr = ex is ApiProblemException ape ? ape.ErrorCode : ex.GetType().Name;
                var failedOutcome = new SingleEvalOutcome(
                    baseline, rec, "failed", [], 0, 0, swTotal.ElapsedMilliseconds, null, 0, 0, 0, 1, true, sanitizedErr,
                    EmbeddingUsageReported: false, ActualProviderHttpCalls: 1, RetryCalls: 0);
                outcomes.Add(failedOutcome);
                AppendOutcomeCheckpoint(PersistedOutcomeRecord.FromOutcome(failedOutcome));
            }
        }

        if (quotaStoppedEarly)
        {
            break;
        }

        foreach (var o in outcomes)
        {
            resultLines.Add(JsonSerializer.Serialize(new
            {
                baseline = o.Baseline,
                reportId = o.Record.Id,
                split = o.Record.Split,
                isAmbiguous = o.Record.IsAmbiguous,
                isScamGroundTruth = o.Record.IsScam,
                predictedRiskLevel = o.PredictedRisk,
                top5Patterns = o.Top5Patterns,
                emittedQuotes = o.TotalQuotesEmitted,
                groundedQuotes = o.GroundedQuotesVerified,
                latencyMs = o.LatencyMs,
                assessmentOnlyLatencyMs = o.AssessmentOnlyLatencyMs,
                promptTokens = o.PromptTokens,
                completionTokens = o.CompletionTokens,
                embeddingTokens = o.EmbeddingUsageReported ? (object)o.EmbeddingTokens : "not_reported",
                providerCalls = o.ProviderCalls,
                actualProviderHttpCalls = o.ActualProviderHttpCalls,
                retryCalls = o.RetryCalls,
                failed = o.Failed,
                errorCode = o.ErrorCode
            }, jsonLineOpts));
        }

        allMetrics[baseline] = EvaluationMetricsCalculator.Compute(
            outcomes,
            evalRecords,
            extractedHmacsByReport,
            knownSupportPatternIds,
            emitsCandidatePairs,
            performsPatternRetrieval,
            setupTokens,
            verifiedPricing);
    }

    if (quotaStoppedEarly)
    {
        WriteManifest("incomplete_quota_exhausted", quotaStopReason);
        Console.Error.WriteLine($"INCOMPLETE_RUN: Re-run with --resume-dir \"{runDir}\" after quota resets.");
        return 3;
    }

    File.WriteAllLines(Path.Combine(runDir, "results.jsonl"), resultLines, Encoding.UTF8);
    WriteManifest("completed");

    var fullMetricsPayload = new
    {
        runId,
        executedAtUtc = startedAtUtc,
        completedAtUtc = DateTimeOffset.UtcNow,
        status = "completed",
        datasetVariant,
        datasetFile = jsonlFile,
        datasetSha256,
        datasetLfSha256,
        supportCardsFile = cardsFile,
        supportCardsSha256 = cardsSha256,
        supportCardsLfSha256 = cardsLfSha256,
        split = targetSplit,
        splitContentSha256,
        aiMode,
        configSha256 = currentConfigSha256,
        isMockSmokeNotLiveBenchmark = aiMode != "live",
        pairedAblationReusedExtractionAndEmbedding = isPairedAblation && needsLlm,
        priorFailedAttemptsFromCheckpoint = new
        {
            failedRecordsCount = priorFailedCheckpointRecords,
            failedHttpCalls = priorFailedCheckpointHttpCalls,
            failedRetries = priorFailedCheckpointRetries
        },
        setupAccounting = new
        {
            chatHttpCalls = setupState.SetupChatHttpCalls,
            chatRetries = setupState.SetupChatRetries,
            embedHttpCalls = setupState.SetupEmbedHttpCalls,
            embedRetries = setupState.SetupEmbedRetries,
            setupEmbeddingUsageStatus = ResolveSetupEmbeddingUsageStatus()
        },
        frozenConfig = currentConfig,
        investigationTimeSeconds = "N/A (requires consented paired human analyst study)",
        baselines = allMetrics
    };

    File.WriteAllText(Path.Combine(runDir, "metrics.json"), JsonSerializer.Serialize(fullMetricsPayload, jsonOpts), Encoding.UTF8);
    File.WriteAllText(Path.Combine(runDir, "summary.md"), RenderMarkdownSummary(runId, datasetVariant, targetSplit, aiMode, datasetSha256, allMetrics), Encoding.UTF8);

    Console.WriteLine($"Evaluation complete. Artifacts written to: {runDir}");
    foreach (var (k, m) in allMetrics)
    {
        Console.WriteLine($"[{k}] Coverage={m.CoverageRate} (DecidedNonAmbig={m.DecidedNonAmbiguousSamples}, DecidedAmbig={m.DecidedAmbiguousSamples}, Abstain={m.AbstainedCount}, Err={m.ErrorCount}) | DecidedF1={m.DecidedF1} | PessF1={m.AllSamplePessimisticF1} | DecidedFPR={m.DecidedFalsePositiveRate} | PatRecall@5={m.PatternRecallAt5} | EmbUsage={m.EmbeddingUsageStatus} | HttpCalls={m.ActualProviderHttpCalls} (Retries={m.RetryCalls})");
    }
    return 0;
}
catch (QuotaExhaustedException qex)
{
    WriteManifest("incomplete_quota_exhausted", qex.Message);
    Console.Error.WriteLine($"QUOTA_STOP_SETUP: {qex.Message}. Re-run with --resume-dir \"{runDir}\" after quota resets.");
    return 3;
}

static bool ConfigsMatch(FrozenConfigSnapshot a, FrozenConfigSnapshot b)
{
    static string NormProto(string? p) => string.IsNullOrWhiteSpace(p) ? "OpenAiChatCompletions" : p.Trim();
    static string NormUrl(string? u) => string.IsNullOrWhiteSpace(u) ? string.Empty : u.Trim().TrimEnd('/');

    var protoA = NormProto(a.ChatProtocol);
    var protoB = NormProto(b.ChatProtocol);
    var effEmbA = string.IsNullOrWhiteSpace(a.EmbeddingBaseUrl) ? NormUrl(a.BaseUrl) : NormUrl(a.EmbeddingBaseUrl);
    var effEmbB = string.IsNullOrWhiteSpace(b.EmbeddingBaseUrl) ? NormUrl(b.BaseUrl) : NormUrl(b.EmbeddingBaseUrl);
    var hybridActive = !string.Equals(protoA, "OpenAiChatCompletions", StringComparison.OrdinalIgnoreCase)
                       || !string.Equals(effEmbA, NormUrl(a.BaseUrl), StringComparison.OrdinalIgnoreCase);

    return string.Equals(a.Provider, b.Provider, StringComparison.OrdinalIgnoreCase)
           && string.Equals(a.ChatModel, b.ChatModel, StringComparison.Ordinal)
           && string.Equals(a.EmbeddingModel, b.EmbeddingModel, StringComparison.Ordinal)
           && a.EmbeddingDimension == b.EmbeddingDimension
           && string.Equals(a.PromptVersion, b.PromptVersion, StringComparison.Ordinal)
           && string.Equals(a.DescriptorVersion, b.DescriptorVersion, StringComparison.Ordinal)
           && a.TopK == b.TopK
           && Math.Abs(a.MinimumSimilarity - b.MinimumSimilarity) < 1e-9
           && string.Equals(protoA, protoB, StringComparison.OrdinalIgnoreCase)
           && string.Equals(effEmbA, effEmbB, StringComparison.OrdinalIgnoreCase)
           && (!hybridActive || string.Equals(NormUrl(a.BaseUrl), NormUrl(b.BaseUrl), StringComparison.OrdinalIgnoreCase));
}

static string ComputeConfigSha256(FrozenConfigSnapshot cfg)
{
    var normProto = string.IsNullOrWhiteSpace(cfg.ChatProtocol) ? "OpenAiChatCompletions" : cfg.ChatProtocol.Trim();
    var normEmbUrl = string.IsNullOrWhiteSpace(cfg.EmbeddingBaseUrl) ? cfg.BaseUrl : cfg.EmbeddingBaseUrl;
    var isLegacyV4Shape = string.Equals(normProto, "OpenAiChatCompletions", StringComparison.OrdinalIgnoreCase)
                          && string.Equals(normEmbUrl.TrimEnd('/'), cfg.BaseUrl.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);

    // Keep exact V4 canonical string when OpenAI-compatible single-endpoint config is active so M1.4 frozen hashes stay invariant
    var canonical = isLegacyV4Shape
        ? string.Create(CultureInfo.InvariantCulture, $"{cfg.Provider}|{cfg.ChatModel}|{cfg.EmbeddingModel}|{cfg.EmbeddingDimension}|{cfg.PromptVersion}|{cfg.DescriptorVersion}|{cfg.TopK}|{cfg.MinimumSimilarity:0.####}")
        : string.Create(CultureInfo.InvariantCulture, $"{cfg.Provider}|{cfg.ChatModel}|{cfg.EmbeddingModel}|{cfg.EmbeddingDimension}|{cfg.PromptVersion}|{cfg.DescriptorVersion}|{cfg.TopK}|{cfg.MinimumSimilarity:0.####}|{normProto}|{cfg.BaseUrl.TrimEnd('/')}|{normEmbUrl.TrimEnd('/')}");

    return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
}

static async Task<int> RunLiveSmokeAsync(Dictionary<string, string> argsMap, JsonSerializerOptions jsonOpts, string repoRoot)
{
    var aiOpts = LoadAiOptionsFromEnv("live");
    if (HasLiveCredentialGap(aiOpts, out var credReason))
    {
        Console.Error.WriteLine($"BLOCKED: {credReason} No fake live smoke generated.");
        return 2;
    }

    var chatDelayMs = int.TryParse(argsMap.GetValueOrDefault("chat-delay-ms"), out var cd) && cd >= 0
        ? cd
        : (aiOpts.MinChatSpacingMs > 0 ? aiOpts.MinChatSpacingMs : aiOpts.MinRequestSpacingMs);
    var embedDelayMs = int.TryParse(argsMap.GetValueOrDefault("embed-delay-ms"), out var ed) && ed >= 0
        ? ed
        : (aiOpts.MinEmbeddingSpacingMs > 0 ? aiOpts.MinEmbeddingSpacingMs : aiOpts.MinRequestSpacingMs);
    var maxRetries = int.TryParse(argsMap.GetValueOrDefault("max-retries"), out var mr) && mr >= 0 ? Math.Min(mr, 5) : 1;

    // Enforce spacing cleanly once via ProviderThrottleGuard
    var runnerClientOpts = new AiOptions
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
        MaxRetriesPerCall = aiOpts.MaxRetriesPerCall,
        MinRequestSpacingMs = 0,
        MinChatSpacingMs = 0,
        MinEmbeddingSpacingMs = 0,
        PromptVersion = aiOpts.PromptVersion,
        DescriptorVersion = aiOpts.DescriptorVersion
    };

    using var http = new HttpClient();
    var client = new OpenAiProviderClient(http, Options.Create(runnerClientOpts), NullLogger<OpenAiProviderClient>.Instance);
    var throttle = new ProviderThrottleGuard(chatDelayMs, embedDelayMs, maxRetries);
    var ops = new List<object>();

    var totalChatCalls = 0;
    var totalChatRetries = 0;
    var totalEmbedCalls = 0;
    var totalEmbedRetries = 0;
    var totalPromptTokens = 0;
    var totalCompletionTokens = 0;
    var totalEmbeddingTokens = 0;
    var embeddingUsageReportedCount = 0;

    const string abstractSample = "[DỮ LIỆU GIẢ LẬP] Mô tả trừu tượng: người gửi mạo danh bộ phận hỗ trợ đơn hàng lỗi, thông báo hoàn tiền và yêu cầu nộp phí xác minh trước 500000 VND vào DEMO_ACCOUNT_SMOKE_01.";

    // 1. Extract
    var (ext, extCalls, extRetries) = await throttle.ExecuteChatAsync(() => client.ExtractAsync(abstractSample, CancellationToken.None));
    totalChatCalls += extCalls; totalChatRetries += extRetries;
    totalPromptTokens += ext.PromptTokens ?? 0; totalCompletionTokens += ext.CompletionTokens ?? 0;
    var validatedExt = ReportAnalysisWorkflowService.ValidateAndGroundExtraction(abstractSample, ext.Payload);
    ops.Add(new
    {
        operation = "extract",
        model = ext.Model,
        latencyMs = ext.DurationMs,
        promptTokens = ext.PromptTokens,
        completionTokens = ext.CompletionTokens,
        rawIndicators = ext.Payload.Indicators?.Count ?? 0,
        groundedIndicators = validatedExt.Indicators.Count,
        httpCalls = extCalls,
        retries = extRetries
    });

    // 2. Report Embedding
    var desc = DescriptorBuilder.BuildReportDescriptor(validatedExt);
    var (emb, embCalls, embRetries) = await throttle.ExecuteEmbedAsync(() => client.EmbedAsync(desc, CancellationToken.None));
    totalEmbedCalls += embCalls; totalEmbedRetries += embRetries;
    if (emb.PromptTokens.HasValue) { totalEmbeddingTokens += emb.PromptTokens.Value; embeddingUsageReportedCount++; }
    var norm = Math.Sqrt(emb.Vector.Sum(v => (double)v * v));
    ops.Add(new
    {
        operation = "report_embed",
        model = emb.Model,
        latencyMs = emb.DurationMs,
        promptTokens = emb.PromptTokens,
        dimension = emb.Vector.Length,
        l2Norm = Math.Round(norm, 6),
        httpCalls = embCalls,
        retries = embRetries
    });

    // 3. Assessment without Pattern Cards (baseline D_NO_CARDS / B)
    var (assessNoRag, noRagCalls, noRagRetries) = await throttle.ExecuteChatAsync(
        () => client.AssessAsync(new AssessmentAiInput(abstractSample, validatedExt, []), CancellationToken.None));
    totalChatCalls += noRagCalls; totalChatRetries += noRagRetries;
    totalPromptTokens += assessNoRag.PromptTokens ?? 0; totalCompletionTokens += assessNoRag.CompletionTokens ?? 0;
    var valNoRag = ReportAnalysisWorkflowService.ValidateAssessmentOutput(abstractSample, assessNoRag.Payload, []);
    ops.Add(new
    {
        operation = "assess_no_rag",
        model = assessNoRag.Model,
        latencyMs = assessNoRag.DurationMs,
        promptTokens = assessNoRag.PromptTokens,
        completionTokens = assessNoRag.CompletionTokens,
        riskLevel = valNoRag.RiskLevel,
        groundedIndicators = valNoRag.MatchedIndicators.Count,
        citedCount = valNoRag.CitedCards.Count,
        httpCalls = noRagCalls,
        retries = noRagRetries
    });

    // 4. Pattern Draft
    var srcId = Guid.NewGuid();
    var anaId = Guid.NewGuid();
    var (draft, draftCalls, draftRetries) = await throttle.ExecuteChatAsync(
        () => client.ProposeAsync(new DraftAiInput([new DraftSourceReportInput(srcId, anaId, abstractSample, validatedExt)]), CancellationToken.None));
    totalChatCalls += draftCalls; totalChatRetries += draftRetries;
    totalPromptTokens += draft.PromptTokens ?? 0; totalCompletionTokens += draft.CompletionTokens ?? 0;
    ops.Add(new
    {
        operation = "pattern_draft",
        model = draft.Model,
        latencyMs = draft.DurationMs,
        promptTokens = draft.PromptTokens,
        completionTokens = draft.CompletionTokens,
        sourceRefsCount = draft.ProposedContent.SourceRefs?.Count ?? 0,
        exclusionConditionsCount = draft.ProposedContent.ExclusionConditions?.Count ?? 0,
        httpCalls = draftCalls,
        retries = draftRetries
    });

    // 5. Approval Pattern Embedding (spaced by embedDelayMs = 1000ms)
    var patDesc = DescriptorBuilder.BuildPatternDescriptor(draft.ProposedContent);
    var (patEmb, patEmbCalls, patEmbRetries) = await throttle.ExecuteEmbedAsync(() => client.EmbedAsync(patDesc, CancellationToken.None));
    totalEmbedCalls += patEmbCalls; totalEmbedRetries += patEmbRetries;
    if (patEmb.PromptTokens.HasValue) { totalEmbeddingTokens += patEmb.PromptTokens.Value; embeddingUsageReportedCount++; }
    var patNorm = Math.Sqrt(patEmb.Vector.Sum(v => (double)v * v));
    ops.Add(new
    {
        operation = "approval_embed",
        model = patEmb.Model,
        latencyMs = patEmb.DurationMs,
        promptTokens = patEmb.PromptTokens,
        dimension = patEmb.Vector.Length,
        l2Norm = Math.Round(patNorm, 6),
        httpCalls = patEmbCalls,
        retries = patEmbRetries
    });

    // 6. Assessment WITH RAG Pattern Card
    var cardCtx = new RetrievedCardContext(Guid.NewGuid(), Guid.NewGuid(), "PAT-SMOKE", 1, 0.85, draft.ProposedContent);
    var (assessWithRag, ragCalls, ragRetries) = await throttle.ExecuteChatAsync(
        () => client.AssessAsync(new AssessmentAiInput(abstractSample, validatedExt, [cardCtx]), CancellationToken.None));
    totalChatCalls += ragCalls; totalChatRetries += ragRetries;
    totalPromptTokens += assessWithRag.PromptTokens ?? 0; totalCompletionTokens += assessWithRag.CompletionTokens ?? 0;
    var valWithRag = ReportAnalysisWorkflowService.ValidateAssessmentOutput(abstractSample, assessWithRag.Payload, [cardCtx]);
    ops.Add(new
    {
        operation = "assess_with_rag",
        model = assessWithRag.Model,
        latencyMs = assessWithRag.DurationMs,
        promptTokens = assessWithRag.PromptTokens,
        completionTokens = assessWithRag.CompletionTokens,
        riskLevel = valWithRag.RiskLevel,
        groundedIndicators = valWithRag.MatchedIndicators.Count,
        citedCount = valWithRag.CitedCards.Count,
        httpCalls = ragCalls,
        retries = ragRetries
    });

    var outFile = argsMap.TryGetValue("out", out var customOut) && !string.IsNullOrWhiteSpace(customOut)
        ? Path.GetFullPath(customOut)
        : Path.Combine(repoRoot, "docs", "evidence", $"hybrid-live-smoke-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json");
    Directory.CreateDirectory(Path.GetDirectoryName(outFile)!);

    var sanitizedChatUrl = SanitizeEndpointUrl(aiOpts.BaseUrl);
    var sanitizedEmbUrl = SanitizeEndpointUrl(!string.IsNullOrWhiteSpace(aiOpts.EmbeddingBaseUrl) ? aiOpts.EmbeddingBaseUrl : aiOpts.BaseUrl);

    File.WriteAllText(outFile, JsonSerializer.Serialize(new
    {
        timestampUtc = DateTimeOffset.UtcNow,
        status = "PASS_LIVE",
        provider = aiOpts.Provider,
        chatProtocol = aiOpts.ChatProtocol,
        chatBaseUrl = sanitizedChatUrl,
        embeddingBaseUrl = sanitizedEmbUrl,
        configuredChatModel = aiOpts.ChatModel,
        configuredEmbeddingModel = aiOpts.EmbeddingModel,
        embeddingDimension = aiOpts.EmbeddingDimension,
        modelIdentityUnverifiedViaGateway = !IsOfficialFirstPartyEndpoint(sanitizedChatUrl),
        throttling = new { chatDelayMs, embedDelayMs, maxRetries, timeoutSeconds = aiOpts.TimeoutSeconds },
        summary = new
        {
            operationsCount = ops.Count,
            totalChatHttpCalls = totalChatCalls,
            totalChatRetries = totalChatRetries,
            totalEmbedHttpCalls = totalEmbedCalls,
            totalEmbedRetries = totalEmbedRetries,
            totalPromptTokens,
            totalCompletionTokens,
            embeddingUsageStatus = embeddingUsageReportedCount == 2 ? "reported" : embeddingUsageReportedCount == 0 ? "not_reported" : "partial",
            totalEmbeddingTokens
        },
        operations = ops
    }, jsonOpts));

    Console.WriteLine($"PASS_LIVE: Sanitized live smoke report written to {outFile}");
    return 0;
}

static AiOptions LoadAiOptionsFromEnv(string aiMode)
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

static bool HasLiveCredentialGap(AiOptions aiOpts, out string reason)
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

static string SanitizeEndpointUrl(string url)
{
    if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri))
    {
        return (url ?? string.Empty).Trim();
    }
    var b = new UriBuilder(uri) { UserName = string.Empty, Password = string.Empty, Query = string.Empty, Fragment = string.Empty };
    return b.Uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
}

static bool IsOfficialFirstPartyEndpoint(string url)
{
    if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
    return string.Equals(uri.Host, "generativelanguage.googleapis.com", StringComparison.OrdinalIgnoreCase) ||
           string.Equals(uri.Host, "api.openai.com", StringComparison.OrdinalIgnoreCase);
}

static void TryPopulateEnvFromDotEnv(string repoRoot)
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

static PricingRatesUsdPerMillion? TryLoadVerifiedPricingFromEnv()
{
    if (double.TryParse(Environment.GetEnvironmentVariable("EVAL_PRICE_INPUT_PER_1M"), out var pIn) &&
        double.TryParse(Environment.GetEnvironmentVariable("EVAL_PRICE_OUTPUT_PER_1M"), out var pOut) &&
        double.TryParse(Environment.GetEnvironmentVariable("EVAL_PRICE_EMBED_PER_1M"), out var pEmb))
    {
        return new PricingRatesUsdPerMillion(pIn, pOut, pEmb);
    }
    return null;
}

static (string Risk, List<string> Quotes) RunRuleBaselineA(
    string redacted,
    HashSet<string> reportHmacs,
    HashSet<string> supportBlacklistHmacs)
{
    var lower = redacted.ToLowerInvariant();
    var quotes = new List<string>();
    var matchedBlacklist = reportHmacs.Overlaps(supportBlacklistHmacs);

    var ruleKeywords = new[]
    {
        "phí xác minh", "phí kích hoạt", "phí giải ngân", "nộp phí trước",
        "khóa tài khoản khẩn", "lợi nhuận cam kết", "rút vốn cần nộp",
        "chuyển giúp vào tài khoản khác", "mượn gấp"
    };

    foreach (var kw in ruleKeywords)
    {
        var idx = lower.IndexOf(kw, StringComparison.Ordinal);
        if (idx >= 0) quotes.Add(redacted.Substring(idx, kw.Length));
    }

    if (matchedBlacklist || quotes.Count > 0 || lower.Contains("hoàn tiền") || lower.Contains("công an") || lower.Contains("nhiệm vụ"))
    {
        return (DomainStates.RiskLevel.Suspicious, quotes);
    }

    return (DomainStates.RiskLevel.NoClearIndicators, quotes);
}

static string RenderMarkdownSummary(
    string runId,
    string datasetVariant,
    string split,
    string aiMode,
    string datasetHash,
    Dictionary<string, BaselineMetricsSummary> metrics)
{
    var sb = new StringBuilder();
    sb.AppendLine($"# ScamGraph V4/V5 Evaluation Summary — `{runId}`");
    sb.AppendLine();
    sb.AppendLine($"- **Dataset:** `{datasetVariant}` (`{datasetHash}`) | **Split:** `{split}` | **AI Mode:** `{aiMode}`");
    sb.AppendLine("- **Methodology Note:** `Decided*` binary metrics (`TP/FP/TN/FN`) evaluate strictly over decided **non-ambiguous** samples (`DecidedNonAmbig = TP+FP+TN+FN`); ambiguous samples are tracked separately (`DecidedAmbig`, `AbstainAmbig`) and never counted in binary confusion. `insufficient_information` (abstain) and `failed` (error) are never treated as True Negatives. Embedding usage is marked `not_reported` when the provider omits usage fields.");
    sb.AppendLine();
    sb.AppendLine("| Baseline | N (NonAmbig/Ambig) | Coverage (DecNonAmbig/DecAmbig) | Abstain | Error | TP/FP/TN/FN | Decided F1 | All-Sample Pess F1 | Decided FPR | Pat Recall@5 | Evid Pair F1 | Quote Grounded | Med/P95 (ms) | Embed Usage | Logical/HTTP (Retries) |");
    sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
    foreach (var (k, m) in metrics)
    {
        sb.AppendLine($"| `{k}` | {m.TotalSamples} ({m.NonAmbiguousSamples}/{m.AmbiguousSamples}) | {m.CoverageRate} ({m.DecidedNonAmbiguousSamples}/{m.DecidedAmbiguousSamples}) | {m.AbstainRate} ({m.AbstainedCount}) | {m.ErrorRate} ({m.ErrorCount}) | {m.DecidedTruePositives}/{m.DecidedFalsePositives}/{m.DecidedTrueNegatives}/{m.DecidedFalseNegatives} | {m.DecidedF1} | {m.AllSamplePessimisticF1} | {m.DecidedFalsePositiveRate} | {m.PatternRecallAt5} | {m.EvidencePairF1} | {m.QuoteExistenceRate} | {m.MedianLatencyMs}/{m.P95LatencyMs} | {m.EmbeddingUsageStatus} | {m.TotalProviderCalls}/{m.ActualProviderHttpCalls} ({m.RetryCalls}) |");
    }
    return sb.ToString();
}

static Dictionary<string, string> ParseArgs(string[] rawArgs)
{
    var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    for (var i = 0; i < rawArgs.Length; i++)
    {
        if (rawArgs[i].StartsWith("--") && i + 1 < rawArgs.Length && !rawArgs[i + 1].StartsWith("--"))
        {
            map[rawArgs[i][2..]] = rawArgs[i + 1];
            i++;
        }
    }
    return map;
}

static string FindRepoRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null)
    {
        if (File.Exists(Path.Combine(dir.FullName, "ScamGraph.sln"))) return dir.FullName;
        dir = dir.Parent;
    }
    return Directory.GetCurrentDirectory();
}

internal sealed class QuotaExhaustedException(string message) : Exception(message);

internal sealed class ProviderThrottleGuard(int chatDelayMs, int embedDelayMs, int maxRetries)
{
    private DateTimeOffset _lastChat = DateTimeOffset.MinValue;
    private DateTimeOffset _lastEmbed = DateTimeOffset.MinValue;
    private int _consecutive429s;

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
            try
            {
                var res = await action();
                if (isChat) _lastChat = DateTimeOffset.UtcNow;
                else _lastEmbed = DateTimeOffset.UtcNow;
                _consecutive429s = 0;
                return (res, calls, retries);
            }
            catch (ApiProblemException ex) when (ex.ErrorCode is "AI_UPSTREAM_429" or "AI_UPSTREAM_503" or "AI_PROVIDER_TIMEOUT")
            {
                if (isChat) _lastChat = DateTimeOffset.UtcNow;
                else _lastEmbed = DateTimeOffset.UtcNow;

                var is429 = ex.ErrorCode == "AI_UPSTREAM_429";
                if (is429) _consecutive429s++;

                if (attempt < maxRetries)
                {
                    retries++;
                    var backoffSec = Math.Min(30, (int)Math.Pow(2, attempt + 1) * 2); // 4s, 8s, 16s, 30s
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

internal sealed record FrozenConfigSnapshot(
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
    bool ModelIdentityUnverifiedViaGateway = false);

internal sealed record CachedSupportReport(
    ExtractionSchemaDto Extraction,
    float[] Vector,
    int? EmbeddingTokens);

internal sealed record CachedSupportCard(
    float[] Vector,
    int? EmbeddingTokens);

internal sealed class SetupCheckpointState
{
    public int SetupChatHttpCalls { get; set; }
    public int SetupChatRetries { get; set; }
    public int SetupEmbedHttpCalls { get; set; }
    public int SetupEmbedRetries { get; set; }
    public Dictionary<string, CachedSupportReport> SupportReports { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, CachedSupportCard> SupportCards { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, SharedPipelineStageResult> SharedPairedStages { get; set; } = new(StringComparer.Ordinal);
}

internal sealed record PersistedOutcomeRecord(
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

internal sealed record SharedPipelineStageResult(
    ExtractionSchemaDto ValidatedExtraction,
    float[] Embedding,
    int EmittedQuotes,
    int GroundedQuotes,
    int PromptTokens,
    int CompletionTokens,
    int EmbeddingTokens,
    bool EmbeddingUsageReported,
    long StageLatencyMs);
