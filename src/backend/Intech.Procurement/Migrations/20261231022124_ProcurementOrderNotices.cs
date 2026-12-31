using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Procurement.Migrations
{
    /// <inheritdoc />
    public partial class ProcurementOrderNotices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "RoundId",
                schema: "procurement",
                table: "workflow_notices",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid[]>(
                name: "DocumentIds",
                schema: "procurement",
                table: "workflow_notices",
                type: "uuid[]",
                nullable: false,
                defaultValueSql: "'{}'::uuid[]");

            migrationBuilder.AddColumn<Guid>(
                name: "OrderId",
                schema: "procurement",
                table: "workflow_notices",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_workflow_notices_OrderId",
                schema: "procurement",
                table: "workflow_notices",
                column: "OrderId");

            migrationBuilder.AddCheckConstraint(
                name: "ck_procurement_notice_subject",
                schema: "procurement",
                table: "workflow_notices",
                sql: "num_nonnulls(\"RoundId\", \"OrderId\") = 1");

            migrationBuilder.AddForeignKey(
                name: "FK_workflow_notices_supplier_orders_OrderId",
                schema: "procurement",
                table: "workflow_notices",
                column: "OrderId",
                principalSchema: "procurement",
                principalTable: "supplier_orders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_workflow_notices_supplier_orders_OrderId",
                schema: "procurement",
                table: "workflow_notices");

            migrationBuilder.DropIndex(
                name: "IX_workflow_notices_OrderId",
                schema: "procurement",
                table: "workflow_notices");

            migrationBuilder.DropCheckConstraint(
                name: "ck_procurement_notice_subject",
                schema: "procurement",
                table: "workflow_notices");

            migrationBuilder.DropColumn(
                name: "DocumentIds",
                schema: "procurement",
                table: "workflow_notices");

            migrationBuilder.DropColumn(
                name: "OrderId",
                schema: "procurement",
                table: "workflow_notices");

            migrationBuilder.AlterColumn<Guid>(
                name: "RoundId",
                schema: "procurement",
                table: "workflow_notices",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
