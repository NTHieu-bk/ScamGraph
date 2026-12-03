using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Features.Discovery;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;
using ScamGraph.Api.Infrastructure.Security;

namespace ScamGraph.Api.Features.Dashboard;

/// <summary>
/// Read-only Fraud Intelligence Workspace aggregation service (IMPLEMENT_V5.md §9).
/// Computes all KPIs, queues, UTC trends, and template briefing directly from SQL database state
/// without LLM calls, quota consumption, or hidden mutations.
/// </summary>
public sealed class DashboardQueryService(
    ScamGraphDbContext db,
    WorkspaceSessionContext sessionContext,
    IOptions<AiOptions> aiOptions,
    IOptions<DiscoveryOptions> discoveryOptions,
    IOptions<FeatureFlagsOptions> featureFlagsOptions)
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly AiOptions _aiOpts = aiOptions.Value;
    private readonly DiscoveryOptions _discOpts = discoveryOptions.Value;
    private readonly FeatureFlagsOptions _features = featureFlagsOptions.Value;

    public async Task<DashboardOverviewResponse> GetOverviewAsync(int? days, CancellationToken ct)
    {
        if (!_features.DashboardEnabled)
        {
            throw new ApiProblemException(
                StatusCodes.Status404NotFound,
                "FEATURE_DISABLED",
                "Tính năng Tổng quan chưa được bật",
                "Không gian tổng quan Fraud Intelligence Workspace hiện đang tắt theo cấu hình hệ thống.");
        }

        sessionContext.EnsureAnalyst();

        var windowDays = days ?? 7;
        if (windowDays is < 1 or > 30)
        {
            throw new ApiProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "INVALID_DASHBOARD_DAYS",
                "Khoảng thời gian thống kê không hợp lệ",
                "Tham số days phải nằm trong khoảng từ 1 đến 30 ngày.");
        }

        var workspaceId = sessionContext.WorkspaceId;
        var generation = sessionContext.WorkspaceGeneration;
        var asOf = DateTimeOffset.UtcNow;
        var endDay = DateOnly.FromDateTime(asOf.UtcDateTime);
        var startDay = endDay.AddDays(-(windowDays - 1));
        var windowStartUtc = new DateTimeOffset(startDay.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        var isPg = WorkspaceLockHelper.IsPostgres(db);
        await using var readTx = isPg
            ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct)
            : null;

        // 1. Period reports (bounded strictly to [windowStartUtc, asOf] without loading raw text)
        var periodReports = await db.Reports.AsNoTracking()
            .Where(r => r.WorkspaceId == workspaceId && r.CreatedAt >= windowStartUtc && r.CreatedAt <= asOf)
            .Select(r => new { r.Id, r.Status, r.CreatedAt })
            .ToListAsync(ct);

        var analyzedReportIds = periodReports
            .Where(r => r.Status == DomainStates.Report.Analyzed)
            .Select(r => r.Id)
            .ToList();

        // Load only latest completed successful analysis RiskLevel for currently analyzed reports
        var latestRiskByReport = new Dictionary<Guid, string?>();
        if (analyzedReportIds.Count > 0)
        {
            var analysisRows = await db.Analyses.AsNoTracking()
                .Where(a => a.WorkspaceId == workspaceId &&
                            analyzedReportIds.Contains(a.ReportId) &&
                            !a.InFlight &&
                            a.CompletedAt != null &&
                            a.ErrorCode == null)
                .Select(a => new { a.ReportId, a.AttemptNo, a.RiskLevel })
                .ToListAsync(ct);

            foreach (var grp in analysisRows.GroupBy(a => a.ReportId))
            {
                var latest = grp.OrderByDescending(x => x.AttemptNo).First();
                latestRiskByReport[grp.Key] = latest.RiskLevel;
            }
        }

        var totalReports = periodReports.Count;
        var analyzedCount = 0;
        var suspiciousCount = 0;
        var insufficientCount = 0;
        var noClearCount = 0;
        var unknownAssessmentCount = 0;
        var periodPendingCount = 0;
        var periodAnalyzingCount = 0;
        var periodFailedCount = 0;

        var dailyTotal = new Dictionary<DateOnly, int>();
        var dailySuspicious = new Dictionary<DateOnly, int>();

        foreach (var r in periodReports)
        {
            var day = DateOnly.FromDateTime(r.CreatedAt.UtcDateTime);
            dailyTotal[day] = dailyTotal.GetValueOrDefault(day) + 1;

            switch (r.Status)
            {
                case DomainStates.Report.Analyzed:
                    analyzedCount++;
                    if (latestRiskByReport.TryGetValue(r.Id, out var risk) && !string.IsNullOrWhiteSpace(risk))
                    {
                        if (risk == DomainStates.RiskLevel.Suspicious)
                        {
                            suspiciousCount++;
                            dailySuspicious[day] = dailySuspicious.GetValueOrDefault(day) + 1;
                        }
                        else if (risk == DomainStates.RiskLevel.InsufficientInformation)
                        {
                            insufficientCount++;
                        }
                        else if (risk == DomainStates.RiskLevel.NoClearIndicators)
                        {
                            noClearCount++;
                        }
                        else
                        {
                            unknownAssessmentCount++;
                        }
                    }
                    else
                    {
                        unknownAssessmentCount++;
                    }
                    break;
                case DomainStates.Report.Pending:
                    periodPendingCount++;
                    break;
                case DomainStates.Report.Analyzing:
                    periodAnalyzingCount++;
                    break;
                case DomainStates.Report.Failed:
                    periodFailedCount++;
                    break;
            }
        }

        var periodMetrics = new DashboardPeriodMetricsDto(
            totalReports,
            analyzedCount,
            suspiciousCount,
            insufficientCount,
            noClearCount,
            unknownAssessmentCount,
            periodPendingCount,
            periodAnalyzingCount,
            periodFailedCount);

        // 2. Zero-filled UTC trend buckets (inclusive of partial current UTC day)
        var trend = new List<DashboardTrendPointDto>(windowDays);
        for (var i = 0; i < windowDays; i++)
        {
            var day = startDay.AddDays(i);
            trend.Add(new DashboardTrendPointDto(
                day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                dailyTotal.GetValueOrDefault(day, 0),
                dailySuspicious.GetValueOrDefault(day, 0),
                day == endDay));
        }

        const string trendNote =
            "Biểu đồ nhóm theo ngày tạo báo cáo (UTC, gồm ngày hiện tại chưa kết thúc) và phản ánh kết quả đánh giá mới nhất tính đến thời điểm truy vấn.";

        // 3. Workspace-wide Knowledge & Operational Queues (not scoped to reporting window)
        var activeCardsCount = await db.PatternCards.AsNoTracking()
            .CountAsync(c => c.WorkspaceId == workspaceId && c.Status == DomainStates.CardStatus.Active, ct);

        var draftVersionsCount = await db.PatternVersions.AsNoTracking()
            .CountAsync(v => v.WorkspaceId == workspaceId && v.State == DomainStates.VersionState.Draft, ct);

        var workspaceTotalReports = await db.Reports.AsNoTracking()
            .CountAsync(r => r.WorkspaceId == workspaceId, ct);

        var queuePendingReports = await db.Reports.AsNoTracking()
            .CountAsync(r => r.WorkspaceId == workspaceId && r.Status == DomainStates.Report.Pending, ct);

        var queueFailedReports = await db.Reports.AsNoTracking()
            .CountAsync(r => r.WorkspaceId == workspaceId && r.Status == DomainStates.Report.Failed, ct);

        var queueEvidenceCandidates = await db.EvidenceLinks.AsNoTracking()
            .CountAsync(e => e.WorkspaceId == workspaceId && e.State == DomainStates.EvidenceState.Candidate, ct);

        var (discoveryPending, discoveryStaleExcluded) = _features.DiscoveryEnabled
            ? await CountActionableDiscoveryCandidatesAsync(workspaceId, generation, ct)
            : (0, 0);

        var knowledge = new DashboardKnowledgeMetricsDto(activeCardsCount, draftVersionsCount);
        var queues = new DashboardOperationalQueuesDto(
            queuePendingReports,
            queueFailedReports,
            queueEvidenceCandidates,
            draftVersionsCount,
            discoveryPending,
            discoveryStaleExcluded);

        // 4. Deterministic template briefing in operational priority order
        var briefing = BuildBriefing(
            workspaceTotalReports,
            activeCardsCount,
            queues,
            _features.DiscoveryEnabled);

        if (readTx is not null)
        {
            await readTx.CommitAsync(ct);
        }

        return new DashboardOverviewResponse(
            asOf,
            windowDays,
            periodMetrics,
            knowledge,
            queues,
            trend,
            trendNote,
            briefing,
            _features.DiscoveryEnabled);
    }

    private async Task<(int ActionablePending, int StaleExcluded)> CountActionableDiscoveryCandidatesAsync(
        Guid workspaceId,
        int currentGeneration,
        CancellationToken ct)
    {
        var pendingCandidates = await db.DiscoveryCandidates.AsNoTracking()
            .Where(c => c.WorkspaceId == workspaceId &&
                        c.WorkspaceGeneration == currentGeneration &&
                        c.Status == DomainStates.DiscoveryCandidateStatus.PendingReview)
            .Select(c => new
            {
                c.Id,
                c.Model,
                c.Dimension,
                c.DescriptorVersion,
                c.AlgorithmVersion,
                c.ActiveVersionsSnapshotJson
            })
            .ToListAsync(ct);

        if (pendingCandidates.Count == 0)
        {
            return (0, 0);
        }

        var liveActivePairs = await db.PatternCards.AsNoTracking()
            .Where(c => c.WorkspaceId == workspaceId && c.Status == DomainStates.CardStatus.Active && c.ActiveVersionId != null)
            .Select(c => new { c.Id, VersionId = c.ActiveVersionId!.Value })
            .ToListAsync(ct);

        var orderedLivePairs = liveActivePairs
            .Select(c => (c.Id, c.VersionId))
            .OrderBy(p => p.Id.ToString("D"), StringComparer.Ordinal)
            .ThenBy(p => p.VersionId.ToString("D"), StringComparer.Ordinal)
            .ToList();

        var candIds = pendingCandidates.Select(c => c.Id).ToList();
        var memberRows = await db.DiscoveryCandidateReports.AsNoTracking()
            .Where(m => m.WorkspaceId == workspaceId && candIds.Contains(m.CandidateId))
            .Select(m => new { m.CandidateId, m.ReportId, m.AnalysisId })
            .ToListAsync(ct);

        var reportIds = memberRows.Select(m => m.ReportId).Distinct().ToList();
        var latestVectorsByReport = reportIds.Count == 0
            ? new Dictionary<Guid, Guid>()
            : await db.ReportVectors.AsNoTracking()
                .Where(rv => rv.WorkspaceId == workspaceId && rv.IsLatestForReport && reportIds.Contains(rv.ReportId))
                .Select(rv => new { rv.ReportId, rv.AnalysisId })
                .ToDictionaryAsync(rv => rv.ReportId, rv => rv.AnalysisId, ct);

        var membersByCandidate = memberRows
            .GroupBy(m => m.CandidateId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var actionable = 0;
        var staleExcluded = 0;

        foreach (var cand in pendingCandidates)
        {
            var stale = !string.Equals(cand.Model, _aiOpts.EmbeddingModel, StringComparison.Ordinal) ||
                        cand.Dimension != _aiOpts.EmbeddingDimension ||
                        !string.Equals(cand.DescriptorVersion, _aiOpts.DescriptorVersion, StringComparison.Ordinal) ||
                        !string.Equals(cand.AlgorithmVersion, _discOpts.AlgorithmVersion, StringComparison.Ordinal);

            if (!stale)
            {
                var snapRefs = JsonSerializer.Deserialize<List<SnapshotCardRef>>(cand.ActiveVersionsSnapshotJson, JsonOpts) ?? [];
                var snapPairs = snapRefs
                    .Select(s => (s.PatternId, s.VersionId))
                    .OrderBy(p => p.PatternId.ToString("D"), StringComparer.Ordinal)
                    .ThenBy(p => p.VersionId.ToString("D"), StringComparer.Ordinal)
                    .ToList();
                if (!EmergingPatternService.AreVersionSetsEqual(snapPairs, orderedLivePairs))
                {
                    stale = true;
                }
            }

            if (!stale && membersByCandidate.TryGetValue(cand.Id, out var members))
            {
                foreach (var m in members)
                {
                    if (!latestVectorsByReport.TryGetValue(m.ReportId, out var latestAnalysisId) ||
                        latestAnalysisId != m.AnalysisId)
                    {
                        stale = true;
                        break;
                    }
                }
            }

            if (stale)
            {
                staleExcluded++;
            }
            else
            {
                actionable++;
            }
        }

        return (actionable, staleExcluded);
    }

    private static List<DashboardBriefingItemDto> BuildBriefing(
        int workspaceTotalReports,
        int activeCards,
        DashboardOperationalQueuesDto queues,
        bool discoveryEnabled)
    {
        var items = new List<DashboardBriefingItemDto>();

        if (discoveryEnabled && queues.DiscoveryPending > 0)
        {
            items.Add(new DashboardBriefingItemDto(
                "discovery_review",
                queues.DiscoveryPending,
                "/discovery?status=pending_review",
                $"Có {queues.DiscoveryPending} nhóm hành vi mới cần rà soát."));
        }

        if (queues.EvidenceCandidates > 0)
        {
            items.Add(new DashboardBriefingItemDto(
                "evidence_review",
                queues.EvidenceCandidates,
                "/investigation?tab=evidence",
                $"Có {queues.EvidenceCandidates} liên kết bằng chứng định danh chờ kiểm chứng."));
        }

        if (queues.DraftVersions > 0)
        {
            items.Add(new DashboardBriefingItemDto(
                "draft_approval",
                queues.DraftVersions,
                "/patterns?status=draft",
                $"Có {queues.DraftVersions} bản nháp Pattern Card đang chờ phê duyệt."));
        }

        if (queues.PendingReports > 0)
        {
            items.Add(new DashboardBriefingItemDto(
                "pending_reports",
                queues.PendingReports,
                "/investigation?status=pending",
                $"Có {queues.PendingReports} báo cáo chưa được phân tích."));
        }

        if (queues.FailedReports > 0)
        {
            items.Add(new DashboardBriefingItemDto(
                "failed_reports",
                queues.FailedReports,
                "/investigation?status=failed",
                $"Có {queues.FailedReports} báo cáo gặp lỗi phân tích cần thử lại."));
        }

        if (items.Count == 0)
        {
            if (workspaceTotalReports == 0 && activeCards == 0)
            {
                items.Add(new DashboardBriefingItemDto(
                    "onboarding",
                    0,
                    "/report",
                    "Workspace hiện chưa có dữ liệu báo cáo giả lập. Gửi báo cáo đầu tiên hoặc kiểm tra qua ScamGraph Protect để bắt đầu chu trình học tri thức."));
            }
            else
            {
                items.Add(new DashboardBriefingItemDto(
                    "all_clear",
                    0,
                    "/investigation",
                    "Không có công việc tồn đọng cần rà soát ngay trong hàng đợi hiện tại."));
            }
        }

        return items;
    }

    private sealed record SnapshotCardRef(Guid PatternId, Guid VersionId);
}
