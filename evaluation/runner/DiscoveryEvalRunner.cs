using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Features.Discovery;
using ScamGraph.Api.Features.Reports;
using ScamGraph.Api.Infrastructure.Ai;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;
using ScamGraph.Api.Infrastructure.Security;

namespace ScamGraph.EvalRunner;

public sealed record DiscoveryEvalRecord(
    string Id,
    string Split,
    string FamilyId,
    string Role,
    bool IsScam,
    string? ExpectedClusterId,
    string? DuplicateOfId,
    string? CoveredBySupportPatternId,
    string Text);

public sealed record DiscoveryAnalysisCheckpoint(
    string RecordId,
    string Split,
    string FamilyId,
    string Role,
    bool IsScam,
    string? ExpectedClusterId,
    string? DuplicateOfId,
    string? CoveredBySupportPatternId,
    Guid ReportGuid,
    Guid AnalysisGuid,
    string RedactedText,
    string DescriptorText,
    ExtractionSchemaDto? Extraction,
    string PredictedRiskLevel,
    float[]? RawVector,
    int PromptTokens,
    int CompletionTokens,
    int EmbeddingTokens,
    bool EmbeddingUsageReported,
    long TotalLatencyMs,
    int HttpCalls,
    int Retries,
    bool Failed,
    string? ErrorCode);

public sealed record DiscoveryScenarioSummary(
    string ScenarioName,
    double IntraClusterThreshold,
    double CoverageThreshold,
    long ScanLatencyMs,
    int TotalSplitReports,
    int EligibleReports,
    int ScannedReports,
    int DuplicateReportsSuppressed,
    int SkippedInvalidVectors,
    int FailedAnalysisExcluded,
    int UnclusteredReports,
    int CandidatesSurfaced,
    int CohesiveClusterCount,
    int GroundTruthCohesiveFamilies,
    int TruePositivePairs,
    int PredictedPairs,
    int GroundTruthPairs,
    string CandidatePairPrecision,
    string CandidatePairRecall,
    string CandidatePairF1,
    string MeanClusterPurity,
    string NovelFamilyRecall,
    string KnownFamilySuppressionRate,
    int KnownFamilyFalseDiscoveryCount,
    int BenignFalseDiscoveryCandidateCount,
    IReadOnlyList<object> CandidateDetails);

public static class DiscoveryEvalRunner
{
    public static async Task<int> RunAsync(
        Dictionary<string, string> argsMap,
        JsonSerializerOptions jsonOpts,
        JsonSerializerOptions jsonLineOpts,
        string repoRoot)
    {
        var targetSplit = (argsMap.GetValueOrDefault("split") ?? "validation").ToLowerInvariant();
        if (targetSplit is not ("validation" or "test"))
        {
            Console.Error.WriteLine($"INVALID_ARGUMENT: --split must be 'validation' or 'test' (got '{targetSplit}').");
            return 1;
        }

        var aiMode = (argsMap.GetValueOrDefault("ai-mode") ?? Environment.GetEnvironmentVariable("AI__Mode") ?? "live").ToLowerInvariant();
        if (aiMode is not ("live" or "mock_smoke"))
        {
            Console.Error.WriteLine($"INVALID_ARGUMENT: --ai-mode must be 'live' or 'mock_smoke' (got '{aiMode}').");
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

        var intraThreshold = double.TryParse(argsMap.GetValueOrDefault("intra-threshold"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var itVal)
            ? itVal
            : 0.78;
        var covThreshold = double.TryParse(argsMap.GetValueOrDefault("coverage-threshold"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ctVal)
            ? ctVal
            : 0.65;

        var dataDir = argsMap.TryGetValue("data-dir", out var dd) ? Path.GetFullPath(dd) : Path.Combine(repoRoot, "evaluation", "data");
        var outRoot = argsMap.TryGetValue("out-dir", out var od) ? Path.GetFullPath(od) : Path.Combine(repoRoot, "evaluation", "results_v5");
        var resumeDirArg = argsMap.GetValueOrDefault("resume-dir");
        var frozenConfigPathArg = argsMap.GetValueOrDefault("frozen-config");
        var supportCacheArg = argsMap.GetValueOrDefault("support-cache");

        var discPath = Path.Combine(dataDir, "discovery_v5.jsonl");
        var cardsPath = Path.Combine(dataDir, "support_pattern_cards_v5.json");
        if (!File.Exists(discPath) || !File.Exists(cardsPath))
        {
            Console.Error.WriteLine($"DATASET_MISSING: Expected '{discPath}' and '{cardsPath}'.");
            return 1;
        }

        var allDisc = File.ReadAllLines(discPath)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => JsonSerializer.Deserialize<DiscoveryEvalRecord>(l, jsonOpts)!)
            .ToList();
        var supportCards = JsonSerializer.Deserialize<List<SupportCardItem>>(File.ReadAllText(cardsPath), jsonOpts)!;
        var splitRecords = allDisc.Where(r => string.Equals(r.Split, targetSplit, StringComparison.OrdinalIgnoreCase)).ToList();

        var datasetSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(discPath)));
        var datasetLfSha256 = DatasetIntegrityValidator.ComputeNormalizedLfSha256(discPath);
        var cardsSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(cardsPath)));
        var cardsLfSha256 = DatasetIntegrityValidator.ComputeNormalizedLfSha256(cardsPath);

        var currentConfig = EvalConfigHelpers.BuildSnapshot(
            aiOpts, needsLlm: true, aiMode, maxRunnerRetries, chatDelayMs, embedDelayMs, intraThreshold, covThreshold);
        var currentConfigSha256 = EvalConfigHelpers.ComputeConfigSha256(currentConfig);

        if (!string.IsNullOrWhiteSpace(frozenConfigPathArg))
        {
            var fullFrozen = Path.GetFullPath(frozenConfigPathArg);
            if (!File.Exists(fullFrozen))
            {
                Console.Error.WriteLine($"FROZEN_CONFIG_MISSING: '{fullFrozen}' does not exist.");
                return 1;
            }
            var expectedFrozen = JsonSerializer.Deserialize<FrozenConfigSnapshot>(File.ReadAllText(fullFrozen), jsonOpts);
            if (expectedFrozen is null || !EvalConfigHelpers.ConfigsMatch(expectedFrozen, currentConfig))
            {
                Console.Error.WriteLine("FROZEN_CONFIG_MISMATCH: Runtime config does not match --frozen-config.");
                return 1;
            }
        }

        if (aiMode == "live" && EvalConfigHelpers.HasLiveCredentialGap(aiOpts, out var credReason))
        {
            Console.Error.WriteLine($"BLOCKED: {credReason}");
            return 2;
        }

        string runId;
        string runDir;
        if (!string.IsNullOrWhiteSpace(resumeDirArg))
        {
            runDir = Path.GetFullPath(resumeDirArg);
            runId = Path.GetFileName(runDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            var prevCfgPath = Path.Combine(runDir, "frozen_config.json");
            var prevManPath = Path.Combine(runDir, "run_manifest.json");
            if (!File.Exists(prevCfgPath) || !File.Exists(prevManPath))
            {
                Console.Error.WriteLine("RESUME_METADATA_MISSING: Missing frozen_config.json or run_manifest.json.");
                return 1;
            }
            var prevCfg = JsonSerializer.Deserialize<FrozenConfigSnapshot>(File.ReadAllText(prevCfgPath), jsonOpts);
            using var prevMan = JsonDocument.Parse(File.ReadAllText(prevManPath));
            var pr = prevMan.RootElement;
            var prevTask = pr.TryGetProperty("task", out var tp) ? tp.GetString() : null;
            var prevSplit = pr.GetProperty("split").GetString();
            var prevAi = pr.GetProperty("aiMode").GetString();
            var prevDiscLf = pr.TryGetProperty("datasetLfSha256", out var dlf) ? dlf.GetString() : null;
            var prevCardsLf = pr.TryGetProperty("supportCardsLfSha256", out var clf) ? clf.GetString() : null;
            if (prevCfg is null || !EvalConfigHelpers.ConfigsMatch(prevCfg, currentConfig) ||
                prevTask != "discovery" || prevSplit != targetSplit || !string.Equals(prevAi, aiMode, StringComparison.OrdinalIgnoreCase) ||
                prevDiscLf != datasetLfSha256 || prevCardsLf != cardsLfSha256)
            {
                Console.Error.WriteLine("RESUME_INTEGRITY_MISMATCH: Discovery checkpoint does not match current parameters.");
                return 1;
            }
        }
        else
        {
            var modeSuffix = aiMode == "mock_smoke" ? "-MOCK-SMOKE" : "-live";
            runId = $"disc-v5-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{targetSplit}{modeSuffix}";
            runDir = Path.Combine(outRoot, runId);
            Directory.CreateDirectory(runDir);
        }

        var startedAtUtc = DateTimeOffset.UtcNow;
        var sourceCommit = EvalConfigHelpers.ResolveGitShortCommit(repoRoot);
        var ckptPath = Path.Combine(runDir, "checkpoint_discovery_analyses.jsonl");
        File.WriteAllText(Path.Combine(runDir, "frozen_config.json"), JsonSerializer.Serialize(currentConfig, jsonOpts), Encoding.UTF8);

        var cachedAnalyses = new Dictionary<string, DiscoveryAnalysisCheckpoint>(StringComparer.Ordinal);
        var priorFailedCount = 0;
        var priorFailedHttp = 0;
        var priorFailedRetries = 0;
        if (File.Exists(ckptPath))
        {
            foreach (var line in File.ReadAllLines(ckptPath).Where(l => !string.IsNullOrWhiteSpace(l)))
            {
                var item = JsonSerializer.Deserialize<DiscoveryAnalysisCheckpoint>(line, jsonOpts);
                if (item is null) continue;
                if (item.Failed)
                {
                    priorFailedCount++;
                    priorFailedHttp += item.HttpCalls;
                    priorFailedRetries += item.Retries;
                }
                else
                {
                    cachedAnalyses[item.RecordId] = item;
                }
            }
        }

        void WriteManifest(string status, string? stopReason = null)
        {
            var man = new
            {
                manifestSchemaVersion = "v5.2",
                task = "discovery",
                runId,
                executedAtUtc = startedAtUtc,
                updatedAtUtc = DateTimeOffset.UtcNow,
                sourceCommit,
                status,
                stopReason,
                datasetFile = "discovery_v5.jsonl",
                datasetSha256,
                datasetLfSha256,
                supportCardsFile = "support_pattern_cards_v5.json",
                supportCardsSha256 = cardsSha256,
                supportCardsLfSha256 = cardsLfSha256,
                split = targetSplit,
                aiMode,
                promptVersion = aiOpts.PromptVersion,
                descriptorVersion = aiOpts.DescriptorVersion,
                configSha256 = currentConfigSha256,
                throttling = new { chatDelayMs, embedDelayMs, maxRunnerRetries },
                embeddingUsagePolicy = "unknown_not_reported_when_omitted_by_provider_never_interpreted_as_zero",
                priorFailedAttemptsFromCheckpoint = new { failedRecordsCount = priorFailedCount, failedHttpCalls = priorFailedHttp, failedRetries = priorFailedRetries },
                supportCachePath = string.IsNullOrWhiteSpace(supportCacheArg) ? null : Path.GetFullPath(supportCacheArg)
            };
            File.WriteAllText(Path.Combine(runDir, "run_manifest.json"), JsonSerializer.Serialize(man, jsonOpts), Encoding.UTF8);
        }

        WriteManifest("in_progress");

        using var httpClient = EvalConfigHelpers.CreateNoRedirectHttpClient();
        IExtractionService extractor;
        IEmbeddingService embedder;
        IAssessmentService assessor;

        if (aiMode == "mock_smoke")
        {
            var mock = new DeterministicMockAiServices(Options.Create(aiOpts));
            extractor = mock;
            embedder = mock;
            assessor = mock;
        }
        else
        {
            var liveOpts = EvalConfigHelpers.CreateRunnerClientOptions(aiOpts);
            var live = new OpenAiProviderClient(httpClient, Options.Create(liveOpts), NullLogger<OpenAiProviderClient>.Instance);
            extractor = live;
            embedder = live;
            assessor = live;
        }

        var throttle = new ProviderThrottleGuard(chatDelayMs, embedDelayMs, maxRunnerRetries);
        var redaction = new RedactionAndEntityService();
        var clustering = new ReportClusteringService();

        // 1. Load support card vectors (prefer verified --support-cache to avoid redundant embeds)
        var activeSupportCards = new List<DiscoveryActiveCardInput>();
        var supportCardSetupEmbedCalls = 0;
        var supportCardSetupEmbedRetries = 0;
        var supportCardSetupReused = false;
        Dictionary<string, CachedSupportCard>? cachedCardMap = null;

        if (!string.IsNullOrWhiteSpace(supportCacheArg) && File.Exists(Path.GetFullPath(supportCacheArg)))
        {
            var scFile = JsonSerializer.Deserialize<VerifiedSupportCacheFile>(File.ReadAllText(Path.GetFullPath(supportCacheArg)), jsonOpts);
            if (scFile is null ||
                !string.Equals(scFile.EmbeddingModel, currentConfig.EmbeddingModel, StringComparison.Ordinal) ||
                scFile.EmbeddingDimension != currentConfig.EmbeddingDimension ||
                !string.Equals(scFile.DescriptorVersion, currentConfig.DescriptorVersion, StringComparison.Ordinal) ||
                !string.Equals(scFile.SupportCardsLfSha256, cardsLfSha256, StringComparison.Ordinal))
            {
                Console.Error.WriteLine("SUPPORT_CACHE_PROVENANCE_MISMATCH: Discovery support card cache provenance does not match current config/cards.");
                return 1;
            }
            cachedCardMap = scFile.SupportCards;
            supportCardSetupReused = true;
        }

        for (var idx = 0; idx < supportCards.Count; idx++)
        {
            var sc = supportCards[idx];
            float[] rawVec;
            if (cachedCardMap is not null && cachedCardMap.TryGetValue(sc.PatternId, out var cCard))
            {
                rawVec = cCard.Vector;
            }
            else
            {
                var dto = new PatternContentDto(
                    sc.Title, sc.SuspectedType, sc.Objective, sc.BehaviorSteps, sc.Indicators,
                    sc.ExclusionConditions, sc.Variants, sc.PreventionAdvice, []);
                var patDesc = DescriptorBuilder.BuildPatternDescriptor(dto);
                var (emb, cCalls, cRetries) = await throttle.ExecuteEmbedAsync(() => embedder.EmbedAsync(patDesc, CancellationToken.None));
                supportCardSetupEmbedCalls += cCalls;
                supportCardSetupEmbedRetries += cRetries;
                rawVec = emb.Vector;
            }

            if (!ReportClusteringService.TryValidateAndNormalize(rawVec, aiOpts.EmbeddingDimension, out var normVec))
            {
                Console.Error.WriteLine($"INVALID_SUPPORT_CARD_VECTOR: Card {sc.PatternId} failed L2 normalization.");
                return 1;
            }

            activeSupportCards.Add(new DiscoveryActiveCardInput(
                EvalConfigHelpers.StableGuidFromSeed($"card:{sc.PatternId}"),
                EvalConfigHelpers.StableGuidFromSeed($"cardver:{sc.PatternId}:v1"),
                sc.PatternId,
                sc.Title,
                1,
                normVec));
        }

        // 2. Analyze & embed every report in split using REAL production pipeline (Extract -> Ground -> Embed -> Assess)
        var outcomes = new List<DiscoveryAnalysisCheckpoint>();
        var quotaStopped = false;
        string? stopMsg = null;

        try
        {
            foreach (var rec in splitRecords)
            {
                if (cachedAnalyses.TryGetValue(rec.Id, out var done))
                {
                    outcomes.Add(done);
                    continue;
                }

                throttle.ResetSampleAttemptTracker();
                var sw = Stopwatch.StartNew();
                try
                {
                    var redacted = redaction.ValidateAndRedact(rec.Text, 4000).RedactedText;
                    var (extRaw, extCalls, extRetries) = await throttle.ExecuteChatAsync(() => extractor.ExtractAsync(redacted, CancellationToken.None));
                    var extVal = ReportAnalysisWorkflowService.ValidateAndGroundExtraction(redacted, extRaw.Payload);
                    var desc = DescriptorBuilder.BuildReportDescriptor(extVal);
                    var (emb, embCalls, embRetries) = await throttle.ExecuteEmbedAsync(() => embedder.EmbedAsync(desc, CancellationToken.None));
                    var (assRaw, assCalls, assRetries) = await throttle.ExecuteChatAsync(() => assessor.AssessAsync(new AssessmentAiInput(redacted, extVal, [], null), CancellationToken.None));
                    var assVal = ReportAnalysisWorkflowService.ValidateAssessmentOutput(redacted, assRaw.Payload, []);
                    sw.Stop();

                    var ckpt = new DiscoveryAnalysisCheckpoint(
                        rec.Id, rec.Split, rec.FamilyId, rec.Role, rec.IsScam, rec.ExpectedClusterId, rec.DuplicateOfId, rec.CoveredBySupportPatternId,
                        EvalConfigHelpers.StableGuidFromSeed($"report:{rec.Id}"),
                        EvalConfigHelpers.StableGuidFromSeed($"analysis:{rec.Id}"),
                        redacted,
                        desc,
                        extVal,
                        assVal.RiskLevel,
                        emb.Vector,
                        (extRaw.PromptTokens ?? 0) + (assRaw.PromptTokens ?? 0),
                        (extRaw.CompletionTokens ?? 0) + (assRaw.CompletionTokens ?? 0),
                        emb.PromptTokens ?? 0,
                        emb.PromptTokens.HasValue,
                        sw.ElapsedMilliseconds,
                        extCalls + embCalls + assCalls,
                        extRetries + embRetries + assRetries,
                        false,
                        null);

                    outcomes.Add(ckpt);
                    cachedAnalyses[rec.Id] = ckpt;
                    File.AppendAllText(ckptPath, JsonSerializer.Serialize(ckpt, jsonLineOpts) + Environment.NewLine, Encoding.UTF8);
                    Console.WriteLine($"[Discovery:{targetSplit}] {rec.Id} -> {ckpt.PredictedRiskLevel} ({ckpt.TotalLatencyMs}ms, http={ckpt.HttpCalls})");
                }
                catch (QuotaExhaustedException qex)
                {
                    sw.Stop();
                    quotaStopped = true;
                    stopMsg = qex.Message;
                    break;
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    var (httpUsed, retriesUsed) = throttle.GetSampleAttemptTracker();
                    var errCode = ex is ApiProblemException ape ? ape.ErrorCode : ex.GetType().Name;
                    var failedCkpt = new DiscoveryAnalysisCheckpoint(
                        rec.Id, rec.Split, rec.FamilyId, rec.Role, rec.IsScam, rec.ExpectedClusterId, rec.DuplicateOfId, rec.CoveredBySupportPatternId,
                        EvalConfigHelpers.StableGuidFromSeed($"report:{rec.Id}"),
                        EvalConfigHelpers.StableGuidFromSeed($"analysis:{rec.Id}"),
                        string.Empty, string.Empty, null, "failed", null, 0, 0, 0, false,
                        sw.ElapsedMilliseconds, httpUsed, retriesUsed, true, errCode);
                    outcomes.Add(failedCkpt);
                    File.AppendAllText(ckptPath, JsonSerializer.Serialize(failedCkpt, jsonLineOpts) + Environment.NewLine, Encoding.UTF8);
                }
            }
        }
        catch (QuotaExhaustedException qex)
        {
            quotaStopped = true;
            stopMsg = qex.Message;
        }

        if (quotaStopped)
        {
            WriteManifest("incomplete_quota_exhausted", stopMsg);
            Console.Error.WriteLine($"QUOTA_STOP: {stopMsg}. Resume with --resume-dir \"{runDir}\".");
            return 3;
        }

        // 3. Prepare snapshots for REAL ReportClusteringService (ZERO ground-truth RiskLevel injected!)
        var byReportGuid = outcomes.ToDictionary(o => o.ReportGuid, o => o);
        var failedCount = outcomes.Count(o => o.Failed || o.Extraction is null);
        var baseCreatedAt = new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

        List<DiscoveryReportSnapshotInput> BuildSnapshots(bool useOracleRiskLevel)
        {
            var list = new List<DiscoveryReportSnapshotInput>();
            for (var i = 0; i < splitRecords.Count; i++)
            {
                var o = outcomes[i];
                if (o.Failed || o.Extraction is null) continue;
                var createdAt = string.IsNullOrEmpty(o.DuplicateOfId)
                    ? baseCreatedAt.AddMinutes(500 - i)
                    : baseCreatedAt.AddMinutes(-1 - i); // duplicates sort strictly after canonical originals
                var risk = useOracleRiskLevel
                    ? (o.IsScam ? DomainStates.RiskLevel.Suspicious : DomainStates.RiskLevel.NoClearIndicators)
                    : o.PredictedRiskLevel;

                list.Add(new DiscoveryReportSnapshotInput(
                    o.ReportGuid, o.AnalysisGuid, o.RedactedText, o.DescriptorText, o.Extraction, risk, o.RawVector, createdAt));
            }
            return list;
        }

        DiscoveryScenarioSummary EvaluateScenario(
            string name,
            IReadOnlyList<DiscoveryReportSnapshotInput> snapshots,
            IReadOnlyList<DiscoveryActiveCardInput> cards,
            double intra,
            double cov)
        {
            var opts = new DiscoveryOptions
            {
                IntraClusterThreshold = intra,
                PatternCoverageThreshold = cov,
                MinClusterSize = 3,
                MaxClusterSize = 10,
                MinSuspiciousMembers = 2,
                MinGroundedMembers = 2,
                MaxReports = 200,
                MaxCandidatesPerScan = 20,
                AlgorithmVersion = "complete-link-v1"
            };
            var swScan = Stopwatch.StartNew();
            var res = clustering.ClusterAndEvaluateCoverage(snapshots, cards, aiOpts.EmbeddingModel, aiOpts.EmbeddingDimension, aiOpts.DescriptorVersion, opts, CancellationToken.None);
            swScan.Stop();

            // Ground-truth cohesive families relevant to this scenario:
            // - Cold start (cards empty): all non-duplicate cohesive scam families (known + novel)
            // - Populated KB: ONLY novel cohesive families (coveredBySupportPatternId == null) are expected to surface!
            var gtAllClusterIds = splitRecords
                .Where(r => r.ExpectedClusterId is not null)
                .Select(r => r.ExpectedClusterId!)
                .Distinct(StringComparer.Ordinal)
                .ToHashSet(StringComparer.Ordinal);

            var gtExpectedTargetFamilies = cards.Count == 0
                ? gtAllClusterIds
                : splitRecords
                    .Where(r => r.ExpectedClusterId is not null && r.CoveredBySupportPatternId is null)
                    .Select(r => r.ExpectedClusterId!)
                    .Distinct(StringComparer.Ordinal)
                    .ToHashSet(StringComparer.Ordinal);

            var gtKnownFamilies = splitRecords
                .Where(r => r.ExpectedClusterId is not null && r.CoveredBySupportPatternId is not null)
                .Select(r => r.ExpectedClusterId!)
                .Distinct(StringComparer.Ordinal)
                .ToHashSet(StringComparer.Ordinal);

            var gtPairs = new HashSet<(string, string)>();
            foreach (var fam in gtExpectedTargetFamilies)
            {
                var memIds = splitRecords.Where(r => r.ExpectedClusterId == fam).Select(r => r.Id).ToList();
                for (var a = 0; a < memIds.Count; a++)
                    for (var b = a + 1; b < memIds.Count; b++)
                        gtPairs.Add(EvaluationMetricsCalculator.OrderPair(memIds[a], memIds[b]));
            }

            var predPairs = new HashSet<(string, string)>();
            var purities = new List<double>();
            var detectedTargetFamilies = new HashSet<string>(StringComparer.Ordinal);
            var detectedKnownFamilies = new HashSet<string>(StringComparer.Ordinal);
            var benignFalseCandCount = 0;
            var candDetails = new List<object>();

            foreach (var cand in res.Candidates)
            {
                var memberRecs = cand.Members.Select(m => byReportGuid[m.ReportId]).ToList();
                var memberIds = memberRecs.Select(m => m.RecordId).ToList();
                for (var a = 0; a < memberIds.Count; a++)
                    for (var b = a + 1; b < memberIds.Count; b++)
                        predPairs.Add(EvaluationMetricsCalculator.OrderPair(memberIds[a], memberIds[b]));

                var famCounts = memberRecs
                    .Where(m => m.ExpectedClusterId is not null)
                    .GroupBy(m => m.ExpectedClusterId!, StringComparer.Ordinal)
                    .OrderByDescending(g => g.Count())
                    .ToList();

                var dominantCount = famCounts.FirstOrDefault()?.Count() ?? 0;
                var purity = memberRecs.Count > 0 ? (double)dominantCount / memberRecs.Count : 0.0;
                purities.Add(purity);

                if (famCounts.FirstOrDefault()?.Key is { } domFam)
                {
                    if (gtExpectedTargetFamilies.Contains(domFam)) detectedTargetFamilies.Add(domFam);
                    if (gtKnownFamilies.Contains(domFam)) detectedKnownFamilies.Add(domFam);
                }

                var benignMembers = memberRecs.Count(m => !m.IsScam);
                if (benignMembers > 0) benignFalseCandCount++;

                candDetails.Add(new
                {
                    fingerprintPrefix = cand.Fingerprint[..12],
                    memberCount = cand.Members.Count,
                    memberIds,
                    dominantFamily = famCounts.FirstOrDefault()?.Key ?? "none_control",
                    purity = Math.Round(purity, 4),
                    cohesion = Math.Round(cand.Cohesion, 4),
                    meanSimilarity = Math.Round(cand.MeanSimilarity, 4),
                    coverageStatus = cand.CoverageStatus,
                    bestPatternCode = cand.BestPattern?.PatternCode,
                    bestPatternSim = cand.BestPatternSimilarity.HasValue ? Math.Round(cand.BestPatternSimilarity.Value, 4) : (double?)null,
                    benignMembersCount = benignMembers
                });
            }

            var tpPairs = predPairs.Count(gtPairs.Contains);
            double? p = predPairs.Count > 0 ? (double)tpPairs / predPairs.Count : null;
            double? r = gtPairs.Count > 0 ? (double)tpPairs / gtPairs.Count : null;
            double? f1 = (p.HasValue && r.HasValue && (p.Value + r.Value) > 0) ? (2 * p.Value * r.Value) / (p.Value + r.Value) : (p.HasValue || r.HasValue ? 0.0 : null);

            var novelCount = splitRecords.Where(x => x.ExpectedClusterId is not null && x.CoveredBySupportPatternId is null).Select(x => x.ExpectedClusterId!).Distinct().Count();
            var novelFound = detectedTargetFamilies.Count(f => !gtKnownFamilies.Contains(f));
            var knownSuppressed = gtKnownFamilies.Count - detectedKnownFamilies.Count;
            var clusteredUniqueReports = res.Candidates.Sum(c => c.Members.Count);

            return new DiscoveryScenarioSummary(
                ScenarioName: name,
                IntraClusterThreshold: intra,
                CoverageThreshold: cov,
                ScanLatencyMs: swScan.ElapsedMilliseconds,
                TotalSplitReports: splitRecords.Count,
                EligibleReports: res.EligibleReportCount,
                ScannedReports: res.ScannedReportCount,
                DuplicateReportsSuppressed: res.DuplicateReportCount,
                SkippedInvalidVectors: res.SkippedInvalidVectorCount,
                FailedAnalysisExcluded: failedCount,
                UnclusteredReports: Math.Max(0, res.ScannedReportCount - clusteredUniqueReports),
                CandidatesSurfaced: res.Candidates.Count,
                CohesiveClusterCount: res.CohesiveClusterCount,
                GroundTruthCohesiveFamilies: gtExpectedTargetFamilies.Count,
                TruePositivePairs: tpPairs,
                PredictedPairs: predPairs.Count,
                GroundTruthPairs: gtPairs.Count,
                CandidatePairPrecision: p?.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture) ?? "N/A",
                CandidatePairRecall: r?.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture) ?? "N/A",
                CandidatePairF1: f1?.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture) ?? "N/A",
                MeanClusterPurity: purities.Count > 0 ? purities.Average().ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture) : "N/A",
                NovelFamilyRecall: novelCount > 0 ? ((double)novelFound / novelCount).ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture) : "N/A",
                KnownFamilySuppressionRate: cards.Count > 0 && gtKnownFamilies.Count > 0
                    ? ((double)knownSuppressed / gtKnownFamilies.Count).ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture)
                    : "N/A",
                KnownFamilyFalseDiscoveryCount: cards.Count > 0 ? detectedKnownFamilies.Count : 0,
                BenignFalseDiscoveryCandidateCount: benignFalseCandCount,
                CandidateDetails: candDetails);
        }

        var prodSnapshots = BuildSnapshots(useOracleRiskLevel: false);
        var scenarioA_ColdStart = EvaluateScenario("A_cold_start_empty_kb", prodSnapshots, [], intraThreshold, covThreshold);
        var scenarioB_PopulatedKb = EvaluateScenario("B_populated_kb_6_support_cards", prodSnapshots, activeSupportCards, intraThreshold, covThreshold);

        // Scenario C: Repeated scan determinism + explicit synthetic invalid vector handling verification (0 AI calls)
        var scenarioB_Repeat = EvaluateScenario("C_repeated_scan_determinism", prodSnapshots, activeSupportCards, intraThreshold, covThreshold);
        var deterministicRepeatMatched = scenarioB_PopulatedKb.CohesiveClusterCount == scenarioB_Repeat.CohesiveClusterCount
                                         && scenarioB_PopulatedKb.CandidatesSurfaced == scenarioB_Repeat.CandidatesSurfaced;

        var invalidTestSnapshots = new List<DiscoveryReportSnapshotInput>(prodSnapshots)
        {
            new(EvalConfigHelpers.StableGuidFromSeed("invalid_dim"), Guid.NewGuid(), "dim_bad", "dim_bad",
                new ExtractionSchemaDto("1", "other", null, null, [], [], [], []), DomainStates.RiskLevel.Suspicious, new float[128], baseCreatedAt.AddMinutes(-900)),
            new(EvalConfigHelpers.StableGuidFromSeed("invalid_zero"), Guid.NewGuid(), "zero_bad", "zero_bad",
                new ExtractionSchemaDto("1", "other", null, null, [], [], [], []), DomainStates.RiskLevel.Suspicious, new float[aiOpts.EmbeddingDimension], baseCreatedAt.AddMinutes(-901))
        };
        var invalidRes = clustering.ClusterAndEvaluateCoverage(
            invalidTestSnapshots,
            activeSupportCards,
            aiOpts.EmbeddingModel,
            aiOpts.EmbeddingDimension,
            aiOpts.DescriptorVersion,
            new DiscoveryOptions
            {
                IntraClusterThreshold = intraThreshold,
                PatternCoverageThreshold = covThreshold,
                MinClusterSize = 3,
                MaxClusterSize = 10,
                MinSuspiciousMembers = 2,
                MinGroundedMembers = 2,
                MaxReports = 200
            },
            CancellationToken.None);

        // Scenario D: Threshold comparison ONLY on validation split (never tune on held-out test!)
        var thresholdSweepValidationOnly = new List<object>();
        if (targetSplit == "validation")
        {
            foreach (var thr in new[] { 0.74, 0.78, 0.82 })
            {
                var swA = EvaluateScenario($"val_cold_{thr:0.00}", prodSnapshots, [], thr, covThreshold);
                var swB = EvaluateScenario($"val_kb_{thr:0.00}", prodSnapshots, activeSupportCards, thr, covThreshold);
                thresholdSweepValidationOnly.Add(new
                {
                    intraClusterThreshold = thr,
                    coldStartPairF1 = swA.CandidatePairF1,
                    coldStartPurity = swA.MeanClusterPurity,
                    coldStartClusters = swA.CohesiveClusterCount,
                    populatedKbPairF1 = swB.CandidatePairF1,
                    populatedNovelRecall = swB.NovelFamilyRecall,
                    populatedKnownSuppression = swB.KnownFamilySuppressionRate,
                    benignFalseCandidates = swB.BenignFalseDiscoveryCandidateCount
                });
            }
        }

        // Quarantined oracle-assisted diagnostic (explicitly NOT production-equivalent!)
        var oracleSnapshots = BuildSnapshots(useOracleRiskLevel: true);
        var oracleDiagB = EvaluateScenario("ORACLE_DIAGNOSTIC_NOT_PRODUCTION_populated_kb", oracleSnapshots, activeSupportCards, intraThreshold, covThreshold);

        // Risk classification telemetry breakdown across the split
        var perRoleRiskSummary = outcomes
            .GroupBy(o => o.Role, StringComparer.Ordinal)
            .Select(g => new
            {
                role = g.Key,
                total = g.Count(),
                suspicious = g.Count(x => x.PredictedRiskLevel == DomainStates.RiskLevel.Suspicious),
                noClear = g.Count(x => x.PredictedRiskLevel == DomainStates.RiskLevel.NoClearIndicators),
                abstain = g.Count(x => x.PredictedRiskLevel == DomainStates.RiskLevel.InsufficientInformation),
                failed = g.Count(x => x.Failed)
            })
            .ToList();

        var totalPromptTok = outcomes.Sum(o => o.PromptTokens);
        var totalCompTok = outcomes.Sum(o => o.CompletionTokens);
        var totalHttp = outcomes.Sum(o => o.HttpCalls);
        var totalRetries = outcomes.Sum(o => o.Retries);
        var embedReportedCount = outcomes.Count(o => !o.Failed && o.EmbeddingUsageReported);
        var embedSucceededCount = outcomes.Count(o => !o.Failed);

        var latencies = outcomes.Where(o => !o.Failed).Select(o => o.TotalLatencyMs).OrderBy(x => x).ToList();
        var medLat = latencies.Count > 0 ? latencies[latencies.Count / 2] : 0;
        var p95Lat = latencies.Count > 0 ? latencies[(int)Math.Min(latencies.Count - 1, Math.Ceiling(latencies.Count * 0.95) - 1)] : 0;

        File.WriteAllLines(
            Path.Combine(runDir, "discovery_analyses.jsonl"),
            outcomes.Select(o => JsonSerializer.Serialize(new
            {
                o.RecordId, o.Split, o.FamilyId, o.Role, o.IsScam, o.ExpectedClusterId, o.DuplicateOfId, o.CoveredBySupportPatternId,
                o.PredictedRiskLevel, o.PromptTokens, o.CompletionTokens,
                embeddingTokens = o.EmbeddingUsageReported ? (object)o.EmbeddingTokens : "not_reported",
                o.TotalLatencyMs, o.HttpCalls, o.Retries, o.Failed, o.ErrorCode
            }, jsonLineOpts)),
            Encoding.UTF8);

        var fullPayload = new
        {
            runId,
            task = "discovery",
            split = targetSplit,
            aiMode,
            sourceCommit,
            configSha256 = currentConfigSha256,
            frozenConfig = currentConfig,
            executedAtUtc = startedAtUtc,
            completedAtUtc = DateTimeOffset.UtcNow,
            accounting = new
            {
                totalSplitReports = splitRecords.Count,
                succeededAnalyses = embedSucceededCount,
                failedAnalyses = failedCount,
                firstPassSucceeded = outcomes.Count(o => !o.Failed && o.Retries == 0),
                succeededAfterRetry = outcomes.Count(o => !o.Failed && o.Retries > 0),
                supportCardSetupReused,
                supportCardSetupEmbedCalls,
                supportCardSetupEmbedRetries,
                reportAnalysisHttpCalls = totalHttp,
                reportAnalysisRetries = totalRetries,
                totalPhysicalHttpCalls = totalHttp + supportCardSetupEmbedCalls,
                priorCheckpointFailedRecords = priorFailedCount,
                totalPromptTokens = totalPromptTok,
                totalCompletionTokens = totalCompTok,
                embeddingUsageStatus = embedSucceededCount == 0 ? "not_applicable" : embedReportedCount == 0 ? "not_reported" : embedReportedCount == embedSucceededCount ? "reported" : "partial",
                medianAnalysisLatencyMs = medLat,
                p95AnalysisLatencyMs = p95Lat,
                scanAiCallsPerScan = 0
            },
            perRoleRiskClassification = perRoleRiskSummary,
            scenarioA_ColdStart,
            scenarioB_PopulatedKb,
            scenarioC_RepeatAndInvalidGuard = new
            {
                deterministicRepeatMatched,
                invalidVectorsPassed = 2,
                skippedInvalidVectorCountObserved = invalidRes.SkippedInvalidVectorCount,
                invalidGuardPassed = invalidRes.SkippedInvalidVectorCount == 2
            },
            scenarioD_ValidationThresholdSweep = targetSplit == "validation" ? (object)thresholdSweepValidationOnly : "not_run_on_held_out_test",
            oracleAssistedDiagnosticNotProduction = new
            {
                warning = "Uses ground-truth RiskLevel solely to isolate clustering geometry from LLM risk classification; NOT production-equivalent.",
                populatedKbResult = oracleDiagB
            }
        };

        File.WriteAllText(Path.Combine(runDir, "discovery_metrics.json"), JsonSerializer.Serialize(fullPayload, jsonOpts), Encoding.UTF8);
        WriteManifest("completed");

        Console.WriteLine($"Discovery V5 ({targetSplit}) completed cleanly: {runDir}");
        Console.WriteLine($"  ColdStart: Clusters={scenarioA_ColdStart.CohesiveClusterCount}/{scenarioA_ColdStart.GroundTruthCohesiveFamilies}, PairF1={scenarioA_ColdStart.CandidatePairF1}, Purity={scenarioA_ColdStart.MeanClusterPurity}, BenignFalse={scenarioA_ColdStart.BenignFalseDiscoveryCandidateCount}");
        Console.WriteLine($"  PopulatedKB: Candidates={scenarioB_PopulatedKb.CandidatesSurfaced}, NovelRecall={scenarioB_PopulatedKb.NovelFamilyRecall}, KnownSupp={scenarioB_PopulatedKb.KnownFamilySuppressionRate}, PairF1={scenarioB_PopulatedKb.CandidatePairF1}, Purity={scenarioB_PopulatedKb.MeanClusterPurity}, DedupSuppressed={scenarioB_PopulatedKb.DuplicateReportsSuppressed}, InvalidGuard={invalidRes.SkippedInvalidVectorCount == 2}, Failed={failedCount}");
        return 0;
    }
}
