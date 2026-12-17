using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Sales.Migrations
{
    /// <inheritdoc />
    public partial class SalesDraftClassification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Classification",
                schema: "sales",
                table: "opportunities",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "opportunity_drafts",
                schema: "sales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: true),
                    BusinessUnitId = table.Column<Guid>(type: "uuid", nullable: true),
                    Payload = table.Column<string>(type: "jsonb", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PromotedOpportunityId = table.Column<Guid>(type: "uuid", nullable: true),
                    Discarded = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_opportunity_drafts", x => x.Id);
                    table.CheckConstraint("CK_draft_unit", "\"BusinessUnitId\" IS NULL OR \"CompanyId\" IS NOT NULL");
                    table.ForeignKey(
                        name: "FK_opportunity_drafts_business_units_BusinessUnitId_CompanyId",
                        columns: x => new { x.BusinessUnitId, x.CompanyId },
                        principalSchema: "organization",
                        principalTable: "business_units",
                        principalColumns: new[] { "Id", "CompanyId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_opportunity_drafts_companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "organization",
                        principalTable: "companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_opportunity_drafts_opportunities_PromotedOpportunityId",
                        column: x => x.PromotedOpportunityId,
                        principalSchema: "sales",
                        principalTable: "opportunities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_opportunity_drafts_users_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_opportunities_CompanyId_Classification",
                schema: "sales",
                table: "opportunities",
                columns: new[] { "CompanyId", "Classification" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_opportunity_classification",
                schema: "sales",
                table: "opportunities",
                sql: "\"Classification\" IS NULL OR \"Classification\" IN ('urgent','potential','not_urgent')");

            migrationBuilder.CreateIndex(
                name: "IX_opportunity_drafts_BusinessUnitId_CompanyId",
                schema: "sales",
                table: "opportunity_drafts",
                columns: new[] { "BusinessUnitId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_opportunity_drafts_CompanyId",
                schema: "sales",
                table: "opportunity_drafts",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_opportunity_drafts_PromotedOpportunityId",
                schema: "sales",
                table: "opportunity_drafts",
                column: "PromotedOpportunityId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_opportunity_drafts_UserId_Discarded_UpdatedAt",
                schema: "sales",
                table: "opportunity_drafts",
                columns: new[] { "UserId", "Discarded", "UpdatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "opportunity_drafts",
                schema: "sales");

            migrationBuilder.DropIndex(
                name: "IX_opportunities_CompanyId_Classification",
                schema: "sales",
                table: "opportunities");

            migrationBuilder.DropCheckConstraint(
                name: "CK_opportunity_classification",
                schema: "sales",
                table: "opportunities");

            migrationBuilder.DropColumn(
                name: "Classification",
                schema: "sales",
                table: "opportunities");
        }
    }
}
