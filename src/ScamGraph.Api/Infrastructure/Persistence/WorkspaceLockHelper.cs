using Microsoft.EntityFrameworkCore;
using ScamGraph.Api.Infrastructure.Security;

namespace ScamGraph.Api.Infrastructure.Persistence;

/// <summary>
/// Shared short-transaction workspace row locking helper (IMPLEMENT_V5.md §8.7).
/// Consistent lock order across all write paths:
/// workspaces -> discovery_candidates -> pattern_cards/pattern_versions -> reports/analyses.
/// Never hold database row locks across outbound AI provider requests.
/// </summary>
internal static class WorkspaceLockHelper
{
    public static bool IsPostgres(ScamGraphDbContext db) =>
        db.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;

    public static async Task<WorkspaceEntity> LockActiveWorkspaceAsync(
        ScamGraphDbContext db,
        Guid workspaceId,
        int? expectedGeneration,
        CancellationToken ct,
        string? resetTitle = null,
        string? resetDetail = null)
    {
        var isPg = IsPostgres(db);
        var ws = isPg
            ? await db.Workspaces
                .FromSqlInterpolated($"SELECT * FROM workspaces WHERE \"Id\" = {workspaceId} FOR UPDATE")
                .FirstOrDefaultAsync(ct)
            : await db.Workspaces.FirstOrDefaultAsync(w => w.Id == workspaceId, ct);

        if (ws is null ||
            ws.Status != DomainStates.Workspace.Active ||
            (expectedGeneration.HasValue && ws.Generation != expectedGeneration.Value))
        {
            throw new ApiProblemException(
                StatusCodes.Status409Conflict,
                "WORKSPACE_GENERATION_CHANGED",
                resetTitle ?? "Workspace đã được đặt lại trong khi đang xử lý",
                resetDetail ?? "Thao tác từ thế hệ workspace cũ bị hủy để bảo toàn tính cô lập dữ liệu.");
        }

        return ws;
    }
}
