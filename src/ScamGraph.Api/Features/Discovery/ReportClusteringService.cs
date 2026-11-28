using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Infrastructure.Ai;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;

namespace ScamGraph.Api.Features.Discovery;

public sealed record DiscoveryReportSnapshotInput(
    Guid ReportId,
    Guid AnalysisId,
    string SourceTextRedacted,
    string DescriptorText,
    ExtractionSchemaDto Extraction,
    string RiskLevel,
    float[]? RawVector,
    DateTimeOffset CreatedAt);

public sealed record DiscoveryActiveCardInput(
    Guid PatternId,
    Guid VersionId,
    string PatternCode,
    string Title,
    int VersionNo,
    float[] NormalizedVector);

public sealed record DiscoveryClusterMember(
    Guid ReportId,
    Guid AnalysisId,
    double SimilarityToMedoid,
    bool IsRepresentative);

public sealed record DiscoveryClusterCandidate(
    string Fingerprint,
    string Summary,
    double Cohesion,
    double MeanSimilarity,
    double? BestPatternSimilarity,
    double? NoveltyScore,
    string CoverageStatus,
    Guid RepresentativeReportId,
    DiscoveryActiveCardInput? BestPattern,
    IReadOnlyList<DiscoveryClusterMember> Members);

public sealed record DiscoveryClusteringResult(
    int EligibleReportCount,
    int ScannedReportCount,
    int DuplicateReportCount,
    int SkippedInvalidVectorCount,
    bool Truncated,
    int CohesiveClusterCount,
    IReadOnlyList<DiscoveryClusterCandidate> Candidates);

/// <summary>
/// Pure deterministic complete-link behavioral clustering & novelty comparison engine (IMPLEMENT_V5.md §8.3).
/// Performs zero database I/O and zero AI provider calls.
/// </summary>
public sealed class ReportClusteringService
{
    public static bool TryValidateAndNormalize(float[]? raw, int expectedDimension, out float[] normalized)
    {
        normalized = [];
        if (raw is null || raw.Length == 0 || raw.Length != expectedDimension)
        {
            return false;
        }

        double normSq = 0;
        for (var i = 0; i < raw.Length; i++)
        {
            var val = raw[i];
            if (!float.IsFinite(val))
            {
                return false;
            }
            normSq += (double)val * val;
        }

        if (!double.IsFinite(normSq) || normSq <= 1e-12)
        {
            return false;
        }

        var norm = Math.Sqrt(normSq);
        var result = new float[raw.Length];
        for (var i = 0; i < raw.Length; i++)
        {
            var scaled = (float)(raw[i] / norm);
            if (!float.IsFinite(scaled))
            {
                return false;
            }
            result[i] = scaled;
        }

        normalized = result;
        return true;
    }

    public static double CosineNormalized(float[] a, float[] b)
    {
        return VectorSearchService.ComputeCosineSimilarity(a, b);
    }

    public DiscoveryClusteringResult ClusterAndEvaluateCoverage(
        IReadOnlyList<DiscoveryReportSnapshotInput> snapshots,
        IReadOnlyList<DiscoveryActiveCardInput> activeCards,
        string embeddingModel,
        int expectedDimension,
        string descriptorVersion,
        DiscoveryOptions options,
        CancellationToken ct)
    {
        // Sort deterministically before deduplication & cap: latest CreatedAt desc, canonical ReportId asc
        var sorted = snapshots
            .OrderByDescending(s => s.CreatedAt)
            .ThenBy(s => s.ReportId.ToString("D"), StringComparer.Ordinal)
            .ToList();

        var invalidCount = 0;
        var duplicateCount = 0;
        var seenContentHashes = new HashSet<string>(StringComparer.Ordinal);
        var seenReportIds = new HashSet<Guid>();
        var eligible = new List<(DiscoveryReportSnapshotInput Input, float[] Vector, bool HasGrounded)>();

        foreach (var item in sorted)
        {
            ct.ThrowIfCancellationRequested();
            if (!seenReportIds.Add(item.ReportId))
            {
                continue;
            }

            if (!TryValidateAndNormalize(item.RawVector, expectedDimension, out var normalized))
            {
                invalidCount++;
                continue;
            }

            var dedupKey = ComputeContentDedupKey(item.SourceTextRedacted, item.DescriptorText);
            if (!seenContentHashes.Add(dedupKey))
            {
                duplicateCount++;
                continue;
            }

            var hasGrounded = item.Extraction.Indicators.Any(i => i.GroundedInSource);
            eligible.Add((item, normalized, hasGrounded));
        }

        var eligibleCount = eligible.Count;
        var truncated = eligibleCount > options.MaxReports;
        var working = truncated ? eligible.Take(options.MaxReports).ToList() : eligible;
        var scannedCount = working.Count;

        if (scannedCount < options.MinClusterSize)
        {
            return new DiscoveryClusteringResult(
                eligibleCount,
                scannedCount,
                duplicateCount,
                invalidCount,
                truncated,
                0,
                []);
        }

        // Canonical member ordering ensures deterministic matrix indexing regardless of input permutation
        working = working
            .OrderBy(w => w.Input.ReportId.ToString("D"), StringComparer.Ordinal)
            .ToList();

        var n = working.Count;
        var pairSim = new double[n, n];
        for (var i = 0; i < n; i++)
        {
            pairSim[i, i] = 1.0;
            for (var j = i + 1; j < n; j++)
            {
                var sim = CosineNormalized(working[i].Vector, working[j].Vector);
                pairSim[i, j] = sim;
                pairSim[j, i] = sim;
            }
        }

        // Complete-link agglomeration with cached cluster-to-cluster minimum similarity
        var clusters = new List<ClusterNode>(n);
        for (var i = 0; i < n; i++)
        {
            clusters.Add(new ClusterNode([i], working[i].Input.ReportId.ToString("D")));
        }

        // clusterMinSim[a, b] maintains min pairwise cosine between active cluster indices a and b
        var clusterMinSim = new double[n, n];
        for (var i = 0; i < n; i++)
        {
            for (var j = i + 1; j < n; j++)
            {
                clusterMinSim[i, j] = pairSim[i, j];
                clusterMinSim[j, i] = pairSim[j, i];
            }
        }

        while (clusters.Count > 1)
        {
            ct.ThrowIfCancellationRequested();

            var bestI = -1;
            var bestJ = -1;
            var bestMinSim = double.NegativeInfinity;
            string bestTieKey = string.Empty;

            for (var i = 0; i < clusters.Count; i++)
            {
                for (var j = i + 1; j < clusters.Count; j++)
                {
                    if (clusters[i].Members.Count + clusters[j].Members.Count > options.MaxClusterSize)
                    {
                        continue;
                    }

                    var minSim = clusterMinSim[clusters[i].Slot, clusters[j].Slot];
                    if (minSim + 1e-12 < options.IntraClusterThreshold)
                    {
                        continue;
                    }

                    var mergedKey = $"{clusters[i].CanonicalKey}+{clusters[j].CanonicalKey}";
                    if (minSim > bestMinSim + 1e-12 ||
                        (Math.Abs(minSim - bestMinSim) <= 1e-12 &&
                         (bestI < 0 || string.CompareOrdinal(mergedKey, bestTieKey) < 0)))
                    {
                        bestI = i;
                        bestJ = j;
                        bestMinSim = minSim;
                        bestTieKey = mergedKey;
                    }
                }
            }

            if (bestI < 0)
            {
                break;
            }

            var left = clusters[bestI];
            var right = clusters[bestJ];
            var mergedMembers = left.Members.Concat(right.Members).OrderBy(x => x).ToList();
            var mergedCanonical = string.Join(",", mergedMembers.Select(idx => working[idx].Input.ReportId.ToString("D")));
            var mergedSlot = left.Slot;

            // Update minimum linkage similarity from merged cluster to all remaining clusters
            for (var k = 0; k < clusters.Count; k++)
            {
                if (k == bestI || k == bestJ) continue;
                var otherSlot = clusters[k].Slot;
                var updatedMin = Math.Min(clusterMinSim[left.Slot, otherSlot], clusterMinSim[right.Slot, otherSlot]);
                clusterMinSim[mergedSlot, otherSlot] = updatedMin;
                clusterMinSim[otherSlot, mergedSlot] = updatedMin;
            }

            clusters[bestI] = new ClusterNode(mergedMembers, mergedCanonical, mergedSlot);
            clusters.RemoveAt(bestJ);
        }

        // Order active cards canonically for deterministic tie breaking & fingerprint
        var orderedCards = activeCards
            .OrderBy(c => c.PatternId.ToString("D"), StringComparer.Ordinal)
            .ThenBy(c => c.VersionId.ToString("D"), StringComparer.Ordinal)
            .ToList();

        var cohesiveClusterCount = 0;
        var candidates = new List<DiscoveryClusterCandidate>();

        foreach (var cluster in clusters)
        {
            ct.ThrowIfCancellationRequested();
            if (cluster.Members.Count < options.MinClusterSize)
            {
                continue;
            }

            var suspiciousCount = cluster.Members.Count(idx =>
                string.Equals(working[idx].Input.RiskLevel, DomainStates.RiskLevel.Suspicious, StringComparison.Ordinal));
            var groundedCount = cluster.Members.Count(idx => working[idx].HasGrounded);

            if (suspiciousCount < options.MinSuspiciousMembers || groundedCount < options.MinGroundedMembers)
            {
                continue;
            }

            cohesiveClusterCount++;

            // Cohesion (min pair) & mean pairwise similarity
            var cohesion = 1.0;
            double pairSum = 0;
            var pairCount = 0;
            for (var a = 0; a < cluster.Members.Count; a++)
            {
                for (var b = a + 1; b < cluster.Members.Count; b++)
                {
                    var s = pairSim[cluster.Members[a], cluster.Members[b]];
                    cohesion = Math.Min(cohesion, s);
                    pairSum += s;
                    pairCount++;
                }
            }
            var meanSim = pairCount > 0 ? pairSum / pairCount : 1.0;

            // Medoid: highest mean similarity to other cluster members, tie-break canonical ReportId asc
            var medoidIdx = cluster.Members[0];
            var bestMedoidMean = double.NegativeInfinity;
            foreach (var mIdx in cluster.Members)
            {
                double sum = 0;
                foreach (var oIdx in cluster.Members)
                {
                    if (mIdx != oIdx) sum += pairSim[mIdx, oIdx];
                }
                var mean = sum / (cluster.Members.Count - 1);
                if (mean > bestMedoidMean + 1e-12)
                {
                    bestMedoidMean = mean;
                    medoidIdx = mIdx;
                }
            }

            // Conservative coverage check: max similarity over ALL (member, active card) pairs
            DiscoveryActiveCardInput? bestCard = null;
            double? bestCardSim = null;
            double? noveltyScore = null;
            string coverageStatus;

            if (orderedCards.Count == 0)
            {
                coverageStatus = DomainStates.DiscoveryCoverageStatus.NoActiveCards;
            }
            else
            {
                var maxSim = double.NegativeInfinity;
                foreach (var mIdx in cluster.Members)
                {
                    foreach (var card in orderedCards)
                    {
                        var sim = CosineNormalized(working[mIdx].Vector, card.NormalizedVector);
                        if (sim > maxSim + 1e-12)
                        {
                            maxSim = sim;
                            bestCard = card;
                        }
                    }
                }

                if (maxSim >= options.PatternCoverageThreshold)
                {
                    // Covered by an existing approved Pattern Card -> skip candidate
                    continue;
                }

                coverageStatus = DomainStates.DiscoveryCoverageStatus.BelowThreshold;
                bestCardSim = maxSim;
                noveltyScore = Math.Clamp(1.0 - Math.Clamp(maxSim, 0.0, 1.0), 0.0, 1.0);
            }

            var medoidReportId = working[medoidIdx].Input.ReportId;
            var memberDtos = cluster.Members
                .Select(mIdx => new DiscoveryClusterMember(
                    working[mIdx].Input.ReportId,
                    working[mIdx].Input.AnalysisId,
                    mIdx == medoidIdx ? 1.0 : pairSim[mIdx, medoidIdx],
                    mIdx == medoidIdx))
                .ToList();

            var memberSnapPairs = cluster.Members
                .Select(mIdx => (working[mIdx].Input.ReportId, working[mIdx].Input.AnalysisId))
                .ToList();
            var fingerprint = ComputeFingerprint(
                options,
                embeddingModel,
                expectedDimension,
                descriptorVersion,
                memberSnapPairs,
                orderedCards.Select(c => (c.PatternId, c.VersionId)).ToList());

            var summary = BuildSafeClusterSummary(
                cluster.Members.Select(idx => working[idx].Input).ToList(),
                coverageStatus);

            candidates.Add(new DiscoveryClusterCandidate(
                fingerprint,
                summary,
                cohesion,
                meanSim,
                bestCardSim,
                noveltyScore,
                coverageStatus,
                medoidReportId,
                bestCard,
                memberDtos));
        }

        var orderedCandidates = candidates
            .OrderByDescending(c => c.Members.Count)
            .ThenByDescending(c => c.Cohesion)
            .ThenBy(c => c.Fingerprint, StringComparer.Ordinal)
            .ToList();

        if (orderedCandidates.Count > options.MaxCandidatesPerScan)
        {
            truncated = true;
            orderedCandidates = orderedCandidates.Take(options.MaxCandidatesPerScan).ToList();
        }

        return new DiscoveryClusteringResult(
            eligibleCount,
            scannedCount,
            duplicateCount,
            invalidCount,
            truncated,
            cohesiveClusterCount,
            orderedCandidates);
    }

    public static string ComputeFingerprint(
        DiscoveryOptions options,
        string embeddingModel,
        int dimension,
        string descriptorVersion,
        IReadOnlyList<(Guid ReportId, Guid AnalysisId)> memberPairs,
        IReadOnlyList<(Guid PatternId, Guid VersionId)> activeCardVersions)
    {
        var sb = new StringBuilder();
        sb.Append(options.AlgorithmVersion).Append('|')
          .Append(embeddingModel).Append('|')
          .Append(dimension).Append('|')
          .Append(descriptorVersion).Append('|')
          .Append(options.IntraClusterThreshold.ToString("R", CultureInfo.InvariantCulture)).Append('|')
          .Append(options.PatternCoverageThreshold.ToString("R", CultureInfo.InvariantCulture)).Append('|')
          .Append(options.MinClusterSize).Append('|')
          .Append(options.MaxClusterSize).Append('|');

        sb.Append("M:");
        foreach (var (rId, aId) in memberPairs
                     .OrderBy(p => p.ReportId.ToString("D"), StringComparer.Ordinal)
                     .ThenBy(p => p.AnalysisId.ToString("D"), StringComparer.Ordinal))
        {
            sb.Append(rId.ToString("D")).Append(':').Append(aId.ToString("D")).Append(';');
        }

        sb.Append("|C:");
        foreach (var (pId, vId) in activeCardVersions
                     .OrderBy(c => c.PatternId.ToString("D"), StringComparer.Ordinal)
                     .ThenBy(c => c.VersionId.ToString("D"), StringComparer.Ordinal))
        {
            sb.Append(pId.ToString("D")).Append(':').Append(vId.ToString("D")).Append(';');
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    private static string ComputeContentDedupKey(string redactedText, string descriptorText)
    {
        var normSource = Regex.Replace((redactedText ?? string.Empty).Trim(), @"\s+", " ").ToLowerInvariant();
        var normDesc = Regex.Replace((descriptorText ?? string.Empty).Trim(), @"\s+", " ").ToLowerInvariant();
        var raw = $"{normSource}\n---\n{normDesc}";
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
    }

    private static string BuildSafeClusterSummary(
        IReadOnlyList<DiscoveryReportSnapshotInput> members,
        string coverageStatus)
    {
        var dominantType = members
            .Select(m => m.Extraction.SuspectedType)
            .GroupBy(t => t, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.Key)
            .FirstOrDefault() ?? DomainStates.SuspectedType.Unknown;

        var typeLabel = dominantType switch
        {
            DomainStates.SuspectedType.RefundRelated => "kịch bản giả mạo hoàn tiền / bồi hoàn",
            DomainStates.SuspectedType.JobRelated => "kịch bản nhiệm vụ / cộng tác viên",
            DomainStates.SuspectedType.Impersonation => "kịch bản mạo danh gây áp lực khẩn",
            DomainStates.SuspectedType.InvestmentRelated => "kịch bản mời gọi đầu tư / cam kết lợi nhuận",
            DomainStates.SuspectedType.Other => "nhóm hành vi đáng chú ý",
            _ => "nhóm hành vi tương đồng"
        };

        var coverageNote = coverageStatus == DomainStates.DiscoveryCoverageStatus.NoActiveCards
            ? "chưa có tri thức được duyệt trong workspace để đối chiếu"
            : "chưa được bao phủ đầy đủ bởi kho tri thức đã duyệt";

        return $"{members.Count} báo cáo có {typeLabel} tương đồng cần chuyên viên rà soát ({coverageNote}).";
    }

    private sealed class ClusterNode(List<int> members, string canonicalKey, int slot = -1)
    {
        public List<int> Members { get; } = members;
        public string CanonicalKey { get; } = canonicalKey;
        public int Slot { get; } = slot >= 0 ? slot : members[0];
    }
}
