using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.BuildingBlocks.Migrations
{
    /// <inheritdoc />
    public partial class ErpScopedRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "scoped_roles",
                schema: "identity",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Module = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ScopeKind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Permissions = table.Column<string[]>(type: "text[]", nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_scoped_roles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "scoped_role_assignments",
                schema: "identity",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ScopeId = table.Column<Guid>(type: "uuid", nullable: false),
                    GrantedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    GrantedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_scoped_role_assignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_scoped_role_assignments_scoped_roles_RoleId",
                        column: x => x.RoleId,
                        principalSchema: "identity",
                        principalTable: "scoped_roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_scoped_role_assignments_users_GrantedBy",
                        column: x => x.GrantedBy,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_scoped_role_assignments_users_UserId",
                        column: x => x.UserId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_scoped_role_assignments_GrantedBy",
                schema: "identity",
                table: "scoped_role_assignments",
                column: "GrantedBy");

            migrationBuilder.CreateIndex(
                name: "IX_scoped_role_assignments_RoleId",
                schema: "identity",
                table: "scoped_role_assignments",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "IX_scoped_role_assignments_UserId_RoleId_ScopeId",
                schema: "identity",
                table: "scoped_role_assignments",
                columns: new[] { "UserId", "RoleId", "ScopeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_scoped_roles_Module_Code",
                schema: "identity",
                table: "scoped_roles",
                columns: new[] { "Module", "Code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "scoped_role_assignments",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "scoped_roles",
                schema: "identity");
        }
    }
}
