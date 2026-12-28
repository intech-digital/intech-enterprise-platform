using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.BuildingBlocks.Migrations
{
    /// <inheritdoc />
    public partial class ErpOrganizationDirectory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "directory_entries",
                schema: "organization",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_directory_entries", x => x.Id);
                    table.UniqueConstraint("AK_directory_entries_Id_CompanyId_Kind", x => new { x.Id, x.CompanyId, x.Kind });
                    table.CheckConstraint("ck_org_directory_kind", "\"Kind\" IN ('department', 'position')");
                    table.ForeignKey(
                        name: "FK_directory_entries_companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "organization",
                        principalTable: "companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "employee_affiliations",
                schema: "organization",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    PositionId = table.Column<Guid>(type: "uuid", nullable: true),
                    DepartmentKind = table.Column<string>(type: "character varying(20)", nullable: false),
                    PositionKind = table.Column<string>(type: "character varying(20)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_employee_affiliations", x => x.Id);
                    table.CheckConstraint("ck_employee_affiliation_kind", "\"DepartmentKind\" = 'department' AND \"PositionKind\" = 'position' AND (\"DepartmentId\" IS NOT NULL OR \"PositionId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_employee_affiliations_directory_entries_DepartmentId_Compan~",
                        columns: x => new { x.DepartmentId, x.CompanyId, x.DepartmentKind },
                        principalSchema: "organization",
                        principalTable: "directory_entries",
                        principalColumns: new[] { "Id", "CompanyId", "Kind" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_employee_affiliations_directory_entries_PositionId_CompanyI~",
                        columns: x => new { x.PositionId, x.CompanyId, x.PositionKind },
                        principalSchema: "organization",
                        principalTable: "directory_entries",
                        principalColumns: new[] { "Id", "CompanyId", "Kind" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_employee_affiliations_users_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_directory_entries_CompanyId_Kind_Code",
                schema: "organization",
                table: "directory_entries",
                columns: new[] { "CompanyId", "Kind", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_employee_affiliations_DepartmentId_CompanyId_DepartmentKind",
                schema: "organization",
                table: "employee_affiliations",
                columns: new[] { "DepartmentId", "CompanyId", "DepartmentKind" });

            migrationBuilder.CreateIndex(
                name: "IX_employee_affiliations_PositionId_CompanyId_PositionKind",
                schema: "organization",
                table: "employee_affiliations",
                columns: new[] { "PositionId", "CompanyId", "PositionKind" });

            migrationBuilder.CreateIndex(
                name: "IX_employee_affiliations_UserId_CompanyId_DepartmentId_Positio~",
                schema: "organization",
                table: "employee_affiliations",
                columns: new[] { "UserId", "CompanyId", "DepartmentId", "PositionId" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "employee_affiliations",
                schema: "organization");

            migrationBuilder.DropTable(
                name: "directory_entries",
                schema: "organization");
        }
    }
}
