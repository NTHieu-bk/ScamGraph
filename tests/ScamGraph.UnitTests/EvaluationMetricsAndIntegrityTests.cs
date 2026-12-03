using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using ScamGraph.Api.Infrastructure.Persistence;
using ScamGraph.Api.Infrastructure.Security;
using ScamGraph.EvalRunner;
using Xunit;

namespace ScamGraph.UnitTests;

public sealed class EvaluationMetricsAndIntegrityTests
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    [Fact]
    public void R14_KnownAnswer_ConfusionMatrix_Never_Counts_Abstain_Or_Error_As_TrueNegative()
    {
        var split = new List<EvalReportItem>
        {
            MakeItem("R1", isScam: true, patternId: "P1", evPeers: ["R2"]),
            MakeItem("R2", isScam: true, patternId: "P1", evPeers: ["R1"]),
            MakeItem("R3", isScam: true, patternId: "P2", evPeers: []),   // will abstain
            MakeItem("R4", isScam: false, patternId: null, evPeers: []),  // decided FP
            MakeItem("R5", isScam: false, patternId: null, evPeers: []),  // decided TN
            MakeItem("R6", isScam: false, patternId: null, evPeers: [])   // provider error (MUST NOT count as TN!)
        };

        var outcomes = new List<SingleEvalOutcome>
        {
            new("D", split[0], DomainStates.RiskLevel.Suspicious, ["P1"], 2, 2, 100, 40, 50, 30, 10, 3, false, null),       // TP, hit P1
            new("D", split[1], DomainStates.RiskLevel.NoClearIndicators, [], 1, 0, 120, 50, 50, 30, 10, 3, false, null),    // FN, miss P1
            new("D", split[2], DomainStates.RiskLevel.InsufficientInformation, [], 0, 0, 90, 35, 50, 30, 10, 3, false, null), // Abstain (not FN in decided, but missed in AllSampleRecall!)
            new("D", split[3], DomainStates.RiskLevel.Suspicious, ["P1"], 1, 1, 110, 45, 50, 30, 10, 3, false, null),       // FP
            new("D", split[4], DomainStates.RiskLevel.NoClearIndicators, [], 0, 0, 80, 30, 50, 30, 10, 3, false, null),     // TN
            new("D", split[5], "failed", [], 0, 0, 200, null, 0, 0, 0, 1, true, "AI_PROVIDER_TIMEOUT")                      // Error
        };

        var hmacs = new Dictionary<string, HashSet<string>>
        {
            ["R1"] = ["demo_account:HASH_SHARED"],
            ["R2"] = ["demo_account:HASH_SHARED"],
            ["R3"] = [],
            ["R4"] = [],
            ["R5"] = [],
            ["R6"] = []
        };

        var summary = EvaluationMetricsCalculator.Compute(
            outcomes,
            split,
            hmacs,
            new HashSet<string> { "P1", "P2" },
            emitsCandidatePairs: true,
            performsPatternRetrieval: true);

        Assert.Equal(6, summary.TotalSamples);
        Assert.Equal(4, summary.DecidedSamples);
        Assert.Equal(1, summary.AbstainedCount);
        Assert.Equal(1, summary.ErrorCount);
        Assert.Equal("0.6667", summary.CoverageRate); // 4 / 6
        Assert.Equal("0.1667", summary.AbstainRate);  // 1 / 6
        Assert.Equal("0.1667", summary.ErrorRate);    // 1 / 6

        // Decided binary counts: TP=1 (R1), FN=1 (R2), FP=1 (R4), TN=1 (R5) — R6 (error) is NOT TN!
        Assert.Equal(1, summary.DecidedTruePositives);
        Assert.Equal(1, summary.DecidedFalseNegatives);
        Assert.Equal(1, summary.DecidedFalsePositives);
        Assert.Equal(1, summary.DecidedTrueNegatives);
        Assert.Equal("0.5000", summary.DecidedPrecision);
        Assert.Equal("0.5000", summary.DecidedRecall);
        Assert.Equal("0.5000", summary.DecidedF1);
        Assert.Equal("0.5000", summary.DecidedFalsePositiveRate); // 1 / (1 + 1)

        // All-sample recall includes abstained R3 in denominator: 1 / 3 = 0.3333
        Assert.Equal("0.3333", summary.AllSampleRecall);

        // Pattern Recall@5 includes all 3 positives (R1, R2, R3): 1 hit / 3 = 0.3333
        Assert.Equal(3, summary.EligibleSupportPatternPositives);
        Assert.Equal("0.3333", summary.PatternRecallAt5);

        // Grounding breakdown: 4 emitted quotes, 3 grounded, 1 rejected -> 0.7500 existence, 0.2500 rejection
        Assert.Equal("0.7500", summary.QuoteExistenceRate);
        Assert.Equal("0.2500", summary.QuoteRejectionRate);

        // Pairwise evidence: predicted (R1,R2) matches GT (R1,R2) -> 1.0000
        Assert.Equal("1.0000", summary.EvidencePairPrecision);
        Assert.Equal("1.0000", summary.EvidencePairRecall);
        Assert.Equal("1.0000", summary.EvidencePairF1);
    }

    [Fact]
    public void R14_EdgeCases_AllAbstain_AllError_NoPositive_DuplicateAndOutOfSplitPeers_Return_NA_Safely()
    {
        var benignOnly = new List<EvalReportItem>
        {
            MakeItem("B1", isScam: false, patternId: null, evPeers: ["OUT_OF_SPLIT_999", "B1"]), // out-of-split & self peer ignored!
            MakeItem("B2", isScam: false, patternId: null, evPeers: [])
        };

        var allAbstain = new List<SingleEvalOutcome>
        {
            new("B", benignOnly[0], DomainStates.RiskLevel.InsufficientInformation, [], 0, 0, 50, 20, 10, 10, 0, 2, false, null),
            new("B", benignOnly[1], DomainStates.RiskLevel.InsufficientInformation, [], 0, 0, 60, 25, 10, 10, 0, 2, false, null)
        };

        var resAbstain = EvaluationMetricsCalculator.Compute(
            allAbstain, benignOnly, new Dictionary<string, HashSet<string>>(), new HashSet<string>(),
            emitsCandidatePairs: false, performsPatternRetrieval: false);

        Assert.Equal("0.0000", resAbstain.CoverageRate);
        Assert.Equal("1.0000", resAbstain.AbstainRate);
        Assert.Equal("N/A", resAbstain.DecidedF1);
        Assert.Equal("N/A", resAbstain.DecidedFalsePositiveRate);
        Assert.Equal("N/A", resAbstain.PatternRecallAt5);
        Assert.Equal("N/A", resAbstain.EvidencePairPrecision);
        Assert.Equal("N/A", resAbstain.QuoteExistenceRate);

        var allError = new List<SingleEvalOutcome>
        {
            new("D", benignOnly[0], "failed", [], 0, 0, 10, null, 0, 0, 0, 1, true, "ERR"),
            new("D", benignOnly[1], "failed", [], 0, 0, 10, null, 0, 0, 0, 1, true, "ERR")
        };

        var resError = EvaluationMetricsCalculator.Compute(
            allError, benignOnly, new Dictionary<string, HashSet<string>>(), new HashSet<string>(),
            emitsCandidatePairs: true, performsPatternRetrieval: true);

        Assert.Equal("1.0000", resError.ErrorRate);
        Assert.Equal("N/A", resError.DecidedF1);
        Assert.Equal("N/A", resError.EvidencePairPrecision);
        Assert.Equal("N/A", resError.EvidencePairRecall);
    }

    [Fact]
    public void M1_4_Ambiguous_Decided_And_MissingEmbeddingUsage_Are_Accounted_Explicitly()
    {
        var split = new List<EvalReportItem>
        {
            MakeItem("V1", isScam: true, patternId: "P1", evPeers: []),
            MakeItem("V2", isScam: true, patternId: "P1", evPeers: []),
            MakeItem("V3", isScam: true, patternId: "P1", evPeers: []),
            MakeItem("V4", isScam: true, patternId: "P1", evPeers: []),
            MakeItem("V5", isScam: false, patternId: null, evPeers: []),
            MakeItem("V6", isScam: false, patternId: null, evPeers: []),
            new("V7", "validation", "benign", "unknown", false, true, null, "FAM_V7", null, "Ambiguous decided", [], []),
            new("V8", "validation", "benign", "unknown", false, true, null, "FAM_V8", null, "Ambiguous abstain", [], [])
        };

        var outcomes = new List<SingleEvalOutcome>
        {
            new("D", split[0], DomainStates.RiskLevel.Suspicious, ["P1"], 2, 2, 100, 40, 100, 50, 0, 3, false, null, EmbeddingUsageReported: false, ActualProviderHttpCalls: 3, RetryCalls: 0),
            new("D", split[1], DomainStates.RiskLevel.Suspicious, ["P1"], 2, 2, 100, 40, 100, 50, 0, 3, false, null, EmbeddingUsageReported: false, ActualProviderHttpCalls: 3, RetryCalls: 0),
            new("D", split[2], DomainStates.RiskLevel.Suspicious, ["P1"], 2, 2, 100, 40, 100, 50, 0, 3, false, null, EmbeddingUsageReported: false, ActualProviderHttpCalls: 3, RetryCalls: 0),
            new("D", split[3], DomainStates.RiskLevel.Suspicious, ["P1"], 2, 2, 100, 40, 100, 50, 0, 3, false, null, EmbeddingUsageReported: false, ActualProviderHttpCalls: 3, RetryCalls: 0),
            new("D", split[4], DomainStates.RiskLevel.NoClearIndicators, [], 1, 1, 100, 40, 100, 50, 0, 3, false, null, EmbeddingUsageReported: false, ActualProviderHttpCalls: 3, RetryCalls: 0),
            new("D", split[5], DomainStates.RiskLevel.NoClearIndicators, [], 1, 1, 100, 40, 100, 50, 0, 3, false, null, EmbeddingUsageReported: false, ActualProviderHttpCalls: 3, RetryCalls: 0),
            new("D", split[6], DomainStates.RiskLevel.NoClearIndicators, [], 1, 1, 100, 40, 100, 50, 0, 3, false, null, EmbeddingUsageReported: false, ActualProviderHttpCalls: 4, RetryCalls: 1),
            new("D", split[7], DomainStates.RiskLevel.InsufficientInformation, [], 1, 1, 100, 40, 100, 50, 0, 3, false, null, EmbeddingUsageReported: false, ActualProviderHttpCalls: 3, RetryCalls: 0)
        };

        var summary = EvaluationMetricsCalculator.Compute(
            outcomes, split, new Dictionary<string, HashSet<string>>(), new HashSet<string> { "P1" },
            emitsCandidatePairs: false, performsPatternRetrieval: true);

        Assert.Equal(8, summary.TotalSamples);
        Assert.Equal(6, summary.NonAmbiguousSamples);
        Assert.Equal(2, summary.AmbiguousSamples);
        Assert.Equal(7, summary.DecidedSamples);
        Assert.Equal(6, summary.DecidedNonAmbiguousSamples);
        Assert.Equal(1, summary.DecidedAmbiguousSamples);
        Assert.Equal(0, summary.AbstainedNonAmbiguousSamples);
        Assert.Equal(1, summary.AbstainedAmbiguousSamples);
        Assert.Equal(summary.DecidedNonAmbiguousSamples, summary.DecidedTruePositives + summary.DecidedFalsePositives + summary.DecidedTrueNegatives + summary.DecidedFalseNegatives);
        Assert.Equal(summary.DecidedSamples, summary.DecidedNonAmbiguousSamples + summary.DecidedAmbiguousSamples);
        Assert.Equal(summary.TotalSamples, summary.DecidedSamples + summary.AbstainedCount + summary.ErrorCount);
        Assert.Equal("not_reported", summary.EmbeddingUsageStatus);
        Assert.Equal(24, summary.TotalProviderCalls);
        Assert.Equal(25, summary.ActualProviderHttpCalls);
        Assert.Equal(1, summary.RetryCalls);
    }

    [Fact]
    public void R15_Both_V1_And_V2_Repository_Datasets_Pass_Split_Integrity_And_Frozen_Hashes()
    {
        var repoRoot = FindRepoRoot();
        var dataDir = Path.Combine(repoRoot, "evaluation", "data");

        VerifyDatasetFiles(
            Path.Combine(dataDir, "synthetic_reports_100.jsonl"),
            Path.Combine(dataDir, "support_pattern_cards.json"),
            Path.Combine(dataDir, "manifest.json"),
            expectedCount: 100);

        var v2Path = Path.Combine(dataDir, "challenge_hard_v2.jsonl");
        if (File.Exists(v2Path))
        {
            var v2Records = VerifyDatasetFiles(
                v2Path,
                Path.Combine(dataDir, "support_pattern_cards_v2.json"),
                Path.Combine(dataDir, "manifest_v2.json"),
                expectedCount: 30);

            // R16 / §6.1: Verify v2 explicitly decouples evidenceTruth from campaignTruth!
            Assert.Contains(v2Records, r => r.GroundTruthEvidencePeers.Count > 0 && r.GroundTruthCampaignPeers.Count == 0);
            Assert.Contains(v2Records, r => r.GroundTruthCampaignPeers.Count > 0 && r.GroundTruthEvidencePeers.Count == 0);
        }
    }

    [Fact]
    public async Task M6_LfNormalizedHashParity_And_EvalRunner_FrozenConfig_And_ResumeIntegrity_Work()
    {
        var tmpRoot = Path.Combine(Path.GetTempPath(), $"sg_eval_m6_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpRoot);
        try
        {
            // 1. Verify LF-normalized SHA-256 produces identical hashes for CRLF and LF line endings
            var crlfPath = Path.Combine(tmpRoot, "crlf.txt");
            var lfPath = Path.Combine(tmpRoot, "lf.txt");
            await File.WriteAllBytesAsync(crlfPath, Encoding.UTF8.GetBytes("{\"id\":\"1\"}\r\n{\"id\":\"2\"}\r\n"));
            await File.WriteAllBytesAsync(lfPath, Encoding.UTF8.GetBytes("{\"id\":\"1\"}\n{\"id\":\"2\"}\n"));
            Assert.Equal(
                DatasetIntegrityValidator.ComputeNormalizedLfSha256(lfPath),
                DatasetIntegrityValidator.ComputeNormalizedLfSha256(crlfPath));

            // 2. Verify EvalRunner CLI rejects Hybrid config against V4 frozen_config.json & validates resume aiMode/baseline
            var repoRoot = FindRepoRoot();
            var runnerExe = Path.Combine(repoRoot, "evaluation", "runner", "bin", "Debug", "net10.0", "ScamGraph.EvalRunner.dll");
            Assert.True(File.Exists(runnerExe), $"Expected EvalRunner binary at {runnerExe}");

            var frozenV4Path = Path.Combine(repoRoot, "evaluation", "results", "run-20261128-093502-v1-all-test-live", "frozen_config.json");
            var outDir = Path.Combine(tmpRoot, "out");

            var (mismatchExit, mismatchErr) = await RunEvalRunnerCliAsync(
                runnerExe,
                ["--no-dotenv", "--baseline", "D", "--split", "validation", "--ai-mode", "mock_smoke", "--frozen-config", frozenV4Path, "--out-dir", outDir],
                new Dictionary<string, string>
                {
                    ["AI__Provider"] = "OpenAI",
                    ["AI__ChatProtocol"] = "AnthropicMessages",
                    ["AI__BaseUrl"] = "https://1gw.gwai.cloud/v1",
                    ["AI__EmbeddingBaseUrl"] = "https://generativelanguage.googleapis.com/v1beta/openai/",
                    ["AI__ChatModel"] = "gemini-3.8-flash",
                    ["AI__EmbeddingModel"] = "gemini-embedding-001",
                    ["AI__ApiKey"] = "",
                    ["AI__EmbeddingApiKey"] = ""
                });
            Assert.Equal(1, mismatchExit);
            Assert.Contains("FROZEN_CONFIG_MISMATCH", mismatchErr, StringComparison.Ordinal);

            // 2b. Verify V4 OpenAI-compatible Gemini config matches M1.4 frozen_config.json without mismatch (blocks on missing live key -> exit 2)
            var (v4MatchExit, v4MatchErr) = await RunEvalRunnerCliAsync(
                runnerExe,
                ["--no-dotenv", "--baseline", "D", "--split", "validation", "--ai-mode", "live", "--frozen-config", frozenV4Path, "--out-dir", outDir],
                new Dictionary<string, string>
                {
                    ["AI__Provider"] = "Gemini",
                    ["AI__ChatProtocol"] = "OpenAiChatCompletions",
                    ["AI__BaseUrl"] = "https://generativelanguage.googleapis.com/v1beta/openai/",
                    ["AI__EmbeddingBaseUrl"] = "",
                    ["AI__ChatModel"] = "gemini-3.5-flash-lite",
                    ["AI__EmbeddingModel"] = "gemini-embedding-001",
                    ["AI__ApiKey"] = "",
                    ["AI__EmbeddingApiKey"] = ""
                });
            Assert.Equal(2, v4MatchExit);
            Assert.Contains("BLOCKED:", v4MatchErr, StringComparison.Ordinal);

            // 3. Create a mock_smoke run for Baseline A, then verify --resume-dir rejects mismatched --ai-mode and mismatched --baseline
            var (okExit, okErr) = await RunEvalRunnerCliAsync(
                runnerExe,
                ["--no-dotenv", "--baseline", "A", "--split", "validation", "--ai-mode", "mock_smoke", "--out-dir", outDir],
                new Dictionary<string, string>());
            Assert.True(okExit == 0, $"Baseline A smoke failed ({okExit}): {okErr}");

            var runDir = Directory.GetDirectories(outDir).Single();
            using var manifestDoc = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(runDir, "run_manifest.json")));
            Assert.True(manifestDoc.RootElement.TryGetProperty("datasetLfSha256", out _));
            Assert.True(manifestDoc.RootElement.TryGetProperty("priorFailedAttemptsFromCheckpoint", out _));
            Assert.True(manifestDoc.RootElement.TryGetProperty("setupAccounting", out _));

            var (badModeExit, badModeErr) = await RunEvalRunnerCliAsync(
                runnerExe,
                ["--no-dotenv", "--baseline", "A", "--split", "validation", "--ai-mode", "live", "--resume-dir", runDir],
                new Dictionary<string, string>());
            Assert.Equal(1, badModeExit);
            Assert.Contains("RESUME_INTEGRITY_MISMATCH", badModeErr, StringComparison.Ordinal);

            var (badBaseExit, badBaseErr) = await RunEvalRunnerCliAsync(
                runnerExe,
                ["--no-dotenv", "--baseline", "B", "--split", "validation", "--ai-mode", "mock_smoke", "--resume-dir", runDir],
                new Dictionary<string, string>());
            Assert.Equal(1, badBaseExit);
            Assert.Contains("RESUME_INTEGRITY_MISMATCH", badBaseErr, StringComparison.Ordinal);
        }
        finally
        {
            try { if (Directory.Exists(tmpRoot)) Directory.Delete(tmpRoot, recursive: true); } catch { /* ignore */ }
        }
    }

    private static async Task<(int ExitCode, string StdErr)> RunEvalRunnerCliAsync(
        string runnerDll,
        string[] cliArgs,
        Dictionary<string, string> envOverrides)
    {
        var psi = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        psi.ArgumentList.Add(runnerDll);
        foreach (var a in cliArgs) psi.ArgumentList.Add(a);
        foreach (var (k, v) in envOverrides) psi.Environment[k] = v;

        using var proc = Process.Start(psi)!;
        var stdOutTask = proc.StandardOutput.ReadToEndAsync();
        var stdErrTask = proc.StandardError.ReadToEndAsync();
        await proc.WaitForExitAsync();
        _ = await stdOutTask;
        var stdErr = await stdErrTask;
        return (proc.ExitCode, stdErr);
    }

    [Fact]
    public async Task M6_Stage2_V5Datasets_ThrottleFailAccounting_DiscoveryAndStabilityMock_And_CacheProvenance_Work()
    {
        var repoRoot = FindRepoRoot();
        var dataDir = Path.Combine(repoRoot, "evaluation", "data");

        // 1. Validate V5 Prevention (72), Support Cards (6), Discovery (96), and manifest_v5.json LF hashes
        var prevPath = Path.Combine(dataDir, "prevention_v5.jsonl");
        var cardsPath = Path.Combine(dataDir, "support_pattern_cards_v5.json");
        var discPath = Path.Combine(dataDir, "discovery_v5.jsonl");
        var manPath = Path.Combine(dataDir, "manifest_v5.json");

        var prevRecords = (await File.ReadAllLinesAsync(prevPath))
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => JsonSerializer.Deserialize<EvalReportItem>(l, JsonOpts)!)
            .ToList();
        Assert.Equal(72, prevRecords.Count);
        Assert.Equal(12, prevRecords.Count(r => r.Split == "support"));
        Assert.Equal(20, prevRecords.Count(r => r.Split == "validation"));
        Assert.Equal(40, prevRecords.Count(r => r.Split == "test"));

        var v5Cards = JsonSerializer.Deserialize<List<SupportCardItem>>(await File.ReadAllTextAsync(cardsPath), JsonOpts)!;
        Assert.Equal(6, v5Cards.Count);
        Assert.Empty(DatasetIntegrityValidator.ValidateDatasetAndCards(prevRecords, v5Cards));

        var discRecords = (await File.ReadAllLinesAsync(discPath))
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => JsonSerializer.Deserialize<DiscoveryEvalRecord>(l, JsonOpts)!)
            .ToList();
        Assert.Equal(96, discRecords.Count);
        Assert.Equal(36, discRecords.Count(r => r.Split == "validation"));
        Assert.Equal(60, discRecords.Count(r => r.Split == "test"));
        Assert.Equal(12, discRecords.Where(r => r.ExpectedClusterId is not null).Select(r => r.ExpectedClusterId!).Distinct().Count());

        using var manDoc = JsonDocument.Parse(await File.ReadAllTextAsync(manPath));
        var hashes = manDoc.RootElement.GetProperty("filesLfSha256");
        Assert.Equal(hashes.GetProperty("support_pattern_cards_v5.json").GetString(), DatasetIntegrityValidator.ComputeNormalizedLfSha256(cardsPath));
        Assert.Equal(hashes.GetProperty("prevention_v5.jsonl").GetString(), DatasetIntegrityValidator.ComputeNormalizedLfSha256(prevPath));
        Assert.Equal(hashes.GetProperty("discovery_v5.jsonl").GetString(), DatasetIntegrityValidator.ComputeNormalizedLfSha256(discPath));

        // 2. Verify ProviderThrottleGuard accurately tracks multi-attempt failures instead of hardcoding 1
        var throttle = new ProviderThrottleGuard(chatDelayMs: 0, embedDelayMs: 0, maxRetries: 2);
        throttle.ResetSampleAttemptTracker();
        var attemptCounter = 0;
        await Assert.ThrowsAsync<ApiProblemException>(() => throttle.ExecuteChatAsync<int>(() =>
        {
            attemptCounter++;
            throw new ApiProblemException(StatusCodes.Status503ServiceUnavailable, "AI_UPSTREAM_503", "Transient", "Fail");
        }));
        var (trackedCalls, trackedRetries) = throttle.GetSampleAttemptTracker();
        Assert.Equal(3, trackedCalls);
        Assert.Equal(2, trackedRetries);

        // 3. End-to-end mock_smoke CLI check for Stage 2 runners (support cache write + provenance mismatch + discovery + stability)
        var tmpOut = Path.Combine(Path.GetTempPath(), $"sg_m6_s2_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpOut);
        try
        {
            var runnerExe = Path.Combine(repoRoot, "evaluation", "runner", "bin", "Debug", "net10.0", "ScamGraph.EvalRunner.dll");
            var cachePath = Path.Combine(tmpOut, "cache.json");

            var (valExit, valErr) = await RunEvalRunnerCliAsync(
                runnerExe,
                ["--no-dotenv", "--dataset", "v5", "--baseline", "ALL", "--split", "validation", "--ai-mode", "mock_smoke", "--support-cache", cachePath, "--out-dir", tmpOut],
                new Dictionary<string, string>());
            Assert.True(valExit == 0, $"V5 val mock_smoke failed: {valErr}");
            Assert.True(File.Exists(cachePath));

            var valRunDir = Directory.GetDirectories(tmpOut, "run-*").Single();
            Assert.True(File.Exists(Path.Combine(valRunDir, "paired_ablation_diff.json")));

            // Provenance mismatch check: change PromptVersion and confirm cache is rejected (exit 1)
            var (badCacheExit, badCacheErr) = await RunEvalRunnerCliAsync(
                runnerExe,
                ["--no-dotenv", "--dataset", "v5", "--baseline", "ALL", "--split", "test", "--ai-mode", "mock_smoke", "--support-cache", cachePath, "--out-dir", tmpOut],
                new Dictionary<string, string> { ["AI__PromptVersion"] = "v9.9-changed" });
            Assert.Equal(1, badCacheExit);
            Assert.Contains("SUPPORT_CACHE_PROVENANCE_MISMATCH", badCacheErr, StringComparison.Ordinal);

            // Discovery mock_smoke run
            var (discExit, discErr) = await RunEvalRunnerCliAsync(
                runnerExe,
                ["--no-dotenv", "--task", "discovery", "--split", "validation", "--ai-mode", "mock_smoke", "--support-cache", cachePath, "--out-dir", tmpOut],
                new Dictionary<string, string>());
            Assert.True(discExit == 0, $"Discovery mock_smoke failed: {discErr}");
            var discRunDir = Directory.GetDirectories(tmpOut, "disc-v5-*").Single();
            using var discMetrics = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(discRunDir, "discovery_metrics.json")));
            Assert.True(discMetrics.RootElement.GetProperty("scenarioC_RepeatAndInvalidGuard").GetProperty("invalidGuardPassed").GetBoolean());

            // Stability mock_smoke run
            var frozenPath = Path.Combine(valRunDir, "frozen_config.json");
            var (stabExit, stabErr) = await RunEvalRunnerCliAsync(
                runnerExe,
                ["--no-dotenv", "--task", "stability", "--ai-mode", "mock_smoke", "--frozen-config", frozenPath, "--support-cache", cachePath, "--run1-dir", valRunDir, "--out-dir", tmpOut],
                new Dictionary<string, string>());
            Assert.True(stabExit == 0, $"Stability mock_smoke failed: {stabErr}");
            var stabRunDir = Directory.GetDirectories(tmpOut, "stability-v5-*").Single();
            using var stabMetrics = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(stabRunDir, "stability_metrics.json")));
            Assert.Equal(36, stabMetrics.RootElement.GetProperty("totalSampleRuns").GetInt32());
        }
        finally
        {
            try { if (Directory.Exists(tmpOut)) Directory.Delete(tmpOut, recursive: true); } catch { /* ignore */ }
        }
    }

    private static List<EvalReportItem> VerifyDatasetFiles(string jsonlPath, string cardsPath, string manifestPath, int expectedCount)
    {
        var records = File.ReadAllLines(jsonlPath)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => JsonSerializer.Deserialize<EvalReportItem>(l, JsonOpts)!)
            .ToList();
        Assert.Equal(expectedCount, records.Count);

        var cards = JsonSerializer.Deserialize<List<SupportCardItem>>(File.ReadAllText(cardsPath), JsonOpts)!;
        var errors = DatasetIntegrityValidator.ValidateDatasetAndCards(records, cards);
        Assert.Empty(errors);

        using var manifestDoc = JsonDocument.Parse(File.ReadAllText(manifestPath));
        var filesObj = manifestDoc.RootElement.GetProperty("files");
        var actualJsonlHash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(jsonlPath)));
        var expectedJsonlHash = filesObj.GetProperty(Path.GetFileName(jsonlPath)).GetString();
        Assert.Equal(expectedJsonlHash, actualJsonlHash);

        return records;
    }

    private static EvalReportItem MakeItem(string id, bool isScam, string? patternId, List<string> evPeers)
        => new(id, "test", "refund_related", "refund_related", isScam, false, patternId, $"FAM_{id}", null, $"Text {id}", evPeers, []);

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "ScamGraph.sln"))) return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate ScamGraph.sln");
    }
}
