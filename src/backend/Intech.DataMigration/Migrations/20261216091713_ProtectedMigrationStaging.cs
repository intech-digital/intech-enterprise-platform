using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.DataMigration.Migrations
{
    /// <inheritdoc />
    public partial class ProtectedMigrationStaging : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "migration");

            migrationBuilder.CreateTable(
                name: "runs",
                schema: "migration",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SnapshotId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ManifestSha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Checkpoint = table.Column<int>(type: "integer", nullable: false),
                    RecordCount = table.Column<int>(type: "integer", nullable: false),
                    BlockingExceptions = table.Column<int>(type: "integer", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_runs", x => x.Id);
                    table.CheckConstraint("CK_migration_state", "\"State\" IN ('Staging','Staged','Blocked','Completed')");
                });

            migrationBuilder.CreateTable(
                name: "records",
                schema: "migration",
                columns: table => new
                {
                    RunId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reference = table.Column<Guid>(type: "uuid", nullable: false),
                    Category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SourceSha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Ciphertext = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_records", x => new { x.RunId, x.Reference });
                    table.ForeignKey(
                        name: "FK_records_runs_RunId",
                        column: x => x.RunId,
                        principalSchema: "migration",
                        principalTable: "runs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_records_RunId_Category",
                schema: "migration",
                table: "records",
                columns: new[] { "RunId", "Category" });

            migrationBuilder.CreateIndex(
                name: "IX_runs_SnapshotId",
                schema: "migration",
                table: "runs",
                column: "SnapshotId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "records",
                schema: "migration");

            migrationBuilder.DropTable(
                name: "runs",
                schema: "migration");
        }
    }
}
