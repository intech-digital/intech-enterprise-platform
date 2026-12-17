using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.DataMigration.ApplicationMigrations
{
    /// <inheritdoc />
    public partial class LegacyApplicationImportEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "migration_application");

            migrationBuilder.CreateTable(
                name: "executions",
                schema: "migration_application",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SnapshotChecksum = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    MappingVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PlanChecksum = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ApprovalChecksum = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Checkpoint = table.Column<int>(type: "integer", nullable: false),
                    State = table.Column<string>(type: "text", nullable: false),
                    ImportedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_executions", x => x.Id);
                    table.CheckConstraint("CK_application_execution", "\"State\" IN ('Importing','CompletedPartial','Completed')");
                });

            migrationBuilder.CreateTable(
                name: "configurations",
                schema: "migration_application",
                columns: table => new
                {
                    ExecutionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    ProtectedConfiguration = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_configurations", x => new { x.ExecutionId, x.Key });
                    table.CheckConstraint("CK_import_config_disabled", "NOT \"Enabled\"");
                    table.ForeignKey(
                        name: "FK_configurations_executions_ExecutionId",
                        column: x => x.ExecutionId,
                        principalSchema: "migration_application",
                        principalTable: "executions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "files",
                schema: "migration_application",
                columns: table => new
                {
                    ExecutionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reference = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ProtectedMetadata = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_files", x => new { x.ExecutionId, x.Reference });
                    table.ForeignKey(
                        name: "FK_files_executions_ExecutionId",
                        column: x => x.ExecutionId,
                        principalSchema: "migration_application",
                        principalTable: "executions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "imported_rows",
                schema: "migration_application",
                columns: table => new
                {
                    ExecutionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Reference = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetChecksum = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_imported_rows", x => new { x.ExecutionId, x.Kind, x.Reference });
                    table.ForeignKey(
                        name: "FK_imported_rows_executions_ExecutionId",
                        column: x => x.ExecutionId,
                        principalSchema: "migration_application",
                        principalTable: "executions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "origins",
                schema: "migration_application",
                columns: table => new
                {
                    ExecutionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reference = table.Column<Guid>(type: "uuid", nullable: false),
                    Category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    State = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreationProvenance = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    HistoricalCreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ImportedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ProtectedOriginal = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_origins", x => new { x.ExecutionId, x.Reference });
                    table.ForeignKey(
                        name: "FK_origins_executions_ExecutionId",
                        column: x => x.ExecutionId,
                        principalSchema: "migration_application",
                        principalTable: "executions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "configurations",
                schema: "migration_application");

            migrationBuilder.DropTable(
                name: "files",
                schema: "migration_application");

            migrationBuilder.DropTable(
                name: "imported_rows",
                schema: "migration_application");

            migrationBuilder.DropTable(
                name: "origins",
                schema: "migration_application");

            migrationBuilder.DropTable(
                name: "executions",
                schema: "migration_application");
        }
    }
}
