using System.Text;
using ScamGraph.Api.Contracts;

namespace ScamGraph.Api.Infrastructure.Ai;

public sealed record RawIndicatorCandidate(string Kind, string Quote, string? Source = null);

public sealed record MultimodalImageAttachment(
    byte[] CleanBytes,
    string MimeType,
    int Width,
    int Height);

public sealed record MultimodalExtractionInput(
    string? UserProvidedText,
    MultimodalImageAttachment? Image);

public sealed record ExtractionAiPayload(
    string SchemaVersion,
    string SuspectedType,
    string? ClaimedRole,
    string? RequestedAction,
    IReadOnlyList<string> BehaviorSteps,
    IReadOnlyList<RawIndicatorCandidate> Indicators,
    IReadOnlyList<string> Exclusions,
    IReadOnlyList<string> Unknowns,
    string? ObservedImageText = null,
    IReadOnlyList<string>? VisualObservations = null,
    bool? ImageUnreadable = null,
    bool? ImagePartialRead = null);

public sealed record ExtractionAiResult(
    ExtractionAiPayload Payload,
    string Model,
    int? PromptTokens,
    int? CompletionTokens,
    long DurationMs);

public sealed record EmbeddingAiResult(
    float[] Vector,
    string Model,
    int? PromptTokens,
    long DurationMs);

public sealed record RetrievedCardContext(
    Guid PatternId,
    Guid VersionId,
    string PatternCode,
    int VersionNo,
    double Similarity,
    PatternContentDto Content);

public sealed record RetrievedReportContext(
    Guid ReportId,
    double Similarity,
    string SuspectedType,
    IReadOnlyList<string> BehaviorSteps,
    string SanitizedSummary);

public sealed record AssessmentAiInput(
    string RedactedReportText,
    ExtractionSchemaDto ValidatedExtraction,
    IReadOnlyList<RetrievedCardContext> RetrievedCards,
    IReadOnlyList<RetrievedReportContext>? RetrievedReportsForBaselineC = null);

public sealed record RawPatternCitationClaim(
    Guid PatternId,
    int VersionNo,
    string MatchReason);

public sealed record AssessmentAiPayload(
    string RiskLevel,
    string Summary,
    IReadOnlyList<RawIndicatorCandidate> MatchedIndicators,
    IReadOnlyList<ExclusionCheckDto> ExclusionChecks,
    IReadOnlyList<string> Unknowns,
    IReadOnlyList<RawPatternCitationClaim> CitedPatterns,
    IReadOnlyList<string> Advice);

public sealed record AssessmentAiResult(
    AssessmentAiPayload Payload,
    string Model,
    int? PromptTokens,
    int? CompletionTokens,
    long DurationMs);

public sealed record DraftSourceReportInput(
    Guid ReportId,
    Guid AnalysisId,
    string RedactedText,
    ExtractionSchemaDto Extraction);

public sealed record DraftAiInput(
    IReadOnlyList<DraftSourceReportInput> SourceReports,
    PatternContentDto? ExistingActiveContent = null);

public sealed record PatternDraftAiResult(
    PatternContentDto ProposedContent,
    string Model,
    int? PromptTokens,
    int? CompletionTokens,
    long DurationMs);

public interface IExtractionService
{
    Task<ExtractionAiResult> ExtractAsync(string redactedText, CancellationToken ct);
    Task<ExtractionAiResult> ExtractMultimodalAsync(MultimodalExtractionInput input, CancellationToken ct);
}

public interface IEmbeddingService
{
    Task<EmbeddingAiResult> EmbedAsync(string descriptor, CancellationToken ct);
}

public interface IAssessmentService
{
    Task<AssessmentAiResult> AssessAsync(AssessmentAiInput input, CancellationToken ct);
}

public sealed record ImageExtractionAiPayload(
    string ExtractedText,
    bool Unreadable,
    bool PartialRead);

public sealed record ImageExtractionAiResult(
    ImageExtractionAiPayload Payload,
    string Model,
    int? PromptTokens,
    int? CompletionTokens,
    long DurationMs);

public interface IPatternDraftService
{
    Task<PatternDraftAiResult> ProposeAsync(DraftAiInput input, CancellationToken ct);
}

public interface IImageExtractionService
{
    Task<ImageExtractionAiResult> ExtractTextFromImageAsync(byte[] cleanImageBytes, string mimeType, CancellationToken ct);
}

public static class DescriptorBuilder
{
    public static string BuildReportDescriptor(ExtractionSchemaDto extraction)
    {
        var sb = new StringBuilder();
        sb.Append("type:").Append(NormalizeToken(extraction.SuspectedType));
        sb.Append(" | role:").Append(NormalizeToken(extraction.ClaimedRole ?? "unspecified"));
        sb.Append(" | action:").Append(NormalizeToken(extraction.RequestedAction ?? "unspecified"));

        var steps = extraction.BehaviorSteps
            .Select(NormalizeToken)
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.Ordinal);
        sb.Append(" | steps:").Append(string.Join(',', steps));

        var indicators = extraction.Indicators
            .Where(i => i.GroundedInSource)
            .Select(i => NormalizeToken(i.Kind))
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.Ordinal);
        sb.Append(" | indicators:").Append(string.Join(',', indicators));

        var exclusions = extraction.Exclusions
            .Select(NormalizeToken)
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.Ordinal);
        sb.Append(" | exclusions:").Append(string.Join(',', exclusions));

        return sb.ToString();
    }

    public static string BuildPatternDescriptor(PatternContentDto content)
    {
        var sb = new StringBuilder();
        sb.Append("type:").Append(NormalizeToken(content.SuspectedType));
        sb.Append(" | objective:").Append(NormalizeFreeText(content.Objective));

        var steps = content.BehaviorSteps
            .Select(NormalizeToken)
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.Ordinal);
        sb.Append(" | steps:").Append(string.Join(',', steps));

        var indicators = content.Indicators
            .Select(NormalizeToken)
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.Ordinal);
        sb.Append(" | indicators:").Append(string.Join(',', indicators));

        var variants = content.Variants
            .Select(NormalizeFreeText)
            .Where(x => x.Length > 0);
        sb.Append(" | variants:").Append(string.Join(';', variants));

        return sb.ToString();
    }

    private static string NormalizeToken(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var norm = value.Normalize(NormalizationForm.FormKC).Trim().ToLowerInvariant();
        var chars = norm.Select(c => char.IsLetterOrDigit(c) || c == '_' ? c : '_').ToArray();
        return string.Join('_', new string(chars).Split('_', StringSplitOptions.RemoveEmptyEntries));
    }

    private static string NormalizeFreeText(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var norm = value.Normalize(NormalizationForm.FormKC).Trim().ToLowerInvariant();
        return string.Join(' ', norm.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
