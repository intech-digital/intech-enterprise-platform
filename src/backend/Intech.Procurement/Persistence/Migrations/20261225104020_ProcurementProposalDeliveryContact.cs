using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Procurement.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProcurementProposalDeliveryContact : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DeliveryAddress",
                schema: "procurement",
                table: "proposal_revisions",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EngineerName",
                schema: "procurement",
                table: "proposal_revisions",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EngineerPhone",
                schema: "procurement",
                table: "proposal_revisions",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DeliveryAddress",
                schema: "procurement",
                table: "proposal_revisions");

            migrationBuilder.DropColumn(
                name: "EngineerName",
                schema: "procurement",
                table: "proposal_revisions");

            migrationBuilder.DropColumn(
                name: "EngineerPhone",
                schema: "procurement",
                table: "proposal_revisions");
        }
    }
}
