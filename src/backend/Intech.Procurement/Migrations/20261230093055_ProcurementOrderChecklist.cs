using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Procurement.Migrations
{
    /// <inheritdoc />
    public partial class ProcurementOrderChecklist : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_procurement_order_needs",
                schema: "procurement",
                table: "supplier_orders");

            migrationBuilder.AddColumn<string[]>(
                name: "NeededKinds",
                schema: "procurement",
                table: "supplier_orders",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'::text[]");

            migrationBuilder.AddColumn<string[]>(
                name: "SkippedKinds",
                schema: "procurement",
                table: "supplier_orders",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'::text[]");

            // The two former choices become ticks of the checklist.
            migrationBuilder.Sql("""
                UPDATE procurement.supplier_orders SET
                    "NeededKinds" = array_remove(ARRAY[CASE WHEN "ContractNeed" = 'needed' THEN 'contract' END, CASE WHEN "QualityNeed" = 'needed' THEN 'quality' END], NULL),
                    "SkippedKinds" = array_remove(ARRAY[CASE WHEN "ContractNeed" = 'none' THEN 'contract' END, CASE WHEN "QualityNeed" = 'none' THEN 'quality' END], NULL)
                WHERE "ContractNeed" IS NOT NULL OR "QualityNeed" IS NOT NULL;
                """);

            migrationBuilder.DropColumn(
                name: "ContractNeed",
                schema: "procurement",
                table: "supplier_orders");

            migrationBuilder.DropColumn(
                name: "QualityNeed",
                schema: "procurement",
                table: "supplier_orders");

            migrationBuilder.CreateTable(
                name: "order_events",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Detail = table.Column<string>(type: "character varying(1200)", maxLength: 1200, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_order_events", x => x.Id);
                    table.ForeignKey(
                        name: "FK_order_events_order_documents_DocumentId",
                        column: x => x.DocumentId,
                        principalSchema: "procurement",
                        principalTable: "order_documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_order_events_supplier_orders_OrderId",
                        column: x => x.OrderId,
                        principalSchema: "procurement",
                        principalTable: "supplier_orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_procurement_order_needs",
                schema: "procurement",
                table: "supplier_orders",
                sql: "NOT (\"NeededKinds\" && \"SkippedKinds\")");

            migrationBuilder.CreateIndex(
                name: "IX_order_events_DocumentId",
                schema: "procurement",
                table: "order_events",
                column: "DocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_order_events_OrderId_At",
                schema: "procurement",
                table: "order_events",
                columns: new[] { "OrderId", "At" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "order_events",
                schema: "procurement");

            migrationBuilder.DropCheckConstraint(
                name: "ck_procurement_order_needs",
                schema: "procurement",
                table: "supplier_orders");

            migrationBuilder.DropColumn(
                name: "NeededKinds",
                schema: "procurement",
                table: "supplier_orders");

            migrationBuilder.DropColumn(
                name: "SkippedKinds",
                schema: "procurement",
                table: "supplier_orders");

            migrationBuilder.AddColumn<string>(
                name: "ContractNeed",
                schema: "procurement",
                table: "supplier_orders",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "QualityNeed",
                schema: "procurement",
                table: "supplier_orders",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_procurement_order_needs",
                schema: "procurement",
                table: "supplier_orders",
                sql: "(\"ContractNeed\" IS NULL OR \"ContractNeed\" IN ('needed', 'none')) AND (\"QualityNeed\" IS NULL OR \"QualityNeed\" IN ('needed', 'none'))");
        }
    }
}
