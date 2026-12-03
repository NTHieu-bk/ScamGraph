namespace ScamGraph.Api.Contracts;

public sealed record ImageExtractResponse(
    string SourceType,
    string ExtractedText,
    bool RequiresUserReview,
    IReadOnlyList<string> Warnings,
    bool Truncated);
