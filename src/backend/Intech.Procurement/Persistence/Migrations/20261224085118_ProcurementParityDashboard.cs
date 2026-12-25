using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Procurement.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProcurementParityDashboard : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "LegacyCancelled",
                schema: "procurement",
                table: "purchase_tracking",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "LegacyState",
                schema: "procurement",
                table: "proposal_revisions",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Urgent",
                schema: "procurement",
                table: "proposal_revisions",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ContractAfterVat",
                schema: "procurement",
                table: "projects",
                type: "numeric(28,8)",
                precision: 28,
                scale: 8,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProjectType",
                schema: "procurement",
                table: "projects",
                type: "character varying(24)",
                maxLength: 24,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "AmountSnapshot",
                schema: "procurement",
                table: "norm_lines",
                type: "numeric(28,8)",
                precision: 28,
                scale: 8,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LegacyCancelled",
                schema: "procurement",
                table: "purchase_tracking");

            migrationBuilder.DropColumn(
                name: "LegacyState",
                schema: "procurement",
                table: "proposal_revisions");

            migrationBuilder.DropColumn(
                name: "Urgent",
                schema: "procurement",
                table: "proposal_revisions");

            migrationBuilder.DropColumn(
                name: "ContractAfterVat",
                schema: "procurement",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "ProjectType",
                schema: "procurement",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "AmountSnapshot",
                schema: "procurement",
                table: "norm_lines");
        }
    }
}
