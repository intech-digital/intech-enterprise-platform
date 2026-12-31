using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Procurement.Migrations
{
    /// <inheritdoc />
    public partial class ProcurementSupplierOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Completes",
                schema: "procurement",
                table: "receipt_lines",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Quantity",
                schema: "procurement",
                table: "receipt_lines",
                type: "numeric(28,8)",
                precision: 28,
                scale: 8,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OrderNumber",
                schema: "procurement",
                table: "proposals",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShortName",
                schema: "procurement",
                table: "projects",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "supplier_orders",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProposalId = table.Column<Guid>(type: "uuid", nullable: false),
                    SupplierId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContractNeed = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    QualityNeed = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    Note = table.Column<string>(type: "character varying(1200)", maxLength: 1200, nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_supplier_orders", x => x.Id);
                    table.CheckConstraint("ck_procurement_order_needs", "(\"ContractNeed\" IS NULL OR \"ContractNeed\" IN ('needed', 'none')) AND (\"QualityNeed\" IS NULL OR \"QualityNeed\" IN ('needed', 'none'))");
                    table.ForeignKey(
                        name: "FK_supplier_orders_proposals_ProposalId",
                        column: x => x.ProposalId,
                        principalSchema: "procurement",
                        principalTable: "proposals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_supplier_orders_suppliers_SupplierId",
                        column: x => x.SupplierId,
                        principalSchema: "procurement",
                        principalTable: "suppliers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_documents",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Number = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    IssuedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: true),
                    Note = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    RecordedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RemovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RemovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_order_documents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_order_documents_supplier_orders_OrderId",
                        column: x => x.OrderId,
                        principalSchema: "procurement",
                        principalTable: "supplier_orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_handovers",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    OrderCode = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    SentBy = table.Column<Guid>(type: "uuid", nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Note = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    Outcome = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Reason = table.Column<string>(type: "character varying(1200)", maxLength: 1200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_order_handovers", x => x.Id);
                    table.CheckConstraint("ck_procurement_order_handover", "(\"Outcome\" IS NULL AND \"DecidedAt\" IS NULL) OR (\"Outcome\" IN ('received', 'returned') AND \"DecidedAt\" IS NOT NULL AND \"DecidedBy\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_order_handovers_order_documents_DocumentId",
                        column: x => x.DocumentId,
                        principalSchema: "procurement",
                        principalTable: "order_documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_order_documents_OrderId",
                schema: "procurement",
                table: "order_documents",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_order_handovers_DocumentId_Position",
                schema: "procurement",
                table: "order_handovers",
                columns: new[] { "DocumentId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_supplier_orders_ProposalId_SupplierId",
                schema: "procurement",
                table: "supplier_orders",
                columns: new[] { "ProposalId", "SupplierId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_supplier_orders_SupplierId",
                schema: "procurement",
                table: "supplier_orders",
                column: "SupplierId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "order_handovers",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "order_documents",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "supplier_orders",
                schema: "procurement");

            migrationBuilder.DropColumn(
                name: "Completes",
                schema: "procurement",
                table: "receipt_lines");

            migrationBuilder.DropColumn(
                name: "Quantity",
                schema: "procurement",
                table: "receipt_lines");

            migrationBuilder.DropColumn(
                name: "OrderNumber",
                schema: "procurement",
                table: "proposals");

            migrationBuilder.DropColumn(
                name: "ShortName",
                schema: "procurement",
                table: "projects");
        }
    }
}
