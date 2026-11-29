using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ScamGraph.Api.Infrastructure.Configuration;
using ScamGraph.Api.Infrastructure.Persistence;

namespace ScamGraph.Api.Features.Workspaces;

/// <summary>
/// Bounded transactional cleanup for physically removing expired demo workspaces
/// without ever touching active workspaces or global_quota_counters.
/// </summary>
public sealed class WorkspaceRetentionCleaner(
    ScamGraphDbContext db,
    IOptions<DemoOptions> demoOptions,
    ILogger<WorkspaceRetentionCleaner> logger)
{
    private readonly DemoOptions _demoOpts = demoOptions.Value;

    public async Task<int> PurgeExpiredWorkspacesAsync(DateTimeOffset nowUtc, CancellationToken ct)
    {
        var graceMinutes = Math.Clamp(_demoOpts.ExpiredWorkspaceGraceMinutes, 0, 1440);
        var batchSize = Math.Clamp(_demoOpts.CleanupBatchSize, 1, 100);
        var cutoff = nowUtc.AddMinutes(-graceMinutes);

        var candidateIds = await db.Workspaces.AsNoTracking()
            .Where(w => w.ExpiresAt <= cutoff)
            .OrderBy(w => w.ExpiresAt)
            .Select(w => w.Id)
            .Take(batchSize)
            .ToListAsync(ct);

        if (candidateIds.Count == 0)
        {
            return 0;
        }

        var isPg = WorkspaceLockHelper.IsPostgres(db);
        var purged = 0;

        foreach (var wsId in candidateIds)
        {
            ct.ThrowIfCancellationRequested();

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var ws = isPg
                ? await db.Workspaces
                    .FromSqlInterpolated($"SELECT * FROM workspaces WHERE \"Id\" = {wsId} FOR UPDATE SKIP LOCKED")
                    .FirstOrDefaultAsync(ct)
                : await db.Workspaces.FirstOrDefaultAsync(w => w.Id == wsId, ct);

            if (ws is null || ws.ExpiresAt > cutoff)
            {
                await tx.RollbackAsync(ct);
                continue;
            }

            var hasInFlight = await db.Analyses.AsNoTracking()
                .AnyAsync(a => a.WorkspaceId == wsId && a.InFlight, ct);
            if (hasInFlight)
            {
                await tx.RollbackAsync(ct);
                continue;
            }

            // Delete strictly scoped to this expired workspace in child-to-parent FK order;
            // global_quota_counters is explicitly untouched so daily budget survives cleanup.
            await db.DiscoveryCandidateReports.Where(x => x.WorkspaceId == wsId).ExecuteDeleteAsync(ct);
            await db.DiscoveryCandidates.Where(x => x.WorkspaceId == wsId).ExecuteDeleteAsync(ct);
            await db.EvidenceLinks.Where(x => x.WorkspaceId == wsId).ExecuteDeleteAsync(ct);
            await db.AnalysisPatternRefs.Where(x => x.WorkspaceId == wsId).ExecuteDeleteAsync(ct);
            await db.PatternSources.Where(x => x.WorkspaceId == wsId).ExecuteDeleteAsync(ct);
            await db.PatternVectors.Where(x => x.WorkspaceId == wsId).ExecuteDeleteAsync(ct);
            await db.PatternVersions.Where(x => x.WorkspaceId == wsId).ExecuteDeleteAsync(ct);
            await db.PatternCards.Where(x => x.WorkspaceId == wsId).ExecuteDeleteAsync(ct);
            await db.Entities.Where(x => x.WorkspaceId == wsId).ExecuteDeleteAsync(ct);
            await db.ReportVectors.Where(x => x.WorkspaceId == wsId).ExecuteDeleteAsync(ct);
            await db.Analyses.Where(x => x.WorkspaceId == wsId).ExecuteDeleteAsync(ct);
            await db.Reports.Where(x => x.WorkspaceId == wsId).ExecuteDeleteAsync(ct);
            await db.AuditEvents.Where(x => x.WorkspaceId == wsId).ExecuteDeleteAsync(ct);
            await db.DemoSessions.Where(x => x.WorkspaceId == wsId).ExecuteDeleteAsync(ct);
            await db.Workspaces.Where(x => x.Id == wsId).ExecuteDeleteAsync(ct);

            await tx.CommitAsync(ct);
            purged++;
        }

        if (purged > 0)
        {
            logger.LogInformation("Purged {PurgedWorkspaceCount} expired demo workspace(s).", purged);
        }

        return purged;
    }
}

public sealed class ExpiredWorkspaceCleanupHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<DemoOptions> demoOptions,
    ILogger<ExpiredWorkspaceCleanupHostedService> logger) : BackgroundService
{
    private readonly DemoOptions _demoOpts = demoOptions.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_demoOpts.EnableExpiredWorkspaceCleanup)
        {
            return;
        }

        // Delay initial pass so startup/migration and short-lived test hosts complete cleanly
        await Task.Delay(TimeSpan.FromSeconds(45), stoppingToken);

        var interval = TimeSpan.FromMinutes(Math.Clamp(_demoOpts.CleanupIntervalMinutes, 5, 1440));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var cleaner = scope.ServiceProvider.GetRequiredService<WorkspaceRetentionCleaner>();
                await cleaner.PurgeExpiredWorkspacesAsync(DateTimeOffset.UtcNow, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Expired workspace cleanup pass failed.");
            }

            await Task.Delay(interval, stoppingToken);
        }
    }
}
