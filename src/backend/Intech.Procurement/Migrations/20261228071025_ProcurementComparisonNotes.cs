using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Procurement.Migrations
{
    /// <inheritdoc />
    public partial class ProcurementComparisonNotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Note",
                schema: "procurement",
                table: "quote_lines",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Note",
                schema: "procurement",
                table: "evaluation_revisions",
                type: "character varying(1200)",
                maxLength: 1200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Title",
                schema: "procurement",
                table: "evaluation_revisions",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Note",
                schema: "procurement",
                table: "quote_lines");

            migrationBuilder.DropColumn(
                name: "Note",
                schema: "procurement",
                table: "evaluation_revisions");

            migrationBuilder.DropColumn(
                name: "Title",
                schema: "procurement",
                table: "evaluation_revisions");
        }
    }
}
