using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Pgvector;

#nullable disable

namespace ScamGraph.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialPostgresSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:vector", ",,");

            migrationBuilder.CreateTable(
                name: "audit_events",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorSessionId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActorRole = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Action = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    TargetType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    TargetId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    MetadataJson = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_events", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "global_quota_counters",
                columns: table => new
                {
                    QuotaDay = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RequestsUsed = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_global_quota_counters", x => x.QuotaDay);
                });

            migrationBuilder.CreateTable(
                name: "workspaces",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DisplayCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Generation = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_workspaces", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "demo_sessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReporterSubjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    Role = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    AllowAnalystSwitch = table.Column<bool>(type: "boolean", nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CsrfTokenHash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_demo_sessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_demo_sessions_workspaces_WorkspaceId",
                        column: x => x.WorkspaceId,
                        principalTable: "workspaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "pattern_cards",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ActiveVersionId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pattern_cards", x => x.Id);
                    table.UniqueConstraint("AK_pattern_cards_WorkspaceId_Id", x => new { x.WorkspaceId, x.Id });
                    table.ForeignKey(
                        name: "FK_pattern_cards_workspaces_WorkspaceId",
                        column: x => x.WorkspaceId,
                        principalTable: "workspaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "reports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReporterSubjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    SourceTextRedacted = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                    RedactionSummaryJson = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reports", x => x.Id);
                    table.UniqueConstraint("AK_reports_WorkspaceId_Id", x => new { x.WorkspaceId, x.Id });
                    table.ForeignKey(
                        name: "FK_reports_workspaces_WorkspaceId",
                        column: x => x.WorkspaceId,
                        principalTable: "workspaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "pattern_versions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatternId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionNo = table.Column<int>(type: "integer", nullable: false),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    RevisionToken = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ReviewConfirmed = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RejectionReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevocationReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pattern_versions", x => x.Id);
                    table.UniqueConstraint("AK_pattern_versions_WorkspaceId_Id", x => new { x.WorkspaceId, x.Id });
                    table.ForeignKey(
                        name: "FK_pattern_versions_pattern_cards_WorkspaceId_PatternId",
                        columns: x => new { x.WorkspaceId, x.PatternId },
                        principalTable: "pattern_cards",
                        principalColumns: new[] { "WorkspaceId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "analyses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    AttemptNo = table.Column<int>(type: "integer", nullable: false),
                    InFlight = table.Column<bool>(type: "boolean", nullable: false),
                    SchemaVersion = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ExtractionJson = table.Column<string>(type: "text", nullable: true),
                    DescriptorText = table.Column<string>(type: "text", nullable: true),
                    RiskLevel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    AssessmentJson = table.Column<string>(type: "text", nullable: true),
                    LlmModel = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    EmbeddingModel = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    PromptVersion = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ErrorCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ErrorMessage = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    RetrievalStatus = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PromptTokens = table.Column<int>(type: "integer", nullable: true),
                    CompletionTokens = table.Column<int>(type: "integer", nullable: true),
                    DurationMs = table.Column<long>(type: "bigint", nullable: true),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_analyses", x => x.Id);
                    table.UniqueConstraint("AK_analyses_WorkspaceId_Id", x => new { x.WorkspaceId, x.Id });
                    table.ForeignKey(
                        name: "FK_analyses_reports_WorkspaceId_ReportId",
                        columns: x => new { x.WorkspaceId, x.ReportId },
                        principalTable: "reports",
                        principalColumns: new[] { "WorkspaceId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "pattern_vectors",
                columns: table => new
                {
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatternId = table.Column<Guid>(type: "uuid", nullable: false),
                    Model = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Dimension = table.Column<int>(type: "integer", nullable: false),
                    Embedding = table.Column<Vector>(type: "vector", nullable: true),
                    EmbeddingFallbackJson = table.Column<string>(type: "text", nullable: false),
                    DescriptorVersion = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pattern_vectors", x => new { x.WorkspaceId, x.VersionId });
                    table.ForeignKey(
                        name: "FK_pattern_vectors_pattern_versions_WorkspaceId_VersionId",
                        columns: x => new { x.WorkspaceId, x.VersionId },
                        principalTable: "pattern_versions",
                        principalColumns: new[] { "WorkspaceId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "analysis_pattern_refs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    AnalysisId = table.Column<Guid>(type: "uuid", nullable: false),
                    PatternId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionNo = table.Column<int>(type: "integer", nullable: false),
                    Rank = table.Column<int>(type: "integer", nullable: false),
                    Similarity = table.Column<double>(type: "double precision", nullable: false),
                    Cited = table.Column<bool>(type: "boolean", nullable: false),
                    SnapshotJson = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_analysis_pattern_refs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_analysis_pattern_refs_analyses_WorkspaceId_AnalysisId",
                        columns: x => new { x.WorkspaceId, x.AnalysisId },
                        principalTable: "analyses",
                        principalColumns: new[] { "WorkspaceId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "entities",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    AnalysisId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DisplayMasked = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    NormalizedKeyHmac = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    SourceSpanStart = table.Column<int>(type: "integer", nullable: false),
                    SourceSpanLength = table.Column<int>(type: "integer", nullable: false),
                    Verified = table.Column<bool>(type: "boolean", nullable: false),
                    IsGenericExcluded = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_entities", x => x.Id);
                    table.UniqueConstraint("AK_entities_WorkspaceId_Id", x => new { x.WorkspaceId, x.Id });
                    table.ForeignKey(
                        name: "FK_entities_analyses_WorkspaceId_AnalysisId",
                        columns: x => new { x.WorkspaceId, x.AnalysisId },
                        principalTable: "analyses",
                        principalColumns: new[] { "WorkspaceId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "pattern_sources",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    AnalysisId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pattern_sources", x => x.Id);
                    table.ForeignKey(
                        name: "FK_pattern_sources_analyses_WorkspaceId_AnalysisId",
                        columns: x => new { x.WorkspaceId, x.AnalysisId },
                        principalTable: "analyses",
                        principalColumns: new[] { "WorkspaceId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pattern_sources_pattern_versions_WorkspaceId_VersionId",
                        columns: x => new { x.WorkspaceId, x.VersionId },
                        principalTable: "pattern_versions",
                        principalColumns: new[] { "WorkspaceId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_pattern_sources_reports_WorkspaceId_ReportId",
                        columns: x => new { x.WorkspaceId, x.ReportId },
                        principalTable: "reports",
                        principalColumns: new[] { "WorkspaceId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "report_vectors",
                columns: table => new
                {
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    AnalysisId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    IsLatestForReport = table.Column<bool>(type: "boolean", nullable: false),
                    Model = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Dimension = table.Column<int>(type: "integer", nullable: false),
                    Embedding = table.Column<Vector>(type: "vector", nullable: true),
                    EmbeddingFallbackJson = table.Column<string>(type: "text", nullable: false),
                    DescriptorVersion = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_report_vectors", x => new { x.WorkspaceId, x.AnalysisId });
                    table.ForeignKey(
                        name: "FK_report_vectors_analyses_WorkspaceId_AnalysisId",
                        columns: x => new { x.WorkspaceId, x.AnalysisId },
                        principalTable: "analyses",
                        principalColumns: new[] { "WorkspaceId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "evidence_links",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    LeftReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    RightReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntityKind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    EvidenceKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    DisplayMasked = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Strength = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    LeftEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    RightEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ReviewReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ReviewedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_evidence_links", x => x.Id);
                    table.CheckConstraint("CK_evidence_links_distinct_reports", "\"LeftReportId\" <> \"RightReportId\"");
                    table.ForeignKey(
                        name: "FK_evidence_links_entities_WorkspaceId_LeftEntityId",
                        columns: x => new { x.WorkspaceId, x.LeftEntityId },
                        principalTable: "entities",
                        principalColumns: new[] { "WorkspaceId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_evidence_links_entities_WorkspaceId_RightEntityId",
                        columns: x => new { x.WorkspaceId, x.RightEntityId },
                        principalTable: "entities",
                        principalColumns: new[] { "WorkspaceId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_evidence_links_reports_WorkspaceId_LeftReportId",
                        columns: x => new { x.WorkspaceId, x.LeftReportId },
                        principalTable: "reports",
                        principalColumns: new[] { "WorkspaceId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_evidence_links_reports_WorkspaceId_RightReportId",
                        columns: x => new { x.WorkspaceId, x.RightReportId },
                        principalTable: "reports",
                        principalColumns: new[] { "WorkspaceId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_analyses_WorkspaceId_ReportId",
                table: "analyses",
                columns: new[] { "WorkspaceId", "ReportId" },
                unique: true,
                filter: "\"InFlight\" = TRUE");

            migrationBuilder.CreateIndex(
                name: "IX_analyses_WorkspaceId_ReportId_AttemptNo",
                table: "analyses",
                columns: new[] { "WorkspaceId", "ReportId", "AttemptNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_analysis_pattern_refs_WorkspaceId_AnalysisId_VersionId",
                table: "analysis_pattern_refs",
                columns: new[] { "WorkspaceId", "AnalysisId", "VersionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_audit_events_WorkspaceId_TargetType_TargetId_CreatedAt",
                table: "audit_events",
                columns: new[] { "WorkspaceId", "TargetType", "TargetId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_demo_sessions_TokenHash",
                table: "demo_sessions",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_demo_sessions_WorkspaceId_ReporterSubjectId",
                table: "demo_sessions",
                columns: new[] { "WorkspaceId", "ReporterSubjectId" });

            migrationBuilder.CreateIndex(
                name: "IX_entities_WorkspaceId_AnalysisId",
                table: "entities",
                columns: new[] { "WorkspaceId", "AnalysisId" });

            migrationBuilder.CreateIndex(
                name: "IX_entities_WorkspaceId_Kind_NormalizedKeyHmac_IsGenericExclud~",
                table: "entities",
                columns: new[] { "WorkspaceId", "Kind", "NormalizedKeyHmac", "IsGenericExcluded" });

            migrationBuilder.CreateIndex(
                name: "IX_evidence_links_WorkspaceId_LeftEntityId",
                table: "evidence_links",
                columns: new[] { "WorkspaceId", "LeftEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_evidence_links_WorkspaceId_LeftReportId_RightReportId_Entit~",
                table: "evidence_links",
                columns: new[] { "WorkspaceId", "LeftReportId", "RightReportId", "EntityKind", "EvidenceKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_evidence_links_WorkspaceId_RightEntityId",
                table: "evidence_links",
                columns: new[] { "WorkspaceId", "RightEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_evidence_links_WorkspaceId_RightReportId",
                table: "evidence_links",
                columns: new[] { "WorkspaceId", "RightReportId" });

            migrationBuilder.CreateIndex(
                name: "IX_pattern_cards_WorkspaceId_Code",
                table: "pattern_cards",
                columns: new[] { "WorkspaceId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_pattern_cards_WorkspaceId_Status",
                table: "pattern_cards",
                columns: new[] { "WorkspaceId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_pattern_sources_WorkspaceId_AnalysisId",
                table: "pattern_sources",
                columns: new[] { "WorkspaceId", "AnalysisId" });

            migrationBuilder.CreateIndex(
                name: "IX_pattern_sources_WorkspaceId_ReportId",
                table: "pattern_sources",
                columns: new[] { "WorkspaceId", "ReportId" });

            migrationBuilder.CreateIndex(
                name: "IX_pattern_sources_WorkspaceId_VersionId_ReportId",
                table: "pattern_sources",
                columns: new[] { "WorkspaceId", "VersionId", "ReportId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_pattern_vectors_WorkspaceId_Model_DescriptorVersion",
                table: "pattern_vectors",
                columns: new[] { "WorkspaceId", "Model", "DescriptorVersion" });

            migrationBuilder.CreateIndex(
                name: "IX_pattern_versions_WorkspaceId_PatternId",
                table: "pattern_versions",
                columns: new[] { "WorkspaceId", "PatternId" },
                unique: true,
                filter: "\"State\" = 'approved'");

            migrationBuilder.CreateIndex(
                name: "IX_pattern_versions_WorkspaceId_PatternId_VersionNo",
                table: "pattern_versions",
                columns: new[] { "WorkspaceId", "PatternId", "VersionNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_report_vectors_WorkspaceId_IsLatestForReport_Model_Descript~",
                table: "report_vectors",
                columns: new[] { "WorkspaceId", "IsLatestForReport", "Model", "DescriptorVersion" });

            migrationBuilder.CreateIndex(
                name: "IX_reports_WorkspaceId_ReporterSubjectId_IdempotencyKey",
                table: "reports",
                columns: new[] { "WorkspaceId", "ReporterSubjectId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reports_WorkspaceId_Status_CreatedAt",
                table: "reports",
                columns: new[] { "WorkspaceId", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_workspaces_DisplayCode",
                table: "workspaces",
                column: "DisplayCode");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "analysis_pattern_refs");

            migrationBuilder.DropTable(
                name: "audit_events");

            migrationBuilder.DropTable(
                name: "demo_sessions");

            migrationBuilder.DropTable(
                name: "evidence_links");

            migrationBuilder.DropTable(
                name: "global_quota_counters");

            migrationBuilder.DropTable(
                name: "pattern_sources");

            migrationBuilder.DropTable(
                name: "pattern_vectors");

            migrationBuilder.DropTable(
                name: "report_vectors");

            migrationBuilder.DropTable(
                name: "entities");

            migrationBuilder.DropTable(
                name: "pattern_versions");

            migrationBuilder.DropTable(
                name: "analyses");

            migrationBuilder.DropTable(
                name: "pattern_cards");

            migrationBuilder.DropTable(
                name: "reports");

            migrationBuilder.DropTable(
                name: "workspaces");
        }
    }
}
