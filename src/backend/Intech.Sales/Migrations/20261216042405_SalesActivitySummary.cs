using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Sales.Migrations
{
    /// <inheritdoc />
    public partial class SalesActivitySummary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastActivityAt",
                schema: "sales",
                table: "opportunities",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LastActivityAt",
                schema: "sales",
                table: "opportunities");
        }
    }
}
