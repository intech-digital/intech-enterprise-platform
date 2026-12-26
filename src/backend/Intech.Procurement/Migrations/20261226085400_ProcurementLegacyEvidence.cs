using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Procurement.Migrations
{
    /// <inheritdoc />
    public partial class ProcurementLegacyEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "legacy_evaluation_evidence",
                schema: "procurement",
                columns: table => new
                {
                    EvaluationRevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    SubmittedById = table.Column<Guid>(type: "uuid", nullable: true),
                    SubmittedByName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Steps = table.Column<string>(type: "jsonb", nullable: false),
                    SelectedQuoteId = table.Column<Guid>(type: "uuid", nullable: true),
                    DocumentedTotal = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: true),
                    DocumentedPaid = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: true),
                    LedgerEntryCount = table.Column<int>(type: "integer", nullable: true),
                    DueOn = table.Column<DateOnly>(type: "date", nullable: true),
                    SourceRevision = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_legacy_evaluation_evidence", x => x.EvaluationRevisionId);
                    table.ForeignKey(
                        name: "FK_legacy_evaluation_evidence_evaluation_revisions_EvaluationR~",
                        column: x => x.EvaluationRevisionId,
                        principalSchema: "procurement",
                        principalTable: "evaluation_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_legacy_evaluation_evidence_supplier_quotes_SelectedQuoteId",
                        column: x => x.SelectedQuoteId,
                        principalSchema: "procurement",
                        principalTable: "supplier_quotes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "legacy_proposal_attribution",
                schema: "procurement",
                columns: table => new
                {
                    ProposalRevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedById = table.Column<Guid>(type: "uuid", nullable: true),
                    RequestedByName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    SourceRevision = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_legacy_proposal_attribution", x => x.ProposalRevisionId);
                    table.ForeignKey(
                        name: "FK_legacy_proposal_attribution_proposal_revisions_ProposalRevi~",
                        column: x => x.ProposalRevisionId,
                        principalSchema: "procurement",
                        principalTable: "proposal_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_legacy_evaluation_evidence_SelectedQuoteId",
                schema: "procurement",
                table: "legacy_evaluation_evidence",
                column: "SelectedQuoteId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "legacy_evaluation_evidence",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "legacy_proposal_attribution",
                schema: "procurement");
        }
    }
}
