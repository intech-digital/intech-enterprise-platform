using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.BuildingBlocks.Migrations
{
    /// <inheritdoc />
    public partial class AuditRelationships : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_events_CompanyId",
                schema: "audit",
                table: "events",
                column: "CompanyId");

            migrationBuilder.AddForeignKey(
                name: "FK_events_companies_CompanyId",
                schema: "audit",
                table: "events",
                column: "CompanyId",
                principalSchema: "organization",
                principalTable: "companies",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_events_users_ActorId",
                schema: "audit",
                table: "events",
                column: "ActorId",
                principalSchema: "identity",
                principalTable: "users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_events_companies_CompanyId",
                schema: "audit",
                table: "events");

            migrationBuilder.DropForeignKey(
                name: "FK_events_users_ActorId",
                schema: "audit",
                table: "events");

            migrationBuilder.DropIndex(
                name: "IX_events_CompanyId",
                schema: "audit",
                table: "events");
        }
    }
}
