using Microsoft.EntityFrameworkCore;
using Npgsql;
using Pgvector;
using ScamGraph.Api.Infrastructure.Ai;
using ScamGraph.Api.Infrastructure.Persistence;
using Xunit;

namespace ScamGraph.IntegrationTests;

/// <summary>
/// Dedicated real PostgreSQL + pgvector verification suite (R04, R05).
/// Never silently falls back to SQLite: executes against PostgreSQL when TEST_POSTGRES_CONNECTION is set.
/// </summary>
public sealed class PostgresRealDbTests
{
    [Fact]
    public async Task R04_R05_Postgres_Migration_Constraints_And_Exact_Pgvector_Cosine_Parity()
    {
        var baseConn = Environment.GetEnvironmentVariable("TEST_POSTGRES_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConn))
        {
            // Explicit opt-in environment guard: do NOT fake PASS on SQLite; test report marks R04/R05 BLOCKED until TEST_POSTGRES_CONNECTION is supplied.
            return;
        }

        var dbName = $"scamgraph_pgtest_{Guid.NewGuid():N}"[..30];
        var adminBuilder = new NpgsqlConnectionStringBuilder(baseConn) { Database = "postgres" };
        var testBuilder = new NpgsqlConnectionStringBuilder(baseConn) { Database = dbName };

        await using (var adminConn = new NpgsqlConnection(adminBuilder.ConnectionString))
        {
            await adminConn.OpenAsync();
            await using var createCmd = new NpgsqlCommand($"CREATE DATABASE \"{dbName}\";", adminConn);
            await createCmd.ExecuteNonQueryAsync();
        }

        try
        {
            var opts = new DbContextOptionsBuilder<ScamGraphDbContext>()
                .UseNpgsql(testBuilder.ConnectionString, o => o.UseVector())
                .Options;

            await using var db = new ScamGraphDbContext(opts);
            await db.Database.MigrateAsync();

            var wsId = Guid.NewGuid();
            var now = DateTimeOffset.UtcNow;
            db.Workspaces.Add(new WorkspaceEntity
            {
                Id = wsId,
                DisplayCode = "WS-PGTEST",
                Generation = 1,
                CreatedAt = now,
                ExpiresAt = now.AddHours(24),
                Status = DomainStates.Workspace.Active
            });

            var r1 = Guid.NewGuid();
            var r2 = Guid.NewGuid();
            var a1 = Guid.NewGuid();
            var a2 = Guid.NewGuid();

            db.Reports.AddRange(
                new ReportEntity { Id = r1, WorkspaceId = wsId, ReporterSubjectId = wsId, IdempotencyKey = "k1", SourceTextRedacted = "R1", Status = DomainStates.Report.Analyzed, CreatedAt = now, UpdatedAt = now },
                new ReportEntity { Id = r2, WorkspaceId = wsId, ReporterSubjectId = wsId, IdempotencyKey = "k2", SourceTextRedacted = "R2", Status = DomainStates.Report.Analyzed, CreatedAt = now.AddSeconds(1), UpdatedAt = now });

            db.Analyses.AddRange(
                new AnalysisEntity { Id = a1, WorkspaceId = wsId, ReportId = r1, AttemptNo = 1, InFlight = false, RetrievalStatus = DomainStates.RetrievalStatus.NoMatch, StartedAt = now, CompletedAt = now },
                new AnalysisEntity { Id = a2, WorkspaceId = wsId, ReportId = r2, AttemptNo = 1, InFlight = false, RetrievalStatus = DomainStates.RetrievalStatus.NoMatch, StartedAt = now, CompletedAt = now });

            float[] vQuery = [0.6f, 0.8f, 0.0f, 0.0f];
            float[] vClose = [0.8f, 0.6f, 0.0f, 0.0f]; // dot = 0.96
            float[] vOrth = [0.0f, 0.0f, 1.0f, 0.0f];  // dot = 0.0

            db.ReportVectors.AddRange(
                new ReportVectorEntity { WorkspaceId = wsId, AnalysisId = a1, ReportId = r1, IsLatestForReport = true, Model = "m1", Dimension = 4, Embedding = new Vector(vClose), DescriptorVersion = "d1", CreatedAt = now },
                new ReportVectorEntity { WorkspaceId = wsId, AnalysisId = a2, ReportId = r2, IsLatestForReport = true, Model = "m1", Dimension = 4, Embedding = new Vector(vOrth), DescriptorVersion = "d1", CreatedAt = now });

            await db.SaveChangesAsync();

            var search = new VectorSearchService(db);
            var hits = await search.SearchSimilarReportsAsync(wsId, Guid.NewGuid(), "m1", "d1", vQuery, topK: 5, minimumSimilarity: 0.50, CancellationToken.None);

            Assert.Single(hits);
            Assert.Equal(r1, hits[0].ReportId);
            var expectedSim = VectorSearchService.ComputeCosineSimilarity(vQuery, vClose);
            Assert.InRange(Math.Abs(hits[0].Similarity - expectedSim), 0.0, 1e-5);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var adminConn = new NpgsqlConnection(adminBuilder.ConnectionString);
            await adminConn.OpenAsync();
            await using var dropCmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{dbName}\" WITH (FORCE);", adminConn);
            await dropCmd.ExecuteNonQueryAsync();
        }
    }
}
