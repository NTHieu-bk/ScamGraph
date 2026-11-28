using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ScamGraph.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDiscoveryCandidates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "discovery_candidates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceGeneration = table.Column<int>(type: "integer", nullable: false),
                    Fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    RevisionToken = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Summary = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Cohesion = table.Column<double>(type: "double precision", nullable: false),
                    MeanSimilarity = table.Column<double>(type: "double precision", nullable: false),
                    BestPatternSimilarity = table.Column<double>(type: "double precision", nullable: true),
                    NoveltyScore = table.Column<double>(type: "double precision", nullable: true),
                    CoverageStatus = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RepresentativeReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    BestPatternId = table.Column<Guid>(type: "uuid", nullable: true),
                    BestPatternVersionId = table.Column<Guid>(type: "uuid", nullable: true),
                    Model = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    DescriptorVersion = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    AlgorithmVersion = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Dimension = table.Column<int>(type: "integer", nullable: false),
                    ConfigSnapshotJson = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    ActiveVersionsSnapshotJson = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    LookbackDays = table.Column<int>(type: "integer", nullable: false),
                    AsOf = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReviewReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ReviewedBySessionId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DraftPatternId = table.Column<Guid>(type: "uuid", nullable: true),
                    DraftVersionId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_discovery_candidates", x => x.Id);
                    table.UniqueConstraint("AK_discovery_candidates_WorkspaceId_Id", x => new { x.WorkspaceId, x.Id });
                    table.CheckConstraint("CK_discovery_candidates_best_pair", "(\"BestPatternId\" IS NULL AND \"BestPatternVersionId\" IS NULL) OR (\"BestPatternId\" IS NOT NULL AND \"BestPatternVersionId\" IS NOT NULL)");
                    table.CheckConstraint("CK_discovery_candidates_draft_pair", "(\"DraftPatternId\" IS NULL AND \"DraftVersionId\" IS NULL) OR (\"DraftPatternId\" IS NOT NULL AND \"DraftVersionId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_discovery_candidates_pattern_cards_WorkspaceId_BestPatternId",
                        columns: x => new { x.WorkspaceId, x.BestPatternId },
                        principalTable: "pattern_cards",
                        principalColumns: new[] { "WorkspaceId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_discovery_candidates_pattern_cards_WorkspaceId_DraftPattern~",
                        columns: x => new { x.WorkspaceId, x.DraftPatternId },
                        principalTable: "pattern_cards",
                        principalColumns: new[] { "WorkspaceId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_discovery_candidates_pattern_versions_WorkspaceId_BestPatte~",
                        columns: x => new { x.WorkspaceId, x.BestPatternVersionId },
                        principalTable: "pattern_versions",
                        principalColumns: new[] { "WorkspaceId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_discovery_candidates_pattern_versions_WorkspaceId_DraftVers~",
                        columns: x => new { x.WorkspaceId, x.DraftVersionId },
                        principalTable: "pattern_versions",
                        principalColumns: new[] { "WorkspaceId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_discovery_candidates_reports_WorkspaceId_RepresentativeRepo~",
                        columns: x => new { x.WorkspaceId, x.RepresentativeReportId },
                        principalTable: "reports",
                        principalColumns: new[] { "WorkspaceId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_discovery_candidates_workspaces_WorkspaceId",
                        column: x => x.WorkspaceId,
                        principalTable: "workspaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "discovery_candidate_reports",
                columns: table => new
                {
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    CandidateId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    AnalysisId = table.Column<Guid>(type: "uuid", nullable: false),
                    SimilarityToMedoid = table.Column<double>(type: "double precision", nullable: false),
                    IsRepresentative = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_discovery_candidate_reports", x => new { x.WorkspaceId, x.CandidateId, x.ReportId });
                    table.ForeignKey(
                        name: "FK_discovery_candidate_reports_analyses_WorkspaceId_AnalysisId",
                        columns: x => new { x.WorkspaceId, x.AnalysisId },
                        principalTable: "analyses",
                        principalColumns: new[] { "WorkspaceId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_discovery_candidate_reports_discovery_candidates_WorkspaceI~",
                        columns: x => new { x.WorkspaceId, x.CandidateId },
                        principalTable: "discovery_candidates",
                        principalColumns: new[] { "WorkspaceId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_discovery_candidate_reports_reports_WorkspaceId_ReportId",
                        columns: x => new { x.WorkspaceId, x.ReportId },
                        principalTable: "reports",
                        principalColumns: new[] { "WorkspaceId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_discovery_candidate_reports_WorkspaceId_AnalysisId",
                table: "discovery_candidate_reports",
                columns: new[] { "WorkspaceId", "AnalysisId" });

            migrationBuilder.CreateIndex(
                name: "IX_discovery_candidate_reports_WorkspaceId_ReportId",
                table: "discovery_candidate_reports",
                columns: new[] { "WorkspaceId", "ReportId" });

            migrationBuilder.CreateIndex(
                name: "IX_discovery_candidates_WorkspaceId_BestPatternId",
                table: "discovery_candidates",
                columns: new[] { "WorkspaceId", "BestPatternId" });

            migrationBuilder.CreateIndex(
                name: "IX_discovery_candidates_WorkspaceId_BestPatternVersionId",
                table: "discovery_candidates",
                columns: new[] { "WorkspaceId", "BestPatternVersionId" });

            migrationBuilder.CreateIndex(
                name: "IX_discovery_candidates_WorkspaceId_DraftPatternId",
                table: "discovery_candidates",
                columns: new[] { "WorkspaceId", "DraftPatternId" });

            migrationBuilder.CreateIndex(
                name: "IX_discovery_candidates_WorkspaceId_DraftVersionId",
                table: "discovery_candidates",
                columns: new[] { "WorkspaceId", "DraftVersionId" },
                unique: true,
                filter: "\"DraftVersionId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_discovery_candidates_WorkspaceId_RepresentativeReportId",
                table: "discovery_candidates",
                columns: new[] { "WorkspaceId", "RepresentativeReportId" });

            migrationBuilder.CreateIndex(
                name: "IX_discovery_candidates_WorkspaceId_Status_CreatedAt",
                table: "discovery_candidates",
                columns: new[] { "WorkspaceId", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_discovery_candidates_WorkspaceId_WorkspaceGeneration_Finger~",
                table: "discovery_candidates",
                columns: new[] { "WorkspaceId", "WorkspaceGeneration", "Fingerprint" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "discovery_candidate_reports");

            migrationBuilder.DropTable(
                name: "discovery_candidates");
        }
    }
}
