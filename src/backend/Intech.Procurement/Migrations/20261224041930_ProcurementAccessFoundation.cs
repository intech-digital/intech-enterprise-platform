using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Procurement.Migrations
{
    /// <inheritdoc />
    public partial class ProcurementAccessFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RevokedAt",
                schema: "procurement",
                table: "proposals",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ClosedAt",
                schema: "procurement",
                table: "approval_rounds",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "legacy_identity_links",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceRecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceSystem = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SourceSubject = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    ErpUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    VerifiedEmployeeIdentifier = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    HistoricalActorReference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ResolutionReference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ReviewedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_legacy_identity_links", x => x.Id);
                    table.CheckConstraint("CK_proc_identity_resolution", "(\"Status\" = 'Verified' AND \"ErpUserId\" IS NOT NULL AND\n length(btrim(coalesce(\"VerifiedEmployeeIdentifier\", ''))) > 0 AND\n \"ReviewedBy\" IS NOT NULL AND \"ReviewedBy\" <> \"ErpUserId\" AND \"ReviewedAt\" IS NOT NULL AND\n length(btrim(coalesce(\"ResolutionReference\", ''))) > 0)\nOR (\"Status\" IN ('Unresolved','Conflict','HistoricalOnly') AND \"ErpUserId\" IS NULL\n    AND \"VerifiedEmployeeIdentifier\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_legacy_identity_links_source_records_SourceRecordId",
                        column: x => x.SourceRecordId,
                        principalSchema: "procurement",
                        principalTable: "source_records",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "module_access",
                schema: "procurement",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProcurementOnly = table.Column<bool>(type: "boolean", nullable: false),
                    GrantedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    GrantedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_module_access", x => x.UserId);
                    table.CheckConstraint("CK_proc_module_provenance", "\"UserId\" <> '00000000-0000-0000-0000-000000000000' AND\n\"GrantedBy\" <> '00000000-0000-0000-0000-000000000000' AND \"GrantedBy\" <> \"UserId\" AND\n((\"RevokedBy\" IS NULL AND \"RevokedAt\" IS NULL) OR\n (\"RevokedBy\" IS NOT NULL AND \"RevokedBy\" NOT IN (\"UserId\", '00000000-0000-0000-0000-000000000000') AND\n  \"RevokedAt\" IS NOT NULL AND \"RevokedAt\" >= \"GrantedAt\"))");
                });

            migrationBuilder.CreateTable(
                name: "project_action_grants",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessUnitId = table.Column<Guid>(type: "uuid", nullable: true),
                    Action = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Reach = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    GrantedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    GrantedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_action_grants", x => x.Id);
                    table.CheckConstraint("CK_proc_grant_provenance", "\"GrantedBy\" <> \"UserId\" AND \"GrantedBy\" <> '00000000-0000-0000-0000-000000000000' AND\n((\"RevokedBy\" IS NULL AND \"RevokedAt\" IS NULL) OR\n (\"RevokedBy\" IS NOT NULL AND \"RevokedBy\" NOT IN (\"UserId\", '00000000-0000-0000-0000-000000000000') AND\n  \"RevokedAt\" IS NOT NULL AND \"RevokedAt\" >= \"GrantedAt\"))");
                    table.CheckConstraint("CK_proc_grant_reach", "\"Reach\" IN ('Project','Owner','Assigned')");
                    table.ForeignKey(
                        name: "FK_project_action_grants_module_access_UserId",
                        column: x => x.UserId,
                        principalSchema: "procurement",
                        principalTable: "module_access",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_project_action_grants_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalSchema: "procurement",
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_legacy_identity_links_SourceRecordId",
                schema: "procurement",
                table: "legacy_identity_links",
                column: "SourceRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_legacy_identity_links_SourceSystem_SourceSubject",
                schema: "procurement",
                table: "legacy_identity_links",
                columns: new[] { "SourceSystem", "SourceSubject" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_project_action_grants_ProjectId",
                schema: "procurement",
                table: "project_action_grants",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "UX_proc_active_project_action",
                schema: "procurement",
                table: "project_action_grants",
                columns: new[] { "UserId", "Action", "ProjectId", "Reach" },
                unique: true,
                filter: "\"RevokedAt\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "legacy_identity_links",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "project_action_grants",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "module_access",
                schema: "procurement");

            migrationBuilder.DropColumn(
                name: "RevokedAt",
                schema: "procurement",
                table: "proposals");

            migrationBuilder.DropColumn(
                name: "ClosedAt",
                schema: "procurement",
                table: "approval_rounds");
        }
    }
}
