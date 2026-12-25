using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.BuildingBlocks.Migrations
{
    /// <inheritdoc />
    public partial class ProcurementAccountSignatures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "CompanyId",
                schema: "storage",
                table: "objects",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddCheckConstraint(
                name: "ck_objects_scope",
                schema: "storage",
                table: "objects",
                sql: "(\"ResourceType\" = 'procurement-account-signature' AND \"CompanyId\" IS NULL AND \"BusinessUnitId\" IS NULL) OR (\"ResourceType\" <> 'procurement-account-signature' AND \"CompanyId\" IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_objects_scope",
                schema: "storage",
                table: "objects");

            migrationBuilder.AlterColumn<Guid>(
                name: "CompanyId",
                schema: "storage",
                table: "objects",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
