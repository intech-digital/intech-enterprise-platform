using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Sales.Migrations
{
    /// <inheritdoc />
    public partial class SalesFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "sales");

            migrationBuilder.CreateTable(
                name: "customers",
                schema: "sales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    NormalizedName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    TaxCode = table.Column<string>(type: "character varying(13)", maxLength: 13, nullable: false),
                    Phone = table.Column<string>(type: "text", nullable: false),
                    Address = table.Column<string>(type: "text", nullable: false),
                    Industry = table.Column<string>(type: "text", nullable: false),
                    Region = table.Column<string>(type: "text", nullable: false),
                    Source = table.Column<string>(type: "text", nullable: false),
                    SourceDetail = table.Column<string>(type: "text", nullable: false),
                    Website = table.Column<string>(type: "text", nullable: false),
                    ContactName = table.Column<string>(type: "text", nullable: false),
                    ContactPosition = table.Column<string>(type: "text", nullable: false),
                    ContactPhone = table.Column<string>(type: "text", nullable: false),
                    Email = table.Column<string>(type: "text", nullable: false),
                    Note = table.Column<string>(type: "text", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessUnitId = table.Column<Guid>(type: "uuid", nullable: true),
                    ScopeKey = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false),
                    LegacyId = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customers", x => x.Id);
                    table.UniqueConstraint("AK_customers_Id_CompanyId_ScopeKey", x => new { x.Id, x.CompanyId, x.ScopeKey });
                    table.CheckConstraint("CK_customer_scope", "\"ScopeKey\" = COALESCE(\"BusinessUnitId\", '00000000-0000-0000-0000-000000000000'::uuid)");
                    table.ForeignKey(
                        name: "FK_customers_business_units_BusinessUnitId_CompanyId",
                        columns: x => new { x.BusinessUnitId, x.CompanyId },
                        principalSchema: "organization",
                        principalTable: "business_units",
                        principalColumns: new[] { "Id", "CompanyId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customers_companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "organization",
                        principalTable: "companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customers_users_OwnerId",
                        column: x => x.OwnerId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "import_runs",
                schema: "sales",
                columns: table => new
                {
                    Source = table.Column<string>(type: "text", nullable: false),
                    Sha256 = table.Column<string>(type: "text", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_import_runs", x => x.Source);
                });

            migrationBuilder.CreateTable(
                name: "targets",
                schema: "sales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessUnitId = table.Column<Guid>(type: "uuid", nullable: true),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Month = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_targets", x => x.Id);
                    table.CheckConstraint("CK_target_valid", "\"Year\" BETWEEN 2000 AND 2200 AND \"Month\" BETWEEN 1 AND 12 AND \"Amount\" >= 0");
                    table.ForeignKey(
                        name: "FK_targets_business_units_BusinessUnitId_CompanyId",
                        columns: x => new { x.BusinessUnitId, x.CompanyId },
                        principalSchema: "organization",
                        principalTable: "business_units",
                        principalColumns: new[] { "Id", "CompanyId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_targets_companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "organization",
                        principalTable: "companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_targets_users_OwnerId",
                        column: x => x.OwnerId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "opportunities",
                schema: "sales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Stage = table.Column<string>(type: "text", nullable: false),
                    StageDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Value = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    CloseDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Service = table.Column<string>(type: "text", nullable: false),
                    Team = table.Column<string>(type: "text", nullable: false),
                    Source = table.Column<string>(type: "text", nullable: false),
                    SourceDetail = table.Column<string>(type: "text", nullable: false),
                    ContactName = table.Column<string>(type: "text", nullable: false),
                    ContactPosition = table.Column<string>(type: "text", nullable: false),
                    ContactPhone = table.Column<string>(type: "text", nullable: false),
                    ContactEmail = table.Column<string>(type: "text", nullable: false),
                    Request = table.Column<string>(type: "text", nullable: false),
                    Note = table.Column<string>(type: "text", nullable: false),
                    CrmId = table.Column<string>(type: "text", nullable: false),
                    NextAction = table.Column<string>(type: "text", nullable: false),
                    NextDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ReceivedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ReceivedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    Evaluation = table.Column<string>(type: "text", nullable: false),
                    EvaluationReason = table.Column<string>(type: "text", nullable: false),
                    EvaluatedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    EvaluatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    SurveyDate = table.Column<DateOnly>(type: "date", nullable: true),
                    DecisionMaker = table.Column<string>(type: "text", nullable: false),
                    QuoteNo = table.Column<string>(type: "text", nullable: false),
                    QuoteDate = table.Column<DateOnly>(type: "date", nullable: true),
                    QuoteValue = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    PriceAsked = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    PriceOffered = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    PriceNote = table.Column<string>(type: "text", nullable: false),
                    PaymentAsked = table.Column<string>(type: "text", nullable: false),
                    PaymentOffered = table.Column<string>(type: "text", nullable: false),
                    WarrantyAsked = table.Column<string>(type: "text", nullable: false),
                    WarrantyOffered = table.Column<string>(type: "text", nullable: false),
                    NegotiationOther = table.Column<string>(type: "text", nullable: false),
                    ContractNo = table.Column<string>(type: "text", nullable: false),
                    ContractValue = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    WonDate = table.Column<DateOnly>(type: "date", nullable: true),
                    LostReason = table.Column<string>(type: "text", nullable: false),
                    LostTo = table.Column<string>(type: "text", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessUnitId = table.Column<Guid>(type: "uuid", nullable: true),
                    ScopeKey = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Archived = table.Column<bool>(type: "boolean", nullable: false),
                    LegacyId = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_opportunities", x => x.Id);
                    table.UniqueConstraint("AK_opportunities_Id_CompanyId", x => new { x.Id, x.CompanyId });
                    table.CheckConstraint("CK_opportunity_money", "\"Value\" >= 0 AND \"ContractValue\" >= 0 AND \"QuoteValue\" >= 0 AND \"PriceAsked\" >= 0 AND \"PriceOffered\" >= 0");
                    table.CheckConstraint("CK_opportunity_scope", "\"ScopeKey\" = COALESCE(\"BusinessUnitId\", '00000000-0000-0000-0000-000000000000'::uuid)");
                    table.CheckConstraint("CK_opportunity_stage", "\"Stage\" IN ('moi','khao_sat','bao_gia','cham_soc','thuong_thao','ket_thuc','trung','mat','khong_cs')");
                    table.ForeignKey(
                        name: "FK_opportunities_business_units_BusinessUnitId_CompanyId",
                        columns: x => new { x.BusinessUnitId, x.CompanyId },
                        principalSchema: "organization",
                        principalTable: "business_units",
                        principalColumns: new[] { "Id", "CompanyId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_opportunities_companies_CompanyId",
                        column: x => x.CompanyId,
                        principalSchema: "organization",
                        principalTable: "companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_opportunities_customers_CustomerId_CompanyId_ScopeKey",
                        columns: x => new { x.CustomerId, x.CompanyId, x.ScopeKey },
                        principalSchema: "sales",
                        principalTable: "customers",
                        principalColumns: new[] { "Id", "CompanyId", "ScopeKey" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_opportunities_users_OwnerId",
                        column: x => x.OwnerId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cares",
                schema: "sales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OpportunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Type = table.Column<string>(type: "text", nullable: false),
                    ResponsibleId = table.Column<Guid>(type: "uuid", nullable: false),
                    Content = table.Column<string>(type: "text", nullable: false),
                    NextAction = table.Column<string>(type: "text", nullable: false),
                    NextDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Completed = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cares", x => x.Id);
                    table.ForeignKey(
                        name: "FK_cares_opportunities_OpportunityId",
                        column: x => x.OpportunityId,
                        principalSchema: "sales",
                        principalTable: "opportunities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_cares_users_ResponsibleId",
                        column: x => x.ResponsibleId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "history",
                schema: "sales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: true),
                    OpportunityId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActorLabel = table.Column<string>(type: "text", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Action = table.Column<string>(type: "text", nullable: false),
                    Text = table.Column<string>(type: "text", nullable: false),
                    PreviousStage = table.Column<string>(type: "text", nullable: false),
                    NewStage = table.Column<string>(type: "text", nullable: false),
                    LegacyId = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_history", x => x.Id);
                    table.CheckConstraint("CK_history_parent", "(\"CustomerId\" IS NULL) <> (\"OpportunityId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_history_customers_CustomerId",
                        column: x => x.CustomerId,
                        principalSchema: "sales",
                        principalTable: "customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_history_opportunities_OpportunityId",
                        column: x => x.OpportunityId,
                        principalSchema: "sales",
                        principalTable: "opportunities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_history_users_ActorId",
                        column: x => x.ActorId,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "intakes",
                schema: "sales",
                columns: table => new
                {
                    OpportunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerName = table.Column<string>(type: "text", nullable: false),
                    ContactName = table.Column<string>(type: "text", nullable: false),
                    ContactPosition = table.Column<string>(type: "text", nullable: false),
                    ContactPhone = table.Column<string>(type: "text", nullable: false),
                    ContactEmail = table.Column<string>(type: "text", nullable: false),
                    Source = table.Column<string>(type: "text", nullable: false),
                    Service = table.Column<string>(type: "text", nullable: false),
                    Value = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    Request = table.Column<string>(type: "text", nullable: false),
                    Note = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_intakes", x => x.OpportunityId);
                    table.ForeignKey(
                        name: "FK_intakes_opportunities_OpportunityId",
                        column: x => x.OpportunityId,
                        principalSchema: "sales",
                        principalTable: "opportunities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "quotes",
                schema: "sales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OpportunityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<string>(type: "text", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(20,2)", precision: 20, scale: 2, nullable: false),
                    Notes = table.Column<string>(type: "text", nullable: false),
                    ExternalLink = table.Column<string>(type: "text", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_quotes", x => x.Id);
                    table.UniqueConstraint("AK_quotes_Id_OpportunityId", x => new { x.Id, x.OpportunityId });
                    table.CheckConstraint("CK_quote_amount", "\"Amount\" >= 0");
                    table.ForeignKey(
                        name: "FK_quotes_opportunities_OpportunityId",
                        column: x => x.OpportunityId,
                        principalSchema: "sales",
                        principalTable: "opportunities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "quote_files",
                schema: "sales",
                columns: table => new
                {
                    FileId = table.Column<Guid>(type: "uuid", nullable: false),
                    QuoteId = table.Column<Guid>(type: "uuid", nullable: false),
                    OpportunityId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_quote_files", x => x.FileId);
                    table.ForeignKey(
                        name: "FK_quote_files_objects_FileId",
                        column: x => x.FileId,
                        principalSchema: "storage",
                        principalTable: "objects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_quote_files_quotes_QuoteId_OpportunityId",
                        columns: x => new { x.QuoteId, x.OpportunityId },
                        principalSchema: "sales",
                        principalTable: "quotes",
                        principalColumns: new[] { "Id", "OpportunityId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_cares_OpportunityId_Ordinal",
                schema: "sales",
                table: "cares",
                columns: new[] { "OpportunityId", "Ordinal" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cares_ResponsibleId",
                schema: "sales",
                table: "cares",
                column: "ResponsibleId");

            migrationBuilder.CreateIndex(
                name: "IX_customers_BusinessUnitId_CompanyId",
                schema: "sales",
                table: "customers",
                columns: new[] { "BusinessUnitId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_customers_CompanyId_BusinessUnitId_OwnerId",
                schema: "sales",
                table: "customers",
                columns: new[] { "CompanyId", "BusinessUnitId", "OwnerId" });

            migrationBuilder.CreateIndex(
                name: "IX_customers_CompanyId_NormalizedName",
                schema: "sales",
                table: "customers",
                columns: new[] { "CompanyId", "NormalizedName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_customers_CompanyId_TaxCode",
                schema: "sales",
                table: "customers",
                columns: new[] { "CompanyId", "TaxCode" },
                unique: true,
                filter: "\"TaxCode\" <> ''");

            migrationBuilder.CreateIndex(
                name: "IX_customers_CreatedAt",
                schema: "sales",
                table: "customers",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_customers_LegacyId",
                schema: "sales",
                table: "customers",
                column: "LegacyId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_customers_OwnerId",
                schema: "sales",
                table: "customers",
                column: "OwnerId");

            migrationBuilder.CreateIndex(
                name: "IX_history_ActorId",
                schema: "sales",
                table: "history",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_history_CustomerId_At",
                schema: "sales",
                table: "history",
                columns: new[] { "CustomerId", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_history_LegacyId",
                schema: "sales",
                table: "history",
                column: "LegacyId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_history_OpportunityId_At",
                schema: "sales",
                table: "history",
                columns: new[] { "OpportunityId", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_opportunities_BusinessUnitId_CompanyId",
                schema: "sales",
                table: "opportunities",
                columns: new[] { "BusinessUnitId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_opportunities_CompanyId_BusinessUnitId_OwnerId",
                schema: "sales",
                table: "opportunities",
                columns: new[] { "CompanyId", "BusinessUnitId", "OwnerId" });

            migrationBuilder.CreateIndex(
                name: "IX_opportunities_CompanyId_Stage_CloseDate",
                schema: "sales",
                table: "opportunities",
                columns: new[] { "CompanyId", "Stage", "CloseDate" });

            migrationBuilder.CreateIndex(
                name: "IX_opportunities_CustomerId",
                schema: "sales",
                table: "opportunities",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_opportunities_CustomerId_CompanyId_ScopeKey",
                schema: "sales",
                table: "opportunities",
                columns: new[] { "CustomerId", "CompanyId", "ScopeKey" });

            migrationBuilder.CreateIndex(
                name: "IX_opportunities_LegacyId",
                schema: "sales",
                table: "opportunities",
                column: "LegacyId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_opportunities_OwnerId_WonDate",
                schema: "sales",
                table: "opportunities",
                columns: new[] { "OwnerId", "WonDate" });

            migrationBuilder.CreateIndex(
                name: "IX_quote_files_QuoteId_OpportunityId",
                schema: "sales",
                table: "quote_files",
                columns: new[] { "QuoteId", "OpportunityId" });

            migrationBuilder.CreateIndex(
                name: "IX_quotes_OpportunityId_Ordinal",
                schema: "sales",
                table: "quotes",
                columns: new[] { "OpportunityId", "Ordinal" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_targets_BusinessUnitId_CompanyId",
                schema: "sales",
                table: "targets",
                columns: new[] { "BusinessUnitId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_targets_CompanyId_BusinessUnitId_OwnerId_Year_Month",
                schema: "sales",
                table: "targets",
                columns: new[] { "CompanyId", "BusinessUnitId", "OwnerId", "Year", "Month" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_targets_OwnerId",
                schema: "sales",
                table: "targets",
                column: "OwnerId");
            migrationBuilder.Sql("""
                CREATE TRIGGER history_append_only BEFORE UPDATE OR DELETE ON sales.history
                FOR EACH ROW EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER intake_immutable BEFORE UPDATE OR DELETE ON sales.intakes
                FOR EACH ROW EXECUTE FUNCTION audit.reject_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cares",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "history",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "import_runs",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "intakes",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "quote_files",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "targets",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "quotes",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "opportunities",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "customers",
                schema: "sales");
        }
    }
}
