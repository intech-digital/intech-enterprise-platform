using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Procurement.Migrations
{
    /// <inheritdoc />
    public partial class ProcurementWorkbookCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "BatchAnchorRevisionId",
                schema: "procurement",
                table: "code_request_revisions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_code_request_revisions_BatchAnchorRevisionId",
                schema: "procurement",
                table: "code_request_revisions",
                column: "BatchAnchorRevisionId");

            migrationBuilder.AddForeignKey(
                name: "FK_code_request_revisions_code_request_revisions_BatchAnchorRe~",
                schema: "procurement",
                table: "code_request_revisions",
                column: "BatchAnchorRevisionId",
                principalSchema: "procurement",
                principalTable: "code_request_revisions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_code_request_revisions_code_request_revisions_BatchAnchorRe~",
                schema: "procurement",
                table: "code_request_revisions");

            migrationBuilder.DropIndex(
                name: "IX_code_request_revisions_BatchAnchorRevisionId",
                schema: "procurement",
                table: "code_request_revisions");

            migrationBuilder.DropColumn(
                name: "BatchAnchorRevisionId",
                schema: "procurement",
                table: "code_request_revisions");
        }
    }
}
