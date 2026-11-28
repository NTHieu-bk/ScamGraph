namespace ScamGraph.Api.Contracts;

public sealed record DashboardPeriodMetricsDto(
    int TotalReports,
    int AnalyzedReports,
    int SuspiciousReports,
    int InsufficientInformationReports,
    int NoClearIndicatorsReports,
    int UnknownAssessmentReports,
    int PendingReports,
    int AnalyzingReports,
    int FailedReports);

public sealed record DashboardKnowledgeMetricsDto(
    int ActiveCards,
    int DraftVersions);

public sealed record DashboardOperationalQueuesDto(
    int PendingReports,
    int FailedReports,
    int EvidenceCandidates,
    int DraftVersions,
    int DiscoveryPending,
    int DiscoveryStaleExcluded);

public sealed record DashboardTrendPointDto(
    string Date,
    int TotalReports,
    int SuspiciousReports,
    bool IsPartialDay);

public sealed record DashboardBriefingItemDto(
    string Kind,
    int Count,
    string Route,
    string Message);

public sealed record DashboardOverviewResponse(
    DateTimeOffset AsOf,
    int WindowDays,
    DashboardPeriodMetricsDto Period,
    DashboardKnowledgeMetricsDto Knowledge,
    DashboardOperationalQueuesDto Queues,
    IReadOnlyList<DashboardTrendPointDto> Trend,
    string TrendNote,
    IReadOnlyList<DashboardBriefingItemDto> Briefing,
    bool DiscoveryEnabled);
