using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ScamGraph.Api.Infrastructure.Persistence;

public sealed class ScamGraphDbContext(DbContextOptions<ScamGraphDbContext> options) : DbContext(options)
{
    public DbSet<WorkspaceEntity> Workspaces => Set<WorkspaceEntity>();
    public DbSet<DemoSessionEntity> DemoSessions => Set<DemoSessionEntity>();
    public DbSet<ReportEntity> Reports => Set<ReportEntity>();
    public DbSet<AnalysisEntity> Analyses => Set<AnalysisEntity>();
    public DbSet<ReportVectorEntity> ReportVectors => Set<ReportVectorEntity>();
    public DbSet<ExtractedEntityRecord> Entities => Set<ExtractedEntityRecord>();
    public DbSet<EvidenceLinkEntity> EvidenceLinks => Set<EvidenceLinkEntity>();
    public DbSet<PatternCardEntity> PatternCards => Set<PatternCardEntity>();
    public DbSet<PatternVersionEntity> PatternVersions => Set<PatternVersionEntity>();
    public DbSet<PatternSourceEntity> PatternSources => Set<PatternSourceEntity>();
    public DbSet<PatternVectorEntity> PatternVectors => Set<PatternVectorEntity>();
    public DbSet<AnalysisPatternRefEntity> AnalysisPatternRefs => Set<AnalysisPatternRefEntity>();
    public DbSet<AuditEventEntity> AuditEvents => Set<AuditEventEntity>();
    public DbSet<GlobalQuotaCounterEntity> GlobalQuotaCounters => Set<GlobalQuotaCounterEntity>();
    public DbSet<DiscoveryCandidateEntity> DiscoveryCandidates => Set<DiscoveryCandidateEntity>();
    public DbSet<DiscoveryCandidateReportEntity> DiscoveryCandidateReports => Set<DiscoveryCandidateReportEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var isPostgres = Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
        if (isPostgres)
        {
            modelBuilder.HasPostgresExtension("vector");
        }

        modelBuilder.Entity<WorkspaceEntity>(b =>
        {
            b.ToTable("workspaces");
            b.HasKey(x => x.Id);
            b.Property(x => x.DisplayCode).HasMaxLength(32).IsRequired();
            b.Property(x => x.Status).HasMaxLength(24).IsRequired();
            b.HasIndex(x => x.DisplayCode);
        });

        modelBuilder.Entity<DemoSessionEntity>(b =>
        {
            b.ToTable("demo_sessions");
            b.HasKey(x => x.Id);
            b.Property(x => x.Role).HasMaxLength(24).IsRequired();
            b.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
            b.Property(x => x.CsrfTokenHash).HasMaxLength(128).IsRequired();
            b.HasIndex(x => x.TokenHash).IsUnique();
            b.HasIndex(x => new { x.WorkspaceId, x.ReporterSubjectId });
            b.HasOne<WorkspaceEntity>()
                .WithMany()
                .HasForeignKey(x => x.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ReportEntity>(b =>
        {
            b.ToTable("reports");
            b.HasKey(x => x.Id);
            b.HasAlternateKey(x => new { x.WorkspaceId, x.Id });
            b.Property(x => x.IdempotencyKey).HasMaxLength(128).IsRequired();
            b.Property(x => x.SourceTextRedacted).HasMaxLength(5000).IsRequired();
            b.Property(x => x.ContentFingerprint).HasMaxLength(64);
            b.Property(x => x.RedactionSummaryJson).HasMaxLength(1000).IsRequired();
            b.Property(x => x.Status).HasMaxLength(24).IsRequired();
            b.HasIndex(x => new { x.WorkspaceId, x.ReporterSubjectId, x.IdempotencyKey }).IsUnique();
            b.HasIndex(x => new { x.WorkspaceId, x.Status, x.CreatedAt });
            b.HasOne<WorkspaceEntity>()
                .WithMany()
                .HasForeignKey(x => x.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AnalysisEntity>(b =>
        {
            b.ToTable("analyses");
            b.HasKey(x => x.Id);
            b.HasAlternateKey(x => new { x.WorkspaceId, x.Id });
            b.Property(x => x.SchemaVersion).HasMaxLength(16).IsRequired();
            b.Property(x => x.RiskLevel).HasMaxLength(32);
            b.Property(x => x.LlmModel).HasMaxLength(128);
            b.Property(x => x.EmbeddingModel).HasMaxLength(128);
            b.Property(x => x.PromptVersion).HasMaxLength(32).IsRequired();
            b.Property(x => x.ErrorCode).HasMaxLength(64);
            b.Property(x => x.ErrorMessage).HasMaxLength(512);
            b.Property(x => x.RetrievalStatus).HasMaxLength(32).IsRequired();
            b.HasIndex(x => new { x.WorkspaceId, x.ReportId, x.AttemptNo }).IsUnique();
            b.HasIndex(x => new { x.WorkspaceId, x.ReportId })
                .IsUnique()
                .HasFilter(isPostgres ? "\"InFlight\" = TRUE" : "\"InFlight\" = 1");
            b.HasOne<ReportEntity>()
                .WithMany()
                .HasForeignKey(x => new { x.WorkspaceId, x.ReportId })
                .HasPrincipalKey(r => new { r.WorkspaceId, r.Id })
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ReportVectorEntity>(b =>
        {
            b.ToTable("report_vectors");
            b.HasKey(x => new { x.WorkspaceId, x.AnalysisId });
            b.Property(x => x.Model).HasMaxLength(128).IsRequired();
            b.Property(x => x.DescriptorVersion).HasMaxLength(32).IsRequired();
            if (isPostgres)
            {
                b.Property(x => x.Embedding).HasColumnType("vector");
            }
            else
            {
                b.Ignore(x => x.Embedding);
            }
            b.HasIndex(x => new { x.WorkspaceId, x.IsLatestForReport, x.Model, x.DescriptorVersion });
            b.HasOne<AnalysisEntity>()
                .WithOne()
                .HasForeignKey<ReportVectorEntity>(x => new { x.WorkspaceId, x.AnalysisId })
                .HasPrincipalKey<AnalysisEntity>(a => new { a.WorkspaceId, a.Id })
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ExtractedEntityRecord>(b =>
        {
            b.ToTable("entities");
            b.HasKey(x => x.Id);
            b.HasAlternateKey(x => new { x.WorkspaceId, x.Id });
            b.Property(x => x.Kind).HasMaxLength(32).IsRequired();
            b.Property(x => x.DisplayMasked).HasMaxLength(128).IsRequired();
            b.Property(x => x.NormalizedKeyHmac).HasMaxLength(128).IsRequired();
            b.HasIndex(x => new { x.WorkspaceId, x.Kind, x.NormalizedKeyHmac, x.IsGenericExcluded });
            b.HasOne<AnalysisEntity>()
                .WithMany()
                .HasForeignKey(x => new { x.WorkspaceId, x.AnalysisId })
                .HasPrincipalKey(a => new { a.WorkspaceId, a.Id })
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<EvidenceLinkEntity>(b =>
        {
            b.ToTable("evidence_links", t =>
            {
                t.HasCheckConstraint("CK_evidence_links_distinct_reports", "\"LeftReportId\" <> \"RightReportId\"");
            });
            b.HasKey(x => x.Id);
            b.Property(x => x.EntityKind).HasMaxLength(32).IsRequired();
            b.Property(x => x.EvidenceKey).HasMaxLength(128).IsRequired();
            b.Property(x => x.DisplayMasked).HasMaxLength(128).IsRequired();
            b.Property(x => x.Strength).HasMaxLength(32).IsRequired();
            b.Property(x => x.State).HasMaxLength(24).IsRequired();
            b.Property(x => x.ReviewReason).HasMaxLength(1000);
            b.HasIndex(x => new { x.WorkspaceId, x.LeftReportId, x.RightReportId, x.EntityKind, x.EvidenceKey }).IsUnique();
            b.HasOne<ReportEntity>()
                .WithMany()
                .HasForeignKey(x => new { x.WorkspaceId, x.LeftReportId })
                .HasPrincipalKey(r => new { r.WorkspaceId, r.Id })
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne<ReportEntity>()
                .WithMany()
                .HasForeignKey(x => new { x.WorkspaceId, x.RightReportId })
                .HasPrincipalKey(r => new { r.WorkspaceId, r.Id })
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ExtractedEntityRecord>()
                .WithMany()
                .HasForeignKey(x => new { x.WorkspaceId, x.LeftEntityId })
                .HasPrincipalKey(e => new { e.WorkspaceId, e.Id })
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ExtractedEntityRecord>()
                .WithMany()
                .HasForeignKey(x => new { x.WorkspaceId, x.RightEntityId })
                .HasPrincipalKey(e => new { e.WorkspaceId, e.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PatternCardEntity>(b =>
        {
            b.ToTable("pattern_cards");
            b.HasKey(x => x.Id);
            b.HasAlternateKey(x => new { x.WorkspaceId, x.Id });
            b.Property(x => x.Code).HasMaxLength(32).IsRequired();
            b.Property(x => x.Title).HasMaxLength(200).IsRequired();
            b.Property(x => x.Status).HasMaxLength(24).IsRequired();
            b.HasIndex(x => new { x.WorkspaceId, x.Code }).IsUnique();
            b.HasIndex(x => new { x.WorkspaceId, x.Status });
            b.HasOne<WorkspaceEntity>()
                .WithMany()
                .HasForeignKey(x => x.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PatternVersionEntity>(b =>
        {
            b.ToTable("pattern_versions");
            b.HasKey(x => x.Id);
            b.HasAlternateKey(x => new { x.WorkspaceId, x.Id });
            b.Property(x => x.State).HasMaxLength(24).IsRequired();
            b.Property(x => x.RevisionToken).HasMaxLength(64).IsRequired().IsConcurrencyToken();
            b.Property(x => x.ReviewReason).HasMaxLength(1000);
            b.Property(x => x.RejectionReason).HasMaxLength(1000);
            b.Property(x => x.RevocationReason).HasMaxLength(1000);
            b.HasIndex(x => new { x.WorkspaceId, x.PatternId, x.VersionNo }).IsUnique();
            b.HasIndex(x => new { x.WorkspaceId, x.PatternId })
                .IsUnique()
                .HasFilter($"\"State\" = '{DomainStates.VersionState.Approved}'");
            b.HasOne<PatternCardEntity>()
                .WithMany()
                .HasForeignKey(x => new { x.WorkspaceId, x.PatternId })
                .HasPrincipalKey(p => new { p.WorkspaceId, p.Id })
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PatternSourceEntity>(b =>
        {
            b.ToTable("pattern_sources");
            b.HasKey(x => x.Id);
            b.Property(x => x.SourceNote).HasMaxLength(500).IsRequired();
            b.HasIndex(x => new { x.WorkspaceId, x.VersionId, x.ReportId }).IsUnique();
            b.HasOne<PatternVersionEntity>()
                .WithMany()
                .HasForeignKey(x => new { x.WorkspaceId, x.VersionId })
                .HasPrincipalKey(v => new { v.WorkspaceId, v.Id })
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne<ReportEntity>()
                .WithMany()
                .HasForeignKey(x => new { x.WorkspaceId, x.ReportId })
                .HasPrincipalKey(r => new { r.WorkspaceId, r.Id })
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne<AnalysisEntity>()
                .WithMany()
                .HasForeignKey(x => new { x.WorkspaceId, x.AnalysisId })
                .HasPrincipalKey(a => new { a.WorkspaceId, a.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PatternVectorEntity>(b =>
        {
            b.ToTable("pattern_vectors");
            b.HasKey(x => new { x.WorkspaceId, x.VersionId });
            b.Property(x => x.Model).HasMaxLength(128).IsRequired();
            b.Property(x => x.DescriptorVersion).HasMaxLength(32).IsRequired();
            if (isPostgres)
            {
                b.Property(x => x.Embedding).HasColumnType("vector");
            }
            else
            {
                b.Ignore(x => x.Embedding);
            }
            b.HasIndex(x => new { x.WorkspaceId, x.Model, x.DescriptorVersion });
            b.HasOne<PatternVersionEntity>()
                .WithOne()
                .HasForeignKey<PatternVectorEntity>(x => new { x.WorkspaceId, x.VersionId })
                .HasPrincipalKey<PatternVersionEntity>(v => new { v.WorkspaceId, v.Id })
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AnalysisPatternRefEntity>(b =>
        {
            b.ToTable("analysis_pattern_refs");
            b.HasKey(x => x.Id);
            b.HasIndex(x => new { x.WorkspaceId, x.AnalysisId, x.VersionId }).IsUnique();
            b.HasOne<AnalysisEntity>()
                .WithMany()
                .HasForeignKey(x => new { x.WorkspaceId, x.AnalysisId })
                .HasPrincipalKey(a => new { a.WorkspaceId, a.Id })
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AuditEventEntity>(b =>
        {
            b.ToTable("audit_events");
            b.HasKey(x => x.Id);
            b.Property(x => x.ActorRole).HasMaxLength(24).IsRequired();
            b.Property(x => x.Action).HasMaxLength(64).IsRequired();
            b.Property(x => x.TargetType).HasMaxLength(32).IsRequired();
            b.Property(x => x.Reason).HasMaxLength(1000);
            b.HasIndex(x => new { x.WorkspaceId, x.TargetType, x.TargetId, x.CreatedAt });
        });

        modelBuilder.Entity<GlobalQuotaCounterEntity>(b =>
        {
            b.ToTable("global_quota_counters");
            b.HasKey(x => x.QuotaDay);
            b.Property(x => x.QuotaDay).HasMaxLength(16).IsRequired();
        });

        modelBuilder.Entity<DiscoveryCandidateEntity>(b =>
        {
            b.ToTable("discovery_candidates", t =>
            {
                t.HasCheckConstraint(
                    "CK_discovery_candidates_best_pair",
                    "(\"BestPatternId\" IS NULL AND \"BestPatternVersionId\" IS NULL) OR (\"BestPatternId\" IS NOT NULL AND \"BestPatternVersionId\" IS NOT NULL)");
                t.HasCheckConstraint(
                    "CK_discovery_candidates_draft_pair",
                    "(\"DraftPatternId\" IS NULL AND \"DraftVersionId\" IS NULL) OR (\"DraftPatternId\" IS NOT NULL AND \"DraftVersionId\" IS NOT NULL)");
            });
            b.HasKey(x => x.Id);
            b.HasAlternateKey(x => new { x.WorkspaceId, x.Id });
            b.Property(x => x.Fingerprint).HasMaxLength(64).IsRequired();
            b.Property(x => x.Status).HasMaxLength(24).IsRequired();
            b.Property(x => x.RevisionToken).HasMaxLength(128).IsRequired().IsConcurrencyToken();
            b.Property(x => x.Summary).HasMaxLength(1000).IsRequired();
            b.Property(x => x.CoverageStatus).HasMaxLength(32).IsRequired();
            b.Property(x => x.Model).HasMaxLength(128).IsRequired();
            b.Property(x => x.DescriptorVersion).HasMaxLength(32).IsRequired();
            b.Property(x => x.AlgorithmVersion).HasMaxLength(32).IsRequired();
            b.Property(x => x.ConfigSnapshotJson).HasMaxLength(2000).IsRequired();
            b.Property(x => x.ActiveVersionsSnapshotJson).HasMaxLength(4000).IsRequired();
            b.Property(x => x.ReviewReason).HasMaxLength(1000);

            b.HasIndex(x => new { x.WorkspaceId, x.WorkspaceGeneration, x.Fingerprint }).IsUnique();
            b.HasIndex(x => new { x.WorkspaceId, x.Status, x.CreatedAt });
            b.HasIndex(x => new { x.WorkspaceId, x.DraftVersionId })
                .IsUnique()
                .HasFilter("\"DraftVersionId\" IS NOT NULL");

            b.HasOne<WorkspaceEntity>()
                .WithMany()
                .HasForeignKey(x => x.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne<ReportEntity>()
                .WithMany()
                .HasForeignKey(x => new { x.WorkspaceId, x.RepresentativeReportId })
                .HasPrincipalKey(r => new { r.WorkspaceId, r.Id })
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PatternCardEntity>()
                .WithMany()
                .HasForeignKey(x => new { x.WorkspaceId, x.BestPatternId })
                .HasPrincipalKey(p => new { p.WorkspaceId, p.Id })
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PatternVersionEntity>()
                .WithMany()
                .HasForeignKey(x => new { x.WorkspaceId, x.BestPatternVersionId })
                .HasPrincipalKey(v => new { v.WorkspaceId, v.Id })
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PatternCardEntity>()
                .WithMany()
                .HasForeignKey(x => new { x.WorkspaceId, x.DraftPatternId })
                .HasPrincipalKey(p => new { p.WorkspaceId, p.Id })
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PatternVersionEntity>()
                .WithMany()
                .HasForeignKey(x => new { x.WorkspaceId, x.DraftVersionId })
                .HasPrincipalKey(v => new { v.WorkspaceId, v.Id })
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DiscoveryCandidateReportEntity>(b =>
        {
            b.ToTable("discovery_candidate_reports");
            b.HasKey(x => new { x.WorkspaceId, x.CandidateId, x.ReportId });
            b.HasOne<DiscoveryCandidateEntity>()
                .WithMany()
                .HasForeignKey(x => new { x.WorkspaceId, x.CandidateId })
                .HasPrincipalKey(c => new { c.WorkspaceId, c.Id })
                .OnDelete(DeleteBehavior.Cascade);
            b.HasOne<ReportEntity>()
                .WithMany()
                .HasForeignKey(x => new { x.WorkspaceId, x.ReportId })
                .HasPrincipalKey(r => new { r.WorkspaceId, r.Id })
                .OnDelete(DeleteBehavior.Restrict);
            b.HasOne<AnalysisEntity>()
                .WithMany()
                .HasForeignKey(x => new { x.WorkspaceId, x.AnalysisId })
                .HasPrincipalKey(a => new { a.WorkspaceId, a.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        if (!isPostgres)
        {
            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                var dtoProps = entityType.ClrType.GetProperties()
                    .Where(p => p.PropertyType == typeof(DateTimeOffset) || p.PropertyType == typeof(DateTimeOffset?));
                foreach (var prop in dtoProps)
                {
                    modelBuilder.Entity(entityType.Name).Property(prop.Name)
                        .HasConversion(new DateTimeOffsetToBinaryConverter());
                }
            }
        }
    }
}
