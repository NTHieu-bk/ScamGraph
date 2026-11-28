using System.Diagnostics;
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

if (args.Contains("--live-smoke", StringComparer.OrdinalIgnoreCase))
{
    return await RunLiveSmokeAsync(jsonOpts);
}

var argsMap = ParseArgs(args);
var requestedBaseline = (argsMap.GetValueOrDefault("baseline") ?? "A").ToUpperInvariant();
var targetSplit = (argsMap.GetValueOrDefault("split") ?? "test").ToLowerInvariant();
var datasetVariant = (argsMap.GetValueOrDefault("dataset") ?? "v1").ToLowerInvariant();
var aiMode = (argsMap.GetValueOrDefault("ai-mode") ?? Environment.GetEnvironmentVariable("AI__Mode") ?? "live").ToLowerInvariant();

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

var repoRoot = FindRepoRoot();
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
var knownSupportPatternIds = supportCards.Select(c => c.PatternId).ToHashSet(StringComparer.Ordinal);

var datasetSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(jsonlPath)));
var cardsSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(cardsPath)));
var splitContentSha256 = DatasetIntegrityValidator.ComputeSplitSha256(evalRecords);

var aiOpts = LoadAiOptionsFromEnv(aiMode);
var verifiedPricing = TryLoadVerifiedPricingFromEnv();

var baselinesToRun = requestedBaseline switch
{
    "ALL" => new[] { "A", "B", "C", "D_NO_CARDS", "D" },
    "D" => new[] { "D_NO_CARDS", "D" },
    _ => new[] { requestedBaseline }
};

var needsLlm = baselinesToRun.Any(b => b != "A");
if (needsLlm && aiMode == "live" && string.IsNullOrWhiteSpace(aiOpts.ApiKey))
{
    Console.Error.WriteLine("BLOCKED: Baselines B/C/D_NO_CARDS/D require a real AI__ApiKey when AI__Mode=live. Refusing to fabricate LLM benchmark scores.");
    return 2;
}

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
        var live = new OpenAiProviderClient(httpClient, Options.Create(aiOpts), NullLogger<OpenAiProviderClient>.Instance);
        extractor = live;
        embedder = live;
        assessor = live;
    }
}

var redactionService = new RedactionAndEntityService();
var evalWorkspaceId = Guid.Parse("11111111-2222-3333-4444-555555555555");
const string evalHmacSecret = "EVAL_SYNTHETIC_WORKSPACE_HMAC_KEY";

var modeSuffix = aiMode == "mock_smoke" ? "-MOCK-SMOKE" : "-live";
var runId = $"run-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{datasetVariant}-{requestedBaseline.ToLowerInvariant()}-{targetSplit}{modeSuffix}";
var runDir = Path.Combine(outRoot, runId);
Directory.CreateDirectory(runDir);

var allMetrics = new Dictionary<string, BaselineMetricsSummary>();
var resultLines = new List<string>();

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

if (needsLlm && embedder is not null && extractor is not null)
{
    if (baselinesToRun.Contains("C"))
    {
        foreach (var sr in supportRecords)
        {
            var red = redactionService.ValidateAndRedact(sr.Text, 4000);
            var extRaw = await extractor.ExtractAsync(red.RedactedText, CancellationToken.None);
            var extVal = ReportAnalysisWorkflowService.ValidateAndGroundExtraction(red.RedactedText, extRaw.Payload);
            var desc = DescriptorBuilder.BuildReportDescriptor(extVal);
            var emb = await embedder.EmbedAsync(desc, CancellationToken.None);
            setupSupportReportEmbedTokens += emb.PromptTokens ?? 0;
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
            var desc = DescriptorBuilder.BuildPatternDescriptor(dto);
            var emb = await embedder.EmbedAsync(desc, CancellationToken.None);
            setupSupportCardEmbedTokens += emb.PromptTokens ?? 0;
            supportCardEmbeddings.Add((cardGuid, sc, dto, emb.Vector));
        }
    }
}

// Paired ablation cache so D_NO_CARDS and D share identical extraction + report embedding per report
var pairedAblationSharedStage = new Dictionary<string, SharedPipelineStageResult>(StringComparer.Ordinal);
var isPairedAblation = baselinesToRun.Contains("D_NO_CARDS") && baselinesToRun.Contains("D");

foreach (var baseline in baselinesToRun)
{
    var outcomes = new List<SingleEvalOutcome>();
    var extractedHmacsByReport = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
    var emitsCandidatePairs = baseline is "A" or "C" or "D_NO_CARDS" or "D";
    var performsPatternRetrieval = baseline is "C" or "D";
    var setupTokens = baseline == "C" ? setupSupportReportEmbedTokens : baseline == "D" ? setupSupportCardEmbedTokens : 0;

    foreach (var rec in evalRecords)
    {
        var swTotal = Stopwatch.StartNew();
        var redacted = redactionService.ValidateAndRedact(rec.Text, 4000).RedactedText;
        var entities = redactionService.ExtractVerifiedDemoIdentifiers(redacted, evalWorkspaceId, evalHmacSecret);
        extractedHmacsByReport[rec.Id] = entities
            .Where(e => !e.IsGenericExcluded)
            .Select(e => $"{e.Kind}:{e.NormalizedKeyHmac}")
            .ToHashSet(StringComparer.Ordinal);

        try
        {
            if (baseline == "A")
            {
                var (risk, quotes) = RunRuleBaselineA(redacted, extractedHmacsByReport[rec.Id], supportKnownHmacs);
                swTotal.Stop();
                var groundedCount = quotes.Count(q => RedactionAndEntityService.ResolveUniqueQuoteSpan(redacted, q) is not null);
                outcomes.Add(new SingleEvalOutcome(
                    baseline, rec, risk, [], quotes.Count, groundedCount,
                    swTotal.ElapsedMilliseconds, null, 0, 0, 0, 0, false, null));
            }
            else if (baseline == "B")
            {
                var extRaw = await extractor!.ExtractAsync(redacted, CancellationToken.None);
                var extVal = ReportAnalysisWorkflowService.ValidateAndGroundExtraction(redacted, extRaw.Payload);

                var swAssess = Stopwatch.StartNew();
                var assessRaw = await assessor!.AssessAsync(
                    new AssessmentAiInput(redacted, extVal, [], null),
                    CancellationToken.None);
                swAssess.Stop();

                var assessVal = ReportAnalysisWorkflowService.ValidateAssessmentOutput(redacted, assessRaw.Payload, []);
                swTotal.Stop();

                outcomes.Add(new SingleEvalOutcome(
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
                    null));
            }
            else
            {
                // C, D_NO_CARDS, and D all run the full extraction + descriptor + report embedding pipeline!
                SharedPipelineStageResult stage;
                if (isPairedAblation && baseline is "D_NO_CARDS" or "D" && pairedAblationSharedStage.TryGetValue(rec.Id, out var cachedStage))
                {
                    stage = cachedStage;
                }
                else
                {
                    var swStage = Stopwatch.StartNew();
                    var extRaw = await extractor!.ExtractAsync(redacted, CancellationToken.None);
                    var extVal = ReportAnalysisWorkflowService.ValidateAndGroundExtraction(redacted, extRaw.Payload);
                    var desc = DescriptorBuilder.BuildReportDescriptor(extVal);
                    var emb = await embedder!.EmbedAsync(desc, CancellationToken.None);
                    swStage.Stop();

                    stage = new SharedPipelineStageResult(
                        extVal,
                        emb.Vector,
                        extRaw.Payload.Indicators?.Count ?? 0,
                        extVal.Indicators.Count,
                        extRaw.PromptTokens ?? 0,
                        extRaw.CompletionTokens ?? 0,
                        emb.PromptTokens ?? 0,
                        swStage.ElapsedMilliseconds);

                    if (isPairedAblation && baseline is "D_NO_CARDS" or "D")
                    {
                        pairedAblationSharedStage[rec.Id] = stage;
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
                    // D_NO_CARDS intentionally leaves retrievedCards empty while running the exact same stage & assessor!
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
                var assessRaw = await assessor!.AssessAsync(
                    new AssessmentAiInput(redacted, stage.ValidatedExtraction, retrievedCards, retrievedReports),
                    CancellationToken.None);
                swAssess.Stop();

                var assessVal = ReportAnalysisWorkflowService.ValidateAssessmentOutput(redacted, assessRaw.Payload, retrievedCards);
                swTotal.Stop();

                outcomes.Add(new SingleEvalOutcome(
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
                    3, // 1 extract + 1 embed + 1 assess in full logical pipeline
                    false,
                    null));
            }
        }
        catch (Exception ex)
        {
            swTotal.Stop();
            var sanitizedErr = ex is ApiProblemException ape ? ape.ErrorCode : ex.GetType().Name;
            outcomes.Add(new SingleEvalOutcome(
                baseline, rec, "failed", [], 0, 0, swTotal.ElapsedMilliseconds, null, 0, 0, 0, 1, true, sanitizedErr));
        }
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
            embeddingTokens = o.EmbeddingTokens,
            providerCalls = o.ProviderCalls,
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

File.WriteAllLines(Path.Combine(runDir, "results.jsonl"), resultLines, Encoding.UTF8);

var frozenConfigObj = new
{
    provider = needsLlm ? aiOpts.Provider : "none (deterministic rules)",
    chatModel = needsLlm ? (aiMode == "mock_smoke" ? "mock-structured-v4" : aiOpts.ChatModel) : "none",
    embeddingModel = needsLlm ? aiOpts.EmbeddingModel : "none",
    embeddingDimension = aiOpts.EmbeddingDimension,
    promptVersion = aiOpts.PromptVersion,
    descriptorVersion = aiOpts.DescriptorVersion,
    topK = aiOpts.TopK,
    minimumSimilarity = aiOpts.MinimumSimilarity
};

var runManifestOnly = new
{
    runId,
    executedAtUtc = DateTimeOffset.UtcNow,
    datasetVariant,
    datasetFile = jsonlFile,
    datasetSha256,
    supportCardsFile = cardsFile,
    supportCardsSha256 = cardsSha256,
    split = targetSplit,
    splitContentSha256,
    aiMode,
    baselinesExecuted = baselinesToRun,
    isMockSmokeNotLiveBenchmark = aiMode != "live",
    pairedAblationReusedExtractionAndEmbedding = isPairedAblation && needsLlm,
    pricingRatesConfigured = verifiedPricing is not null
};

var fullMetricsPayload = new
{
    runId,
    executedAtUtc = runManifestOnly.executedAtUtc,
    datasetVariant,
    datasetFile = jsonlFile,
    datasetSha256,
    supportCardsFile = cardsFile,
    supportCardsSha256 = cardsSha256,
    split = targetSplit,
    splitContentSha256,
    aiMode,
    isMockSmokeNotLiveBenchmark = aiMode != "live",
    pairedAblationReusedExtractionAndEmbedding = isPairedAblation && needsLlm,
    frozenConfig = frozenConfigObj,
    investigationTimeSeconds = "N/A (requires consented paired human analyst study)",
    baselines = allMetrics
};

File.WriteAllText(Path.Combine(runDir, "frozen_config.json"), JsonSerializer.Serialize(frozenConfigObj, jsonOpts), Encoding.UTF8);
File.WriteAllText(Path.Combine(runDir, "run_manifest.json"), JsonSerializer.Serialize(runManifestOnly, jsonOpts), Encoding.UTF8);
File.WriteAllText(Path.Combine(runDir, "metrics.json"), JsonSerializer.Serialize(fullMetricsPayload, jsonOpts), Encoding.UTF8);
File.WriteAllText(Path.Combine(runDir, "summary.md"), RenderMarkdownSummary(runId, datasetVariant, targetSplit, aiMode, datasetSha256, allMetrics), Encoding.UTF8);

Console.WriteLine($"Evaluation complete. Artifacts written to: {runDir}");
foreach (var (k, m) in allMetrics)
{
    Console.WriteLine($"[{k}] Coverage={m.CoverageRate} | DecidedF1={m.DecidedF1} | PessF1={m.AllSamplePessimisticF1} | DecidedFPR={m.DecidedFalsePositiveRate} | PatRecall@5={m.PatternRecallAt5} | EvPairF1={m.EvidencePairF1}");
}
return 0;

static async Task<int> RunLiveSmokeAsync(JsonSerializerOptions jsonOpts)
{
    var aiOpts = LoadAiOptionsFromEnv("live");
    if (string.IsNullOrWhiteSpace(aiOpts.ApiKey))
    {
        Console.Error.WriteLine("BLOCKED: --live-smoke requires a real AI__ApiKey in environment. No fake live smoke generated.");
        return 2;
    }

    using var http = new HttpClient();
    var client = new OpenAiProviderClient(http, Options.Create(aiOpts), NullLogger<OpenAiProviderClient>.Instance);
    var ops = new List<object>();

    const string abstractSample = "[DỮ LIỆU GIẢ LẬP] Mô tả trừu tượng: người gửi mạo danh bộ phận hỗ trợ đơn hàng lỗi, thông báo hoàn tiền và yêu cầu nộp phí trước vào DEMO_ACCOUNT_SMOKE_01.";

    var ext = await client.ExtractAsync(abstractSample, CancellationToken.None);
    var validatedExt = ReportAnalysisWorkflowService.ValidateAndGroundExtraction(abstractSample, ext.Payload);
    ops.Add(new { operation = "extract", model = ext.Model, latencyMs = ext.DurationMs, promptTokens = ext.PromptTokens, completionTokens = ext.CompletionTokens, groundedIndicators = validatedExt.Indicators.Count });

    var desc = DescriptorBuilder.BuildReportDescriptor(validatedExt);
    var emb = await client.EmbedAsync(desc, CancellationToken.None);
    var norm = Math.Sqrt(emb.Vector.Sum(v => (double)v * v));
    ops.Add(new { operation = "report_embed", model = emb.Model, latencyMs = emb.DurationMs, promptTokens = emb.PromptTokens, dimension = emb.Vector.Length, l2Norm = Math.Round(norm, 6) });

    var srcId = Guid.NewGuid();
    var anaId = Guid.NewGuid();
    var draft = await client.ProposeAsync(new DraftAiInput([new DraftSourceReportInput(srcId, anaId, abstractSample, validatedExt)]), CancellationToken.None);
    ops.Add(new { operation = "pattern_draft", model = draft.Model, latencyMs = draft.DurationMs, promptTokens = draft.PromptTokens, completionTokens = draft.CompletionTokens });

    var patDesc = DescriptorBuilder.BuildPatternDescriptor(draft.ProposedContent);
    var patEmb = await client.EmbedAsync(patDesc, CancellationToken.None);
    ops.Add(new { operation = "approval_embed", model = patEmb.Model, latencyMs = patEmb.DurationMs, promptTokens = patEmb.PromptTokens, dimension = patEmb.Vector.Length });

    var cardCtx = new RetrievedCardContext(Guid.NewGuid(), Guid.NewGuid(), "PAT-SMOKE", 1, 0.85, draft.ProposedContent);
    var assess = await client.AssessAsync(new AssessmentAiInput(abstractSample, validatedExt, [cardCtx]), CancellationToken.None);
    var validatedAssess = ReportAnalysisWorkflowService.ValidateAssessmentOutput(abstractSample, assess.Payload, [cardCtx]);
    ops.Add(new { operation = "rag_assess", model = assess.Model, latencyMs = assess.DurationMs, promptTokens = assess.PromptTokens, completionTokens = assess.CompletionTokens, riskLevel = validatedAssess.RiskLevel, citedCount = validatedAssess.CitedCards.Count });

    var repoRoot = FindRepoRoot();
    var outFile = Path.Combine(repoRoot, "evaluation", "results", $"live-smoke-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json");
    File.WriteAllText(outFile, JsonSerializer.Serialize(new
    {
        timestampUtc = DateTimeOffset.UtcNow,
        provider = aiOpts.Provider,
        chatModel = aiOpts.ChatModel,
        embeddingModel = aiOpts.EmbeddingModel,
        status = "PASS_LIVE",
        operations = ops
    }, jsonOpts));

    Console.WriteLine($"PASS_LIVE: Sanitized live smoke report written to {outFile}");
    return 0;
}

static AiOptions LoadAiOptionsFromEnv(string aiMode) => new()
{
    Provider = Environment.GetEnvironmentVariable("AI__Provider") ?? "OpenAI",
    BaseUrl = Environment.GetEnvironmentVariable("AI__BaseUrl") ?? "https://api.openai.com/v1",
    ApiKey = Environment.GetEnvironmentVariable("AI__ApiKey") ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY") ?? string.Empty,
    ChatModel = Environment.GetEnvironmentVariable("AI__ChatModel") ?? "gpt-4o-mini",
    EmbeddingModel = Environment.GetEnvironmentVariable("AI__EmbeddingModel") ?? "text-embedding-3-small",
    EmbeddingDimension = int.TryParse(Environment.GetEnvironmentVariable("AI__EmbeddingDimension"), out var dim) ? dim : 1536,
    Mode = aiMode,
    TopK = int.TryParse(Environment.GetEnvironmentVariable("AI__TopK"), out var topK) ? topK : 5,
    MinimumSimilarity = double.TryParse(Environment.GetEnvironmentVariable("AI__MinimumSimilarity"), out var minSim) ? minSim : 0.65,
    TimeoutSeconds = 25
};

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
    sb.AppendLine($"# ScamGraph V4 Evaluation Summary — `{runId}`");
    sb.AppendLine();
    sb.AppendLine($"- **Dataset:** `{datasetVariant}` (`{datasetHash}`) | **Split:** `{split}` | **AI Mode:** `{aiMode}`");
    sb.AppendLine("- **Methodology Note:** `Decided*` metrics evaluate binary decisions (`suspicious` vs `no_clear_indicators`), never treating `insufficient_information` (abstain) or `failed` (error) as True Negatives. `PessF1` / `WorstF1` report all-sample bounds. Candidate evidence pair matching is a shared deterministic HMAC step across A/C/D.");
    sb.AppendLine();
    sb.AppendLine("| Baseline | N | Coverage | Abstain | Error | Decided F1 | All-Sample Pess F1 | Decided FPR | Pat Recall@5 | Evid Pair F1 | Quote Grounded | Med/P95 (ms) | Cost/Report |");
    sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|");
    foreach (var (k, m) in metrics)
    {
        sb.AppendLine($"| `{k}` | {m.TotalSamples} | {m.CoverageRate} | {m.AbstainRate} | {m.ErrorRate} | {m.DecidedF1} | {m.AllSamplePessimisticF1} | {m.DecidedFalsePositiveRate} | {m.PatternRecallAt5} | {m.EvidencePairF1} | {m.QuoteExistenceRate} | {m.MedianLatencyMs}/{m.P95LatencyMs} | {m.EstimatedCostPerReportUsd} |");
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

internal sealed record SharedPipelineStageResult(
    ExtractionSchemaDto ValidatedExtraction,
    float[] Embedding,
    int EmittedQuotes,
    int GroundedQuotes,
    int PromptTokens,
    int CompletionTokens,
    int EmbeddingTokens,
    long StageLatencyMs);
