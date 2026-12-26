using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Procurement.Migrations
{
    /// <inheritdoc />
    public partial class ProcurementLegacyNormDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "ReferencePrice",
                schema: "procurement",
                table: "norm_lines",
                type: "numeric(36,16)",
                precision: 36,
                scale: 16,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(28,8)",
                oldPrecision: 28,
                oldScale: 8,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "Quantity",
                schema: "procurement",
                table: "norm_lines",
                type: "numeric(36,16)",
                precision: 36,
                scale: 16,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(28,8)",
                oldPrecision: 28,
                oldScale: 8,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "AmountSnapshot",
                schema: "procurement",
                table: "norm_lines",
                type: "numeric(36,16)",
                precision: 36,
                scale: 16,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(28,8)",
                oldPrecision: 28,
                oldScale: 8,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DescriptionSnapshot",
                schema: "procurement",
                table: "norm_lines",
                type: "character varying(600)",
                maxLength: 600,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DescriptionSnapshot",
                schema: "procurement",
                table: "norm_lines");

            migrationBuilder.AlterColumn<decimal>(
                name: "ReferencePrice",
                schema: "procurement",
                table: "norm_lines",
                type: "numeric(28,8)",
                precision: 28,
                scale: 8,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(36,16)",
                oldPrecision: 36,
                oldScale: 16,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "Quantity",
                schema: "procurement",
                table: "norm_lines",
                type: "numeric(28,8)",
                precision: 28,
                scale: 8,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(36,16)",
                oldPrecision: 36,
                oldScale: 16,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "AmountSnapshot",
                schema: "procurement",
                table: "norm_lines",
                type: "numeric(28,8)",
                precision: 28,
                scale: 8,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(36,16)",
                oldPrecision: 36,
                oldScale: 16,
                oldNullable: true);
        }
    }
}
