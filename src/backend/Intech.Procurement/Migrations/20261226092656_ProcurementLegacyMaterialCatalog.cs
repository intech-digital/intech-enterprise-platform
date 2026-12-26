using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Procurement.Migrations
{
    /// <inheritdoc />
    public partial class ProcurementLegacyMaterialCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "legacy_material_catalog_rows",
                schema: "procurement",
                columns: table => new
                {
                    SourceRevision = table.Column<long>(type: "bigint", nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    Code = table.Column<string>(type: "text", nullable: false),
                    NormalizedCode = table.Column<string>(type: "text", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: true),
                    Unit = table.Column<string>(type: "text", nullable: true),
                    SourceRow = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_legacy_material_catalog_rows", x => new { x.SourceRevision, x.Ordinal });
                });

            migrationBuilder.CreateTable(
                name: "legacy_norm_catalog_matches",
                schema: "procurement",
                columns: table => new
                {
                    NormLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceRevision = table.Column<long>(type: "bigint", nullable: false),
                    CatalogOrdinal = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_legacy_norm_catalog_matches", x => x.NormLineId);
                    table.ForeignKey(
                        name: "FK_legacy_norm_catalog_matches_legacy_material_catalog_rows_So~",
                        columns: x => new { x.SourceRevision, x.CatalogOrdinal },
                        principalSchema: "procurement",
                        principalTable: "legacy_material_catalog_rows",
                        principalColumns: new[] { "SourceRevision", "Ordinal" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_legacy_norm_catalog_matches_norm_lines_NormLineId",
                        column: x => x.NormLineId,
                        principalSchema: "procurement",
                        principalTable: "norm_lines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_legacy_material_catalog_rows_SourceRevision_NormalizedCode",
                schema: "procurement",
                table: "legacy_material_catalog_rows",
                columns: new[] { "SourceRevision", "NormalizedCode" });

            migrationBuilder.CreateIndex(
                name: "IX_legacy_norm_catalog_matches_SourceRevision_CatalogOrdinal",
                schema: "procurement",
                table: "legacy_norm_catalog_matches",
                columns: new[] { "SourceRevision", "CatalogOrdinal" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "legacy_norm_catalog_matches",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "legacy_material_catalog_rows",
                schema: "procurement");
        }
    }
}
