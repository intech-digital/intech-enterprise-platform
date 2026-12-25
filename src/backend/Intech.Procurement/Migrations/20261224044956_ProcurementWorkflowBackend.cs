using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Procurement.Migrations
{
    /// <inheritdoc />
    public partial class ProcurementWorkflowBackend : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Address",
                schema: "procurement",
                table: "suppliers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Bank",
                schema: "procurement",
                table: "suppliers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankAccount",
                schema: "procurement",
                table: "suppliers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FullName",
                schema: "procurement",
                table: "suppliers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TaxCode",
                schema: "procurement",
                table: "suppliers",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ArchivedAt",
                schema: "procurement",
                table: "proposals",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SupplierAddress",
                schema: "procurement",
                table: "payment_request_revisions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SupplierBank",
                schema: "procurement",
                table: "payment_request_revisions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SupplierBankAccount",
                schema: "procurement",
                table: "payment_request_revisions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SupplierFullName",
                schema: "procurement",
                table: "payment_request_revisions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SupplierTaxCode",
                schema: "procurement",
                table: "payment_request_revisions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                schema: "procurement",
                table: "payment_entries",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                schema: "procurement",
                table: "command_receipts",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RelatedId",
                schema: "procurement",
                table: "command_receipts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ResultId",
                schema: "procurement",
                table: "command_receipts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResultState",
                schema: "procurement",
                table: "command_receipts",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ResultVersion",
                schema: "procurement",
                table: "command_receipts",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ProjectId",
                schema: "procurement",
                table: "code_request_revisions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SubmitterSignatureAssetId",
                schema: "procurement",
                table: "approval_rounds",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "project_creation_grants",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessUnitId = table.Column<Guid>(type: "uuid", nullable: true),
                    GrantedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    GrantedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_creation_grants", x => x.Id);
                    table.CheckConstraint("CK_proc_project_creation_issuer", "\"GrantedBy\" NOT IN (\"UserId\", '00000000-0000-0000-0000-000000000000') AND\n(\"RevokedAt\" IS NULL OR \"RevokedAt\" >= \"GrantedAt\")");
                    table.ForeignKey(
                        name: "FK_project_creation_grants_module_access_UserId",
                        column: x => x.UserId,
                        principalSchema: "procurement",
                        principalTable: "module_access",
                        principalColumn: "UserId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "project_suppliers",
                schema: "procurement",
                columns: table => new
                {
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    SupplierId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_suppliers", x => new { x.ProjectId, x.SupplierId });
                    table.ForeignKey(
                        name: "FK_project_suppliers_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalSchema: "procurement",
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_project_suppliers_suppliers_SupplierId",
                        column: x => x.SupplierId,
                        principalSchema: "procurement",
                        principalTable: "suppliers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tracking_events",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProposalLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Action = table.Column<string>(type: "text", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RequestedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    OrderedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    CommittedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    PromisedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    DeliveredOn = table.Column<DateOnly>(type: "date", nullable: true),
                    HandedOverAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tracking_events", x => x.Id);
                    table.ForeignKey(
                        name: "FK_tracking_events_proposal_lines_ProposalLineId",
                        column: x => x.ProposalLineId,
                        principalSchema: "procurement",
                        principalTable: "proposal_lines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_code_request_revisions_ProjectId",
                schema: "procurement",
                table: "code_request_revisions",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_project_creation_grants_UserId_CompanyId_BusinessUnitId",
                schema: "procurement",
                table: "project_creation_grants",
                columns: new[] { "UserId", "CompanyId", "BusinessUnitId" },
                unique: true,
                filter: "\"RevokedAt\" IS NULL")
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_project_suppliers_SupplierId",
                schema: "procurement",
                table: "project_suppliers",
                column: "SupplierId");

            migrationBuilder.CreateIndex(
                name: "IX_tracking_events_ProposalLineId_Version",
                schema: "procurement",
                table: "tracking_events",
                columns: new[] { "ProposalLineId", "Version" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_code_request_revisions_projects_ProjectId",
                schema: "procurement",
                table: "code_request_revisions",
                column: "ProjectId",
                principalSchema: "procurement",
                principalTable: "projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                CREATE TRIGGER procurement_append_only
                BEFORE UPDATE OR DELETE ON procurement.tracking_events
                FOR EACH ROW EXECUTE FUNCTION procurement.reject_history_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_code_request_revisions_projects_ProjectId",
                schema: "procurement",
                table: "code_request_revisions");

            migrationBuilder.DropTable(
                name: "project_creation_grants",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "project_suppliers",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "tracking_events",
                schema: "procurement");

            migrationBuilder.DropIndex(
                name: "IX_code_request_revisions_ProjectId",
                schema: "procurement",
                table: "code_request_revisions");

            migrationBuilder.DropColumn(
                name: "Address",
                schema: "procurement",
                table: "suppliers");

            migrationBuilder.DropColumn(
                name: "Bank",
                schema: "procurement",
                table: "suppliers");

            migrationBuilder.DropColumn(
                name: "BankAccount",
                schema: "procurement",
                table: "suppliers");

            migrationBuilder.DropColumn(
                name: "FullName",
                schema: "procurement",
                table: "suppliers");

            migrationBuilder.DropColumn(
                name: "TaxCode",
                schema: "procurement",
                table: "suppliers");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                schema: "procurement",
                table: "proposals");

            migrationBuilder.DropColumn(
                name: "SupplierAddress",
                schema: "procurement",
                table: "payment_request_revisions");

            migrationBuilder.DropColumn(
                name: "SupplierBank",
                schema: "procurement",
                table: "payment_request_revisions");

            migrationBuilder.DropColumn(
                name: "SupplierBankAccount",
                schema: "procurement",
                table: "payment_request_revisions");

            migrationBuilder.DropColumn(
                name: "SupplierFullName",
                schema: "procurement",
                table: "payment_request_revisions");

            migrationBuilder.DropColumn(
                name: "SupplierTaxCode",
                schema: "procurement",
                table: "payment_request_revisions");

            migrationBuilder.DropColumn(
                name: "Kind",
                schema: "procurement",
                table: "payment_entries");

            migrationBuilder.DropColumn(
                name: "Reason",
                schema: "procurement",
                table: "command_receipts");

            migrationBuilder.DropColumn(
                name: "RelatedId",
                schema: "procurement",
                table: "command_receipts");

            migrationBuilder.DropColumn(
                name: "ResultId",
                schema: "procurement",
                table: "command_receipts");

            migrationBuilder.DropColumn(
                name: "ResultState",
                schema: "procurement",
                table: "command_receipts");

            migrationBuilder.DropColumn(
                name: "ResultVersion",
                schema: "procurement",
                table: "command_receipts");

            migrationBuilder.DropColumn(
                name: "ProjectId",
                schema: "procurement",
                table: "code_request_revisions");

            migrationBuilder.DropColumn(
                name: "SubmitterSignatureAssetId",
                schema: "procurement",
                table: "approval_rounds");
        }
    }
}
