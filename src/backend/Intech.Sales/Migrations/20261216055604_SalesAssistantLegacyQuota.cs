using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Sales.Migrations
{
    /// <inheritdoc />
    public partial class SalesAssistantLegacyQuota : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_assistant_calls",
                schema: "sales",
                table: "assistant_usage");

            migrationBuilder.AddCheckConstraint(
                name: "CK_assistant_calls",
                schema: "sales",
                table: "assistant_usage",
                sql: "\"Calls\" BETWEEN 0 AND 150");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_assistant_calls",
                schema: "sales",
                table: "assistant_usage");

            migrationBuilder.AddCheckConstraint(
                name: "CK_assistant_calls",
                schema: "sales",
                table: "assistant_usage",
                sql: "\"Calls\" BETWEEN 0 AND 20");
        }
    }
}
