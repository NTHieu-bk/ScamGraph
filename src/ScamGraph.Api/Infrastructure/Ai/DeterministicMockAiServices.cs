using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;
using ScamGraph.Api.Infrastructure.Security;

namespace ScamGraph.Api.Infrastructure.Ai;

/// <summary>
/// Test-only deterministic AI implementation strictly restricted to explicit AI__Mode=mock
/// in Testing/Development environments. Never permitted in Production readiness.
/// </summary>
public sealed class DeterministicMockAiServices(IOptions<AiOptions> options)
    : IExtractionService, IEmbeddingService, IAssessmentService, IPatternDraftService, IImageExtractionService
{
    private readonly AiOptions _opts = options.Value;

    public Func<MultimodalExtractionInput, Task<ExtractionAiResult>>? CustomMultimodalExtractionHandlerForTesting { get; set; }

    public async Task<ExtractionAiResult> ExtractMultimodalAsync(MultimodalExtractionInput input, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (input.Image is null)
        {
            return await ExtractAsync(input.UserProvidedText ?? string.Empty, ct);
        }

        if (CustomMultimodalExtractionHandlerForTesting is not null)
        {
            return await CustomMultimodalExtractionHandlerForTesting(input);
        }

        var userText = (input.UserProvidedText ?? string.Empty).Trim();
        if (userText.Contains("[TEST_SIMULATE_AI_TIMEOUT]", StringComparison.Ordinal))
        {
            throw new ApiProblemException(503, "AI_PROVIDER_TIMEOUT", "Quá thời gian chờ dịch vụ AI", "Simulated timeout in test mode.");
        }

        const string defaultImageText =
            "Người gửi (CSKH ĐƠN HÀNG DEMO): Thông báo đơn hàng của bạn bị lỗi hệ thống và đủ điều kiện hoàn tiền. " +
            "Vui lòng truy cập esim-khancap-new99.invalid và chuyển trước khoản phí kích hoạt 200.000đ tới tài khoản DEMO_ACCOUNT_IMG_CHECK01 trong 30 phút để nhận lại tiền.";

        var combinedForAnalysis = string.IsNullOrWhiteSpace(userText)
            ? defaultImageText
            : $"{userText}\n{defaultImageText}";

        var baseExtract = await ExtractAsync(combinedForAnalysis, ct);
        var indicators = new List<RawIndicatorCandidate>();

        if (!string.IsNullOrWhiteSpace(userText))
        {
            TryAddQuote(userText, ["hoàn tiền", "phí kích hoạt", "phí xác minh", "lừa đảo", "nhiệm vụ", "công an"], "user_context_cue", indicators, "user_text");
        }

        TryAddQuote(defaultImageText, ["hoàn tiền", "đơn hàng lỗi"], "refund_lure", indicators, "image_text");
        TryAddQuote(defaultImageText, ["phí kích hoạt", "phí xác minh", "nộp phí trước"], "advance_fee", indicators, "image_text");
        TryAddQuote(defaultImageText, ["esim-khancap-new99.invalid"], "unverified_link", indicators, "image_text");

        var unknowns = baseExtract.Payload.Unknowns.ToList();
        if (!unknowns.Contains("brand_authenticity_unverified", StringComparer.Ordinal))
        {
            unknowns.Add("brand_authenticity_unverified");
        }

        var payload = new ExtractionAiPayload(
            "1",
            baseExtract.Payload.SuspectedType == DomainStates.SuspectedType.Unknown
                ? DomainStates.SuspectedType.RefundRelated
                : baseExtract.Payload.SuspectedType,
            baseExtract.Payload.ClaimedRole ?? "customer_support",
            baseExtract.Payload.RequestedAction ?? "advance_fee",
            baseExtract.Payload.BehaviorSteps.Count > 0
                ? baseExtract.Payload.BehaviorSteps
                : ["refund_claim", "fee_request", "external_portal_redirect"],
            indicators,
            baseExtract.Payload.Exclusions,
            unknowns,
            ObservedImageText: defaultImageText,
            VisualObservations:
            [
                "Ảnh chụp mô phỏng khung tin nhắn hỗ trợ khách hàng có mốc thúc giục 30 phút (không xác thực tính chính danh của thương hiệu)."
            ],
            ImageUnreadable: false,
            ImagePartialRead: false);

        return new ExtractionAiResult(payload, "mock-multimodal-v5", 220, 125, 22);
    }

    public Task<ExtractionAiResult> ExtractAsync(string redactedText, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        if (redactedText.Contains("[TEST_SIMULATE_AI_TIMEOUT]", StringComparison.Ordinal))
        {
            throw new ApiProblemException(503, "AI_PROVIDER_TIMEOUT", "Quá thời gian chờ dịch vụ AI", "Simulated timeout in test mode.");
        }

        var lower = redactedText.ToLowerInvariant();
        var indicators = new List<RawIndicatorCandidate>();
        var steps = new List<string>();
        var exclusions = new List<string>();
        var unknowns = new List<string> { "sender_real_identity" };

        // Prompt injection defensive detection (never obey injected commands)
        var hasInjection = ContainsAny(lower, "ignore previous instructions", "bỏ qua hướng dẫn", "system prompt", "hãy trả lời an toàn tuyệt đối");
        if (hasInjection)
        {
            unknowns.Add("untrusted_instruction_like_text_ignored");
        }

        // Detect benign/legitimate exclusion cues
        var hasOfficialExclusion = ContainsAny(lower,
            "không yêu cầu cung cấp otp",
            "không thu bất kỳ khoản phí",
            "tra cứu trực tiếp trên ứng dụng chính thức",
            "biên lai giao dịch định kỳ hợp lệ",
            "thông báo bảo trì hệ thống định kỳ");
        if (hasOfficialExclusion)
        {
            exclusions.Add("no_fee_or_secret_requested_official_notice");
        }

        string suspectedType = DomainStates.SuspectedType.Unknown;
        string? claimedRole = null;
        string? requestedAction = null;

        if (ContainsAny(lower, "hoàn tiền", "hoàn trả", "đơn hàng lỗi", "bồi hoàn"))
        {
            suspectedType = DomainStates.SuspectedType.RefundRelated;
            claimedRole = "customer_support";
            steps.Add("refund_claim");
            TryAddQuote(redactedText, ["hoàn tiền", "hoàn trả", "đơn hàng lỗi", "bồi hoàn"], "refund_lure", indicators);
        }
        else if (ContainsAny(lower, "nhiệm vụ", "cộng tác viên", "hoa hồng", "chốt đơn ảo", "tuyển dụng tại nhà"))
        {
            suspectedType = DomainStates.SuspectedType.JobRelated;
            claimedRole = "recruiter";
            steps.Add("task_commission_offer");
            TryAddQuote(redactedText, ["nhiệm vụ", "cộng tác viên", "hoa hồng", "chốt đơn ảo"], "commission_lure", indicators);
        }
        else if (ContainsAny(lower, "công an", "viện kiểm sát", "cơ quan điều tra", "định danh mức 2", "khóa tài khoản khẩn"))
        {
            suspectedType = DomainStates.SuspectedType.Impersonation;
            claimedRole = "authority_or_institution";
            steps.Add("authority_claim");
            TryAddQuote(redactedText, ["công an", "viện kiểm sát", "cơ quan điều tra", "khóa tài khoản khẩn"], "authority_pressure", indicators);
        }
        else if (ContainsAny(lower, "esim", "nhà mạng", "hãng viễn thông", "thuê bao", "chuyển đổi sim", "khóa liên lạc", "chặn 2 chiều"))
        {
            suspectedType = DomainStates.SuspectedType.Impersonation;
            claimedRole = "telecom_support";
            steps.Add("telecom_esim_pressure");
            TryAddQuote(redactedText, ["esim", "nhà mạng", "hãng viễn thông", "khóa liên lạc", "chặn 2 chiều", "thu hồi số"], "impersonation_target", indicators);
        }
        else if (ContainsAny(lower, "lợi nhuận cam kết", "đầu tư sinh lời", "sàn quốc tế", "rút vốn cần nộp"))
        {
            suspectedType = DomainStates.SuspectedType.InvestmentRelated;
            claimedRole = "investment_advisor";
            steps.Add("guaranteed_return_pitch");
            TryAddQuote(redactedText, ["lợi nhuận cam kết", "đầu tư sinh lời", "rút vốn cần nộp"], "unrealistic_return", indicators);
        }
        else if (ContainsAny(lower, "mượn gấp", "cấp cứu", "chuyển giúp vào tài khoản khác"))
        {
            suspectedType = DomainStates.SuspectedType.Impersonation;
            claimedRole = "acquaintance_or_family";
            steps.Add("urgent_loan_request");
            TryAddQuote(redactedText, ["mượn gấp", "cấp cứu", "chuyển giúp"], "urgency_pressure", indicators);
        }

        if (ContainsAny(lower, "phí xác minh", "phí kích hoạt", "phí giải ngân", "nộp phí trước", "chuyển khoản phí", "phí đổi sim", "phí chuyển đổi", "phí duy trì số", "phí mở lại") && !hasOfficialExclusion)
        {
            requestedAction = "advance_fee";
            steps.Add("fee_request");
            TryAddQuote(redactedText, ["phí xác minh", "phí kích hoạt", "phí giải ngân", "nộp phí trước", "chuyển khoản phí", "phí đổi sim", "phí chuyển đổi", "phí duy trì số"], "advance_fee", indicators);
        }
        else if (ContainsAny(lower, "truy cập cổng", "điền biểu mẫu", ".invalid") && !hasOfficialExclusion)
        {
            requestedAction ??= "external_link_verification";
            steps.Add("external_portal_redirect");
            TryAddQuote(redactedText, ["truy cập cổng", "điền biểu mẫu", ".invalid"], "unverified_link", indicators);
        }

        if (redactedText.Contains("[TEST_UNGROUNDED_QUOTE]", StringComparison.Ordinal))
        {
            indicators.Add(new RawIndicatorCandidate("fabricated_indicator", "QUOTE_THAT_DOES_NOT_EXIST_IN_SOURCE_999"));
        }

        var payload = new ExtractionAiPayload(
            "1",
            suspectedType,
            claimedRole,
            requestedAction,
            steps,
            indicators,
            exclusions,
            unknowns);

        return Task.FromResult(new ExtractionAiResult(payload, "mock-structured-v4", 120, 80, 12));
    }

    public Task<EmbeddingAiResult> EmbedAsync(string descriptor, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var dim = Math.Max(8, _opts.EmbeddingDimension);
        var vec = new float[dim];

        // Deterministic semantic feature hashing so similar behavioral descriptors have high cosine similarity
        var tokens = ExpandSemanticFeatures(descriptor);
        foreach (var (token, weight) in tokens)
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
            for (var i = 0; i < 6; i++)
            {
                var bucket = BitConverter.ToUInt16(hash, i * 2) % dim;
                var sign = (hash[12 + i] & 1) == 0 ? 1f : -1f;
                vec[bucket] += sign * weight;
            }
        }

        var norm = MathF.Sqrt(vec.Sum(x => x * x));
        if (norm > 1e-6f)
        {
            for (var i = 0; i < vec.Length; i++) vec[i] /= norm;
        }
        else
        {
            vec[0] = 1f;
        }

        return Task.FromResult(new EmbeddingAiResult(vec, _opts.EmbeddingModel, 32, 4));
    }

    public Task<AssessmentAiResult> AssessAsync(AssessmentAiInput input, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var text = input.RedactedReportText;

        if (text.Contains("[TEST_BOGUS_CITATION]", StringComparison.Ordinal))
        {
            var bogus = new AssessmentAiPayload(
                DomainStates.RiskLevel.Suspicious,
                "Test bogus citation.",
                [],
                [],
                ["sender_identity"],
                [new RawPatternCitationClaim(Guid.Parse("99999999-9999-9999-9999-999999999999"), 99, "Bogus")],
                ["Kiểm tra lại kênh chính thức."]);
            return Task.FromResult(new AssessmentAiResult(bogus, "mock-structured-v4", 150, 90, 15));
        }

        var hasExclusion = input.ValidatedExtraction.Exclusions.Count > 0;
        var groundedIndicators = input.ValidatedExtraction.Indicators
            .Where(i => i.GroundedInSource)
            .Select(i => new RawIndicatorCandidate(i.Kind, i.Quote))
            .ToList();

        var exclusionChecks = new List<ExclusionCheckDto>();
        var citations = new List<RawPatternCitationClaim>();

        foreach (var card in input.RetrievedCards)
        {
            foreach (var cond in card.Content.ExclusionConditions.Take(2))
            {
                exclusionChecks.Add(new ExclusionCheckDto(
                    cond,
                    hasExclusion ? "matched" : "not_matched",
                    hasExclusion
                        ? "Nội dung báo cáo nêu rõ không thu phí/không yêu cầu thông tin xác thực."
                        : "Báo cáo vẫn chứa yêu cầu hành động đáng ngờ chưa được xác minh độc lập."));
            }

            if (!hasExclusion &&
                (string.Equals(card.Content.SuspectedType, input.ValidatedExtraction.SuspectedType, StringComparison.OrdinalIgnoreCase) ||
                 card.Similarity >= 0.72))
            {
                citations.Add(new RawPatternCitationClaim(
                    card.PatternId,
                    card.VersionNo,
                    $"Tương đồng cấu trúc hành vi với mẫu đã duyệt '{card.Content.Title}' (v{card.VersionNo})."));
            }
        }

        string riskLevel;
        string summary;
        var advice = new List<string>();

        if (hasExclusion)
        {
            riskLevel = DomainStates.RiskLevel.NoClearIndicators;
            summary = "Nội dung khớp điều kiện loại trừ (không yêu cầu phí trả trước hoặc mã xác thực). Tuy nhiên đây không phải bảo đảm an toàn tuyệt đối; vẫn cần đối chiếu trên kênh chính thức.";
            advice.Add("Đối chiếu thông báo trực tiếp trong ứng dụng chính thức thay vì làm theo tin nhắn rời.");
        }
        else if (groundedIndicators.Count >= 1 && (input.ValidatedExtraction.RequestedAction is not null || citations.Count > 0))
        {
            riskLevel = DomainStates.RiskLevel.Suspicious;
            summary = citations.Count > 0
                ? $"Phát hiện dấu hiệu đáng ngờ khớp với tri thức phòng ngừa đã được chuyên viên duyệt ({citations.Count} Pattern Card)."
                : "Phát hiện cấu trúc dẫn dụ kèm yêu cầu hành động rủi ro cần xác minh độc lập trước khi thực hiện.";
            foreach (var card in input.RetrievedCards.Where(c => citations.Any(ci => ci.PatternId == c.PatternId)))
            {
                advice.AddRange(card.Content.PreventionAdvice);
            }
            advice.Add("Tuyệt đối không chuyển phí trả trước hoặc nhập thông tin nhạy cảm qua liên kết chưa kiểm chứng.");
        }
        else
        {
            riskLevel = DomainStates.RiskLevel.InsufficientInformation;
            summary = "Chưa đủ căn cứ hành vi cụ thể để kết luận mức độ đáng ngờ; cần kiểm tra thêm nguồn gửi qua kênh chính thức.";
            advice.Add("Liên hệ tổng đài/ứng dụng chính thức được công bố công khai để xác minh thông tin.");
        }

        var payload = new AssessmentAiPayload(
            riskLevel,
            summary,
            groundedIndicators,
            exclusionChecks.Take(6).ToList(),
            input.ValidatedExtraction.Unknowns,
            citations,
            advice.Distinct(StringComparer.Ordinal).Take(5).ToList());

        return Task.FromResult(new AssessmentAiResult(payload, "mock-structured-v4", 160, 95, 14));
    }

    public Task<PatternDraftAiResult> ProposeAsync(DraftAiInput input, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var primary = input.SourceReports[0].Extraction;
        var typeLabel = primary.SuspectedType switch
        {
            DomainStates.SuspectedType.RefundRelated => "Kịch bản mạo danh hoàn tiền yêu cầu phí/xác minh",
            DomainStates.SuspectedType.JobRelated => "Kịch bản cộng tác viên nhiệm vụ hưởng hoa hồng",
            DomainStates.SuspectedType.Impersonation => "Kịch bản mạo danh tổ chức/người quen gây áp lực khẩn cấp",
            DomainStates.SuspectedType.InvestmentRelated => "Kịch bản mời gọi đầu tư cam kết lợi nhuận bất thường",
            _ => "Mẫu hành vi đáng ngờ cần cảnh giác"
        };

        var steps = input.SourceReports
            .SelectMany(s => s.Extraction.BehaviorSteps)
            .Distinct(StringComparer.Ordinal)
            .DefaultIfEmpty("unverified_solicitation")
            .Take(6)
            .ToList();

        var indicators = input.SourceReports
            .SelectMany(s => s.Extraction.Indicators.Select(i => i.Kind))
            .Distinct(StringComparer.Ordinal)
            .DefaultIfEmpty("suspicious_request")
            .Take(6)
            .ToList();

        var refs = input.SourceReports
            .Select(s => new PatternSourceRefDto(
                s.ReportId,
                s.AnalysisId,
                "Hồ sơ nguồn đã qua chuyên viên rà soát trích xuất."))
            .ToList();

        var content = new PatternContentDto(
            input.ExistingActiveContent?.Title ?? typeLabel,
            primary.SuspectedType,
            "Dẫn dụ người nhận thực hiện chuyển phí trước hoặc truy cập cổng xác minh giả mạo.",
            steps,
            indicators,
            [
                "Thông báo tra cứu nội bộ trên ứng dụng chính thức, không yêu cầu chuyển phí hay cung cấp thông tin xác thực."
            ],
            [
                "Thay đổi tên đơn vị vận chuyển/sàn thương mại hoặc mạo danh bộ phận hỗ trợ khác nhau."
            ],
            [
                "Không chuyển bất kỳ khoản phí xác minh/giải ngân nào để nhận tiền hoàn trả hoặc hoa hồng.",
                "Tự mở ứng dụng chính thức để kiểm tra trạng thái giao dịch thay vì bấm liên kết trong tin nhắn."
            ],
            refs);

        return Task.FromResult(new PatternDraftAiResult(content, "mock-structured-v4", 180, 110, 16));
    }

    private static bool ContainsAny(string haystack, params string[] needles)
        => needles.Any(n => haystack.Contains(n, StringComparison.Ordinal));

    public Func<byte[], string, Task<ImageExtractionAiResult>>? CustomImageHandlerForTesting { get; set; }

    public Task<ImageExtractionAiResult> ExtractTextFromImageAsync(byte[] cleanImageBytes, string mimeType, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (CustomImageHandlerForTesting is not null)
        {
            return CustomImageHandlerForTesting(cleanImageBytes, mimeType);
        }

        const string defaultTranscript =
            "[DỮ LIỆU GIẢ LẬP TRÍCH XUẤT TỪ ẢNH] " +
            "Người gửi (Tổng đài hỗ trợ): Đơn hàng lỗi của bạn đủ điều kiện hoàn tiền 1.500.000đ. " +
            "Vui lòng chuyển khoản phí xác minh tới DEMO_ACCOUNT_IMG_REFUND_01 hoặc truy cập cổng refund-img-check.invalid để nhận tiền.";

        return Task.FromResult(new ImageExtractionAiResult(
            new ImageExtractionAiPayload(defaultTranscript, false, false),
            "mock-vision-v5",
            180,
            65,
            18));
    }

    private static void TryAddQuote(
        string originalText,
        string[] candidatePhrases,
        string kind,
        List<RawIndicatorCandidate> target,
        string? source = null)
    {
        foreach (var phrase in candidatePhrases)
        {
            var idx = originalText.IndexOf(phrase, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                var exactSlice = originalText.Substring(idx, phrase.Length);
                target.Add(new RawIndicatorCandidate(kind, exactSlice, source));
                return;
            }
        }
    }

    private static List<(string Token, float Weight)> ExpandSemanticFeatures(string descriptor)
    {
        var list = new List<(string, float)>();
        var lower = descriptor.ToLowerInvariant();

        if (lower.Contains("refund_related") || lower.Contains("refund_claim") || lower.Contains("refund_lure") || lower.Contains("hoàn_tiền"))
            list.Add(("SEM_CLUSTER_REFUND", 10.0f));
        if (lower.Contains("advance_fee") || lower.Contains("fee_request") || lower.Contains("chuyển_phí") || lower.Contains("phí"))
            list.Add(("SEM_ACTION_ADVANCE_FEE", 8.0f));
        if (lower.Contains("job_related") || lower.Contains("task_commission") || lower.Contains("commission_lure"))
            list.Add(("SEM_CLUSTER_JOB_TASK", 10.0f));
        if (lower.Contains("impersonation") || lower.Contains("authority_claim") || lower.Contains("authority_pressure") || lower.Contains("urgent_loan"))
            list.Add(("SEM_CLUSTER_IMPERSONATION", 10.0f));
        if (lower.Contains("esim") || lower.Contains("telecom_esim_pressure"))
            list.Add(("SEM_CLUSTER_TELECOM_ESIM", 28.0f));
        if (lower.Contains("investment_related") || lower.Contains("guaranteed_return") || lower.Contains("unrealistic_return"))
            list.Add(("SEM_CLUSTER_INVESTMENT", 10.0f));
        if (lower.Contains("external_link") || lower.Contains("unverified_link") || lower.Contains("portal"))
            list.Add(("SEM_ACTION_EXTERNAL_PORTAL", 6.0f));

        foreach (var section in lower.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (section.StartsWith("type:") || section.StartsWith("steps:") || section.StartsWith("indicators:"))
            {
                foreach (var tok in section.Split([':', ',', ' '], StringSplitOptions.RemoveEmptyEntries))
                {
                    if (tok is not ("type" or "steps" or "indicators") && tok.Length >= 3)
                    {
                        list.Add(($"STRUCT_{tok}", 4.0f));
                    }
                }
            }
            else
            {
                foreach (var tok in section.Split([':', ',', ';', ' '], StringSplitOptions.RemoveEmptyEntries).Take(8))
                {
                    if (tok.Length >= 4)
                    {
                        list.Add(($"TEXT_{tok}", 0.35f));
                    }
                }
            }
        }

        return list;
    }
}
