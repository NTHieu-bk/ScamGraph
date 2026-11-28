using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Features.Reports;
using ScamGraph.Api.Infrastructure.Ai;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;
using ScamGraph.Api.Infrastructure.Security;
using Xunit;

namespace ScamGraph.UnitTests;

public sealed class DomainAndPipelineUnitTests
{
    private readonly RedactionAndEntityService _redaction = new();

    [Fact]
    public void Redaction_Rejects_Explicit_Otp_And_Secrets()
    {
        var res = _redaction.ValidateAndRedact("Tin nhắn có mã OTP: 482910 cần kiểm tra.", 4000);
        Assert.True(res.IsRejectedSensitive);
        Assert.Equal("SENSITIVE_SECRET_DETECTED", res.RejectionCode);
    }

    [Fact]
    public void Redaction_Masks_Pii_While_Preserving_Synthetic_Demo_Tokens()
    {
        var raw = "Liên hệ 0912345678 hoặc user@gmail.com, chuyển vào DEMO_ACCOUNT_REFUND_01 qua https://evil-real-site.com/login và portal-test.invalid.";
        var res = _redaction.ValidateAndRedact(raw, 4000);

        Assert.False(res.IsRejectedSensitive);
        Assert.DoesNotContain("0912345678", res.RedactedText);
        Assert.DoesNotContain("user@gmail.com", res.RedactedText);
        Assert.DoesNotContain("evil-real-site.com", res.RedactedText);
        Assert.Contains("[REDACTED_PHONE]", res.RedactedText);
        Assert.Contains("[REDACTED_EMAIL]", res.RedactedText);
        Assert.Contains("[REDACTED_EXTERNAL_URL]", res.RedactedText);
        Assert.Contains("DEMO_ACCOUNT_REFUND_01", res.RedactedText);
        Assert.Contains("portal-test.invalid", res.RedactedText);
    }

    [Fact]
    public void WorkspaceHmac_Produces_Distinct_Keys_Across_Workspaces_And_Flags_Generic()
    {
        var text = "Chuyển tới DEMO_ACCOUNT_001 hoặc tổng đài chung DEMO_ACCOUNT_MOMO_SUPPORT và official.invalid.";
        var wsA = Guid.NewGuid();
        var wsB = Guid.NewGuid();

        var entsA = _redaction.ExtractVerifiedDemoIdentifiers(text, wsA, "unit-test-secret");
        var entsB = _redaction.ExtractVerifiedDemoIdentifiers(text, wsB, "unit-test-secret");

        Assert.Equal(3, entsA.Count);
        var accA = entsA.Single(e => e.RawMatchedValue == "DEMO_ACCOUNT_001");
        var accB = entsB.Single(e => e.RawMatchedValue == "DEMO_ACCOUNT_001");

        Assert.False(accA.IsGenericExcluded);
        Assert.NotEqual(accA.NormalizedKeyHmac, accB.NormalizedKeyHmac);
        Assert.Equal("DEMO_ACCOUNT_001", text.Substring(accA.SpanStart, accA.SpanLength));

        var genericAcc = entsA.Single(e => e.RawMatchedValue == "DEMO_ACCOUNT_MOMO_SUPPORT");
        var genericDom = entsA.Single(e => e.RawMatchedValue == "official.invalid");
        Assert.True(genericAcc.IsGenericExcluded);
        Assert.True(genericDom.IsGenericExcluded);
    }

    [Fact]
    public void ValidateAndGroundExtraction_Discards_Ungrounded_Quotes()
    {
        var source = "Người gửi thông báo hoàn tiền đơn hàng lỗi và yêu cầu nộp phí trước.";
        var raw = new ExtractionAiPayload(
            "1",
            DomainStates.SuspectedType.RefundRelated,
            "customer_support",
            "advance_fee",
            ["refund_claim", "fee_request"],
            [
                new RawIndicatorCandidate("advance_fee", "nộp phí trước"),
                new RawIndicatorCandidate("hallucinated", "câu này hoàn toàn không tồn tại trong nguồn")
            ],
            [],
            ["sender_identity"]);

        var validated = ReportAnalysisWorkflowService.ValidateAndGroundExtraction(source, raw);

        Assert.Single(validated.Indicators);
        Assert.Equal("advance_fee", validated.Indicators[0].Kind);
        Assert.Equal("nộp phí trước", validated.Indicators[0].Quote);
        Assert.True(validated.Indicators[0].GroundedInSource);
    }

    [Fact]
    public void DescriptorBuilder_Never_Includes_Raw_Identifiers()
    {
        var ext = new ExtractionSchemaDto(
            "1",
            DomainStates.SuspectedType.RefundRelated,
            "customer_support",
            "advance_fee",
            ["refund_claim"],
            [new IndicatorEvidenceDto("advance_fee", "DEMO_ACCOUNT_SECRET_99", 0, 22, true)],
            [],
            []);

        var desc = DescriptorBuilder.BuildReportDescriptor(ext);
        Assert.DoesNotContain("DEMO_ACCOUNT_SECRET_99", desc);
        Assert.Contains("type:refund_related", desc);
        Assert.Contains("indicators:advance_fee", desc);
    }

    [Fact]
    public void ValidateAssessmentOutput_Rejects_Fabricated_Pattern_Citation()
    {
        var source = "Yêu cầu nộp phí trước vào DEMO_ACCOUNT_01.";
        var allowedCard = new RetrievedCardContext(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "PAT-001",
            1,
            0.88,
            new PatternContentDto("Card 1", "refund_related", "Obj", ["step"], ["ind"], ["excl"], [], ["advice"], []));

        var bogusPayload = new AssessmentAiPayload(
            DomainStates.RiskLevel.Suspicious,
            "Tóm tắt đánh giá.",
            [new RawIndicatorCandidate("advance_fee", "nộp phí trước")],
            [],
            [],
            [new RawPatternCitationClaim(Guid.NewGuid(), 99, "Bịa mã Pattern Card")],
            ["Xác minh độc lập."]);

        var ex = Assert.Throws<ApiProblemException>(() =>
            ReportAnalysisWorkflowService.ValidateAssessmentOutput(source, bogusPayload, [allowedCard]));
        Assert.Equal("AI_BOGUS_CITATION_REJECTED", ex.ErrorCode);
    }

    [Fact]
    public async Task OpenAiProvider_Retries_Once_On_429_And_Enforces_Max_Bytes()
    {
        var calls = 0;
        var handler = new StubHttpMessageHandler(_ =>
        {
            calls++;
            if (calls == 1)
            {
                var r429 = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                r429.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromMilliseconds(20));
                return Task.FromResult(r429);
            }

            var oversized = new string('A', 40_000);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(oversized, Encoding.UTF8, "application/json")
            });
        });

        using var http = new HttpClient(handler);
        var client = new OpenAiProviderClient(
            http,
            Options.Create(new AiOptions
            {
                ApiKey = "test-key",
                ChatModel = "gpt-4o-mini",
                EmbeddingModel = "text-embedding-3-small",
                EmbeddingDimension = 8,
                MaxResponseBytes = 16_384,
                TimeoutSeconds = 5
            }),
            NullLogger<OpenAiProviderClient>.Instance);

        var ex = await Assert.ThrowsAsync<ApiProblemException>(() => client.EmbedAsync("type:refund_related", CancellationToken.None));
        Assert.Equal(2, calls);
        Assert.Equal("AI_RESPONSE_TOO_LARGE", ex.ErrorCode);
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => responder(request);
    }
}
