using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Sales.Migrations
{
    /// <inheritdoc />
    public partial class SalesReportingAutomation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "reporting");

            migrationBuilder.CreateTable(
                name: "alert_issues",
                schema: "reporting",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OpportunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    Episode = table.Column<int>(type: "integer", nullable: false),
                    FirstSeen = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastSeen = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_alert_issues", x => x.Id);
                    table.CheckConstraint("CK_alert_episode", "\"Episode\">=1");
                    table.ForeignKey(
                        name: "FK_alert_issues_opportunities_OpportunityId",
                        column: x => x.OpportunityId,
                        principalSchema: "sales",
                        principalTable: "opportunities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "alert_thresholds",
                schema: "reporting",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessUnitId = table.Column<Guid>(type: "uuid", nullable: true),
                    DueDays = table.Column<int>(type: "integer", nullable: false),
                    SlowHours = table.Column<int>(type: "integer", nullable: false),
                    StaleDays = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_alert_thresholds", x => x.Id);
                    table.CheckConstraint("CK_alert_thresholds", "\"DueDays\" BETWEEN 0 AND 30 AND \"SlowHours\" BETWEEN 1 AND 720 AND \"StaleDays\" BETWEEN 1 AND 365");
                    table.ForeignKey(
                        name: "FK_alert_thresholds_business_units_BusinessUnitId_CompanyId",
                        columns: x => new { x.BusinessUnitId, x.CompanyId },
                        principalSchema: "organization",
                        principalTable: "business_units",
                        principalColumns: new[] { "Id", "CompanyId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_alert_thresholds_companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "organization",
                        principalTable: "companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "configurations",
                schema: "reporting",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessUnitId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Definition = table.Column<string>(type: "jsonb", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ActivatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_configurations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_configurations_business_units_BusinessUnitId_CompanyId",
                        columns: x => new { x.BusinessUnitId, x.CompanyId },
                        principalSchema: "organization",
                        principalTable: "business_units",
                        principalColumns: new[] { "Id", "CompanyId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_configurations_companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "organization",
                        principalTable: "companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_configurations_users_CreatorId",
                        column: x => x.CreatorId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "runs",
                schema: "reporting",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConfigurationId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConfigurationVersion = table.Column<long>(type: "bigint", nullable: false),
                    Definition = table.Column<string>(type: "jsonb", nullable: false),
                    Slot = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    State = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RequestedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    LeaseToken = table.Column<Guid>(type: "uuid", nullable: true),
                    LeaseUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ErrorCode = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_runs", x => x.Id);
                    table.CheckConstraint("CK_report_run_state", "\"State\" IN ('Pending','Processing','Generated','Completed','CompletedWithFailures','Ambiguous','Failed','Cancelled') AND \"Attempts\" BETWEEN 0 AND 3");
                    table.ForeignKey(
                        name: "FK_runs_configurations_ConfigurationId",
                        column: x => x.ConfigurationId,
                        principalSchema: "reporting",
                        principalTable: "configurations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_runs_users_RequestedBy",
                        column: x => x.RequestedBy,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "snapshots",
                schema: "reporting",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RunId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessUnitId = table.Column<Guid>(type: "uuid", nullable: true),
                    Data = table.Column<string>(type: "jsonb", nullable: false),
                    GeneratedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CalculationVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AuthorizationStamp = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_snapshots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_snapshots_business_units_BusinessUnitId_CompanyId",
                        columns: x => new { x.BusinessUnitId, x.CompanyId },
                        principalSchema: "organization",
                        principalTable: "business_units",
                        principalColumns: new[] { "Id", "CompanyId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_snapshots_companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "organization",
                        principalTable: "companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_snapshots_runs_RunId",
                        column: x => x.RunId,
                        principalSchema: "reporting",
                        principalTable: "runs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_snapshots_users_RecipientId",
                        column: x => x.RecipientId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "deliveries",
                schema: "reporting",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RunId = table.Column<Guid>(type: "uuid", nullable: false),
                    SnapshotId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Copy = table.Column<bool>(type: "boolean", nullable: false),
                    State = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Subject = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Html = table.Column<string>(type: "text", nullable: false),
                    LeaseToken = table.Column<Guid>(type: "uuid", nullable: true),
                    LeaseUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AttemptCount = table.Column<int>(type: "integer", nullable: false),
                    ErrorCode = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    AcceptedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessUnitId = table.Column<Guid>(type: "uuid", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_deliveries", x => x.Id);
                    table.CheckConstraint("CK_delivery_state", "\"State\" IN ('Pending','Processing','Sent','Failed','RetryScheduled','Ambiguous','Cancelled') AND \"AttemptCount\" BETWEEN 0 AND 10");
                    table.ForeignKey(
                        name: "FK_deliveries_business_units_BusinessUnitId_CompanyId",
                        columns: x => new { x.BusinessUnitId, x.CompanyId },
                        principalSchema: "organization",
                        principalTable: "business_units",
                        principalColumns: new[] { "Id", "CompanyId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_deliveries_companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "organization",
                        principalTable: "companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_deliveries_runs_RunId",
                        column: x => x.RunId,
                        principalSchema: "reporting",
                        principalTable: "runs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_deliveries_snapshots_SnapshotId",
                        column: x => x.SnapshotId,
                        principalSchema: "reporting",
                        principalTable: "snapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_deliveries_users_RecipientId",
                        column: x => x.RecipientId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "delivery_attempts",
                schema: "reporting",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DeliveryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ErrorCode = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    CorrelationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_delivery_attempts", x => x.Id);
                    table.CheckConstraint("CK_attempt_number", "\"Number\" BETWEEN 1 AND 10");
                    table.ForeignKey(
                        name: "FK_delivery_attempts_deliveries_DeliveryId",
                        column: x => x.DeliveryId,
                        principalSchema: "reporting",
                        principalTable: "deliveries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_alert_issues_Active_LastSeen",
                schema: "reporting",
                table: "alert_issues",
                columns: new[] { "Active", "LastSeen" });

            migrationBuilder.CreateIndex(
                name: "IX_alert_issues_OpportunityId_Code",
                schema: "reporting",
                table: "alert_issues",
                columns: new[] { "OpportunityId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_alert_thresholds_BusinessUnitId_CompanyId",
                schema: "reporting",
                table: "alert_thresholds",
                columns: new[] { "BusinessUnitId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_alert_thresholds_CompanyId_BusinessUnitId",
                schema: "reporting",
                table: "alert_thresholds",
                columns: new[] { "CompanyId", "BusinessUnitId" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_configurations_BusinessUnitId_CompanyId",
                schema: "reporting",
                table: "configurations",
                columns: new[] { "BusinessUnitId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_configurations_CompanyId",
                schema: "reporting",
                table: "configurations",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_configurations_CreatorId",
                schema: "reporting",
                table: "configurations",
                column: "CreatorId");

            migrationBuilder.CreateIndex(
                name: "IX_configurations_Enabled_Id",
                schema: "reporting",
                table: "configurations",
                columns: new[] { "Enabled", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_deliveries_BusinessUnitId_CompanyId",
                schema: "reporting",
                table: "deliveries",
                columns: new[] { "BusinessUnitId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_deliveries_CompanyId",
                schema: "reporting",
                table: "deliveries",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_deliveries_RecipientId",
                schema: "reporting",
                table: "deliveries",
                column: "RecipientId");

            migrationBuilder.CreateIndex(
                name: "IX_deliveries_RunId_RecipientId_Channel",
                schema: "reporting",
                table: "deliveries",
                columns: new[] { "RunId", "RecipientId", "Channel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_deliveries_SnapshotId",
                schema: "reporting",
                table: "deliveries",
                column: "SnapshotId");

            migrationBuilder.CreateIndex(
                name: "IX_deliveries_State_NextAttemptAt_LeaseUntil",
                schema: "reporting",
                table: "deliveries",
                columns: new[] { "State", "NextAttemptAt", "LeaseUntil" });

            migrationBuilder.CreateIndex(
                name: "IX_delivery_attempts_DeliveryId_Number",
                schema: "reporting",
                table: "delivery_attempts",
                columns: new[] { "DeliveryId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_runs_ConfigurationId_Slot",
                schema: "reporting",
                table: "runs",
                columns: new[] { "ConfigurationId", "Slot" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_runs_RequestedBy",
                schema: "reporting",
                table: "runs",
                column: "RequestedBy");

            migrationBuilder.CreateIndex(
                name: "IX_runs_State_LeaseUntil_CreatedAt",
                schema: "reporting",
                table: "runs",
                columns: new[] { "State", "LeaseUntil", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_snapshots_BusinessUnitId_CompanyId",
                schema: "reporting",
                table: "snapshots",
                columns: new[] { "BusinessUnitId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_snapshots_CompanyId",
                schema: "reporting",
                table: "snapshots",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_snapshots_RecipientId",
                schema: "reporting",
                table: "snapshots",
                column: "RecipientId");

            migrationBuilder.CreateIndex(
                name: "IX_snapshots_RunId_RecipientId",
                schema: "reporting",
                table: "snapshots",
                columns: new[] { "RunId", "RecipientId" },
                unique: true);
            migrationBuilder.Sql("CREATE FUNCTION reporting.reject_snapshot_mutation() RETURNS trigger LANGUAGE plpgsql AS 'BEGIN RAISE EXCEPTION ''report snapshots are immutable''; END'; CREATE TRIGGER report_snapshot_immutable BEFORE UPDATE OR DELETE ON reporting.snapshots FOR EACH ROW EXECUTE FUNCTION reporting.reject_snapshot_mutation();");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "alert_issues",
                schema: "reporting");

            migrationBuilder.DropTable(
                name: "alert_thresholds",
                schema: "reporting");

            migrationBuilder.DropTable(
                name: "delivery_attempts",
                schema: "reporting");

            migrationBuilder.DropTable(
                name: "deliveries",
                schema: "reporting");

            migrationBuilder.DropTable(
                name: "snapshots",
                schema: "reporting");

            migrationBuilder.DropTable(
                name: "runs",
                schema: "reporting");

            migrationBuilder.DropTable(
                name: "configurations",
                schema: "reporting");
        }
    }
}
