using ScamGraph.Api.Contracts;
using ScamGraph.Api.Features.Discovery;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;
using Xunit;

namespace ScamGraph.UnitTests;

public sealed class DiscoveryClusteringTests
{
    private const int Dim = 8;
    private const string Model = "test-emb";
    private const string DescriptorVersion = "v1";

    private static DiscoveryOptions DefaultOptions() => new()
    {
        DefaultLookbackDays = 7,
        MaxLookbackDays = 30,
        MaxReports = 200,
        MinClusterSize = 3,
        MaxClusterSize = 10,
        IntraClusterThreshold = 0.78,
        PatternCoverageThreshold = 0.65,
        MinSuspiciousMembers = 2,
        MinGroundedMembers = 2,
        MaxCandidatesPerScan = 20,
        MaxScansPer10Minutes = 3,
        MaxActiveCardsForCoverage = 200,
        AlgorithmVersion = "complete-link-v1"
    };

    private static float[] UnitVec(double a, double b, double c = 0, double d = 0)
    {
        var raw = new[] { (float)a, (float)b, (float)c, (float)d, 0f, 0f, 0f, 0f };
        Assert.True(ReportClusteringService.TryValidateAndNormalize(raw, Dim, out var norm));
        return norm;
    }

    private static DiscoveryReportSnapshotInput MakeSnapshot(
        Guid id,
        string sourceText,
        string riskLevel,
        float[]? vector,
        DateTimeOffset createdAt,
        bool grounded = true,
        string suspectedType = DomainStates.SuspectedType.JobRelated)
    {
        var extraction = new ExtractionSchemaDto(
            "1",
            suspectedType,
            "employer_fake",
            "commission_lure",
            ["task_fee"],
            [new IndicatorEvidenceDto("commission_lure", grounded ? sourceText[..Math.Min(16, sourceText.Length)] : "ungrounded", grounded ? 0 : null, grounded ? Math.Min(16, sourceText.Length) : null, grounded)],
            [],
            []);
        return new DiscoveryReportSnapshotInput(
            id,
            Guid.NewGuid(),
            sourceText,
            $"type:{suspectedType};text:{sourceText}",
            extraction,
            riskLevel,
            vector,
            createdAt);
    }

    [Fact]
    public void TryValidateAndNormalize_Rejects_Null_WrongDim_Zero_And_NonFinite_Vectors()
    {
        Assert.False(ReportClusteringService.TryValidateAndNormalize(null, Dim, out _));
        Assert.False(ReportClusteringService.TryValidateAndNormalize([1f, 0f], Dim, out _));
        Assert.False(ReportClusteringService.TryValidateAndNormalize(new float[Dim], Dim, out _));
        Assert.False(ReportClusteringService.TryValidateAndNormalize([float.NaN, 1f, 0, 0, 0, 0, 0, 0], Dim, out _));
        Assert.False(ReportClusteringService.TryValidateAndNormalize([float.PositiveInfinity, 1f, 0, 0, 0, 0, 0, 0], Dim, out _));

        Assert.True(ReportClusteringService.TryValidateAndNormalize([3f, 4f, 0, 0, 0, 0, 0, 0], Dim, out var norm));
        Assert.Equal(0.6f, norm[0], 5);
        Assert.Equal(0.8f, norm[1], 5);
    }

    [Fact]
    public void CompleteLink_Rejects_Chaining_And_Selects_Symmetric_Deterministic_Medoid()
    {
        var svc = new ReportClusteringService();
        var t0 = DateTimeOffset.UtcNow;

        // Three points on an arc: A=(1,0), B=(0.82, 0.572), C=(0.35, 0.936)
        // sim(A,B) ~= 0.82 >= 0.78, sim(B,C) ~= 0.82 >= 0.78, but sim(A,C) = 0.35 < 0.78 (must NOT chain)
        var vA = UnitVec(1.0, 0.0);
        var vB = UnitVec(0.82, 0.5723635);
        var vC = UnitVec(0.35, 0.9367497);
        Assert.True(ReportClusteringService.CosineNormalized(vA, vB) >= 0.78);
        Assert.True(ReportClusteringService.CosineNormalized(vB, vC) >= 0.78);
        Assert.True(ReportClusteringService.CosineNormalized(vA, vC) < 0.78);

        var chainInputs = new[]
        {
            MakeSnapshot(Guid.Parse("00000000-0000-0000-0000-000000000001"), "Báo cáo giả lập A tuyển CTV", DomainStates.RiskLevel.Suspicious, vA, t0),
            MakeSnapshot(Guid.Parse("00000000-0000-0000-0000-000000000002"), "Báo cáo giả lập B chốt đơn", DomainStates.RiskLevel.Suspicious, vB, t0),
            MakeSnapshot(Guid.Parse("00000000-0000-0000-0000-000000000003"), "Báo cáo giả lập C rút tiền", DomainStates.RiskLevel.Suspicious, vC, t0),
        };

        var chainRes = svc.ClusterAndEvaluateCoverage(chainInputs, [], Model, Dim, DescriptorVersion, DefaultOptions(), CancellationToken.None);
        Assert.Empty(chainRes.Candidates);

        // Cohesive 3-member cluster: medoid is vMid (highest sum similarity to both sides)
        var vLeft = UnitVec(0.95, 0.31225);
        var vMid = UnitVec(1.0, 0.0);
        var vRight = UnitVec(0.95, -0.31225);
        var id1 = Guid.Parse("00000000-0000-0000-0000-000000000011");
        var id2 = Guid.Parse("00000000-0000-0000-0000-000000000012");
        var id3 = Guid.Parse("00000000-0000-0000-0000-000000000013");

        var forward = new[]
        {
            MakeSnapshot(id1, "Thủ đoạn làm nhiệm vụ nhận hoa hồng nhóm 1", DomainStates.RiskLevel.Suspicious, vLeft, t0),
            MakeSnapshot(id2, "Thủ đoạn làm nhiệm vụ nhận hoa hồng nhóm 2", DomainStates.RiskLevel.Suspicious, vMid, t0),
            MakeSnapshot(id3, "Thủ đoạn làm nhiệm vụ nhận hoa hồng nhóm 3", DomainStates.RiskLevel.Suspicious, vRight, t0),
        };
        var reversed = forward.Reverse().ToArray();

        var resA = svc.ClusterAndEvaluateCoverage(forward, [], Model, Dim, DescriptorVersion, DefaultOptions(), CancellationToken.None);
        var resB = svc.ClusterAndEvaluateCoverage(reversed, [], Model, Dim, DescriptorVersion, DefaultOptions(), CancellationToken.None);

        var candA = Assert.Single(resA.Candidates);
        var candB = Assert.Single(resB.Candidates);
        Assert.Equal(candA.Fingerprint, candB.Fingerprint);
        Assert.Equal(id2, candA.RepresentativeReportId);
        Assert.Equal(candA.RepresentativeReportId, candB.RepresentativeReportId);
        Assert.Equal(candA.Cohesion, candB.Cohesion, 6);
        Assert.Equal("no_active_cards", candA.CoverageStatus);
        Assert.Null(candA.BestPatternSimilarity);
        Assert.Null(candA.NoveltyScore);
    }

    [Fact]
    public void QualityGates_Exclude_BenignOnly_And_Deduplicate_And_Skip_Invalid_Vectors()
    {
        var svc = new ReportClusteringService();
        var t0 = DateTimeOffset.UtcNow;
        var vec = UnitVec(1.0, 0.0);

        // 3 benign-only reports must NOT produce candidate (< MinSuspiciousMembers=2)
        var benignOnly = new[]
        {
            MakeSnapshot(Guid.NewGuid(), "Thông báo sao kê ngân hàng chuẩn 1", DomainStates.RiskLevel.NoClearIndicators, vec, t0, true, DomainStates.SuspectedType.Other),
            MakeSnapshot(Guid.NewGuid(), "Thông báo sao kê ngân hàng chuẩn 2", DomainStates.RiskLevel.NoClearIndicators, vec, t0, true, DomainStates.SuspectedType.Other),
            MakeSnapshot(Guid.NewGuid(), "Thông báo sao kê ngân hàng chuẩn 3", DomainStates.RiskLevel.NoClearIndicators, vec, t0, true, DomainStates.SuspectedType.Other),
        };
        var benignRes = svc.ClusterAndEvaluateCoverage(benignOnly, [], Model, Dim, DescriptorVersion, DefaultOptions(), CancellationToken.None);
        Assert.Empty(benignRes.Candidates);

        // Exact duplicate texts + invalid vectors do not inflate cluster >= 3
        var mixed = new[]
        {
            MakeSnapshot(Guid.NewGuid(), "Lừa đảo CTV giống hệt", DomainStates.RiskLevel.Suspicious, vec, t0),
            MakeSnapshot(Guid.NewGuid(), "Lừa đảo CTV giống hệt", DomainStates.RiskLevel.Suspicious, vec, t0), // duplicate
            MakeSnapshot(Guid.NewGuid(), "Lừa đảo CTV khác nội dung 2", DomainStates.RiskLevel.Suspicious, vec, t0),
            MakeSnapshot(Guid.NewGuid(), "Lừa đảo CTV vector hỏng", DomainStates.RiskLevel.Suspicious, [float.NaN, 0, 0, 0, 0, 0, 0, 0], t0),
        };
        var dupRes = svc.ClusterAndEvaluateCoverage(mixed, [], Model, Dim, DescriptorVersion, DefaultOptions(), CancellationToken.None);
        Assert.Equal(1, dupRes.DuplicateReportCount);
        Assert.Equal(1, dupRes.SkippedInvalidVectorCount);
        Assert.Equal(2, dupRes.EligibleReportCount);
        Assert.Empty(dupRes.Candidates);

        // 2 suspicious + 1 benign/control cohesive reports with >=2 grounded SHOULD form candidate while keeping control member
        var withBenignControl = new[]
        {
            MakeSnapshot(Guid.NewGuid(), "Chuyển tiền làm nhiệm vụ sàn 1", DomainStates.RiskLevel.Suspicious, UnitVec(0.99, 0.14), t0),
            MakeSnapshot(Guid.NewGuid(), "Chuyển tiền làm nhiệm vụ sàn 2", DomainStates.RiskLevel.Suspicious, UnitVec(0.99, -0.14), t0),
            MakeSnapshot(Guid.NewGuid(), "Biên lai giao dịch bình thường đối chứng", DomainStates.RiskLevel.InsufficientInformation, vec, t0),
        };
        var mixedCand = Assert.Single(svc.ClusterAndEvaluateCoverage(withBenignControl, [], Model, Dim, DescriptorVersion, DefaultOptions(), CancellationToken.None).Candidates);
        Assert.Equal(3, mixedCand.Members.Count);
    }

    [Fact]
    public void CoverageGate_Skips_AlreadyCovered_And_Caps_To_MaxCandidatesPerScan()
    {
        var svc = new ReportClusteringService();
        var t0 = DateTimeOffset.UtcNow;

        // Card covers cluster 1 (vCluster1 similarity = 0.99 >= 0.65), while cluster 2 (vCluster2 orthogonal, sim = 0.0 < 0.65) is novel
        var vCluster1 = UnitVec(1.0, 0.0, 0.0, 0.0);
        var vCluster2 = UnitVec(0.0, 1.0, 0.0, 0.0);
        var vCluster3 = UnitVec(0.0, 0.0, 1.0, 0.0);

        var activeCard = new DiscoveryActiveCardInput(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "PAT-001",
            "Đã phủ cụm 1",
            1,
            vCluster1);

        var snapshots = new[]
        {
            // Covered cluster (3 distinct texts near vCluster1)
            MakeSnapshot(Guid.NewGuid(), "Mẫu đã phủ 1a", DomainStates.RiskLevel.Suspicious, vCluster1, t0),
            MakeSnapshot(Guid.NewGuid(), "Mẫu đã phủ 1b", DomainStates.RiskLevel.Suspicious, UnitVec(0.98, 0.19), t0),
            MakeSnapshot(Guid.NewGuid(), "Mẫu đã phủ 1c", DomainStates.RiskLevel.Suspicious, UnitVec(0.98, -0.19), t0),
            // Novel cluster 2 near vCluster2
            MakeSnapshot(Guid.NewGuid(), "Thủ đoạn mới A1", DomainStates.RiskLevel.Suspicious, vCluster2, t0),
            MakeSnapshot(Guid.NewGuid(), "Thủ đoạn mới A2", DomainStates.RiskLevel.Suspicious, UnitVec(0.0, 0.98, 0.19), t0),
            MakeSnapshot(Guid.NewGuid(), "Thủ đoạn mới A3", DomainStates.RiskLevel.Suspicious, UnitVec(0.0, 0.98, -0.19), t0),
            // Novel cluster 3 near vCluster3
            MakeSnapshot(Guid.NewGuid(), "Thủ đoạn mới B1", DomainStates.RiskLevel.Suspicious, vCluster3, t0),
            MakeSnapshot(Guid.NewGuid(), "Thủ đoạn mới B2", DomainStates.RiskLevel.Suspicious, UnitVec(0.0, 0.19, 0.98), t0),
            MakeSnapshot(Guid.NewGuid(), "Thủ đoạn mới B3", DomainStates.RiskLevel.Suspicious, UnitVec(0.0, -0.19, 0.98), t0),
        };

        var allOpts = DefaultOptions();
        var resAll = svc.ClusterAndEvaluateCoverage(snapshots, [activeCard], Model, Dim, DescriptorVersion, allOpts, CancellationToken.None);
        Assert.Equal(3, resAll.CohesiveClusterCount);
        Assert.Equal(2, resAll.Candidates.Count);
        Assert.All(resAll.Candidates, c =>
        {
            Assert.Equal("below_threshold", c.CoverageStatus);
            Assert.NotNull(c.BestPatternSimilarity);
            Assert.True(c.BestPatternSimilarity < allOpts.PatternCoverageThreshold);
            Assert.Equal(1.0 - c.BestPatternSimilarity!.Value, c.NoveltyScore!.Value, 6);
        });

        var cappedOpts = DefaultOptions();
        cappedOpts.MaxCandidatesPerScan = 1;
        var resCapped = svc.ClusterAndEvaluateCoverage(snapshots, [activeCard], Model, Dim, DescriptorVersion, cappedOpts, CancellationToken.None);
        Assert.Single(resCapped.Candidates);
    }
}
