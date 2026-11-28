using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ScamGraph.Api.Infrastructure.Persistence;

public sealed class DesignTimeScamGraphDbContextFactory : IDesignTimeDbContextFactory<ScamGraphDbContext>
{
    public ScamGraphDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<ScamGraphDbContext>();
        builder.UseNpgsql(
            "Host=localhost;Port=5432;Database=scamgraph_design;Username=app;Password=design_only",
            npgsql => npgsql.UseVector());
        return new ScamGraphDbContext(builder.Options);
    }
}
