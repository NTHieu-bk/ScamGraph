using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ScamGraph.Api.Contracts;
using ScamGraph.Api.Infrastructure.Ai;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;
using ScamGraph.Api.Infrastructure.Security;

namespace ScamGraph.Api.Features.Evidence;

public sealed class SimilarityAndEvidenceService(
    ScamGraphDbContext db,
    WorkspaceSessionContext sessionContext,
    VectorSearchService vectorSearch,
    RedactionAndEntityService redactionService,
    IOptions<AiOptions> aiOptions)
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly AiOptions _aiOpts = aiOptions.Value;

    public async Task<SimilarMatchesResponse> GetSimilarMatchesAsync(Guid reportId, CancellationToken ct)
    {
        sessionContext.EnsureAnalyst();
        var workspaceId = sessionContext.WorkspaceId;

        var report = await db.Reports.AsNoTracking()
            .FirstOrDefaultAsync(r => r.WorkspaceId == workspaceId && r.Id == reportId, ct)
            ?? throw new ApiProblemException(404, "REPORT_NOT_FOUND", "Không tìm thấy báo cáo", "Báo cáo không tồn tại trong workspace.");

        var reportVector = await db.ReportVectors.AsNoTracking()
            .FirstOrDefaultAsync(rv => rv.WorkspaceId == workspaceId && rv.ReportId == reportId && rv.IsLatestForReport, ct);

        if (reportVector is null)
        {
            return new SimilarMatchesResponse(
                report.Id,
                "Báo cáo chưa có vector phân tích thành công. Độ tương đồng hành vi không được dùng để kết luận chiến dịch lừa đảo.",
                [],
                []);
        }

        var queryVec = reportVector.Embedding is not null
            ? reportVector.Embedding.ToArray()
            : JsonSerializer.Deserialize<float[]>(reportVector.EmbeddingFallbackJson) ?? [];

        var focalAnalysis = await db.Analyses.AsNoTracking()
            .FirstOrDefaultAsync(a => a.WorkspaceId == workspaceId && a.Id == reportVector.AnalysisId, ct);
        var focalExtraction = focalAnalysis?.ExtractionJson is not null
            ? JsonSerializer.Deserialize<ExtractionSchemaDto>(focalAnalysis.ExtractionJson, JsonOpts)
            : null;
        var focalSteps = (focalExtraction?.BehaviorSteps ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var reportHits = await vectorSearch.SearchSimilarReportsAsync(
            workspaceId,
            reportId,
            reportVector.Model,
            reportVector.DescriptorVersion,
            queryVec,
            _aiOpts.TopK,
            _aiOpts.MinimumSimilarity,
            ct);

        var hitReportIds = reportHits.Select(h => h.ReportId).ToList();
        var hitAnalysisIds = reportHits.Select(h => h.AnalysisId).ToList();

        var peerReports = await db.Reports.AsNoTracking()
            .Where(r => r.WorkspaceId == workspaceId && hitReportIds.Contains(r.Id))
            .ToDictionaryAsync(r => r.Id, ct);

        var peerAnalyses = await db.Analyses.AsNoTracking()
            .Where(a => a.WorkspaceId == workspaceId && hitAnalysisIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, ct);

        var similarReports = new List<SimilarReportCandidateDto>();
        foreach (var hit in reportHits)
        {
            if (!peerReports.TryGetValue(hit.ReportId, out var pr)) continue;
            peerAnalyses.TryGetValue(hit.AnalysisId, out var pa);
            var pe = pa?.ExtractionJson is not null
                ? JsonSerializer.Deserialize<ExtractionSchemaDto>(pa.ExtractionJson, JsonOpts)
                : null;

            var sharedSteps = (pe?.BehaviorSteps ?? [])
                .Where(s => focalSteps.Contains(s))
                .ToList();

            var preview = pr.SourceTextRedacted.Length <= 150
                ? pr.SourceTextRedacted
                : pr.SourceTextRedacted[..150] + "…";

            similarReports.Add(new SimilarReportCandidateDto(
                pr.Id,
                pr.CreatedAt,
                Math.Round(hit.Similarity, 3),
                pe?.SuspectedType ?? DomainStates.SuspectedType.Unknown,
                pe?.ClaimedRole,
                pe?.RequestedAction,
                sharedSteps,
                preview));
        }

        var patternHits = await vectorSearch.SearchActiveApprovedPatternsAsync(
            workspaceId,
            reportVector.Model,
            reportVector.DescriptorVersion,
            queryVec,
            _aiOpts.TopK,
            _aiOpts.MinimumSimilarity,
            ct);

        var candidatePatterns = new List<SimilarPatternCandidateDto>();
        foreach (var ph in patternHits)
        {
            var content = JsonSerializer.Deserialize<PatternContentDto>(ph.ContentJson, JsonOpts);
            if (content is null) continue;
            candidatePatterns.Add(new SimilarPatternCandidateDto(
                ph.PatternId,
                ph.VersionId,
                ph.PatternCode,
                ph.Title,
                ph.VersionNo,
                Math.Round(ph.Similarity, 3),
                content.Objective,
                content.Indicators));
        }

        return new SimilarMatchesResponse(
            report.Id,
            "Điểm tương đồng cosine phản ánh độ gần cấu trúc hành vi trừu tượng trong khoảng [-1, 1], KHÔNG phải xác suất lừa đảo và KHÔNG tự động chứng minh chung chiến dịch.",
            similarReports,
            candidatePatterns);
    }

    public async Task<ReportEvidenceResponse> GetReportEvidenceAsync(Guid reportId, CancellationToken ct)
    {
        sessionContext.EnsureAnalyst();
        var workspaceId = sessionContext.WorkspaceId;

        var report = await db.Reports.AsNoTracking()
            .FirstOrDefaultAsync(r => r.WorkspaceId == workspaceId && r.Id == reportId, ct)
            ?? throw new ApiProblemException(404, "REPORT_NOT_FOUND", "Không tìm thấy báo cáo", "Báo cáo không tồn tại trong workspace.");

        var links = await db.EvidenceLinks.AsNoTracking()
            .Where(l => l.WorkspaceId == workspaceId && (l.LeftReportId == reportId || l.RightReportId == reportId))
            .OrderByDescending(l => l.CreatedAt)
            .Take(50)
            .ToListAsync(ct);

        var peerIds = links
            .Select(l => l.LeftReportId == reportId ? l.RightReportId : l.LeftReportId)
            .Distinct()
            .ToList();

        var entityIds = links
            .SelectMany(l => new[] { l.LeftEntityId, l.RightEntityId })
            .Distinct()
            .ToList();

        var peerReports = await db.Reports.AsNoTracking()
            .Where(r => r.WorkspaceId == workspaceId && peerIds.Contains(r.Id))
            .ToDictionaryAsync(r => r.Id, ct);

        var entitiesMap = await db.Entities.AsNoTracking()
            .Where(e => e.WorkspaceId == workspaceId && entityIds.Contains(e.Id))
            .ToDictionaryAsync(e => e.Id, ct);

        var items = new List<EvidenceCandidateDto>();
        var graphNodes = new Dictionary<string, EvidenceGraphNodeDto>(StringComparer.Ordinal);
        var graphEdges = new List<EvidenceGraphEdgeDto>();

        var focalNodeId = $"report:{report.Id:N}";
        graphNodes[focalNodeId] = new EvidenceGraphNodeDto(
            focalNodeId,
            "report",
            $"Hồ sơ #{report.Id.ToString("N")[..6].ToUpperInvariant()}",
            true);

        foreach (var link in links)
        {
            var isLeft = link.LeftReportId == reportId;
            var peerReportId = isLeft ? link.RightReportId : link.LeftReportId;
            var currEntityId = isLeft ? link.LeftEntityId : link.RightEntityId;
            var peerEntityId = isLeft ? link.RightEntityId : link.LeftEntityId;

            if (!peerReports.TryGetValue(peerReportId, out var peerReport)) continue;
            if (!entitiesMap.TryGetValue(currEntityId, out var currEnt)) continue;
            if (!entitiesMap.TryGetValue(peerEntityId, out var peerEnt)) continue;

            var preview = peerReport.SourceTextRedacted.Length <= 130
                ? peerReport.SourceTextRedacted
                : peerReport.SourceTextRedacted[..130] + "…";

            items.Add(new EvidenceCandidateDto(
                link.Id,
                peerReportId,
                peerReport.CreatedAt,
                preview,
                link.EntityKind,
                link.DisplayMasked,
                link.Strength,
                currEnt.SourceSpanStart,
                currEnt.SourceSpanLength,
                peerEnt.SourceSpanStart,
                peerEnt.SourceSpanLength,
                link.State,
                link.ReviewReason,
                link.ReviewedAt));

            var identNodeId = $"ident:{link.EntityKind}:{link.EvidenceKey[..16]}";
            if (!graphNodes.ContainsKey(identNodeId))
            {
                graphNodes[identNodeId] = new EvidenceGraphNodeDto(
                    identNodeId,
                    "identifier",
                    link.DisplayMasked,
                    false);
            }

            var peerNodeId = $"report:{peerReportId:N}";
            if (!graphNodes.ContainsKey(peerNodeId))
            {
                graphNodes[peerNodeId] = new EvidenceGraphNodeDto(
                    peerNodeId,
                    "report",
                    $"Hồ sơ #{peerReportId.ToString("N")[..6].ToUpperInvariant()}",
                    false);
            }

            graphEdges.Add(new EvidenceGraphEdgeDto(
                link.Id,
                focalNodeId,
                identNodeId,
                link.State,
                link.EntityKind));
            graphEdges.Add(new EvidenceGraphEdgeDto(
                link.Id,
                identNodeId,
                peerNodeId,
                link.State,
                link.State));
        }

        return new ReportEvidenceResponse(
            report.Id,
            "Trùng định danh giả lập chỉ là bằng chứng hỗ trợ nghi vấn (suspected / shared_identifier), không chứng minh danh tính thủ phạm hoặc kết luận đường dây tội phạm.",
            items,
            graphNodes.Values.ToList(),
            graphEdges);
    }

    public async Task<EvidenceCandidateDto> ReviewEvidenceAsync(
        Guid evidenceId,
        ReviewEvidenceRequest request,
        CancellationToken ct)
    {
        sessionContext.EnsureAnalyst();
        var workspaceId = sessionContext.WorkspaceId;

        var decision = request.Decision?.Trim().ToLowerInvariant() ?? string.Empty;
        if (decision != DomainStates.EvidenceState.Accepted && decision != DomainStates.EvidenceState.Rejected)
        {
            throw new ApiProblemException(422, "INVALID_REVIEW_DECISION", "Quyết định review không hợp lệ", "Decision chỉ nhận 'accepted' hoặc 'rejected'.");
        }

        var rawReason = request.Reason?.Trim() ?? string.Empty;
        if (rawReason.Length < 5 || rawReason.Length > 1000)
        {
            throw new ApiProblemException(422, "REVIEW_REASON_REQUIRED", "Bắt buộc nhập lý do kiểm chứng", "Lý do review bằng chứng phải từ 5 đến 1000 ký tự để phục vụ kiểm toán.");
        }
        var reason = redactionService.SanitizeAuditReason(rawReason);

        var link = await db.EvidenceLinks
            .FirstOrDefaultAsync(l => l.WorkspaceId == workspaceId && l.Id == evidenceId, ct)
            ?? throw new ApiProblemException(404, "EVIDENCE_NOT_FOUND", "Không tìm thấy liên kết bằng chứng", "Bằng chứng không tồn tại trong workspace.");

        var now = DateTimeOffset.UtcNow;
        link.State = decision;
        link.ReviewReason = reason;
        link.ReviewedBy = sessionContext.SessionId;
        link.ReviewedAt = now;

        db.AuditEvents.Add(new AuditEventEntity
        {
            Id = Guid.NewGuid(),
            WorkspaceId = workspaceId,
            ActorSessionId = sessionContext.SessionId,
            ActorRole = sessionContext.Role,
            Action = $"evidence_{decision}",
            TargetType = "evidence_link",
            TargetId = link.Id,
            Reason = reason,
            CreatedAt = now
        });

        await db.SaveChangesAsync(ct);

        var peerReport = await db.Reports.AsNoTracking()
            .FirstAsync(r => r.WorkspaceId == workspaceId && r.Id == link.RightReportId, ct);
        var leftEnt = await db.Entities.AsNoTracking()
            .FirstAsync(e => e.WorkspaceId == workspaceId && e.Id == link.LeftEntityId, ct);
        var rightEnt = await db.Entities.AsNoTracking()
            .FirstAsync(e => e.WorkspaceId == workspaceId && e.Id == link.RightEntityId, ct);

        return new EvidenceCandidateDto(
            link.Id,
            link.RightReportId,
            peerReport.CreatedAt,
            peerReport.SourceTextRedacted.Length <= 130 ? peerReport.SourceTextRedacted : peerReport.SourceTextRedacted[..130] + "…",
            link.EntityKind,
            link.DisplayMasked,
            link.Strength,
            leftEnt.SourceSpanStart,
            leftEnt.SourceSpanLength,
            rightEnt.SourceSpanStart,
            rightEnt.SourceSpanLength,
            link.State,
            link.ReviewReason,
            link.ReviewedAt);
    }
}
