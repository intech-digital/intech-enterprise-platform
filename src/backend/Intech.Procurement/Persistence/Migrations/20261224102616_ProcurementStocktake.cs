using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Procurement.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProcurementStocktake : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "stocktakes",
                schema: "procurement",
                columns: table => new
                {
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SubmittedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SignatureAssetId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewNote = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stocktakes", x => x.ProjectId);
                    table.CheckConstraint("ck_stocktake_state", " \"State\" IN ('draft', 'pending', 'approved', 'rejected') ");
                    table.ForeignKey(
                        name: "FK_stocktakes_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalSchema: "procurement",
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stocktake_lines",
                schema: "procurement",
                columns: table => new
                {
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    MaterialId = table.Column<Guid>(type: "uuid", nullable: false),
                    Balance = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: false),
                    Physical = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: false),
                    Condition = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Treatment = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Note = table.Column<string>(type: "text", nullable: true),
                    RecordedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stocktake_lines", x => new { x.ProjectId, x.MaterialId });
                    table.CheckConstraint("ck_stocktake_condition", " \"Condition\" IN ('tot', 'cu', 'hong') ");
                    table.CheckConstraint("ck_stocktake_physical", " \"Physical\" >= 0 ");
                    table.CheckConstraint("ck_stocktake_treatment", " \"Treatment\" IN ('thu-hoi', 'thanh-ly', 'de-lai', 'tra-ncc') ");
                    table.ForeignKey(
                        name: "FK_stocktake_lines_project_materials_ProjectId_MaterialId",
                        columns: x => new { x.ProjectId, x.MaterialId },
                        principalSchema: "procurement",
                        principalTable: "project_materials",
                        principalColumns: new[] { "ProjectId", "MaterialId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stocktake_lines_stocktakes_ProjectId",
                        column: x => x.ProjectId,
                        principalSchema: "procurement",
                        principalTable: "stocktakes",
                        principalColumn: "ProjectId",
                        onDelete: ReferentialAction.Restrict);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "stocktake_lines",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "stocktakes",
                schema: "procurement");
        }
    }
}
