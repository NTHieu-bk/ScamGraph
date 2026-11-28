using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Pgvector;
using Pgvector.EntityFrameworkCore;
using ScamGraph.Api.Infrastructure.Persistence;

namespace ScamGraph.Api.Infrastructure.Ai;

public sealed record ReportVectorHit(
    Guid ReportId,
    Guid AnalysisId,
    double Similarity);

public sealed record PatternVectorHit(
    Guid PatternId,
    Guid VersionId,
    int VersionNo,
    string PatternCode,
    string Title,
    string ContentJson,
    double Similarity);

public sealed class VectorSearchService(ScamGraphDbContext db)
{
    public async Task<IReadOnlyList<ReportVectorHit>> SearchSimilarReportsAsync(
        Guid workspaceId,
        Guid excludeReportId,
        string embeddingModel,
        string descriptorVersion,
        float[] queryVector,
        int topK,
        double minimumSimilarity,
        CancellationToken ct)
    {
        var isPostgres = db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
        if (isPostgres)
        {
            var pgVec = new Vector(queryVector);
            var maxDistance = 1.0 - minimumSimilarity;

            var rows = await (
                from rv in db.ReportVectors.AsNoTracking()
                join r in db.Reports.AsNoTracking() on new { rv.WorkspaceId, Id = rv.ReportId } equals new { r.WorkspaceId, r.Id }
                where rv.WorkspaceId == workspaceId
                      && rv.IsLatestForReport
                      && rv.ReportId != excludeReportId
                      && rv.Model == embeddingModel
                      && rv.Dimension == queryVector.Length
                      && rv.DescriptorVersion == descriptorVersion
                      && r.Status == DomainStates.Report.Analyzed
                      && rv.Embedding!.CosineDistance(pgVec) <= maxDistance
                orderby rv.Embedding!.CosineDistance(pgVec) ascending, rv.CreatedAt descending, rv.ReportId ascending
                select new
                {
                    rv.ReportId,
                    rv.AnalysisId,
                    Distance = rv.Embedding!.CosineDistance(pgVec)
                }
            ).Take(topK).ToListAsync(ct);

            return rows
                .Select(x => new ReportVectorHit(x.ReportId, x.AnalysisId, Math.Clamp(1.0 - x.Distance, -1.0, 1.0)))
                .ToList();
        }

        // Documented exact cosine fallback for non-pgvector contingency (same filters & math)
        var candidates = await (
            from rv in db.ReportVectors.AsNoTracking()
            join r in db.Reports.AsNoTracking() on new { rv.WorkspaceId, Id = rv.ReportId } equals new { r.WorkspaceId, r.Id }
            where rv.WorkspaceId == workspaceId
                  && rv.IsLatestForReport
                  && rv.ReportId != excludeReportId
                  && rv.Model == embeddingModel
                  && rv.Dimension == queryVector.Length
                  && rv.DescriptorVersion == descriptorVersion
                  && r.Status == DomainStates.Report.Analyzed
            select new { rv.ReportId, rv.AnalysisId, rv.CreatedAt, rv.EmbeddingFallbackJson }
        ).ToListAsync(ct);

        return candidates
            .Select(c =>
            {
                var vec = JsonSerializer.Deserialize<float[]>(c.EmbeddingFallbackJson) ?? [];
                var sim = ComputeCosineSimilarity(queryVector, vec);
                return (Hit: new ReportVectorHit(c.ReportId, c.AnalysisId, sim), c.CreatedAt);
            })
            .Where(x => x.Hit.Similarity >= minimumSimilarity)
            .OrderByDescending(x => x.Hit.Similarity)
            .ThenByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Hit.ReportId)
            .Take(topK)
            .Select(x => x.Hit)
            .ToList();
    }

    public async Task<IReadOnlyList<PatternVectorHit>> SearchActiveApprovedPatternsAsync(
        Guid workspaceId,
        string embeddingModel,
        string descriptorVersion,
        float[] queryVector,
        int topK,
        double minimumSimilarity,
        CancellationToken ct)
    {
        var isPostgres = db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
        if (isPostgres)
        {
            var pgVec = new Vector(queryVector);
            var maxDistance = 1.0 - minimumSimilarity;

            var rows = await (
                from pv in db.PatternVectors.AsNoTracking()
                join v in db.PatternVersions.AsNoTracking() on new { pv.WorkspaceId, Id = pv.VersionId } equals new { v.WorkspaceId, v.Id }
                join c in db.PatternCards.AsNoTracking() on new { v.WorkspaceId, Id = v.PatternId } equals new { c.WorkspaceId, c.Id }
                where pv.WorkspaceId == workspaceId
                      && pv.Model == embeddingModel
                      && pv.Dimension == queryVector.Length
                      && pv.DescriptorVersion == descriptorVersion
                      && v.State == DomainStates.VersionState.Approved
                      && c.Status == DomainStates.CardStatus.Active
                      && c.ActiveVersionId == v.Id
                      && pv.Embedding!.CosineDistance(pgVec) <= maxDistance
                orderby pv.Embedding!.CosineDistance(pgVec) ascending, pv.CreatedAt descending, c.Id ascending
                select new
                {
                    c.Id,
                    VersionId = v.Id,
                    v.VersionNo,
                    c.Code,
                    c.Title,
                    v.ContentJson,
                    Distance = pv.Embedding!.CosineDistance(pgVec)
                }
            ).Take(topK).ToListAsync(ct);

            return rows
                .Select(x => new PatternVectorHit(
                    x.Id,
                    x.VersionId,
                    x.VersionNo,
                    x.Code,
                    x.Title,
                    x.ContentJson,
                    Math.Clamp(1.0 - x.Distance, -1.0, 1.0)))
                .ToList();
        }

        var fallbackRows = await (
            from pv in db.PatternVectors.AsNoTracking()
            join v in db.PatternVersions.AsNoTracking() on new { pv.WorkspaceId, Id = pv.VersionId } equals new { v.WorkspaceId, v.Id }
            join c in db.PatternCards.AsNoTracking() on new { v.WorkspaceId, Id = v.PatternId } equals new { c.WorkspaceId, c.Id }
            where pv.WorkspaceId == workspaceId
                  && pv.Model == embeddingModel
                  && pv.Dimension == queryVector.Length
                  && pv.DescriptorVersion == descriptorVersion
                  && v.State == DomainStates.VersionState.Approved
                  && c.Status == DomainStates.CardStatus.Active
                  && c.ActiveVersionId == v.Id
            select new
            {
                c.Id,
                VersionId = v.Id,
                v.VersionNo,
                c.Code,
                c.Title,
                v.ContentJson,
                pv.CreatedAt,
                pv.EmbeddingFallbackJson
            }
        ).ToListAsync(ct);

        return fallbackRows
            .Select(x =>
            {
                var vec = JsonSerializer.Deserialize<float[]>(x.EmbeddingFallbackJson) ?? [];
                var sim = ComputeCosineSimilarity(queryVector, vec);
                return (Hit: new PatternVectorHit(x.Id, x.VersionId, x.VersionNo, x.Code, x.Title, x.ContentJson, sim), x.CreatedAt);
            })
            .Where(x => x.Hit.Similarity >= minimumSimilarity)
            .OrderByDescending(x => x.Hit.Similarity)
            .ThenByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Hit.PatternId)
            .Take(topK)
            .Select(x => x.Hit)
            .ToList();
    }

    public static double ComputeCosineSimilarity(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        if (a.Length == 0 || a.Length != b.Length) return -1.0;
        double dot = 0, normA = 0, normB = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += (double)a[i] * b[i];
            normA += (double)a[i] * a[i];
            normB += (double)b[i] * b[i];
        }
        var denom = Math.Sqrt(normA) * Math.Sqrt(normB);
        if (denom < 1e-12) return 0.0;
        return Math.Clamp(dot / denom, -1.0, 1.0);
    }
}
