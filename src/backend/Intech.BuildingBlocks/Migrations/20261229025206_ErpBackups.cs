using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.BuildingBlocks.Migrations
{
    /// <inheritdoc />
    public partial class ErpBackups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "backup_packages",
                schema: "storage",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FileName = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Trigger = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Environment = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Instance = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    KeyId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Bytes = table.Column<long>(type: "bigint", nullable: false),
                    Sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Tables = table.Column<int>(type: "integer", nullable: false),
                    Rows = table.Column<long>(type: "bigint", nullable: false),
                    Objects = table.Column<int>(type: "integer", nullable: false),
                    ObjectBytes = table.Column<long>(type: "bigint", nullable: false),
                    SchemaVersion = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Offsite = table.Column<bool>(type: "boolean", nullable: false),
                    RetainUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RestoreTestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_backup_packages", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "backup_policy",
                schema: "storage",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    Frequency = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    MinuteOfDay = table.Column<int>(type: "integer", nullable: false),
                    DayOfWeek = table.Column<int>(type: "integer", nullable: false),
                    DailyDays = table.Column<int>(type: "integer", nullable: false),
                    WeeklyWeeks = table.Column<int>(type: "integer", nullable: false),
                    MonthlyMonths = table.Column<int>(type: "integer", nullable: false),
                    PreMigrationDays = table.Column<int>(type: "integer", nullable: false),
                    ManualDays = table.Column<int>(type: "integer", nullable: true),
                    TestAfterBackup = table.Column<bool>(type: "boolean", nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_backup_policy", x => x.Id);
                    table.CheckConstraint("ck_backup_policy_schedule", "\"Frequency\" IN ('hourly','daily','weekly') AND \"MinuteOfDay\" BETWEEN 0 AND 1439 AND \"DayOfWeek\" BETWEEN 0 AND 6");
                });

            migrationBuilder.CreateTable(
                name: "backup_runner",
                schema: "storage",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Problem = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    FreeBytes = table.Column<long>(type: "bigint", nullable: false),
                    TotalBytes = table.Column<long>(type: "bigint", nullable: false),
                    KeyId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Offsite = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_backup_runner", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "backup_jobs",
                schema: "storage",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Trigger = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Stage = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    SlotKey = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    PackageId = table.Column<Guid>(type: "uuid", nullable: true),
                    RequestedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    Note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    KeepDays = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    NotBefore = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    ErrorCode = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Report = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_backup_jobs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_backup_jobs_backup_packages_PackageId",
                        column: x => x.PackageId,
                        principalSchema: "storage",
                        principalTable: "backup_packages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_backup_jobs_CreatedAt",
                schema: "storage",
                table: "backup_jobs",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_backup_jobs_PackageId",
                schema: "storage",
                table: "backup_jobs",
                column: "PackageId");

            migrationBuilder.CreateIndex(
                name: "IX_backup_jobs_SlotKey",
                schema: "storage",
                table: "backup_jobs",
                column: "SlotKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_backup_jobs_Status_NotBefore",
                schema: "storage",
                table: "backup_jobs",
                columns: new[] { "Status", "NotBefore" });

            migrationBuilder.CreateIndex(
                name: "IX_backup_packages_CreatedAt",
                schema: "storage",
                table: "backup_packages",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_backup_packages_FileName",
                schema: "storage",
                table: "backup_packages",
                column: "FileName",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "backup_jobs",
                schema: "storage");

            migrationBuilder.DropTable(
                name: "backup_policy",
                schema: "storage");

            migrationBuilder.DropTable(
                name: "backup_runner",
                schema: "storage");

            migrationBuilder.DropTable(
                name: "backup_packages",
                schema: "storage");
        }
    }
}
