using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Procurement.Migrations
{
    /// <inheritdoc />
    public partial class ProcurementNormStructure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ChangeReason",
                schema: "procurement",
                table: "norm_revisions",
                type: "character varying(1200)",
                maxLength: 1200,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "DescriptionSnapshot",
                schema: "procurement",
                table: "norm_lines",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(600)",
                oldMaxLength: 600,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Brand",
                schema: "procurement",
                table: "norm_lines",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Category",
                schema: "procurement",
                table: "norm_lines",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ContractQuantity",
                schema: "procurement",
                table: "norm_lines",
                type: "numeric(36,16)",
                precision: 36,
                scale: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ContractQuantityText",
                schema: "procurement",
                table: "norm_lines",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "GroupKey",
                schema: "procurement",
                table: "norm_lines",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LineKey",
                schema: "procurement",
                table: "norm_lines",
                type: "uuid",
                nullable: false,
                defaultValueSql: "gen_random_uuid()");

            migrationBuilder.AddColumn<string>(
                name: "Note",
                schema: "procurement",
                table: "norm_lines",
                type: "character varying(1200)",
                maxLength: 1200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Number",
                schema: "procurement",
                table: "norm_lines",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Origin",
                schema: "procurement",
                table: "norm_lines",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "QuantityText",
                schema: "procurement",
                table: "norm_lines",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SourceRow",
                schema: "procurement",
                table: "norm_lines",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Specification",
                schema: "procurement",
                table: "norm_lines",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            // Existing lines keep their Id, code, order and quantities. Only the new line identity is derived: a line inherits the
            // key of the preceding revision when it holds the same position and material, or when the material occurs once in both.
            // Old lines stay ungrouped because their work item cannot be recovered from stored data.
            migrationBuilder.Sql("""
                ALTER TABLE procurement.norm_lines DISABLE TRIGGER procurement_append_only;
                UPDATE procurement.norm_lines SET "LineKey" = "Id";
                DO $$
                DECLARE revision record;
                BEGIN
                    FOR revision IN SELECT "Id", "PreviousRevisionId" FROM procurement.norm_revisions
                        WHERE "PreviousRevisionId" IS NOT NULL ORDER BY "ProjectId", "Revision"
                    LOOP
                        UPDATE procurement.norm_lines line SET "LineKey" = prior."LineKey"
                        FROM procurement.norm_lines prior
                        WHERE line."RevisionId" = revision."Id" AND prior."RevisionId" = revision."PreviousRevisionId"
                            AND prior."MaterialId" IS NOT DISTINCT FROM line."MaterialId" AND prior."MaterialCode" = line."MaterialCode"
                            AND (prior."Position" = line."Position"
                                OR line."MaterialId" IS NOT NULL
                                    AND NOT EXISTS (SELECT 1 FROM procurement.norm_lines other WHERE other."RevisionId" = line."RevisionId"
                                        AND other."MaterialId" = line."MaterialId" AND other."Id" <> line."Id")
                                    AND NOT EXISTS (SELECT 1 FROM procurement.norm_lines other WHERE other."RevisionId" = prior."RevisionId"
                                        AND other."MaterialId" = prior."MaterialId" AND other."Id" <> prior."Id"));
                    END LOOP;
                END;
                $$;
                ALTER TABLE procurement.norm_lines ENABLE TRIGGER procurement_append_only;
                """);

            migrationBuilder.CreateTable(
                name: "norm_drafts",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    BaseRevisionId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourceNumber = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    ChangeReason = table.Column<string>(type: "character varying(1200)", maxLength: 1200, nullable: true),
                    Content = table.Column<string>(type: "jsonb", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_norm_drafts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_norm_drafts_norm_revisions_BaseRevisionId",
                        column: x => x.BaseRevisionId,
                        principalSchema: "procurement",
                        principalTable: "norm_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_norm_drafts_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalSchema: "procurement",
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "norm_groups",
                schema: "procurement",
                columns: table => new
                {
                    RevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupKey = table.Column<Guid>(type: "uuid", nullable: false),
                    ParentKey = table.Column<Guid>(type: "uuid", nullable: true),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Name = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    Note = table.Column<string>(type: "character varying(1200)", maxLength: 1200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_norm_groups", x => new { x.RevisionId, x.GroupKey });
                    table.ForeignKey(
                        name: "FK_norm_groups_norm_groups_RevisionId_ParentKey",
                        columns: x => new { x.RevisionId, x.ParentKey },
                        principalSchema: "procurement",
                        principalTable: "norm_groups",
                        principalColumns: new[] { "RevisionId", "GroupKey" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_norm_groups_norm_revisions_RevisionId",
                        column: x => x.RevisionId,
                        principalSchema: "procurement",
                        principalTable: "norm_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "norm_line_changes",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    LineKey = table.Column<Guid>(type: "uuid", nullable: false),
                    SplitLineKey = table.Column<Guid>(type: "uuid", nullable: true),
                    OldMaterialId = table.Column<Guid>(type: "uuid", nullable: true),
                    NewMaterialId = table.Column<Guid>(type: "uuid", nullable: true),
                    OldCode = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    NewCode = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    OldUnit = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    NewUnit = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    Reason = table.Column<string>(type: "character varying(1200)", maxLength: 1200, nullable: true),
                    RecordedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_norm_line_changes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_norm_line_changes_materials_NewMaterialId",
                        column: x => x.NewMaterialId,
                        principalSchema: "procurement",
                        principalTable: "materials",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_norm_line_changes_materials_OldMaterialId",
                        column: x => x.OldMaterialId,
                        principalSchema: "procurement",
                        principalTable: "materials",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_norm_line_changes_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalSchema: "procurement",
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "proposal_line_allocations",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProposalLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    NormLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    LineKey = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: false),
                    NormQuantity = table.Column<decimal>(type: "numeric(36,16)", precision: 36, scale: 16, nullable: true),
                    PriorQuantity = table.Column<decimal>(type: "numeric(36,16)", precision: 36, scale: 16, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_proposal_line_allocations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_proposal_line_allocations_norm_lines_NormLineId",
                        column: x => x.NormLineId,
                        principalSchema: "procurement",
                        principalTable: "norm_lines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_proposal_line_allocations_proposal_lines_ProposalLineId",
                        column: x => x.ProposalLineId,
                        principalSchema: "procurement",
                        principalTable: "proposal_lines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_norm_lines_RevisionId_GroupKey",
                schema: "procurement",
                table: "norm_lines",
                columns: new[] { "RevisionId", "GroupKey" });

            migrationBuilder.CreateIndex(
                name: "IX_norm_lines_RevisionId_LineKey",
                schema: "procurement",
                table: "norm_lines",
                columns: new[] { "RevisionId", "LineKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_norm_drafts_BaseRevisionId",
                schema: "procurement",
                table: "norm_drafts",
                column: "BaseRevisionId");

            migrationBuilder.CreateIndex(
                name: "IX_norm_drafts_ProjectId",
                schema: "procurement",
                table: "norm_drafts",
                column: "ProjectId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_norm_groups_RevisionId_ParentKey",
                schema: "procurement",
                table: "norm_groups",
                columns: new[] { "RevisionId", "ParentKey" });

            migrationBuilder.CreateIndex(
                name: "IX_norm_groups_RevisionId_Position",
                schema: "procurement",
                table: "norm_groups",
                columns: new[] { "RevisionId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_norm_line_changes_NewMaterialId",
                schema: "procurement",
                table: "norm_line_changes",
                column: "NewMaterialId");

            migrationBuilder.CreateIndex(
                name: "IX_norm_line_changes_OldMaterialId",
                schema: "procurement",
                table: "norm_line_changes",
                column: "OldMaterialId");

            migrationBuilder.CreateIndex(
                name: "IX_norm_line_changes_ProjectId_LineKey_RecordedAt",
                schema: "procurement",
                table: "norm_line_changes",
                columns: new[] { "ProjectId", "LineKey", "RecordedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_proposal_line_allocations_LineKey",
                schema: "procurement",
                table: "proposal_line_allocations",
                column: "LineKey");

            migrationBuilder.CreateIndex(
                name: "IX_proposal_line_allocations_NormLineId",
                schema: "procurement",
                table: "proposal_line_allocations",
                column: "NormLineId");

            migrationBuilder.CreateIndex(
                name: "IX_proposal_line_allocations_ProposalLineId_LineKey",
                schema: "procurement",
                table: "proposal_line_allocations",
                columns: new[] { "ProposalLineId", "LineKey" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_norm_lines_norm_groups_RevisionId_GroupKey",
                schema: "procurement",
                table: "norm_lines",
                columns: new[] { "RevisionId", "GroupKey" },
                principalSchema: "procurement",
                principalTable: "norm_groups",
                principalColumns: new[] { "RevisionId", "GroupKey" },
                onDelete: ReferentialAction.Restrict);

            foreach (var table in new[] { "norm_groups", "norm_line_changes", "proposal_line_allocations" })
                migrationBuilder.Sql($"""
                    CREATE TRIGGER procurement_append_only
                    BEFORE UPDATE OR DELETE ON procurement.{table}
                    FOR EACH ROW EXECUTE FUNCTION procurement.reject_history_change();
                    """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_norm_lines_norm_groups_RevisionId_GroupKey",
                schema: "procurement",
                table: "norm_lines");

            migrationBuilder.DropTable(
                name: "norm_drafts",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "norm_groups",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "norm_line_changes",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "proposal_line_allocations",
                schema: "procurement");

            migrationBuilder.DropIndex(
                name: "IX_norm_lines_RevisionId_GroupKey",
                schema: "procurement",
                table: "norm_lines");

            migrationBuilder.DropIndex(
                name: "IX_norm_lines_RevisionId_LineKey",
                schema: "procurement",
                table: "norm_lines");

            migrationBuilder.DropColumn(
                name: "ChangeReason",
                schema: "procurement",
                table: "norm_revisions");

            migrationBuilder.DropColumn(
                name: "Brand",
                schema: "procurement",
                table: "norm_lines");

            migrationBuilder.DropColumn(
                name: "Category",
                schema: "procurement",
                table: "norm_lines");

            migrationBuilder.DropColumn(
                name: "ContractQuantity",
                schema: "procurement",
                table: "norm_lines");

            migrationBuilder.DropColumn(
                name: "ContractQuantityText",
                schema: "procurement",
                table: "norm_lines");

            migrationBuilder.DropColumn(
                name: "GroupKey",
                schema: "procurement",
                table: "norm_lines");

            migrationBuilder.DropColumn(
                name: "LineKey",
                schema: "procurement",
                table: "norm_lines");

            migrationBuilder.DropColumn(
                name: "Note",
                schema: "procurement",
                table: "norm_lines");

            migrationBuilder.DropColumn(
                name: "Number",
                schema: "procurement",
                table: "norm_lines");

            migrationBuilder.DropColumn(
                name: "Origin",
                schema: "procurement",
                table: "norm_lines");

            migrationBuilder.DropColumn(
                name: "QuantityText",
                schema: "procurement",
                table: "norm_lines");

            migrationBuilder.DropColumn(
                name: "SourceRow",
                schema: "procurement",
                table: "norm_lines");

            migrationBuilder.DropColumn(
                name: "Specification",
                schema: "procurement",
                table: "norm_lines");

            migrationBuilder.AlterColumn<string>(
                name: "DescriptionSnapshot",
                schema: "procurement",
                table: "norm_lines",
                type: "character varying(600)",
                maxLength: 600,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(2000)",
                oldMaxLength: 2000,
                oldNullable: true);
        }
    }
}
