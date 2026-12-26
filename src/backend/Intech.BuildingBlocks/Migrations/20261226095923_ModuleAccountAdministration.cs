using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.BuildingBlocks.Migrations
{
    /// <inheritdoc />
    public partial class ModuleAccountAdministration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "employee_profiles",
                schema: "identity",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    Phone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Position = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_employee_profiles", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_employee_profiles_users_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "legacy_logins",
                schema: "identity",
                columns: table => new
                {
                    NormalizedUsername = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Verifier = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_legacy_logins", x => new { x.NormalizedUsername, x.Source });
                    table.CheckConstraint("ck_legacy_login_expiry", "(\"Verifier\" IS NULL AND \"ExpiresAt\" IS NULL) OR (\"Verifier\" IS NOT NULL AND \"ExpiresAt\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_legacy_logins_users_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sales_access",
                schema: "identity",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sales_access", x => x.UserId);
                    table.CheckConstraint("ck_sales_access_role", "\"Role\" IN ('viewer','sale','manager','admin')");
                    table.ForeignKey(
                        name: "FK_sales_access_users_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sales_scopes",
                schema: "identity",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessUnitId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sales_scopes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_sales_scopes_business_units_BusinessUnitId_CompanyId",
                        columns: x => new { x.BusinessUnitId, x.CompanyId },
                        principalSchema: "organization",
                        principalTable: "business_units",
                        principalColumns: new[] { "Id", "CompanyId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sales_scopes_companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "organization",
                        principalTable: "companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sales_scopes_sales_access_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "sales_access",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_legacy_logins_UserId",
                schema: "identity",
                table: "legacy_logins",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_sales_scopes_BusinessUnitId_CompanyId",
                schema: "identity",
                table: "sales_scopes",
                columns: new[] { "BusinessUnitId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_sales_scopes_CompanyId",
                schema: "identity",
                table: "sales_scopes",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_sales_scopes_UserId_CompanyId_BusinessUnitId",
                schema: "identity",
                table: "sales_scopes",
                columns: new[] { "UserId", "CompanyId", "BusinessUnitId" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "employee_profiles",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "legacy_logins",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "sales_scopes",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "sales_access",
                schema: "identity");
        }
    }
}
