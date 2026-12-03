namespace ScamGraph.Api.Contracts;

public sealed record FeatureCapabilitiesDto(
    bool ProtectEnabled,
    bool DiscoveryEnabled,
    bool DashboardEnabled,
    bool ImageInputEnabled);

public sealed record SessionInfoResponse(
    Guid SessionId,
    Guid WorkspaceId,
    string WorkspaceDisplayId,
    int WorkspaceGeneration,
    string Role,
    bool CanSwitchToAnalyst,
    string AiMode,
    DateTimeOffset ExpiresAt,
    string CsrfToken,
    FeatureCapabilitiesDto? Features = null);

public sealed record SwitchRoleRequest(string Role);

public sealed record ResetWorkspaceRequest(bool Confirm, bool SeedDemoFixtures = false);

public sealed record LoadSampleCaseRequest(string? FixtureVersion = "v5");

public sealed record LoadSampleCaseResponse(
    bool AlreadyLoaded,
    string FixtureVersion,
    int ImportedReportCount,
    int ActivePatternCardCount,
    int CandidateEvidenceLinkCount,
    string ProvenanceNotice,
    SessionInfoResponse Session);

public sealed record SubmitReportRequest(string Text);

public sealed record SubmitReportResponse(
    Guid ReportId,
    string Status,
    string SourceTextRedacted,
    Dictionary<string, int> RedactedPlaceholders,
    DateTimeOffset CreatedAt);

public sealed record IndicatorEvidenceDto(
    string Kind,
    string Quote,
    int? SpanStart,
    int? SpanLength,
    bool GroundedInSource,
    string? EvidenceSource = null);

public sealed record ExtractionSchemaDto(
    string SchemaVersion,
    string SuspectedType,
    string? ClaimedRole,
    string? RequestedAction,
    IReadOnlyList<string> BehaviorSteps,
    IReadOnlyList<IndicatorEvidenceDto> Indicators,
    IReadOnlyList<string> Exclusions,
    IReadOnlyList<string> Unknowns,
    string? InputModality = null,
    IReadOnlyList<string>? VisualObservations = null,
    bool? ImageUnreadable = null,
    bool? ImagePartialRead = null);

public sealed record ExclusionCheckDto(
    string Condition,
    string Status, // matched | not_matched | unknown
    string Rationale);

public sealed record PatternCitationPublicDto(
    string PatternCode,
    string Title,
    int VersionNo,
    string CardCurrentStatus,
    string MatchReason,
    IReadOnlyList<string> PreventionAdvice);

public sealed record PatternCitationAnalystDto(
    Guid PatternId,
    Guid VersionId,
    string PatternCode,
    string Title,
    int VersionNo,
    double Similarity,
    string CardCurrentStatus,
    string MatchReason,
    IReadOnlyList<string> PreventionAdvice);

public sealed record ReporterAssessmentDto(
    string RiskLevel,
    string Summary,
    IReadOnlyList<IndicatorEvidenceDto> MatchedIndicators,
    IReadOnlyList<ExclusionCheckDto> ExclusionChecks,
    IReadOnlyList<string> Unknowns,
    string KnowledgeStatus,
    IReadOnlyList<PatternCitationPublicDto> PatternCitations,
    IReadOnlyList<string> Advice,
    IReadOnlyList<string>? VisualObservations = null,
    string? InputModality = null,
    bool? ImagePartialRead = null);

public sealed record AnalystAssessmentDto(
    Guid AnalysisId,
    int AttemptNo,
    string RiskLevel,
    string Summary,
    IReadOnlyList<IndicatorEvidenceDto> MatchedIndicators,
    IReadOnlyList<ExclusionCheckDto> ExclusionChecks,
    IReadOnlyList<string> Unknowns,
    string KnowledgeStatus,
    IReadOnlyList<PatternCitationAnalystDto> PatternCitations,
    IReadOnlyList<string> Advice,
    string? LlmModel,
    string? EmbeddingModel,
    long? DurationMs,
    DateTimeOffset CompletedAt,
    IReadOnlyList<string>? VisualObservations = null,
    string? InputModality = null,
    bool? ImagePartialRead = null);

public sealed record VerifiedEntityDto(
    Guid EntityId,
    string Kind,
    string DisplayMasked,
    int SpanStart,
    int SpanLength,
    bool IsGenericExcluded);

public sealed record ReportListItemDto(
    Guid ReportId,
    string Status,
    string PreviewText,
    string? LatestRiskLevel,
    string? SuspectedType,
    string? KnowledgeStatus,
    DateTimeOffset CreatedAt);

public sealed record PagedResponse<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record ReporterReportDetailResponse(
    Guid ReportId,
    string Status,
    string SourceTextRedacted,
    DateTimeOffset CreatedAt,
    string? ErrorCode,
    string? ErrorMessage,
    ReporterAssessmentDto? Assessment);

public sealed record AnalystReportDetailResponse(
    Guid ReportId,
    string Status,
    string SourceTextRedacted,
    Dictionary<string, int> RedactedPlaceholders,
    DateTimeOffset CreatedAt,
    string? ErrorCode,
    string? ErrorMessage,
    ExtractionSchemaDto? Extraction,
    IReadOnlyList<VerifiedEntityDto> Entities,
    AnalystAssessmentDto? Assessment);

public sealed record SimilarReportCandidateDto(
    Guid ReportId,
    DateTimeOffset CreatedAt,
    double SimilarityScore,
    string SuspectedType,
    string? ClaimedRole,
    string? RequestedAction,
    IReadOnlyList<string> SharedBehaviorSteps,
    string PreviewText);

public sealed record SimilarPatternCandidateDto(
    Guid PatternId,
    Guid VersionId,
    string PatternCode,
    string Title,
    int VersionNo,
    double SimilarityScore,
    string Objective,
    IReadOnlyList<string> Indicators);

public sealed record SimilarMatchesResponse(
    Guid ReportId,
    string RetrievalNote,
    IReadOnlyList<SimilarReportCandidateDto> SimilarReports,
    IReadOnlyList<SimilarPatternCandidateDto> CandidatePatterns);

public sealed record EvidenceCandidateDto(
    Guid EvidenceLinkId,
    Guid PeerReportId,
    DateTimeOffset PeerReportCreatedAt,
    string PeerPreviewText,
    string EntityKind,
    string DisplayMasked,
    string Strength,
    int CurrentSpanStart,
    int CurrentSpanLength,
    int PeerSpanStart,
    int PeerSpanLength,
    string State,
    string? ReviewReason,
    DateTimeOffset? ReviewedAt);

public sealed record EvidenceGraphNodeDto(
    string Id,
    string NodeType, // report | identifier
    string Label,
    bool IsFocalReport);

public sealed record EvidenceGraphEdgeDto(
    Guid EvidenceLinkId,
    string Source,
    string Target,
    string State,
    string Label);

public sealed record ReportEvidenceResponse(
    Guid ReportId,
    string Disclaimer,
    IReadOnlyList<EvidenceCandidateDto> EvidenceLinks,
    IReadOnlyList<EvidenceGraphNodeDto> GraphNodes,
    IReadOnlyList<EvidenceGraphEdgeDto> GraphEdges);

public sealed record ReviewEvidenceRequest(
    string Decision, // accepted | rejected
    string Reason);

public sealed record PatternSourceRefDto(
    Guid ReportId,
    Guid AnalysisId,
    string Note);

public sealed record PatternContentDto(
    string Title,
    string SuspectedType,
    string Objective,
    IReadOnlyList<string> BehaviorSteps,
    IReadOnlyList<string> Indicators,
    IReadOnlyList<string> ExclusionConditions,
    IReadOnlyList<string> Variants,
    IReadOnlyList<string> PreventionAdvice,
    IReadOnlyList<PatternSourceRefDto> SourceRefs);

public sealed record CreatePatternDraftRequest(IReadOnlyList<Guid> SourceReportIds);

public sealed record UpdatePatternDraftRequest(
    string RevisionToken,
    PatternContentDto Content);

public sealed record ApprovePatternVersionRequest(
    string RevisionToken,
    bool ReviewConfirmed,
    string Reason);

public sealed record RejectPatternVersionRequest(
    string RevisionToken,
    string Reason);

public sealed record CreatePatternRevisionRequest(IReadOnlyList<Guid> SourceReportIds);

public sealed record RevokePatternCardRequest(
    Guid ActiveVersionId,
    string Reason);

public sealed record PatternCardListItemDto(
    Guid PatternId,
    string Code,
    string Title,
    string Status,
    int? ActiveVersionNo,
    int LatestVersionNo,
    bool HasDraftVersion,
    int SourceCount,
    DateTimeOffset UpdatedAt);

public sealed record PatternVersionDetailDto(
    Guid VersionId,
    int VersionNo,
    string State,
    string RevisionToken,
    bool ReviewConfirmed,
    string? ReviewReason,
    string? RejectionReason,
    string? RevocationReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ApprovedAt,
    DateTimeOffset? RevokedAt,
    PatternContentDto Content);

public sealed record AuditEventDto(
    Guid Id,
    string ActorRole,
    string Action,
    string TargetType,
    Guid TargetId,
    string? Reason,
    DateTimeOffset CreatedAt);

public sealed record PatternCardDetailResponse(
    Guid PatternId,
    string Code,
    string Title,
    string Status,
    Guid? ActiveVersionId,
    IReadOnlyList<PatternVersionDetailDto> Versions,
    IReadOnlyList<AuditEventDto> AuditTrail);
