using Pgvector;

namespace ScamGraph.Api.Infrastructure.Persistence;

public static class DomainStates
{
    public static class Workspace
    {
        public const string Active = "active";
        public const string Revoked = "revoked";
        public const string Expired = "expired";
    }

    public static class Role
    {
        public const string Reporter = "reporter";
        public const string Analyst = "analyst";
    }

    public static class Report
    {
        public const string Pending = "pending";
        public const string Analyzing = "analyzing";
        public const string Analyzed = "analyzed";
        public const string Failed = "failed";
    }

    public static class RiskLevel
    {
        public const string Suspicious = "suspicious";
        public const string InsufficientInformation = "insufficient_information";
        public const string NoClearIndicators = "no_clear_indicators";

        public static readonly HashSet<string> All =
        [
            Suspicious,
            InsufficientInformation,
            NoClearIndicators
        ];
    }

    public static class SuspectedType
    {
        public const string Impersonation = "impersonation";
        public const string JobRelated = "job_related";
        public const string RefundRelated = "refund_related";
        public const string InvestmentRelated = "investment_related";
        public const string Other = "other";
        public const string Unknown = "unknown";

        public static readonly HashSet<string> All =
        [
            Impersonation,
            JobRelated,
            RefundRelated,
            InvestmentRelated,
            Other,
            Unknown
        ];
    }

    public static class RetrievalStatus
    {
        public const string NotStarted = "not_started";
        public const string Matched = "matched";
        public const string NoMatch = "no_match";
        public const string Unavailable = "unavailable";
    }

    public static class EntityKind
    {
        public const string DemoAccount = "demo_account";
        public const string DemoContact = "demo_contact";
        public const string DemoDomain = "demo_domain";

        public static readonly HashSet<string> All =
        [
            DemoAccount,
            DemoContact,
            DemoDomain
        ];
    }

    public static class EvidenceState
    {
        public const string Candidate = "candidate";
        public const string Accepted = "accepted";
        public const string Rejected = "rejected";
    }

    public static class CardStatus
    {
        public const string DraftOnly = "draft_only";
        public const string Active = "active";
        public const string Revoked = "revoked";
    }

    public static class VersionState
    {
        public const string Draft = "draft";
        public const string Approved = "approved";
        public const string Rejected = "rejected";
        public const string Superseded = "superseded";
        public const string Revoked = "revoked";
    }

    public static class DiscoveryCandidateStatus
    {
        public const string PendingReview = "pending_review";
        public const string Dismissed = "dismissed";
        public const string DraftCreated = "draft_created";
        public const string Stale = "stale";
    }

    public static class DiscoveryCoverageStatus
    {
        public const string BelowThreshold = "below_threshold";
        public const string NoActiveCards = "no_active_cards";
        public const string Available = "available";
        public const string CoveredByExistingKnowledge = "covered_by_existing_knowledge";
        public const string PotentialNovelBehavior = "potential_novel_behavior";
    }
}

public sealed class WorkspaceEntity
{
    public Guid Id { get; set; }
    public string DisplayCode { get; set; } = string.Empty;
    public int Generation { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public string Status { get; set; } = DomainStates.Workspace.Active;
}

public sealed class DemoSessionEntity
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid ReporterSubjectId { get; set; }
    public string Role { get; set; } = DomainStates.Role.Reporter;
    public bool AllowAnalystSwitch { get; set; } = true;
    public string TokenHash { get; set; } = string.Empty;
    public string CsrfTokenHash { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public sealed class ReportEntity
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid ReporterSubjectId { get; set; }
    public string IdempotencyKey { get; set; } = string.Empty;
    public string SourceTextRedacted { get; set; } = string.Empty;
    public string? ContentFingerprint { get; set; }
    public string RedactionSummaryJson { get; set; } = "{}";
    public string Status { get; set; } = DomainStates.Report.Pending;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class AnalysisEntity
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid ReportId { get; set; }
    public int AttemptNo { get; set; }
    public bool InFlight { get; set; }
    public string SchemaVersion { get; set; } = "1";
    public string? ExtractionJson { get; set; }
    public string? DescriptorText { get; set; }
    public string? RiskLevel { get; set; }
    public string? AssessmentJson { get; set; }
    public string? LlmModel { get; set; }
    public string? EmbeddingModel { get; set; }
    public string PromptVersion { get; set; } = "v4.1";
    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }
    public string RetrievalStatus { get; set; } = DomainStates.RetrievalStatus.NotStarted;
    public int? PromptTokens { get; set; }
    public int? CompletionTokens { get; set; }
    public long? DurationMs { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}

public sealed class ReportVectorEntity
{
    public Guid WorkspaceId { get; set; }
    public Guid AnalysisId { get; set; }
    public Guid ReportId { get; set; }
    public bool IsLatestForReport { get; set; }
    public string Model { get; set; } = string.Empty;
    public int Dimension { get; set; }
    public Vector? Embedding { get; set; }
    public string EmbeddingFallbackJson { get; set; } = "[]";
    public string DescriptorVersion { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class ExtractedEntityRecord
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid AnalysisId { get; set; }
    public Guid ReportId { get; set; }
    public string Kind { get; set; } = string.Empty;
    public string DisplayMasked { get; set; } = string.Empty;
    public string NormalizedKeyHmac { get; set; } = string.Empty;
    public int SourceSpanStart { get; set; }
    public int SourceSpanLength { get; set; }
    public bool Verified { get; set; }
    public bool IsGenericExcluded { get; set; }
}

public sealed class EvidenceLinkEntity
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid LeftReportId { get; set; }
    public Guid RightReportId { get; set; }
    public string EntityKind { get; set; } = string.Empty;
    public string EvidenceKey { get; set; } = string.Empty;
    public string DisplayMasked { get; set; } = string.Empty;
    public string Strength { get; set; } = "shared_identifier";
    public Guid LeftEntityId { get; set; }
    public Guid RightEntityId { get; set; }
    public string State { get; set; } = DomainStates.EvidenceState.Candidate;
    public string? ReviewReason { get; set; }
    public Guid? ReviewedBy { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class PatternCardEntity
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public Guid? ActiveVersionId { get; set; }
    public string Status { get; set; } = DomainStates.CardStatus.DraftOnly;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class PatternVersionEntity
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid PatternId { get; set; }
    public int VersionNo { get; set; }
    public string State { get; set; } = DomainStates.VersionState.Draft;
    public string ContentJson { get; set; } = "{}";
    public string RevisionToken { get; set; } = string.Empty;
    public bool ReviewConfirmed { get; set; }
    public Guid CreatedBy { get; set; }
    public Guid? ReviewedBy { get; set; }
    public string? ReviewReason { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public string? RejectionReason { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevocationReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class PatternSourceEntity
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid VersionId { get; set; }
    public Guid ReportId { get; set; }
    public Guid AnalysisId { get; set; }
    public string SourceNote { get; set; } = string.Empty;
}

public sealed class PatternVectorEntity
{
    public Guid WorkspaceId { get; set; }
    public Guid VersionId { get; set; }
    public Guid PatternId { get; set; }
    public string Model { get; set; } = string.Empty;
    public int Dimension { get; set; }
    public Vector? Embedding { get; set; }
    public string EmbeddingFallbackJson { get; set; } = "[]";
    public string DescriptorVersion { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class AnalysisPatternRefEntity
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid AnalysisId { get; set; }
    public Guid PatternId { get; set; }
    public Guid VersionId { get; set; }
    public int VersionNo { get; set; }
    public int Rank { get; set; }
    public double Similarity { get; set; }
    public bool Cited { get; set; }
    public string SnapshotJson { get; set; } = "{}";
}

public sealed class AuditEventEntity
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public Guid? ActorSessionId { get; set; }
    public string ActorRole { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string TargetType { get; set; } = string.Empty;
    public Guid TargetId { get; set; }
    public string? Reason { get; set; }
    public string? MetadataJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class GlobalQuotaCounterEntity
{
    public string QuotaDay { get; set; } = string.Empty; // UTC yyyy-MM-dd
    public int RequestsUsed { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class DiscoveryCandidateEntity
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public int WorkspaceGeneration { get; set; }
    public string Fingerprint { get; set; } = string.Empty;
    public string Status { get; set; } = DomainStates.DiscoveryCandidateStatus.PendingReview;
    public string RevisionToken { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public double Cohesion { get; set; }
    public double MeanSimilarity { get; set; }
    public double? BestPatternSimilarity { get; set; }
    public double? NoveltyScore { get; set; }
    public string CoverageStatus { get; set; } = DomainStates.DiscoveryCoverageStatus.BelowThreshold;
    public Guid RepresentativeReportId { get; set; }
    public Guid? BestPatternId { get; set; }
    public Guid? BestPatternVersionId { get; set; }
    public string Model { get; set; } = string.Empty;
    public string DescriptorVersion { get; set; } = string.Empty;
    public string AlgorithmVersion { get; set; } = string.Empty;
    public int Dimension { get; set; }
    public string ConfigSnapshotJson { get; set; } = "{}";
    public string ActiveVersionsSnapshotJson { get; set; } = "[]";
    public int LookbackDays { get; set; }
    public DateTimeOffset AsOf { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public string? ReviewReason { get; set; }
    public Guid? ReviewedBySessionId { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public Guid? DraftPatternId { get; set; }
    public Guid? DraftVersionId { get; set; }
}

public sealed class DiscoveryCandidateReportEntity
{
    public Guid WorkspaceId { get; set; }
    public Guid CandidateId { get; set; }
    public Guid ReportId { get; set; }
    public Guid AnalysisId { get; set; }
    public double SimilarityToMedoid { get; set; }
    public bool IsRepresentative { get; set; }
}
