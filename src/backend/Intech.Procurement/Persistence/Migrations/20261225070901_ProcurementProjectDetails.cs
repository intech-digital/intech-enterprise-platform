using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Procurement.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProcurementProjectDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Address",
                schema: "procurement",
                table: "projects",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TaxCode",
                schema: "procurement",
                table: "projects",
                type: "character varying(14)",
                maxLength: 14,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Address",
                schema: "procurement",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "TaxCode",
                schema: "procurement",
                table: "projects");
        }
    }
}
