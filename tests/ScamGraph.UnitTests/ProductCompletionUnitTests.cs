using System.Text.Json;
using Microsoft.Extensions.Options;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Features.Discovery;
using ScamGraph.Api.Infrastructure.Ai;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;
using ScamGraph.Api.Infrastructure.Security;
using Xunit;

namespace ScamGraph.UnitTests;

public sealed class ProductCompletionUnitTests
{
    private const int Dim = 8;
    private const string Model = "test-emb";
    private const string DescriptorVersion = "desc-v1";

    private static float[] UnitVec(params double[] coords)
    {
        var raw = new float[Dim];
        for (var i = 0; i < Math.Min(coords.Length, Dim); i++) raw[i] = (float)coords[i];
        Assert.True(ReportClusteringService.TryValidateAndNormalize(raw, Dim, out var norm));
        return norm;
    }

    private static DiscoveryReportSnapshotInput MakeSnap(
        Guid id,
        string sourceText,
        float[] vec,
        string? contentFingerprint = null,
        string descriptor = "type:other")
    {
        var extraction = new ExtractionSchemaDto(
            "1",
            DomainStates.SuspectedType.Other,
            "impersonator",
            "advance_fee",
            ["step_1"],
            [new IndicatorEvidenceDto("advance_fee", sourceText[..Math.Min(12, sourceText.Length)], 0, Math.Min(12, sourceText.Length), true)],
            [],
            []);
        return new DiscoveryReportSnapshotInput(
            id,
            Guid.NewGuid(),
            sourceText,
            descriptor,
            extraction,
            DomainStates.RiskLevel.Suspicious,
            vec,
            DateTimeOffset.UtcNow,
            contentFingerprint);
    }

    [Fact]
    public void Discovery_OptionAPlus_ClusterCoverage_And_Dedup_Enforce_Invariants()
    {
        var svc = new ReportClusteringService();
        var opts = new DiscoveryOptions
        {
            IntraClusterThreshold = 0.78,
            PatternCoverageThreshold = 0.75,
            AlgorithmVersion = "complete-link-v2"
        };

        // 1. One high-similarity outlier member + two low-sim members must NOT be covered (requires mean >= 0.75 AND >= ceil(2/3) members)
        var cardA = new DiscoveryActiveCardInput(Guid.NewGuid(), Guid.NewGuid(), "PAT-A", "Card A", 1, UnitVec(1.0, 0.0, 0.0));
        var cardB = new DiscoveryActiveCardInput(Guid.NewGuid(), Guid.NewGuid(), "PAT-B", "Card B", 1, UnitVec(0.0, 1.0, 0.0));
        var novelCluster = new[]
        {
            MakeSnap(Guid.Parse("00000000-0000-0000-0000-000000000101"), "Kịch bản eSIM giả mạo 1", UnitVec(0.95, 0.0, 0.31), "fp-n1"),
            MakeSnap(Guid.Parse("00000000-0000-0000-0000-000000000102"), "Kịch bản eSIM giả mạo 2", UnitVec(0.50, 0.75, 0.43), "fp-n2"),
            MakeSnap(Guid.Parse("00000000-0000-0000-0000-000000000103"), "Kịch bản eSIM giả mạo 3", UnitVec(0.45, 0.15, 0.88), "fp-n3")
        };
        // Even though member1->cardA=0.95 and member2->cardB=0.75 across different cards, NO single card covers >=2 members with mean>=0.75!
        var evalNovel = ReportClusteringService.EvaluateClusterCoverage(novelCluster.Select(x => x.RawVector!).ToList(), [cardA, cardB], 0.75);
        Assert.False(evalNovel.IsCovered);
        Assert.Equal(DomainStates.DiscoveryCoverageStatus.BelowThreshold, evalNovel.CoverageStatus);

        // 2. Covered known cluster: mean >= 0.75 AND all 3 members >= 0.75 against same card
        var knownCluster = new[]
        {
            MakeSnap(Guid.Parse("00000000-0000-0000-0000-000000000201"), "Mẫu hoàn tiền đã biết 1", UnitVec(0.98, 0.19), "fp-k1"),
            MakeSnap(Guid.Parse("00000000-0000-0000-0000-000000000202"), "Mẫu hoàn tiền đã biết 2", UnitVec(0.96, -0.28), "fp-k2"),
            MakeSnap(Guid.Parse("00000000-0000-0000-0000-000000000203"), "Mẫu hoàn tiền đã biết 3", UnitVec(0.99, 0.10), "fp-k3")
        };
        var evalKnown = ReportClusteringService.EvaluateClusterCoverage(knownCluster.Select(x => x.RawVector!).ToList(), [cardA], 0.75);
        Assert.True(evalKnown.IsCovered);
        Assert.Equal(DomainStates.DiscoveryCoverageStatus.CoveredByExistingKnowledge, evalKnown.CoverageStatus);

        // 3. Fingerprint includes AlgorithmVersion ("complete-link-v2")
        var fpV2 = ReportClusteringService.ComputeFingerprint(opts, Model, Dim, DescriptorVersion, [(Guid.NewGuid(), Guid.NewGuid())], []);
        opts.AlgorithmVersion = "complete-link-v1";
        var fpV1 = ReportClusteringService.ComputeFingerprint(opts, Model, Dim, DescriptorVersion, [(Guid.NewGuid(), Guid.NewGuid())], []);
        Assert.NotEqual(fpV2, fpV1);
        opts.AlgorithmVersion = "complete-link-v2";

        // 4. Exact duplicate suppression independent of LLM descriptor + distinct redacted phones NOT merged
        var redaction = new RedactionAndEntityService();
        var ws1 = Guid.NewGuid();
        var ws2 = Guid.NewGuid();
        var secret = "0123456789abcdef0123456789abcdef";
        var rawA = "Tin nhắn giả mạo gọi 0912345678 chuyển tiền";
        var rawB = "Tin nhắn giả mạo gọi 0987654321 chuyển tiền"; // same redacted text "[REDACTED_PHONE]" but distinct phone!
        var fpA1 = redaction.ComputeExactContentFingerprint(rawA, ws1, secret);
        var fpA2 = redaction.ComputeExactContentFingerprint("  " + rawA.ToUpperInvariant() + " ", ws1, secret);
        var fpB = redaction.ComputeExactContentFingerprint(rawB, ws1, secret);
        var fpOtherWs = redaction.ComputeExactContentFingerprint(rawA, ws2, secret);
        Assert.Equal(fpA1, fpA2);
        Assert.NotEqual(fpA1, fpB);
        Assert.NotEqual(fpA1, fpOtherWs); // workspace isolation

        var dedupTest = new[]
        {
            MakeSnap(Guid.NewGuid(), "Tin nhắn giả mạo gọi [REDACTED_PHONE] chuyển tiền", UnitVec(1, 0), fpA1, "descriptor wording alpha"),
            MakeSnap(Guid.NewGuid(), "Tin nhắn giả mạo gọi [REDACTED_PHONE] chuyển tiền", UnitVec(1, 0), fpA2, "completely different descriptor beta"), // exact dup despite different AI descriptor!
            MakeSnap(Guid.NewGuid(), "Tin nhắn giả mạo gọi [REDACTED_PHONE] chuyển tiền", UnitVec(1, 0), fpB, "descriptor wording alpha"), // distinct raw phone -> NOT collapsed!
            MakeSnap(Guid.NewGuid(), "Báo cáo cũ đã ẩn danh [REDACTED_PHONE]", UnitVec(1, 0), null, "legacy 1"),
            MakeSnap(Guid.NewGuid(), "Báo cáo cũ đã ẩn danh [REDACTED_PHONE]", UnitVec(1, 0), null, "legacy 2") // legacy null fingerprint with [REDACTED_] stays separate!
        };
        var res = svc.ClusterAndEvaluateCoverage(dedupTest, [], Model, Dim, DescriptorVersion, opts, CancellationToken.None);
        Assert.Equal(1, res.DuplicateReportCount);
        Assert.Equal(4, res.EligibleReportCount);
    }

    [Fact]
    public void Discovery_OptionAPlus_Offline_Validation_Fixture_Verification()
    {
        // Locate evaluation/results_v5 validation artifacts from test execution dir upward
        var root = Directory.GetCurrentDirectory();
        while (!Directory.Exists(Path.Combine(root, "evaluation")) && Directory.GetParent(root) is not null)
        {
            root = Directory.GetParent(root)!.FullName;
        }

        var analysesPath = Path.Combine(root, "evaluation/results_v5/disc-v5-20261129-132544-validation-live/checkpoint_discovery_analyses.jsonl");
        var cachePath = Path.Combine(root, "evaluation/results_v5/support_cache_v5.json");
        Assert.True(File.Exists(analysesPath));
        Assert.True(File.Exists(cachePath));

        var snapshots = new List<DiscoveryReportSnapshotInput>();
        foreach (var line in File.ReadLines(analysesPath))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            using var doc = JsonDocument.Parse(line);
            var r = doc.RootElement;
            if (r.GetProperty("failed").GetBoolean()) continue;
            var extraction = JsonSerializer.Deserialize<ExtractionSchemaDto>(r.GetProperty("extraction").GetRawText(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
            var vec = JsonSerializer.Deserialize<float[]>(r.GetProperty("rawVector").GetRawText())!;
            snapshots.Add(new DiscoveryReportSnapshotInput(
                r.GetProperty("reportGuid").GetGuid(),
                r.GetProperty("analysisGuid").GetGuid(),
                r.GetProperty("redactedText").GetString()!,
                r.GetProperty("descriptorText").GetString()!,
                extraction,
                r.GetProperty("predictedRiskLevel").GetString()!,
                vec,
                DateTimeOffset.UtcNow));
        }

        using var cacheDoc = JsonDocument.Parse(File.ReadAllText(cachePath));
        var activeCards = new List<DiscoveryActiveCardInput>();
        foreach (var kv in cacheDoc.RootElement.GetProperty("supportCards").EnumerateObject())
        {
            var vec = JsonSerializer.Deserialize<float[]>(kv.Value.GetProperty("vector").GetRawText())!;
            Assert.True(ReportClusteringService.TryValidateAndNormalize(vec, 1536, out var norm));
            activeCards.Add(new DiscoveryActiveCardInput(Guid.NewGuid(), Guid.NewGuid(), kv.Name, kv.Name, 1, norm));
        }

        var svc = new ReportClusteringService();
        var opts = new DiscoveryOptions(); // uses Option A+ defaults: 0.78, 0.75, complete-link-v2
        Assert.Equal(0.75, opts.PatternCoverageThreshold);
        Assert.Equal("complete-link-v2", opts.AlgorithmVersion);

        // Fixed dedup suppresses exact duplicates (DISC-VAL-17 & DISC-VAL-18) regardless of LLM descriptor wording!
        var singleCard = activeCards.Where(c => c.PatternCode == "V5-PAT-JOB-01").ToList();
        var singleKbRes = svc.ClusterAndEvaluateCoverage(snapshots, singleCard, "gemini-embedding-001", 1536, "desc-v1", opts, CancellationToken.None);
        Assert.Equal(2, singleKbRes.DuplicateReportCount);
        Assert.Equal(3, singleKbRes.CohesiveClusterCount);
        // K01_JOB is suppressed by V5-PAT-JOB-01 while novel DISC_FAM_N01_ESIM (4 members) & uncovered K02_REF surface
        Assert.Equal(2, singleKbRes.Candidates.Count);
        Assert.Contains(singleKbRes.Candidates, c => c.Members.Count == 4);

        // With all 6 support cards active: known K01_JOB & K02_REF are suppressed (0 false discoveries on known families)
        var fullKbRes = svc.ClusterAndEvaluateCoverage(snapshots, activeCards, "gemini-embedding-001", 1536, "desc-v1", opts, CancellationToken.None);
        Assert.Equal(3, fullKbRes.CohesiveClusterCount);
        Assert.DoesNotContain(fullKbRes.Candidates, c => c.Members.Count == 3);
    }

    [Fact]
    public void AiJsonParser_Handles_NumericSchemaVersion_And_Rejects_MalformedTypes_Without_InvalidOperationException()
    {
        // Numeric schemaVersion: 1 normalizes cleanly to "1"
        var numericSchemaJson = """
            {
              "schemaVersion": 1,
              "suspectedType": "impersonation",
              "claimedRole": null,
              "requestedAction": "advance_fee",
              "behaviorSteps": ["authority_pressure"],
              "indicators": [{"kind": "advance_fee", "quote": "nộp phí"}],
              "exclusions": [],
              "unknowns": ["sender_identity"]
            }
            """;
        var ok = OpenAiProviderClient.ParseAndValidateExtractionPayload(numericSchemaJson);
        Assert.Equal("1", ok.SchemaVersion);
        Assert.Equal("impersonation", ok.SuspectedType);

        // String schemaVersion: "1" also works
        var strOk = OpenAiProviderClient.ParseAndValidateExtractionPayload(numericSchemaJson.Replace(": 1,", ": \"1\","));
        Assert.Equal("1", strOk.SchemaVersion);

        // Unsupported version, wrong scalar types, wrong array element types -> controlled 503 AI_INVALID_SCHEMA (NEVER InvalidOperationException!)
        var badExtractions = new[]
        {
            numericSchemaJson.Replace(": 1,", ": 2,"),
            numericSchemaJson.Replace(": 1,", ": \"2\","),
            numericSchemaJson.Replace("\"claimedRole\": null", "\"claimedRole\": 123"),
            numericSchemaJson.Replace("\"authority_pressure\"", "999"),
            numericSchemaJson.Replace("\"quote\": \"nộp phí\"", "\"quote\": 42")
        };
        foreach (var bad in badExtractions)
        {
            var ex = Assert.Throws<ApiProblemException>(() => OpenAiProviderClient.ParseAndValidateExtractionPayload(bad));
            Assert.Equal(503, ex.StatusCode);
            Assert.Equal("AI_INVALID_SCHEMA", ex.ErrorCode);
        }

        // Malformed Assessment & Draft field types -> controlled 503 AI_INVALID_SCHEMA
        var badAssessment = """
            {
              "riskLevel": "suspicious",
              "summary": 12345,
              "matchedIndicators": [],
              "exclusionChecks": [],
              "unknowns": [],
              "citedPatterns": [],
              "advice": ["Xác minh kênh chính thức"]
            }
            """;
        var assessEx = Assert.Throws<ApiProblemException>(() => OpenAiProviderClient.ParseAndValidateAssessmentPayload(badAssessment));
        Assert.Equal("AI_INVALID_SCHEMA", assessEx.ErrorCode);

        var badDraft = """
            {
              "title": "Thẻ",
              "suspectedType": "impersonation",
              "objective": "Mục tiêu",
              "behaviorSteps": ["b1"],
              "indicators": ["i1"],
              "exclusionConditions": ["e1"],
              "variants": [],
              "preventionAdvice": ["p1"],
              "sourceRefs": [{"reportId": 123, "analysisId": "a", "note": "n"}]
            }
            """;
        var draftEx = Assert.Throws<ApiProblemException>(() => OpenAiProviderClient.ParseAndValidateDraftPayload(badDraft));
        Assert.Equal("AI_INVALID_SCHEMA", draftEx.ErrorCode);
    }

    [Fact]
    public void GuidedDemo_ValidateFixtureTextOrThrow_FailsClosed_WithoutEchoingSecret()
    {
        var redactor = new RedactionAndEntityService();
        const string secretOtp = "739104";
        var ex = Assert.Throws<ApiProblemException>(() =>
            ScamGraph.Api.Features.Workspaces.WorkspaceDemoService.ValidateFixtureTextOrThrow(
                redactor,
                "guided-demo-v5-test",
                $"Nội dung mẫu lỗi: Mã OTP: {secretOtp} cần chặn.",
                4000));

        Assert.Equal(500, ex.StatusCode);
        Assert.Equal("DEMO_FIXTURE_SENSITIVE_REJECTED", ex.ErrorCode);
        Assert.DoesNotContain(secretOtp, ex.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain(secretOtp, ex.Title, StringComparison.Ordinal);
    }

    [Fact]
    public void MultimodalAndAssessment_SanitizeAndRedactAllAiFields_And_RejectProhibitedSecrets()
    {
        // 1. VisualObservations / ClaimedRole / RequestedAction containing PII must be redacted BEFORE DescriptorBuilder & DB
        var piiPayload = new ExtractionAiPayload(
            "1",
            DomainStates.SuspectedType.Impersonation,
            "Nhân viên support@victim.example 0912345678",
            "Truy cập https://evil-portal.example/pay",
            ["gọi số 0987654321"],
            [new RawIndicatorCandidate("fee_request", "nộp phí kích hoạt", "image_text")],
            ["loại trừ liên hệ fraud@bank.example"],
            ["chưa rõ số 0911223344"],
            ObservedImageText: "nộp phí kích hoạt",
            VisualObservations: ["Ảnh có số 0912345678 và link https://phish-visual.example/login"],
            ImageUnreadable: false,
            ImagePartialRead: false);

        var grounded = ScamGraph.Api.Features.Reports.ReportAnalysisWorkflowService.ValidateAndGroundMultimodalExtraction(
            "[NỘI DUNG ĐỌC TỪ ẢNH]\nnộp phí kích hoạt",
            null,
            "nộp phí kích hoạt",
            "image_only",
            piiPayload);

        Assert.NotNull(grounded.VisualObservations);
        Assert.Contains("[REDACTED_PHONE]", grounded.VisualObservations![0], StringComparison.Ordinal);
        Assert.Contains("[REDACTED_EXTERNAL_URL]", grounded.VisualObservations[0], StringComparison.Ordinal);
        Assert.DoesNotContain("0912345678", grounded.VisualObservations[0], StringComparison.Ordinal);
        Assert.DoesNotContain("phish-visual.example", grounded.VisualObservations[0], StringComparison.Ordinal);

        var descriptor = DescriptorBuilder.BuildReportDescriptor(grounded);
        Assert.DoesNotContain("0912345678", descriptor, StringComparison.Ordinal);
        Assert.DoesNotContain("victim.example", descriptor, StringComparison.Ordinal);
        Assert.DoesNotContain("evil-portal.example", descriptor, StringComparison.Ordinal);

        // 2. Prohibited secret (OTP/PAN) inside visualObservations or assessment summary/advice must fail closed with 422 & zero echo
        const string secretPin = "884422";
        var secretVisualPayload = piiPayload with
        {
            VisualObservations = [$"Hiển thị mã OTP: {secretPin} trên màn hình"]
        };

        var visEx = Assert.Throws<ApiProblemException>(() =>
            ScamGraph.Api.Features.Reports.ReportAnalysisWorkflowService.ValidateAndGroundMultimodalExtraction(
                "[NỘI DUNG ĐỌC TỪ ẢNH]\nnộp phí kích hoạt",
                null,
                "nộp phí kích hoạt",
                "image_only",
                secretVisualPayload));
        Assert.Equal(422, visEx.StatusCode);
        Assert.DoesNotContain(secretPin, visEx.Detail, StringComparison.Ordinal);

        var secretSummaryAssessment = new AssessmentAiPayload(
            DomainStates.RiskLevel.Suspicious,
            $"Phát hiện yêu cầu nhập mật khẩu: {secretPin} từ ảnh.",
            [],
            [],
            [],
            [],
            ["Không chia sẻ thông tin."]);
        var sumEx = Assert.Throws<ApiProblemException>(() =>
            ScamGraph.Api.Features.Reports.ReportAnalysisWorkflowService.ValidateAssessmentOutput(
                "nộp phí kích hoạt",
                secretSummaryAssessment,
                [],
                grounded));
        Assert.Equal(422, sumEx.StatusCode);
        Assert.DoesNotContain(secretPin, sumEx.Detail, StringComparison.Ordinal);

        var secretAdviceAssessment = new AssessmentAiPayload(
            DomainStates.RiskLevel.Suspicious,
            "Cảnh báo đáng ngờ.",
            [],
            [],
            [],
            [],
            [$"Đừng nhập mã PIN: {secretPin} cho bất kỳ ai."]);
        var advEx = Assert.Throws<ApiProblemException>(() =>
            ScamGraph.Api.Features.Reports.ReportAnalysisWorkflowService.ValidateAssessmentOutput(
                "nộp phí kích hoạt",
                secretAdviceAssessment,
                [],
                grounded));
        Assert.Equal(422, advEx.StatusCode);
        Assert.DoesNotContain(secretPin, advEx.Detail, StringComparison.Ordinal);
    }
}
