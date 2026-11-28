namespace ScamGraph.Api.Contracts;

public sealed record DiscoveryScanRequest(int? LookbackDays = null);

public sealed record DiscoveryScanResponse(
    DateTimeOffset ScannedAt,
    int LookbackDays,
    int EligibleReportCount,
    int ScannedReportCount,
    int DuplicateReportCount,
    int SkippedInvalidVectorCount,
    bool Truncated,
    int ActiveCardCount,
    int CompatibleCardCount,
    int CohesiveClusterCount,
    int NewCandidateCount,
    int ExistingCandidateCount,
    string CoverageStatus,
    string AlgorithmVersion,
    IReadOnlyList<Guid> CandidateIds);

public sealed record DiscoveryCandidateListItemDto(
    Guid Id,
    string Status,
    bool IsStale,
    string? StaleReason,
    string Summary,
    int MemberCount,
    double Cohesion,
    double MeanSimilarity,
    double? BestPatternSimilarity,
    double? NoveltyScore,
    string CoverageStatus,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string RevisionToken,
    Guid? DraftPatternId,
    Guid? DraftVersionId);

public sealed record DiscoveryBestPatternDto(
    Guid PatternId,
    Guid VersionId,
    string PatternCode,
    string Title,
    int VersionNo,
    double Similarity);

public sealed record DiscoveryCandidateMemberDto(
    Guid ReportId,
    Guid AnalysisId,
    string PreviewText,
    string SuspectedType,
    string RiskLevel,
    double SimilarityToMedoid,
    bool IsRepresentative,
    DateTimeOffset CreatedAt,
    IReadOnlyList<IndicatorEvidenceDto> GroundedIndicators,
    IReadOnlyList<ExclusionCheckDto> ExclusionChecks);

public sealed record DiscoveryCandidateDetailDto(
    Guid Id,
    string Status,
    bool IsStale,
    string? StaleReason,
    string Summary,
    int MemberCount,
    double Cohesion,
    double MeanSimilarity,
    double? BestPatternSimilarity,
    double? NoveltyScore,
    string CoverageStatus,
    DateTimeOffset AsOf,
    int LookbackDays,
    string AlgorithmVersion,
    string EmbeddingModel,
    int Dimension,
    string DescriptorVersion,
    string RevisionToken,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DiscoveryBestPatternDto? BestPattern,
    string? ReviewReason,
    DateTimeOffset? ReviewedAt,
    Guid? DraftPatternId,
    Guid? DraftVersionId,
    IReadOnlyList<DiscoveryCandidateMemberDto> Members);

public sealed record DismissDiscoveryCandidateRequest(
    string RevisionToken,
    string Reason);

public sealed record CreateDraftFromCandidateRequest(
    string RevisionToken,
    bool ReviewConfirmed,
    string Reason);

public sealed record CreateDraftFromCandidateResponse(
    Guid CandidateId,
    string CandidateStatus,
    Guid PatternId,
    Guid VersionId,
    string PatternStatus);
