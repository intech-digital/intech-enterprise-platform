using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Sales.Migrations
{
    /// <inheritdoc />
    public partial class OpportunityAttachments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "opportunity_attachments",
                schema: "sales",
                columns: table => new
                {
                    FileId = table.Column<Guid>(type: "uuid", nullable: false),
                    DraftId = table.Column<Guid>(type: "uuid", nullable: true),
                    OpportunityId = table.Column<Guid>(type: "uuid", nullable: true),
                    Stage = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_opportunity_attachments", x => x.FileId);
                    table.CheckConstraint("CK_attachment_parent", "(\"DraftId\" IS NULL) <> (\"OpportunityId\" IS NULL)");
                    table.CheckConstraint("CK_attachment_stage", "\"Stage\" IN ('moi','khao_sat','bao_gia','cham_soc','thuong_thao','ket_thuc') AND (\"DraftId\" IS NULL OR \"Stage\" = 'moi')");
                    table.ForeignKey(
                        name: "FK_opportunity_attachments_objects_FileId",
                        column: x => x.FileId,
                        principalSchema: "storage",
                        principalTable: "objects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_opportunity_attachments_opportunities_OpportunityId",
                        column: x => x.OpportunityId,
                        principalSchema: "sales",
                        principalTable: "opportunities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_opportunity_attachments_opportunity_drafts_DraftId",
                        column: x => x.DraftId,
                        principalSchema: "sales",
                        principalTable: "opportunity_drafts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_opportunity_attachments_DraftId",
                schema: "sales",
                table: "opportunity_attachments",
                column: "DraftId");

            migrationBuilder.CreateIndex(
                name: "IX_opportunity_attachments_OpportunityId_Stage",
                schema: "sales",
                table: "opportunity_attachments",
                columns: new[] { "OpportunityId", "Stage" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "opportunity_attachments",
                schema: "sales");
        }
    }
}
