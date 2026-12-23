using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Sales.Migrations
{
    /// <inheritdoc />
    public partial class LegacyOptionalRelations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "OwnerId",
                schema: "sales",
                table: "opportunities",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<Guid>(
                name: "CustomerId",
                schema: "sales",
                table: "opportunities",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<Guid>(
                name: "OwnerId",
                schema: "sales",
                table: "customers",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddCheckConstraint(
                name: "CK_opportunity_legacy_relations",
                schema: "sales",
                table: "opportunities",
                sql: "\"LegacyId\" IS NOT NULL OR (\"CustomerId\" IS NOT NULL AND \"OwnerId\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_customer_legacy_owner",
                schema: "sales",
                table: "customers",
                sql: "\"LegacyId\" IS NOT NULL OR \"OwnerId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_opportunity_legacy_relations",
                schema: "sales",
                table: "opportunities");

            migrationBuilder.DropCheckConstraint(
                name: "CK_customer_legacy_owner",
                schema: "sales",
                table: "customers");

            migrationBuilder.AlterColumn<Guid>(
                name: "OwnerId",
                schema: "sales",
                table: "opportunities",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "CustomerId",
                schema: "sales",
                table: "opportunities",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "OwnerId",
                schema: "sales",
                table: "customers",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
