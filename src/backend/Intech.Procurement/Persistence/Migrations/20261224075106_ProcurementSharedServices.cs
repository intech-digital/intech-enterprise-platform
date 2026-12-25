using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Procurement.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProcurementSharedServices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ArchivedAt",
                schema: "procurement",
                table: "projects",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "documents",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ArchivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_documents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_documents_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalSchema: "procurement",
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "quote_fees",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    QuoteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    SourceRow = table.Column<int>(type: "integer", nullable: true),
                    Description = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    Unit = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    Quantity = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: true),
                    TaxRate = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_quote_fees", x => x.Id);
                    table.ForeignKey(
                        name: "FK_quote_fees_supplier_quotes_QuoteId",
                        column: x => x.QuoteId,
                        principalSchema: "procurement",
                        principalTable: "supplier_quotes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "workflow_notices",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RoundId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectIds = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    RequiredAction = table.Column<int>(type: "integer", nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    StepId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_workflow_notices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_workflow_notices_approval_rounds_RoundId",
                        column: x => x.RoundId,
                        principalSchema: "procurement",
                        principalTable: "approval_rounds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_documents_ProjectId_Kind_TargetId_CreatedAt",
                schema: "procurement",
                table: "documents",
                columns: new[] { "ProjectId", "Kind", "TargetId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_quote_fees_QuoteId_Position",
                schema: "procurement",
                table: "quote_fees",
                columns: new[] { "QuoteId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_workflow_notices_RecipientId_RecordedAt",
                schema: "procurement",
                table: "workflow_notices",
                columns: new[] { "RecipientId", "RecordedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_workflow_notices_RecordedAt",
                schema: "procurement",
                table: "workflow_notices",
                column: "RecordedAt");

            migrationBuilder.CreateIndex(
                name: "IX_workflow_notices_RoundId",
                schema: "procurement",
                table: "workflow_notices",
                column: "RoundId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "documents",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "quote_fees",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "workflow_notices",
                schema: "procurement");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                schema: "procurement",
                table: "projects");
        }
    }
}
