using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Features.Reports;
using ScamGraph.Api.Infrastructure.Ai;
using ScamGraph.Api.Infrastructure.Persistence;
using ScamGraph.Api.Infrastructure.Security;

namespace ScamGraph.EvalRunner;

public sealed record StabilityRepOutcome(
    int Repetition,
    string RecordId,
    string PredictedRiskLevel,
    string ExtractedSuspectedType,
    List<string> CitedPatternIds,
    int EmittedQuotes,
    int GroundedQuotes,
    float[] EmbeddingVector,
    long LatencyMs,
    int PromptTokens,
    int CompletionTokens,
    int HttpCalls,
    int Retries,
    bool Failed,
    string? ErrorCode);

public static class StabilityEvalRunner
{
    public static async Task<int> RunAsync(
        Dictionary<string, string> argsMap,
        JsonSerializerOptions jsonOpts,
        JsonSerializerOptions jsonLineOpts,
        string repoRoot)
    {
        var aiMode = (argsMap.GetValueOrDefault("ai-mode") ?? Environment.GetEnvironmentVariable("AI__Mode") ?? "live").ToLowerInvariant();
        if (aiMode is not ("live" or "mock_smoke"))
        {
            Console.Error.WriteLine($"INVALID_ARGUMENT: --ai-mode must be 'live' or 'mock_smoke'.");
            return 1;
        }

        var run1DirArg = argsMap.GetValueOrDefault("run1-dir");
        var supportCacheArg = argsMap.GetValueOrDefault("support-cache");
        var frozenConfigArg = argsMap.GetValueOrDefault("frozen-config");
        if (string.IsNullOrWhiteSpace(run1DirArg) || string.IsNullOrWhiteSpace(supportCacheArg) || string.IsNullOrWhiteSpace(frozenConfigArg))
        {
            Console.Error.WriteLine("INVALID_ARGUMENT: --task stability requires --run1-dir, --support-cache, and --frozen-config.");
            return 1;
        }

        var fullRun1Dir = Path.GetFullPath(run1DirArg);
        var fullSupportCachePath = Path.GetFullPath(supportCacheArg);
        var fullFrozenPath = Path.GetFullPath(frozenConfigArg);
        if (!Directory.Exists(fullRun1Dir) || !File.Exists(fullSupportCachePath) || !File.Exists(fullFrozenPath))
        {
            Console.Error.WriteLine("STABILITY_PREREQ_MISSING: One of --run1-dir, --support-cache, or --frozen-config does not exist.");
            return 1;
        }

        var aiOpts = EvalConfigHelpers.LoadAiOptionsFromEnv(aiMode);
        var hasDelayArg = int.TryParse(argsMap.GetValueOrDefault("delay-ms"), out var dAll) && dAll >= 0;
        var defaultDelayMs = hasDelayArg ? dAll : 0;
        var chatDelayMs = int.TryParse(argsMap.GetValueOrDefault("chat-delay-ms"), out var dChat) && dChat >= 0
            ? dChat
            : (hasDelayArg ? defaultDelayMs : (aiOpts.MinChatSpacingMs > 0 ? aiOpts.MinChatSpacingMs : aiOpts.MinRequestSpacingMs));
        var embedDelayMs = int.TryParse(argsMap.GetValueOrDefault("embed-delay-ms"), out var dEmb) && dEmb >= 0
            ? dEmb
            : (hasDelayArg ? defaultDelayMs : (aiOpts.MinEmbeddingSpacingMs > 0 ? aiOpts.MinEmbeddingSpacingMs : aiOpts.MinRequestSpacingMs));
        var maxRunnerRetries = int.TryParse(argsMap.GetValueOrDefault("max-retries"), out var mr) && mr >= 0 ? Math.Min(mr, 5) : 1;

        var currentConfig = EvalConfigHelpers.BuildSnapshot(aiOpts, needsLlm: true, aiMode, maxRunnerRetries, chatDelayMs, embedDelayMs);
        var expectedFrozen = JsonSerializer.Deserialize<FrozenConfigSnapshot>(File.ReadAllText(fullFrozenPath), jsonOpts);
        if (expectedFrozen is null || !EvalConfigHelpers.ConfigsMatch(expectedFrozen, currentConfig))
        {
            Console.Error.WriteLine("FROZEN_CONFIG_MISMATCH: Stability runtime config does not match --frozen-config.");
            return 1;
        }

        if (aiMode == "live" && EvalConfigHelpers.HasLiveCredentialGap(aiOpts, out var credReason))
        {
            Console.Error.WriteLine($"BLOCKED: {credReason}");
            return 2;
        }

        var dataDir = argsMap.TryGetValue("data-dir", out var dd) ? Path.GetFullPath(dd) : Path.Combine(repoRoot, "evaluation", "data");
        var outRoot = argsMap.TryGetValue("out-dir", out var od) ? Path.GetFullPath(od) : Path.Combine(repoRoot, "evaluation", "results_v5");

        var manifestPath = Path.Combine(dataDir, "manifest_v5.json");
        var prevPath = Path.Combine(dataDir, "prevention_v5.jsonl");
        var cardsPath = Path.Combine(dataDir, "support_pattern_cards_v5.json");
        using var manDoc = JsonDocument.Parse(File.ReadAllText(manifestPath));
        var stabilityIds = manDoc.RootElement.GetProperty("prevention").GetProperty("predeclaredStabilityIds")
            .EnumerateArray().Select(e => e.GetString()!).ToList();

        var allRecords = File.ReadAllLines(prevPath)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => JsonSerializer.Deserialize<EvalReportItem>(l, jsonOpts)!)
            .ToDictionary(r => r.Id, StringComparer.Ordinal);
        var supportCards = JsonSerializer.Deserialize<List<SupportCardItem>>(File.ReadAllText(cardsPath), jsonOpts)!;
        var subsetRecords = stabilityIds.Select(id => allRecords[id]).ToList();

        // Load Run 1 from validation artifacts (D baseline full pipeline + SharedPairedStages)
        var run1SetupPath = Path.Combine(fullRun1Dir, "checkpoint_setup.json");
        var run1ResultsPath = Path.Combine(fullRun1Dir, "results.jsonl");
        var run1CfgPath = Path.Combine(fullRun1Dir, "frozen_config.json");
        var run1Cfg = JsonSerializer.Deserialize<FrozenConfigSnapshot>(File.ReadAllText(run1CfgPath), jsonOpts);
        if (run1Cfg is null || !EvalConfigHelpers.ConfigsMatch(run1Cfg, currentConfig))
        {
            Console.Error.WriteLine("RUN1_CONFIG_MISMATCH: Run 1 frozen_config does not match current frozen config.");
            return 1;
        }

        var run1Setup = JsonSerializer.Deserialize<SetupCheckpointState>(File.ReadAllText(run1SetupPath), jsonOpts)!;
        var run1OutcomesMap = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var line in File.ReadAllLines(run1ResultsPath).Where(l => !string.IsNullOrWhiteSpace(l)))
        {
            using var rowDoc = JsonDocument.Parse(line);
            if (rowDoc.RootElement.GetProperty("baseline").GetString() == "D")
            {
                run1OutcomesMap[rowDoc.RootElement.GetProperty("reportId").GetString()!] = rowDoc.RootElement.Clone();
            }
        }

        var supportCache = JsonSerializer.Deserialize<VerifiedSupportCacheFile>(File.ReadAllText(fullSupportCachePath), jsonOpts)!;
        var cardsLfSha256 = DatasetIntegrityValidator.ComputeNormalizedLfSha256(cardsPath);
        if (!string.Equals(supportCache.SupportCardsLfSha256, cardsLfSha256, StringComparison.Ordinal) ||
            !string.Equals(supportCache.EmbeddingModel, currentConfig.EmbeddingModel, StringComparison.Ordinal) ||
            supportCache.EmbeddingDimension != currentConfig.EmbeddingDimension)
        {
            Console.Error.WriteLine("SUPPORT_CACHE_PROVENANCE_MISMATCH: Support cache does not match stability config.");
            return 1;
        }

        var supportCardEmbeddings = new List<(Guid CardGuid, SupportCardItem Card, PatternContentDto Dto, float[] Vec)>();
        for (var i = 0; i < supportCards.Count; i++)
        {
            var sc = supportCards[i];
            var cardGuid = Guid.Parse($"00000000-0000-0000-0000-{i + 1:D12}");
            var dto = new PatternContentDto(
                sc.Title, sc.SuspectedType, sc.Objective, sc.BehaviorSteps, sc.Indicators,
                sc.ExclusionConditions, sc.Variants, sc.PreventionAdvice, []);
            supportCardEmbeddings.Add((cardGuid, sc, dto, supportCache.SupportCards[sc.PatternId].Vector));
        }

        var modeSuffix = aiMode == "mock_smoke" ? "-MOCK-SMOKE" : "-live";
        var runId = $"stability-v5-{DateTime.UtcNow:yyyyMMdd-HHmmss}{modeSuffix}";
        var runDir = string.IsNullOrWhiteSpace(argsMap.GetValueOrDefault("resume-dir"))
            ? Path.Combine(outRoot, runId)
            : Path.GetFullPath(argsMap["resume-dir"]!);
        if (!string.IsNullOrWhiteSpace(argsMap.GetValueOrDefault("resume-dir")))
        {
            runId = Path.GetFileName(runDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        }
        Directory.CreateDirectory(runDir);

        var ckptPath = Path.Combine(runDir, "checkpoint_stability.jsonl");
        File.WriteAllText(Path.Combine(runDir, "frozen_config.json"), JsonSerializer.Serialize(currentConfig, jsonOpts), Encoding.UTF8);

        var repOutcomes = new Dictionary<string, StabilityRepOutcome>(StringComparer.Ordinal);
        if (File.Exists(ckptPath))
        {
            foreach (var line in File.ReadAllLines(ckptPath).Where(l => !string.IsNullOrWhiteSpace(l)))
            {
                var item = JsonSerializer.Deserialize<StabilityRepOutcome>(line, jsonOpts);
                if (item is not null && !item.Failed)
                {
                    repOutcomes[$"{item.Repetition}:{item.RecordId}"] = item;
                }
            }
        }

        // Seed Run 1 cleanly from validation D outcomes & shared stage
        foreach (var rec in subsetRecords)
        {
            var row = run1OutcomesMap[rec.Id];
            var stage = run1Setup.SharedPairedStages[rec.Id];
            var top5 = row.GetProperty("top5Patterns").EnumerateArray().Select(x => x.GetString()!).ToList();
            repOutcomes[$"1:{rec.Id}"] = new StabilityRepOutcome(
                Repetition: 1,
                RecordId: rec.Id,
                PredictedRiskLevel: row.GetProperty("predictedRiskLevel").GetString()!,
                ExtractedSuspectedType: stage.ValidatedExtraction.SuspectedType,
                CitedPatternIds: top5,
                EmittedQuotes: row.GetProperty("emittedQuotes").GetInt32(),
                GroundedQuotes: row.GetProperty("groundedQuotes").GetInt32(),
                EmbeddingVector: stage.Embedding,
                LatencyMs: row.GetProperty("latencyMs").GetInt64(),
                PromptTokens: row.GetProperty("promptTokens").GetInt32(),
                CompletionTokens: row.GetProperty("completionTokens").GetInt32(),
                HttpCalls: row.GetProperty("actualProviderHttpCalls").GetInt32(),
                Retries: row.GetProperty("retryCalls").GetInt32(),
                Failed: row.GetProperty("failed").GetBoolean(),
                ErrorCode: row.TryGetProperty("errorCode", out var ec) ? ec.GetString() : null);
        }

        using var httpClient = EvalConfigHelpers.CreateNoRedirectHttpClient();
        IExtractionService extractor;
        IEmbeddingService embedder;
        IAssessmentService assessor;
        if (aiMode == "mock_smoke")
        {
            var mock = new DeterministicMockAiServices(Options.Create(aiOpts));
            extractor = mock; embedder = mock; assessor = mock;
        }
        else
        {
            var live = new OpenAiProviderClient(httpClient, Options.Create(EvalConfigHelpers.CreateRunnerClientOptions(aiOpts)), NullLogger<OpenAiProviderClient>.Instance);
            extractor = live; embedder = live; assessor = live;
        }

        var throttle = new ProviderThrottleGuard(chatDelayMs, embedDelayMs, maxRunnerRetries);
        var redaction = new RedactionAndEntityService();
        var startedAt = DateTimeOffset.UtcNow;

        for (var rep = 2; rep <= 3; rep++)
        {
            foreach (var rec in subsetRecords)
            {
                var key = $"{rep}:{rec.Id}";
                if (repOutcomes.ContainsKey(key)) continue;

                throttle.ResetSampleAttemptTracker();
                var sw = Stopwatch.StartNew();
                try
                {
                    var redacted = redaction.ValidateAndRedact(rec.Text, 4000).RedactedText;
                    var (extRaw, extCalls, extRetries) = await throttle.ExecuteChatAsync(() => extractor.ExtractAsync(redacted, CancellationToken.None));
                    var extVal = ReportAnalysisWorkflowService.ValidateAndGroundExtraction(redacted, extRaw.Payload);
                    var desc = DescriptorBuilder.BuildReportDescriptor(extVal);
                    var (emb, embCalls, embRetries) = await throttle.ExecuteEmbedAsync(() => embedder.EmbedAsync(desc, CancellationToken.None));

                    var rankedCards = supportCardEmbeddings
                        .Select(c => (c.CardGuid, c.Card, c.Dto, Sim: VectorSearchService.ComputeCosineSimilarity(emb.Vector, c.Vec)))
                        .Where(x => x.Sim >= aiOpts.MinimumSimilarity)
                        .OrderByDescending(x => x.Sim)
                        .Take(aiOpts.TopK)
                        .ToList();
                    var top5 = rankedCards.Select(x => x.Card.PatternId).ToList();
                    var ctxCards = rankedCards.Select(x => new RetrievedCardContext(x.CardGuid, x.CardGuid, x.Card.PatternId, 1, x.Sim, x.Dto)).ToList();

                    var (assRaw, assCalls, assRetries) = await throttle.ExecuteChatAsync(() => assessor.AssessAsync(new AssessmentAiInput(redacted, extVal, ctxCards, null), CancellationToken.None));
                    var assVal = ReportAnalysisWorkflowService.ValidateAssessmentOutput(redacted, assRaw.Payload, ctxCards);
                    sw.Stop();

                    var item = new StabilityRepOutcome(
                        rep, rec.Id, assVal.RiskLevel, extVal.SuspectedType, top5,
                        (extRaw.Payload.Indicators?.Count ?? 0) + (assRaw.Payload.MatchedIndicators?.Count ?? 0),
                        extVal.Indicators.Count + assVal.MatchedIndicators.Count,
                        emb.Vector,
                        sw.ElapsedMilliseconds,
                        (extRaw.PromptTokens ?? 0) + (assRaw.PromptTokens ?? 0),
                        (extRaw.CompletionTokens ?? 0) + (assRaw.CompletionTokens ?? 0),
                        extCalls + embCalls + assCalls,
                        extRetries + embRetries + assRetries,
                        false,
                        null);

                    repOutcomes[key] = item;
                    File.AppendAllText(ckptPath, JsonSerializer.Serialize(item, jsonLineOpts) + Environment.NewLine, Encoding.UTF8);
                    Console.WriteLine($"[Stability rep={rep}] {rec.Id} -> {item.PredictedRiskLevel} ({item.LatencyMs}ms)");
                }
                catch (QuotaExhaustedException qex)
                {
                    Console.Error.WriteLine($"QUOTA_STOP: {qex.Message}. Resume with --resume-dir \"{runDir}\".");
                    return 3;
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    var (h, r) = throttle.GetSampleAttemptTracker();
                    var errCode = ex is ApiProblemException ape ? ape.ErrorCode : ex.GetType().Name;
                    var failed = new StabilityRepOutcome(
                        rep, rec.Id, "failed", "unknown", [], 0, 0, [], sw.ElapsedMilliseconds, 0, 0, h, r, true, errCode);
                    repOutcomes[key] = failed;
                    File.AppendAllText(ckptPath, JsonSerializer.Serialize(failed, jsonLineOpts) + Environment.NewLine, Encoding.UTF8);
                }
            }
        }

        // Compute agreement metrics across ALL 3 repetitions (R1, R2, R3)
        var perSampleSummary = new List<object>();
        var unanimousRiskCount = 0;
        var unanimousTypeCount = 0;
        var unanimousTop1PatternCount = 0;
        var unanimousGroundedNonZeroCount = 0;
        var allCosines = new List<double>();
        var run23HttpCalls = 0;
        var run23Retries = 0;
        var run23PromptTok = 0;
        var run23CompTok = 0;

        foreach (var rec in subsetRecords)
        {
            var r1 = repOutcomes[$"1:{rec.Id}"];
            var r2 = repOutcomes[$"2:{rec.Id}"];
            var r3 = repOutcomes[$"3:{rec.Id}"];
            var runs = new[] { r1, r2, r3 };
            run23HttpCalls += r2.HttpCalls + r3.HttpCalls;
            run23Retries += r2.Retries + r3.Retries;
            run23PromptTok += r2.PromptTokens + r3.PromptTokens;
            run23CompTok += r2.CompletionTokens + r3.CompletionTokens;

            var riskMatch = r1.PredictedRiskLevel == r2.PredictedRiskLevel && r2.PredictedRiskLevel == r3.PredictedRiskLevel;
            if (riskMatch) unanimousRiskCount++;

            var typeMatch = r1.ExtractedSuspectedType == r2.ExtractedSuspectedType && r2.ExtractedSuspectedType == r3.ExtractedSuspectedType;
            if (typeMatch) unanimousTypeCount++;

            var t1 = r1.CitedPatternIds.FirstOrDefault() ?? "NONE";
            var t2 = r2.CitedPatternIds.FirstOrDefault() ?? "NONE";
            var t3 = r3.CitedPatternIds.FirstOrDefault() ?? "NONE";
            var patMatch = t1 == t2 && t2 == t3;
            if (patMatch) unanimousTop1PatternCount++;

            var gMatch = (r1.GroundedQuotes > 0) == (r2.GroundedQuotes > 0) && (r2.GroundedQuotes > 0) == (r3.GroundedQuotes > 0);
            if (gMatch) unanimousGroundedNonZeroCount++;

            var pairCos = new List<double>();
            if (!r1.Failed && !r2.Failed) pairCos.Add(VectorSearchService.ComputeCosineSimilarity(r1.EmbeddingVector, r2.EmbeddingVector));
            if (!r1.Failed && !r3.Failed) pairCos.Add(VectorSearchService.ComputeCosineSimilarity(r1.EmbeddingVector, r3.EmbeddingVector));
            if (!r2.Failed && !r3.Failed) pairCos.Add(VectorSearchService.ComputeCosineSimilarity(r2.EmbeddingVector, r3.EmbeddingVector));
            allCosines.AddRange(pairCos);

            perSampleSummary.Add(new
            {
                reportId = rec.Id,
                isScamGroundTruth = rec.IsScam,
                isAmbiguous = rec.IsAmbiguous,
                expectedPatternId = rec.PatternId,
                riskLevels = new[] { r1.PredictedRiskLevel, r2.PredictedRiskLevel, r3.PredictedRiskLevel },
                unanimousRiskAgreement = riskMatch,
                extractedTypes = new[] { r1.ExtractedSuspectedType, r2.ExtractedSuspectedType, r3.ExtractedSuspectedType },
                unanimousTypeAgreement = typeMatch,
                top1Patterns = new[] { t1, t2, t3 },
                unanimousTop1PatternAgreement = patMatch,
                meanPairwiseCosine = pairCos.Count > 0 ? Math.Round(pairCos.Average(), 5) : (double?)null,
                minPairwiseCosine = pairCos.Count > 0 ? Math.Round(pairCos.Min(), 5) : (double?)null,
                groundedQuotes = new[] { r1.GroundedQuotes, r2.GroundedQuotes, r3.GroundedQuotes },
                latenciesMs = new[] { r1.LatencyMs, r2.LatencyMs, r3.LatencyMs },
                failedAny = runs.Any(x => x.Failed)
            });
        }

        var metrics = new
        {
            runId,
            task = "stability",
            aiMode,
            sourceCommit = EvalConfigHelpers.ResolveGitShortCommit(repoRoot),
            run1OriginDir = Path.GetFileName(fullRun1Dir),
            executedAtUtc = startedAt,
            completedAtUtc = DateTimeOffset.UtcNow,
            configSha256 = EvalConfigHelpers.ComputeConfigSha256(currentConfig),
            subsetSize = subsetRecords.Count,
            repetitionsPerSample = 3,
            totalSampleRuns = subsetRecords.Count * 3,
            run23Accounting = new
            {
                httpCalls = run23HttpCalls,
                retries = run23Retries,
                promptTokens = run23PromptTok,
                completionTokens = run23CompTok,
                failures = repOutcomes.Values.Count(v => v.Repetition >= 2 && v.Failed)
            },
            aggregate = new
            {
                unanimousRiskAgreementRate = ((double)unanimousRiskCount / subsetRecords.Count).ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture),
                unanimousExtractionTypeRate = ((double)unanimousTypeCount / subsetRecords.Count).ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture),
                unanimousTop1RetrievalRate = ((double)unanimousTop1PatternCount / subsetRecords.Count).ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture),
                unanimousGroundedPresenceRate = ((double)unanimousGroundedNonZeroCount / subsetRecords.Count).ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture),
                meanPairwiseEmbeddingCosine = allCosines.Count > 0 ? Math.Round(allCosines.Average(), 5) : (double?)null,
                minPairwiseEmbeddingCosine = allCosines.Count > 0 ? Math.Round(allCosines.Min(), 5) : (double?)null,
                totalFailuresAcross36Runs = repOutcomes.Values.Count(v => v.Failed)
            },
            samples = perSampleSummary
        };

        File.WriteAllText(Path.Combine(runDir, "stability_metrics.json"), JsonSerializer.Serialize(metrics, jsonOpts), Encoding.UTF8);
        Console.WriteLine($"Stability V5 completed: {runDir}");
        Console.WriteLine($"  UnanimousRisk={metrics.aggregate.unanimousRiskAgreementRate}, Type={metrics.aggregate.unanimousExtractionTypeRate}, Top1Retrieval={metrics.aggregate.unanimousTop1RetrievalRate}, MeanCos={metrics.aggregate.meanPairwiseEmbeddingCosine}, Run23Http={run23HttpCalls}");
        return 0;
    }
}
