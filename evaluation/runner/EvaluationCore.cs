using System.Security.Cryptography;
using System.Text;
using ScamGraph.Api.Infrastructure.Persistence;

namespace ScamGraph.EvalRunner;

public sealed record EvalEntityItem(
    string Kind,
    string Value,
    bool GenericExcluded);

public sealed record EvalReportItem(
    string Id,
    string Split,
    string Category,
    string SuspectedType,
    bool IsScam,
    bool IsAmbiguous,
    string? PatternId,
    string TemplateFamily,
    string? CampaignId,
    string Text,
    List<string> GroundTruthEvidencePeers,
    List<string> GroundTruthCampaignPeers,
    List<EvalEntityItem>? Entities = null);

public sealed record SupportCardItem(
    string PatternId,
    string Title,
    string SuspectedType,
    string Objective,
    List<string> BehaviorSteps,
    List<string> Indicators,
    List<string> ExclusionConditions,
    List<string> Variants,
    List<string> PreventionAdvice,
    string? DerivedFromSplit = null,
    List<string>? SourceReportIds = null);

public sealed record SingleEvalOutcome(
    string Baseline,
    EvalReportItem Record,
    string PredictedRisk,
    List<string> Top5Patterns,
    int TotalQuotesEmitted,
    int GroundedQuotesVerified,
    long LatencyMs,
    long? AssessmentOnlyLatencyMs,
    int PromptTokens,
    int CompletionTokens,
    int EmbeddingTokens,
    int ProviderCalls,
    bool Failed,
    string? ErrorCode,
    bool EmbeddingUsageReported = true,
    int ActualProviderHttpCalls = 0,
    int RetryCalls = 0);

public sealed record PricingRatesUsdPerMillion(
    double InputTokens,
    double OutputTokens,
    double EmbeddingTokens);

public sealed record BaselineMetricsSummary(
    int TotalSamples,
    int NonAmbiguousSamples,
    int AmbiguousSamples,
    int DecidedSamples,
    int AbstainedCount,
    int ErrorCount,
    string CoverageRate,
    string AbstainRate,
    string ErrorRate,
    int DecidedTruePositives,
    int DecidedFalsePositives,
    int DecidedTrueNegatives,
    int DecidedFalseNegatives,
    string DecidedPrecision,
    string DecidedRecall,
    string DecidedF1,
    string DecidedFalsePositiveRate,
    string AllSampleRecall,
    string AllSampleFalsePositiveRate,
    string AllSamplePessimisticF1,
    string AllSampleWorstCaseF1,
    int EligibleSupportPatternPositives,
    string PatternRecallAt5,
    string ConditionalPatternRecallAt5,
    bool SharedIdentifierMatcherNonAi,
    string EvidencePairPrecision,
    string EvidencePairRecall,
    string EvidencePairF1,
    bool CampaignMetricIsSharedIdProxyOnly,
    string CampaignProxyPrecision,
    string CampaignProxyRecall,
    int EmittedQuotesTotal,
    int VerifiedGroundedQuotes,
    int RejectedUngroundedQuotes,
    string QuoteExistenceRate,
    string QuoteRejectionRate,
    string ReportWithGroundedEvidenceRate,
    bool QuoteExistenceIsNotSemanticCorrectness,
    long MedianLatencyMs,
    long P95LatencyMs,
    int TotalProviderCalls,
    int SetupEmbeddingTokens,
    int ReportPromptTokens,
    int ReportCompletionTokens,
    int ReportEmbeddingTokens,
    string EstimatedCostPerReportUsd,
    int DecidedNonAmbiguousSamples = 0,
    int DecidedAmbiguousSamples = 0,
    int AbstainedNonAmbiguousSamples = 0,
    int AbstainedAmbiguousSamples = 0,
    string EmbeddingUsageStatus = "not_applicable",
    int ActualProviderHttpCalls = 0,
    int RetryCalls = 0);

public static class DatasetIntegrityValidator
{
    public static IReadOnlyList<string> ValidateDatasetAndCards(
        IReadOnlyList<EvalReportItem> allRecords,
        IReadOnlyList<SupportCardItem> supportCards)
    {
        var errors = new List<string>();
        if (allRecords.Count == 0)
        {
            errors.Add("Dataset contains 0 records.");
            return errors;
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in allRecords)
        {
            if (string.IsNullOrWhiteSpace(r.Id)) errors.Add("Record has empty ID.");
            else if (!ids.Add(r.Id)) errors.Add($"Duplicate record ID: {r.Id}");

            if (r.Split is not ("support" or "validation" or "test"))
            {
                errors.Add($"Invalid split '{r.Split}' on record {r.Id}.");
            }
        }

        var byId = allRecords.GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        // Verify templateFamily and campaignId do not leak across splits
        foreach (var famGroup in allRecords.GroupBy(r => r.TemplateFamily, StringComparer.Ordinal))
        {
            var splits = famGroup.Select(x => x.Split).Distinct().ToList();
            if (splits.Count > 1)
            {
                errors.Add($"TemplateFamily '{famGroup.Key}' leaks across splits: {string.Join(",", splits)}");
            }
        }

        foreach (var campGroup in allRecords.Where(r => !string.IsNullOrWhiteSpace(r.CampaignId)).GroupBy(r => r.CampaignId!, StringComparer.Ordinal))
        {
            var splits = campGroup.Select(x => x.Split).Distinct().ToList();
            if (splits.Count > 1)
            {
                errors.Add($"CampaignId '{campGroup.Key}' leaks across splits: {string.Join(",", splits)}");
            }
        }

        // Verify peer symmetry, no self-links, and no cross-split peer references
        foreach (var r in allRecords)
        {
            foreach (var peerId in r.GroundTruthEvidencePeers ?? [])
            {
                if (peerId == r.Id) errors.Add($"Self evidence peer on {r.Id}.");
                else if (!byId.TryGetValue(peerId, out var peer)) errors.Add($"Unknown evidence peer '{peerId}' on {r.Id}.");
                else
                {
                    if (peer.Split != r.Split) errors.Add($"Cross-split evidence peer '{peerId}' ({peer.Split}) on {r.Id} ({r.Split}).");
                    if (!(peer.GroundTruthEvidencePeers ?? []).Contains(r.Id, StringComparer.Ordinal))
                        errors.Add($"Asymmetric evidence peer: {r.Id} -> {peerId} without reverse link.");
                }
            }

            foreach (var peerId in r.GroundTruthCampaignPeers ?? [])
            {
                if (peerId == r.Id) errors.Add($"Self campaign peer on {r.Id}.");
                else if (!byId.TryGetValue(peerId, out var peer)) errors.Add($"Unknown campaign peer '{peerId}' on {r.Id}.");
                else
                {
                    if (peer.Split != r.Split) errors.Add($"Cross-split campaign peer '{peerId}' ({peer.Split}) on {r.Id} ({r.Split}).");
                    if (!(peer.GroundTruthCampaignPeers ?? []).Contains(r.Id, StringComparer.Ordinal))
                        errors.Add($"Asymmetric campaign peer: {r.Id} -> {peerId} without reverse link.");
                }
            }
        }

        // Verify support cards derive strictly from support split when sourceReportIds are specified
        var supportIdSet = allRecords.Where(r => r.Split == "support").Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var card in supportCards)
        {
            if (card.DerivedFromSplit is not null && card.DerivedFromSplit != "support")
            {
                errors.Add($"Support card {card.PatternId} derived from non-support split '{card.DerivedFromSplit}'.");
            }
            foreach (var srcId in card.SourceReportIds ?? [])
            {
                if (!supportIdSet.Contains(srcId))
                {
                    errors.Add($"Support card {card.PatternId} references non-support source report '{srcId}'.");
                }
            }
        }

        return errors;
    }

    public static string ComputeSplitSha256(IEnumerable<EvalReportItem> subset)
    {
        var joined = string.Join("\n", subset.Select(r => $"{r.Id}:{r.Text}"));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(joined)));
    }

    public static string ComputeNormalizedLfSha256(string filePath)
    {
        var text = File.ReadAllText(filePath, Encoding.UTF8);
        if (text.Length > 0 && text[0] == '\uFEFF')
        {
            text = text[1..];
        }
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }
}

public static class EvaluationMetricsCalculator
{
    public static BaselineMetricsSummary Compute(
        IReadOnlyList<SingleEvalOutcome> outcomes,
        IReadOnlyList<EvalReportItem> splitRecords,
        IReadOnlyDictionary<string, HashSet<string>> extractedHmacsByReport,
        IReadOnlySet<string> knownSupportPatternIds,
        bool emitsCandidatePairs,
        bool performsPatternRetrieval,
        int setupEmbeddingTokens = 0,
        PricingRatesUsdPerMillion? verifiedPricing = null)
    {
        var n = splitRecords.Count;
        var splitIdSet = splitRecords.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);

        int ambiguous = splitRecords.Count(r => r.IsAmbiguous);
        int nonAmbiguous = n - ambiguous;
        int totalPosUnambig = splitRecords.Count(r => !r.IsAmbiguous && r.IsScam);
        int totalNegUnambig = splitRecords.Count(r => !r.IsAmbiguous && !r.IsScam);

        int decided = 0, abstained = 0, errors = 0;
        int decidedNonAmbig = 0, decidedAmbig = 0;
        int abstainedNonAmbig = 0, abstainedAmbig = 0;
        int tp = 0, fp = 0, tn = 0, fn = 0;
        int worstCaseFp = 0;

        int eligibleSupportPositives = splitRecords.Count(r =>
            r.IsScam && r.PatternId is not null && knownSupportPatternIds.Contains(r.PatternId));
        int patternHitsTop5 = 0;
        int retrievedNonEmptyEligible = 0;

        int emittedQuotes = 0, groundedQuotes = 0, reportsWithGrounded = 0;
        int providerCalls = 0, actualHttpCalls = 0, retryCalls = 0;
        int promptTokens = 0, completionTokens = 0, reportEmbedTokens = 0;
        bool anyEmbeddingStep = false, anyEmbeddingUsageMissing = false;
        var completedLatencies = new List<long>();

        foreach (var o in outcomes)
        {
            providerCalls += o.ProviderCalls;
            actualHttpCalls += o.ActualProviderHttpCalls > 0 ? o.ActualProviderHttpCalls : o.ProviderCalls;
            retryCalls += o.RetryCalls;
            promptTokens += o.PromptTokens;
            completionTokens += o.CompletionTokens;
            reportEmbedTokens += o.EmbeddingTokens;
            if (o.Baseline is "C" or "D_NO_CARDS" or "D" && !o.Failed)
            {
                anyEmbeddingStep = true;
                if (!o.EmbeddingUsageReported) anyEmbeddingUsageMissing = true;
            }

            if (o.Failed || o.PredictedRisk == "failed")
            {
                errors++;
                if (!o.Record.IsAmbiguous && !o.Record.IsScam)
                {
                    worstCaseFp++; // Worst-case bound treats undecided/error on benign as worst-case risk
                }
                continue;
            }

            completedLatencies.Add(o.LatencyMs);
            emittedQuotes += o.TotalQuotesEmitted;
            groundedQuotes += o.GroundedQuotesVerified;
            if (o.GroundedQuotesVerified > 0) reportsWithGrounded++;

            var isAbstain = o.PredictedRisk == DomainStates.RiskLevel.InsufficientInformation;
            if (isAbstain)
            {
                abstained++;
                if (o.Record.IsAmbiguous) abstainedAmbig++;
                else abstainedNonAmbig++;

                if (!o.Record.IsAmbiguous && !o.Record.IsScam)
                {
                    worstCaseFp++;
                }
            }
            else
            {
                decided++;
                if (o.Record.IsAmbiguous)
                {
                    decidedAmbig++;
                }
                else
                {
                    decidedNonAmbig++;
                    var predPos = o.PredictedRisk == DomainStates.RiskLevel.Suspicious;
                    if (predPos && o.Record.IsScam) tp++;
                    else if (predPos && !o.Record.IsScam) { fp++; worstCaseFp++; }
                    else if (!predPos && !o.Record.IsScam) tn++;
                    else fn++;
                }
            }

            if (o.Record.IsScam && o.Record.PatternId is not null && knownSupportPatternIds.Contains(o.Record.PatternId))
            {
                var distinctTop5 = o.Top5Patterns.Distinct(StringComparer.Ordinal).Take(5).ToList();
                if (distinctTop5.Count > 0) retrievedNonEmptyEligible++;
                if (distinctTop5.Contains(o.Record.PatternId, StringComparer.Ordinal))
                {
                    patternHitsTop5++;
                }
            }
        }

        // Decided binary metrics (strictly over decided non-ambiguous samples; never treats abstain/error as TN!)
        var decPrec = RatioOrNull(tp, tp + fp);
        var decRec = RatioOrNull(tp, tp + fn);
        var decF1 = F1OrNull(decPrec, decRec);
        var decFpr = RatioOrNull(fp, fp + tn);

        // All-sample bounds over all non-ambiguous records (abstain/error on positive = missed recall)
        var allRec = RatioOrNull(tp, totalPosUnambig);
        var allFpr = RatioOrNull(fp, totalNegUnambig);
        var pessF1 = F1OrNull(decPrec, allRec);
        var worstPrec = RatioOrNull(tp, tp + worstCaseFp);
        var worstF1 = F1OrNull(worstPrec, allRec);

        // Pattern Recall@5 over ALL eligible positives (including misses, abstains, and errors!)
        string patRecallStr = "N/A";
        string condPatRecallStr = "N/A";
        if (performsPatternRetrieval && eligibleSupportPositives > 0)
        {
            patRecallStr = FormatRatio(patternHitsTop5, eligibleSupportPositives);
            condPatRecallStr = FormatRatio(patternHitsTop5, retrievedNonEmptyEligible);
        }

        // Pairwise candidate evidence & campaign proxy metrics
        string evPrecStr = "N/A", evRecStr = "N/A", evF1Str = "N/A";
        string campPrecStr = "N/A", campRecStr = "N/A";

        if (emitsCandidatePairs)
        {
            var predictedPairs = new HashSet<(string, string)>();
            var gtEvidencePairs = new HashSet<(string, string)>();
            var gtCampaignPairs = new HashSet<(string, string)>();

            for (var i = 0; i < splitRecords.Count; i++)
            {
                var a = splitRecords[i];
                foreach (var p in (a.GroundTruthEvidencePeers ?? []).Distinct(StringComparer.Ordinal))
                {
                    if (p != a.Id && splitIdSet.Contains(p))
                    {
                        gtEvidencePairs.Add(OrderPair(a.Id, p));
                    }
                }
                foreach (var p in (a.GroundTruthCampaignPeers ?? []).Distinct(StringComparer.Ordinal))
                {
                    if (p != a.Id && splitIdSet.Contains(p))
                    {
                        gtCampaignPairs.Add(OrderPair(a.Id, p));
                    }
                }

                if (!extractedHmacsByReport.TryGetValue(a.Id, out var setA) || setA.Count == 0) continue;

                for (var j = i + 1; j < splitRecords.Count; j++)
                {
                    var b = splitRecords[j];
                    if (b.Id == a.Id) continue;
                    if (extractedHmacsByReport.TryGetValue(b.Id, out var setB) && setA.Overlaps(setB))
                    {
                        predictedPairs.Add(OrderPair(a.Id, b.Id));
                    }
                }
            }

            var evTp = predictedPairs.Count(gtEvidencePairs.Contains);
            var evP = RatioOrNull(evTp, predictedPairs.Count);
            var evR = RatioOrNull(evTp, gtEvidencePairs.Count);
            evPrecStr = FormatDouble(evP);
            evRecStr = FormatDouble(evR);
            evF1Str = FormatDouble(F1OrNull(evP, evR));

            var campTp = predictedPairs.Count(gtCampaignPairs.Contains);
            campPrecStr = FormatRatio(campTp, predictedPairs.Count);
            campRecStr = FormatRatio(campTp, gtCampaignPairs.Count);
        }

        var rejectedQuotes = Math.Max(0, emittedQuotes - groundedQuotes);
        completedLatencies.Sort();
        var medianMs = completedLatencies.Count > 0 ? completedLatencies[completedLatencies.Count / 2] : 0;
        var p95Ms = completedLatencies.Count > 0
            ? completedLatencies[(int)Math.Min(completedLatencies.Count - 1, Math.Ceiling(completedLatencies.Count * 0.95) - 1)]
            : 0;

        string costPerReport = "N/A";
        if (verifiedPricing is not null && n > 0 && (promptTokens + completionTokens + reportEmbedTokens + setupEmbeddingTokens) > 0)
        {
            var totalUsd =
                (promptTokens / 1_000_000.0) * verifiedPricing.InputTokens +
                (completionTokens / 1_000_000.0) * verifiedPricing.OutputTokens +
                ((reportEmbedTokens + setupEmbeddingTokens) / 1_000_000.0) * verifiedPricing.EmbeddingTokens;
            costPerReport = (totalUsd / n).ToString("0.000000");
        }

        var embeddingUsageStatus = !anyEmbeddingStep
            ? "not_applicable"
            : anyEmbeddingUsageMissing
                ? "not_reported"
                : "reported";

        return new BaselineMetricsSummary(
            TotalSamples: n,
            NonAmbiguousSamples: nonAmbiguous,
            AmbiguousSamples: ambiguous,
            DecidedSamples: decided,
            AbstainedCount: abstained,
            ErrorCount: errors,
            CoverageRate: FormatRatio(decided, n),
            AbstainRate: FormatRatio(abstained, n),
            ErrorRate: FormatRatio(errors, n),
            DecidedTruePositives: tp,
            DecidedFalsePositives: fp,
            DecidedTrueNegatives: tn,
            DecidedFalseNegatives: fn,
            DecidedPrecision: FormatDouble(decPrec),
            DecidedRecall: FormatDouble(decRec),
            DecidedF1: FormatDouble(decF1),
            DecidedFalsePositiveRate: FormatDouble(decFpr),
            AllSampleRecall: FormatDouble(allRec),
            AllSampleFalsePositiveRate: FormatDouble(allFpr),
            AllSamplePessimisticF1: FormatDouble(pessF1),
            AllSampleWorstCaseF1: FormatDouble(worstF1),
            EligibleSupportPatternPositives: eligibleSupportPositives,
            PatternRecallAt5: patRecallStr,
            ConditionalPatternRecallAt5: condPatRecallStr,
            SharedIdentifierMatcherNonAi: emitsCandidatePairs,
            EvidencePairPrecision: evPrecStr,
            EvidencePairRecall: evRecStr,
            EvidencePairF1: evF1Str,
            CampaignMetricIsSharedIdProxyOnly: true,
            CampaignProxyPrecision: campPrecStr,
            CampaignProxyRecall: campRecStr,
            EmittedQuotesTotal: emittedQuotes,
            VerifiedGroundedQuotes: groundedQuotes,
            RejectedUngroundedQuotes: rejectedQuotes,
            QuoteExistenceRate: FormatRatio(groundedQuotes, emittedQuotes),
            QuoteRejectionRate: FormatRatio(rejectedQuotes, emittedQuotes),
            ReportWithGroundedEvidenceRate: FormatRatio(reportsWithGrounded, n),
            QuoteExistenceIsNotSemanticCorrectness: true,
            MedianLatencyMs: medianMs,
            P95LatencyMs: p95Ms,
            TotalProviderCalls: providerCalls,
            SetupEmbeddingTokens: setupEmbeddingTokens,
            ReportPromptTokens: promptTokens,
            ReportCompletionTokens: completionTokens,
            ReportEmbeddingTokens: reportEmbedTokens,
            EstimatedCostPerReportUsd: costPerReport,
            DecidedNonAmbiguousSamples: decidedNonAmbig,
            DecidedAmbiguousSamples: decidedAmbig,
            AbstainedNonAmbiguousSamples: abstainedNonAmbig,
            AbstainedAmbiguousSamples: abstainedAmbig,
            EmbeddingUsageStatus: embeddingUsageStatus,
            ActualProviderHttpCalls: actualHttpCalls,
            RetryCalls: retryCalls);
    }

    public static (string, string) OrderPair(string a, string b)
        => string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);

    private static double? RatioOrNull(int num, int den)
        => den <= 0 ? null : (double)num / den;

    private static double? F1OrNull(double? p, double? r)
        => p.HasValue && r.HasValue && (p.Value + r.Value) > 0
            ? 2.0 * p.Value * r.Value / (p.Value + r.Value)
            : null;

    private static string FormatRatio(int num, int den)
        => den <= 0 ? "N/A" : Math.Round((double)num / den, 4).ToString("0.0000");

    private static string FormatDouble(double? val)
        => val.HasValue ? Math.Round(val.Value, 4).ToString("0.0000") : "N/A";
}
