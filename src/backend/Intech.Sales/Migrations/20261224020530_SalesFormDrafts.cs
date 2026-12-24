using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Sales.Migrations
{
    /// <inheritdoc />
    public partial class SalesFormDrafts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "form_drafts",
                schema: "sales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    OpportunityId = table.Column<Guid>(type: "uuid", nullable: true),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: true),
                    BusinessUnitId = table.Column<Guid>(type: "uuid", nullable: true),
                    Payload = table.Column<string>(type: "jsonb", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PromotedId = table.Column<Guid>(type: "uuid", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_form_drafts", x => x.Id);
                    table.CheckConstraint("CK_form_draft_kind", "(\"Kind\" = 'Customer' AND \"OpportunityId\" IS NULL) OR (\"Kind\" IN ('Quote','Care') AND \"OpportunityId\" IS NOT NULL AND \"CompanyId\" IS NOT NULL)");
                    table.CheckConstraint("CK_form_draft_scope", "\"BusinessUnitId\" IS NULL OR \"CompanyId\" IS NOT NULL");
                    table.ForeignKey(
                        name: "FK_form_drafts_business_units_BusinessUnitId_CompanyId",
                        columns: x => new { x.BusinessUnitId, x.CompanyId },
                        principalSchema: "organization",
                        principalTable: "business_units",
                        principalColumns: new[] { "Id", "CompanyId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_form_drafts_companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "organization",
                        principalTable: "companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_form_drafts_opportunities_OpportunityId",
                        column: x => x.OpportunityId,
                        principalSchema: "sales",
                        principalTable: "opportunities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_form_drafts_users_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_form_drafts_BusinessUnitId_CompanyId",
                schema: "sales",
                table: "form_drafts",
                columns: new[] { "BusinessUnitId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_form_drafts_CompanyId",
                schema: "sales",
                table: "form_drafts",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_form_drafts_OpportunityId",
                schema: "sales",
                table: "form_drafts",
                column: "OpportunityId");

            migrationBuilder.CreateIndex(
                name: "IX_form_drafts_UserId_Kind_OpportunityId_UpdatedAt",
                schema: "sales",
                table: "form_drafts",
                columns: new[] { "UserId", "Kind", "OpportunityId", "UpdatedAt" },
                filter: "\"PromotedId\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "form_drafts",
                schema: "sales");
        }
    }
}
