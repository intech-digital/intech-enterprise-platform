using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Procurement.Migrations
{
    /// <inheritdoc />
    public partial class ProcurementFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "procurement");

            migrationBuilder.CreateTable(
                name: "command_receipts",
                schema: "procurement",
                columns: table => new
                {
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    TargetId = table.Column<Guid>(type: "uuid", nullable: false),
                    IntentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Fingerprint = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_command_receipts", x => new { x.ActorId, x.Action, x.TargetId, x.IntentId });
                });

            migrationBuilder.CreateTable(
                name: "material_units",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_material_units", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "payment_requests",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessNumber = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payment_requests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "projects",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessUnitId = table.Column<Guid>(type: "uuid", nullable: true),
                    Code = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Name = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    HasNorm = table.Column<bool>(type: "boolean", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_projects", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "source_records",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceSystem = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SourceDataset = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Generation = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Collection = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ExternalId = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    SourceVersion = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Disposition = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ObservedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_source_records", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "suppliers",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_suppliers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "materials",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitId = table.Column<Guid>(type: "uuid", nullable: true),
                    Code = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Name = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_materials", x => x.Id);
                    table.ForeignKey(
                        name: "FK_materials_material_units_UnitId",
                        column: x => x.UnitId,
                        principalSchema: "procurement",
                        principalTable: "material_units",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "business_policies",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    Key = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    Settings = table.Column<string>(type: "jsonb", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_business_policies", x => x.Id);
                    table.ForeignKey(
                        name: "FK_business_policies_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalSchema: "procurement",
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "norm_revisions",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    PreviousRevisionId = table.Column<Guid>(type: "uuid", nullable: true),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    SourceNumber = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    RecordedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_norm_revisions", x => x.Id);
                    table.UniqueConstraint("AK_norm_revisions_Id_ProjectId", x => new { x.Id, x.ProjectId });
                    table.ForeignKey(
                        name: "FK_norm_revisions_norm_revisions_PreviousRevisionId_ProjectId",
                        columns: x => new { x.PreviousRevisionId, x.ProjectId },
                        principalSchema: "procurement",
                        principalTable: "norm_revisions",
                        principalColumns: new[] { "Id", "ProjectId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_norm_revisions_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalSchema: "procurement",
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "proposals",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessNumber = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    ReplacesProposalId = table.Column<Guid>(type: "uuid", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_proposals", x => x.Id);
                    table.UniqueConstraint("AK_proposals_Id_ProjectId", x => new { x.Id, x.ProjectId });
                    table.ForeignKey(
                        name: "FK_proposals_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalSchema: "procurement",
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_proposals_proposals_ReplacesProposalId_ProjectId",
                        columns: x => new { x.ReplacesProposalId, x.ProjectId },
                        principalSchema: "procurement",
                        principalTable: "proposals",
                        principalColumns: new[] { "Id", "ProjectId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "warehouses",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Name = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_warehouses", x => x.Id);
                    table.UniqueConstraint("AK_warehouses_Id_ProjectId", x => new { x.Id, x.ProjectId });
                    table.ForeignKey(
                        name: "FK_warehouses_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalSchema: "procurement",
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "source_links",
                schema: "procurement",
                columns: table => new
                {
                    SourceRecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetKind = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    TargetId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_source_links", x => new { x.SourceRecordId, x.TargetKind, x.TargetId });
                    table.ForeignKey(
                        name: "FK_source_links_source_records_SourceRecordId",
                        column: x => x.SourceRecordId,
                        principalSchema: "procurement",
                        principalTable: "source_records",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payment_request_revisions",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    SupplierId = table.Column<Guid>(type: "uuid", nullable: true),
                    SupplierSnapshot = table.Column<string>(type: "text", nullable: false),
                    Kind = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    Note = table.Column<string>(type: "text", nullable: true),
                    RequestedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    RecordedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payment_request_revisions", x => x.Id);
                    table.UniqueConstraint("AK_payment_request_revisions_Id_RequestId", x => new { x.Id, x.RequestId });
                    table.ForeignKey(
                        name: "FK_payment_request_revisions_payment_requests_RequestId",
                        column: x => x.RequestId,
                        principalSchema: "procurement",
                        principalTable: "payment_requests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payment_request_revisions_suppliers_SupplierId",
                        column: x => x.SupplierId,
                        principalSchema: "procurement",
                        principalTable: "suppliers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_aliases",
                schema: "procurement",
                columns: table => new
                {
                    SupplierId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_supplier_aliases", x => new { x.SupplierId, x.Name });
                    table.ForeignKey(
                        name: "FK_supplier_aliases_suppliers_SupplierId",
                        column: x => x.SupplierId,
                        principalSchema: "procurement",
                        principalTable: "suppliers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "code_request_revisions",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    MaterialId = table.Column<Guid>(type: "uuid", nullable: true),
                    UnitId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProposedCode = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    RecordedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_code_request_revisions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_code_request_revisions_material_units_UnitId",
                        column: x => x.UnitId,
                        principalSchema: "procurement",
                        principalTable: "material_units",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_code_request_revisions_materials_MaterialId",
                        column: x => x.MaterialId,
                        principalSchema: "procurement",
                        principalTable: "materials",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "material_aliases",
                schema: "procurement",
                columns: table => new
                {
                    MaterialId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_material_aliases", x => new { x.MaterialId, x.Code });
                    table.ForeignKey(
                        name: "FK_material_aliases_materials_MaterialId",
                        column: x => x.MaterialId,
                        principalSchema: "procurement",
                        principalTable: "materials",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "project_materials",
                schema: "procurement",
                columns: table => new
                {
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    MaterialId = table.Column<Guid>(type: "uuid", nullable: false),
                    IsAvailableFromStock = table.Column<bool>(type: "boolean", nullable: true),
                    LowStockThreshold = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: true),
                    OrderBy = table.Column<DateOnly>(type: "date", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_materials", x => new { x.ProjectId, x.MaterialId });
                    table.ForeignKey(
                        name: "FK_project_materials_materials_MaterialId",
                        column: x => x.MaterialId,
                        principalSchema: "procurement",
                        principalTable: "materials",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_project_materials_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalSchema: "procurement",
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "norm_lines",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    MaterialId = table.Column<Guid>(type: "uuid", nullable: true),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    MaterialCode = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    UnitSnapshot = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    Quantity = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: true),
                    ReferencePrice = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: true),
                    PricingActorId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_norm_lines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_norm_lines_materials_MaterialId",
                        column: x => x.MaterialId,
                        principalSchema: "procurement",
                        principalTable: "materials",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_norm_lines_norm_revisions_RevisionId",
                        column: x => x.RevisionId,
                        principalSchema: "procurement",
                        principalTable: "norm_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "evaluations",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProposalId = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessNumber = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_evaluations", x => x.Id);
                    table.UniqueConstraint("AK_evaluations_Id_ProposalId", x => new { x.Id, x.ProposalId });
                    table.ForeignKey(
                        name: "FK_evaluations_proposals_ProposalId",
                        column: x => x.ProposalId,
                        principalSchema: "procurement",
                        principalTable: "proposals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "proposal_buyers",
                schema: "procurement",
                columns: table => new
                {
                    ProposalId = table.Column<Guid>(type: "uuid", nullable: false),
                    BuyerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_proposal_buyers", x => new { x.ProposalId, x.BuyerId });
                    table.ForeignKey(
                        name: "FK_proposal_buyers_proposals_ProposalId",
                        column: x => x.ProposalId,
                        principalSchema: "procurement",
                        principalTable: "proposals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "proposal_revisions",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProposalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    SourceNumber = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    Note = table.Column<string>(type: "text", nullable: true),
                    RecordedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: true),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_proposal_revisions", x => x.Id);
                    table.UniqueConstraint("AK_proposal_revisions_Id_ProposalId", x => new { x.Id, x.ProposalId });
                    table.ForeignKey(
                        name: "FK_proposal_revisions_proposals_ProposalId",
                        column: x => x.ProposalId,
                        principalSchema: "procurement",
                        principalTable: "proposals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payment_postings",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestRevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payment_postings", x => x.Id);
                    table.UniqueConstraint("AK_payment_postings_Id_RequestRevisionId", x => new { x.Id, x.RequestRevisionId });
                    table.ForeignKey(
                        name: "FK_payment_postings_payment_request_revisions_RequestRevisionI~",
                        columns: x => new { x.RequestRevisionId, x.RequestId },
                        principalSchema: "procurement",
                        principalTable: "payment_request_revisions",
                        principalColumns: new[] { "Id", "RequestId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payment_schedules",
                schema: "procurement",
                columns: table => new
                {
                    EvaluationId = table.Column<Guid>(type: "uuid", nullable: false),
                    DueOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payment_schedules", x => x.EvaluationId);
                    table.ForeignKey(
                        name: "FK_payment_schedules_evaluations_EvaluationId",
                        column: x => x.EvaluationId,
                        principalSchema: "procurement",
                        principalTable: "evaluations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "evaluation_revisions",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EvaluationId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProposalId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProposalRevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    RecordedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_evaluation_revisions", x => x.Id);
                    table.UniqueConstraint("AK_evaluation_revisions_Id_ProposalRevisionId", x => new { x.Id, x.ProposalRevisionId });
                    table.ForeignKey(
                        name: "FK_evaluation_revisions_evaluations_EvaluationId_ProposalId",
                        columns: x => new { x.EvaluationId, x.ProposalId },
                        principalSchema: "procurement",
                        principalTable: "evaluations",
                        principalColumns: new[] { "Id", "ProposalId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_evaluation_revisions_proposal_revisions_ProposalRevisionId_~",
                        columns: x => new { x.ProposalRevisionId, x.ProposalId },
                        principalSchema: "procurement",
                        principalTable: "proposal_revisions",
                        principalColumns: new[] { "Id", "ProposalId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "proposal_lines",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    MaterialId = table.Column<Guid>(type: "uuid", nullable: true),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    UnitSnapshot = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    RequestedQuantity = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: true),
                    NormQuantity = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: true),
                    PriorQuantity = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: true),
                    RequiredOn = table.Column<DateOnly>(type: "date", nullable: true),
                    VarianceReason = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_proposal_lines", x => x.Id);
                    table.UniqueConstraint("AK_proposal_lines_Id_RevisionId", x => new { x.Id, x.RevisionId });
                    table.ForeignKey(
                        name: "FK_proposal_lines_materials_MaterialId",
                        column: x => x.MaterialId,
                        principalSchema: "procurement",
                        principalTable: "materials",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_proposal_lines_proposal_revisions_RevisionId",
                        column: x => x.RevisionId,
                        principalSchema: "procurement",
                        principalTable: "proposal_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "receipts",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProposalRevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConfirmedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ConfirmedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Note = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_receipts", x => x.Id);
                    table.UniqueConstraint("AK_receipts_Id_ProposalRevisionId", x => new { x.Id, x.ProposalRevisionId });
                    table.ForeignKey(
                        name: "FK_receipts_proposal_revisions_ProposalRevisionId",
                        column: x => x.ProposalRevisionId,
                        principalSchema: "procurement",
                        principalTable: "proposal_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "approval_rounds",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    NormRevisionId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProposalRevisionId = table.Column<Guid>(type: "uuid", nullable: true),
                    EvaluationRevisionId = table.Column<Guid>(type: "uuid", nullable: true),
                    CodeRequestRevisionId = table.Column<Guid>(type: "uuid", nullable: true),
                    PaymentRequestRevisionId = table.Column<Guid>(type: "uuid", nullable: true),
                    PreviousRoundId = table.Column<Guid>(type: "uuid", nullable: true),
                    Workflow = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    SubmittedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ApprovedBasisSnapshot = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_approval_rounds", x => x.Id);
                    table.CheckConstraint("ck_procurement_approval_revision", "num_nonnulls(\"NormRevisionId\", \"ProposalRevisionId\", \"EvaluationRevisionId\", \"CodeRequestRevisionId\", \"PaymentRequestRevisionId\") = 1");
                    table.ForeignKey(
                        name: "FK_approval_rounds_approval_rounds_PreviousRoundId",
                        column: x => x.PreviousRoundId,
                        principalSchema: "procurement",
                        principalTable: "approval_rounds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_approval_rounds_code_request_revisions_CodeRequestRevisionId",
                        column: x => x.CodeRequestRevisionId,
                        principalSchema: "procurement",
                        principalTable: "code_request_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_approval_rounds_evaluation_revisions_EvaluationRevisionId",
                        column: x => x.EvaluationRevisionId,
                        principalSchema: "procurement",
                        principalTable: "evaluation_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_approval_rounds_norm_revisions_NormRevisionId",
                        column: x => x.NormRevisionId,
                        principalSchema: "procurement",
                        principalTable: "norm_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_approval_rounds_payment_request_revisions_PaymentRequestRev~",
                        column: x => x.PaymentRequestRevisionId,
                        principalSchema: "procurement",
                        principalTable: "payment_request_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_approval_rounds_proposal_revisions_ProposalRevisionId",
                        column: x => x.ProposalRevisionId,
                        principalSchema: "procurement",
                        principalTable: "proposal_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payment_request_lines",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    EvaluationRevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    TotalSnapshot = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: true),
                    OutstandingSnapshot = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payment_request_lines", x => x.Id);
                    table.UniqueConstraint("AK_payment_request_lines_Id_RevisionId_EvaluationRevisionId", x => new { x.Id, x.RevisionId, x.EvaluationRevisionId });
                    table.ForeignKey(
                        name: "FK_payment_request_lines_evaluation_revisions_EvaluationRevisi~",
                        column: x => x.EvaluationRevisionId,
                        principalSchema: "procurement",
                        principalTable: "evaluation_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payment_request_lines_payment_request_revisions_RevisionId",
                        column: x => x.RevisionId,
                        principalSchema: "procurement",
                        principalTable: "payment_request_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_quotes",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EvaluationRevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProposalRevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    SupplierId = table.Column<Guid>(type: "uuid", nullable: true),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    Selected = table.Column<bool>(type: "boolean", nullable: false),
                    SupplierSnapshot = table.Column<string>(type: "text", nullable: false),
                    TermsSnapshot = table.Column<string>(type: "text", nullable: true),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    Shipping = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: true),
                    ShippingTaxRate = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: true),
                    Subtotal = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: true),
                    Tax = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: true),
                    Total = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_supplier_quotes", x => x.Id);
                    table.UniqueConstraint("AK_supplier_quotes_Id_ProposalRevisionId", x => new { x.Id, x.ProposalRevisionId });
                    table.ForeignKey(
                        name: "FK_supplier_quotes_evaluation_revisions_EvaluationRevisionId_P~",
                        columns: x => new { x.EvaluationRevisionId, x.ProposalRevisionId },
                        principalSchema: "procurement",
                        principalTable: "evaluation_revisions",
                        principalColumns: new[] { "Id", "ProposalRevisionId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_supplier_quotes_suppliers_SupplierId",
                        column: x => x.SupplierId,
                        principalSchema: "procurement",
                        principalTable: "suppliers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_ratings",
                schema: "procurement",
                columns: table => new
                {
                    EvaluationRevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    RatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Quality = table.Column<int>(type: "integer", nullable: false),
                    Schedule = table.Column<int>(type: "integer", nullable: false),
                    Note = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_supplier_ratings", x => x.EvaluationRevisionId);
                    table.CheckConstraint("ck_procurement_rating", "\"Quality\" BETWEEN 1 AND 5 AND \"Schedule\" BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_supplier_ratings_evaluation_revisions_EvaluationRevisionId",
                        column: x => x.EvaluationRevisionId,
                        principalSchema: "procurement",
                        principalTable: "evaluation_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inspections",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProposalLineId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Finding = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inspections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_inspections_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalSchema: "procurement",
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inspections_proposal_lines_ProposalLineId",
                        column: x => x.ProposalLineId,
                        principalSchema: "procurement",
                        principalTable: "proposal_lines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_tracking",
                schema: "procurement",
                columns: table => new
                {
                    ProposalLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    OrderedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    CommittedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    QuoteStamped = table.Column<bool>(type: "boolean", nullable: true),
                    InvoiceReceived = table.Column<bool>(type: "boolean", nullable: true),
                    PromisedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    DeliveredOn = table.Column<DateOnly>(type: "date", nullable: true),
                    HandedOverAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_tracking", x => x.ProposalLineId);
                    table.ForeignKey(
                        name: "FK_purchase_tracking_proposal_lines_ProposalLineId",
                        column: x => x.ProposalLineId,
                        principalSchema: "procurement",
                        principalTable: "proposal_lines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "receipt_evidence",
                schema: "procurement",
                columns: table => new
                {
                    ReceiptId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_receipt_evidence", x => new { x.ReceiptId, x.AssetId });
                    table.ForeignKey(
                        name: "FK_receipt_evidence_receipts_ReceiptId",
                        column: x => x.ReceiptId,
                        principalSchema: "procurement",
                        principalTable: "receipts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "receipt_lines",
                schema: "procurement",
                columns: table => new
                {
                    ReceiptId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProposalLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProposalRevisionId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_receipt_lines", x => new { x.ReceiptId, x.ProposalLineId });
                    table.ForeignKey(
                        name: "FK_receipt_lines_proposal_lines_ProposalLineId_ProposalRevisio~",
                        columns: x => new { x.ProposalLineId, x.ProposalRevisionId },
                        principalSchema: "procurement",
                        principalTable: "proposal_lines",
                        principalColumns: new[] { "Id", "RevisionId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_receipt_lines_receipts_ReceiptId_ProposalRevisionId",
                        columns: x => new { x.ReceiptId, x.ProposalRevisionId },
                        principalSchema: "procurement",
                        principalTable: "receipts",
                        principalColumns: new[] { "Id", "ProposalRevisionId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_movements",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "uuid", nullable: true),
                    MaterialId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReceiptId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReversesMovementId = table.Column<Guid>(type: "uuid", nullable: true),
                    Kind = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UnitSnapshot = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: false),
                    StocktakeQuantity = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: true),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: true),
                    RecordedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_movements", x => x.Id);
                    table.UniqueConstraint("AK_stock_movements_Id_ProjectId", x => new { x.Id, x.ProjectId });
                    table.ForeignKey(
                        name: "FK_stock_movements_materials_MaterialId",
                        column: x => x.MaterialId,
                        principalSchema: "procurement",
                        principalTable: "materials",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_movements_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalSchema: "procurement",
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_movements_receipts_ReceiptId",
                        column: x => x.ReceiptId,
                        principalSchema: "procurement",
                        principalTable: "receipts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_movements_stock_movements_ReversesMovementId_ProjectId",
                        columns: x => new { x.ReversesMovementId, x.ProjectId },
                        principalSchema: "procurement",
                        principalTable: "stock_movements",
                        principalColumns: new[] { "Id", "ProjectId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_movements_warehouses_WarehouseId_ProjectId",
                        columns: x => new { x.WarehouseId, x.ProjectId },
                        principalSchema: "procurement",
                        principalTable: "warehouses",
                        principalColumns: new[] { "Id", "ProjectId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "approval_steps",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RoundId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    AssigneeId = table.Column<Guid>(type: "uuid", nullable: true),
                    RoleSnapshot = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_approval_steps", x => x.Id);
                    table.CheckConstraint("ck_procurement_approval_position", "\"Position\" >= 0");
                    table.ForeignKey(
                        name: "FK_approval_steps_approval_rounds_RoundId",
                        column: x => x.RoundId,
                        principalSchema: "procurement",
                        principalTable: "approval_rounds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payment_entries",
                schema: "procurement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EvaluationRevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PostingId = table.Column<Guid>(type: "uuid", nullable: true),
                    RequestRevisionId = table.Column<Guid>(type: "uuid", nullable: true),
                    RequestLineId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReversesEntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: false),
                    PaidOn = table.Column<DateOnly>(type: "date", nullable: true),
                    RecordedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payment_entries", x => x.Id);
                    table.UniqueConstraint("AK_payment_entries_Id_EvaluationRevisionId", x => new { x.Id, x.EvaluationRevisionId });
                    table.CheckConstraint("ck_procurement_payment_posting_link", "num_nonnulls(\"PostingId\", \"RequestRevisionId\", \"RequestLineId\") IN (0, 3)");
                    table.ForeignKey(
                        name: "FK_payment_entries_evaluation_revisions_EvaluationRevisionId",
                        column: x => x.EvaluationRevisionId,
                        principalSchema: "procurement",
                        principalTable: "evaluation_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payment_entries_payment_entries_ReversesEntryId_EvaluationR~",
                        columns: x => new { x.ReversesEntryId, x.EvaluationRevisionId },
                        principalSchema: "procurement",
                        principalTable: "payment_entries",
                        principalColumns: new[] { "Id", "EvaluationRevisionId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payment_entries_payment_postings_PostingId_RequestRevisionId",
                        columns: x => new { x.PostingId, x.RequestRevisionId },
                        principalSchema: "procurement",
                        principalTable: "payment_postings",
                        principalColumns: new[] { "Id", "RequestRevisionId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payment_entries_payment_request_lines_RequestLineId_Request~",
                        columns: x => new { x.RequestLineId, x.RequestRevisionId, x.EvaluationRevisionId },
                        principalSchema: "procurement",
                        principalTable: "payment_request_lines",
                        principalColumns: new[] { "Id", "RevisionId", "EvaluationRevisionId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "quote_lines",
                schema: "procurement",
                columns: table => new
                {
                    QuoteId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProposalLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProposalRevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: true),
                    UnitPrice = table.Column<decimal>(type: "numeric(28,8)", precision: 28, scale: 8, nullable: true),
                    TaxRate = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: true),
                    QuantityChangeReason = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_quote_lines", x => new { x.QuoteId, x.ProposalLineId });
                    table.ForeignKey(
                        name: "FK_quote_lines_proposal_lines_ProposalLineId_ProposalRevisionId",
                        columns: x => new { x.ProposalLineId, x.ProposalRevisionId },
                        principalSchema: "procurement",
                        principalTable: "proposal_lines",
                        principalColumns: new[] { "Id", "RevisionId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_quote_lines_supplier_quotes_QuoteId_ProposalRevisionId",
                        columns: x => new { x.QuoteId, x.ProposalRevisionId },
                        principalSchema: "procurement",
                        principalTable: "supplier_quotes",
                        principalColumns: new[] { "Id", "ProposalRevisionId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inspection_evidence",
                schema: "procurement",
                columns: table => new
                {
                    InspectionId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inspection_evidence", x => new { x.InspectionId, x.AssetId });
                    table.ForeignKey(
                        name: "FK_inspection_evidence_inspections_InspectionId",
                        column: x => x.InspectionId,
                        principalSchema: "procurement",
                        principalTable: "inspections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "approval_decisions",
                schema: "procurement",
                columns: table => new
                {
                    StepId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: true),
                    HistoricalActorReference = table.Column<string>(type: "text", nullable: true),
                    SignatureAssetId = table.Column<Guid>(type: "uuid", nullable: true),
                    SignatureSourceReference = table.Column<string>(type: "text", nullable: true),
                    Outcome = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: true),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_approval_decisions", x => x.StepId);
                    table.ForeignKey(
                        name: "FK_approval_decisions_approval_steps_StepId",
                        column: x => x.StepId,
                        principalSchema: "procurement",
                        principalTable: "approval_steps",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_approval_rounds_CodeRequestRevisionId",
                schema: "procurement",
                table: "approval_rounds",
                column: "CodeRequestRevisionId");

            migrationBuilder.CreateIndex(
                name: "IX_approval_rounds_EvaluationRevisionId",
                schema: "procurement",
                table: "approval_rounds",
                column: "EvaluationRevisionId");

            migrationBuilder.CreateIndex(
                name: "IX_approval_rounds_NormRevisionId",
                schema: "procurement",
                table: "approval_rounds",
                column: "NormRevisionId");

            migrationBuilder.CreateIndex(
                name: "IX_approval_rounds_PaymentRequestRevisionId",
                schema: "procurement",
                table: "approval_rounds",
                column: "PaymentRequestRevisionId");

            migrationBuilder.CreateIndex(
                name: "IX_approval_rounds_PreviousRoundId",
                schema: "procurement",
                table: "approval_rounds",
                column: "PreviousRoundId");

            migrationBuilder.CreateIndex(
                name: "IX_approval_rounds_ProposalRevisionId",
                schema: "procurement",
                table: "approval_rounds",
                column: "ProposalRevisionId");

            migrationBuilder.CreateIndex(
                name: "IX_approval_steps_AssigneeId_RoundId",
                schema: "procurement",
                table: "approval_steps",
                columns: new[] { "AssigneeId", "RoundId" });

            migrationBuilder.CreateIndex(
                name: "IX_approval_steps_RoundId_Position",
                schema: "procurement",
                table: "approval_steps",
                columns: new[] { "RoundId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_business_policies_ProjectId_Key_Revision",
                schema: "procurement",
                table: "business_policies",
                columns: new[] { "ProjectId", "Key", "Revision" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_code_request_revisions_MaterialId",
                schema: "procurement",
                table: "code_request_revisions",
                column: "MaterialId");

            migrationBuilder.CreateIndex(
                name: "IX_code_request_revisions_RequestId_Revision",
                schema: "procurement",
                table: "code_request_revisions",
                columns: new[] { "RequestId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_code_request_revisions_UnitId",
                schema: "procurement",
                table: "code_request_revisions",
                column: "UnitId");

            migrationBuilder.CreateIndex(
                name: "IX_evaluation_revisions_EvaluationId_ProposalId",
                schema: "procurement",
                table: "evaluation_revisions",
                columns: new[] { "EvaluationId", "ProposalId" });

            migrationBuilder.CreateIndex(
                name: "IX_evaluation_revisions_EvaluationId_Revision",
                schema: "procurement",
                table: "evaluation_revisions",
                columns: new[] { "EvaluationId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_evaluation_revisions_ProposalRevisionId_ProposalId",
                schema: "procurement",
                table: "evaluation_revisions",
                columns: new[] { "ProposalRevisionId", "ProposalId" });

            migrationBuilder.CreateIndex(
                name: "IX_evaluations_ProposalId_BusinessNumber",
                schema: "procurement",
                table: "evaluations",
                columns: new[] { "ProposalId", "BusinessNumber" });

            migrationBuilder.CreateIndex(
                name: "IX_inspections_ProjectId_RecordedAt",
                schema: "procurement",
                table: "inspections",
                columns: new[] { "ProjectId", "RecordedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_inspections_ProposalLineId",
                schema: "procurement",
                table: "inspections",
                column: "ProposalLineId");

            migrationBuilder.CreateIndex(
                name: "IX_material_units_Code",
                schema: "procurement",
                table: "material_units",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_materials_Code",
                schema: "procurement",
                table: "materials",
                column: "Code");

            migrationBuilder.CreateIndex(
                name: "IX_materials_UnitId",
                schema: "procurement",
                table: "materials",
                column: "UnitId");

            migrationBuilder.CreateIndex(
                name: "IX_norm_lines_MaterialId",
                schema: "procurement",
                table: "norm_lines",
                column: "MaterialId");

            migrationBuilder.CreateIndex(
                name: "IX_norm_lines_RevisionId_Position",
                schema: "procurement",
                table: "norm_lines",
                columns: new[] { "RevisionId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_norm_revisions_PreviousRevisionId_ProjectId",
                schema: "procurement",
                table: "norm_revisions",
                columns: new[] { "PreviousRevisionId", "ProjectId" });

            migrationBuilder.CreateIndex(
                name: "IX_norm_revisions_ProjectId_Revision",
                schema: "procurement",
                table: "norm_revisions",
                columns: new[] { "ProjectId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_payment_entries_EvaluationRevisionId_PaidOn",
                schema: "procurement",
                table: "payment_entries",
                columns: new[] { "EvaluationRevisionId", "PaidOn" });

            migrationBuilder.CreateIndex(
                name: "IX_payment_entries_PostingId_RequestRevisionId",
                schema: "procurement",
                table: "payment_entries",
                columns: new[] { "PostingId", "RequestRevisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_payment_entries_RequestLineId",
                schema: "procurement",
                table: "payment_entries",
                column: "RequestLineId",
                unique: true,
                filter: "\"RequestLineId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_payment_entries_RequestLineId_RequestRevisionId_EvaluationR~",
                schema: "procurement",
                table: "payment_entries",
                columns: new[] { "RequestLineId", "RequestRevisionId", "EvaluationRevisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_payment_entries_ReversesEntryId_EvaluationRevisionId",
                schema: "procurement",
                table: "payment_entries",
                columns: new[] { "ReversesEntryId", "EvaluationRevisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_payment_postings_RequestId",
                schema: "procurement",
                table: "payment_postings",
                column: "RequestId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_payment_postings_RequestRevisionId_RequestId",
                schema: "procurement",
                table: "payment_postings",
                columns: new[] { "RequestRevisionId", "RequestId" });

            migrationBuilder.CreateIndex(
                name: "IX_payment_request_lines_EvaluationRevisionId",
                schema: "procurement",
                table: "payment_request_lines",
                column: "EvaluationRevisionId");

            migrationBuilder.CreateIndex(
                name: "IX_payment_request_lines_RevisionId_EvaluationRevisionId",
                schema: "procurement",
                table: "payment_request_lines",
                columns: new[] { "RevisionId", "EvaluationRevisionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_payment_request_revisions_RequestId_Revision",
                schema: "procurement",
                table: "payment_request_revisions",
                columns: new[] { "RequestId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_payment_request_revisions_SupplierId",
                schema: "procurement",
                table: "payment_request_revisions",
                column: "SupplierId");

            migrationBuilder.CreateIndex(
                name: "IX_payment_requests_BusinessNumber",
                schema: "procurement",
                table: "payment_requests",
                column: "BusinessNumber");

            migrationBuilder.CreateIndex(
                name: "IX_project_materials_MaterialId",
                schema: "procurement",
                table: "project_materials",
                column: "MaterialId");

            migrationBuilder.CreateIndex(
                name: "IX_projects_CompanyId_BusinessUnitId_Code",
                schema: "procurement",
                table: "projects",
                columns: new[] { "CompanyId", "BusinessUnitId", "Code" });

            migrationBuilder.CreateIndex(
                name: "IX_proposal_buyers_BuyerId_ProposalId",
                schema: "procurement",
                table: "proposal_buyers",
                columns: new[] { "BuyerId", "ProposalId" });

            migrationBuilder.CreateIndex(
                name: "IX_proposal_buyers_ProposalId_Position",
                schema: "procurement",
                table: "proposal_buyers",
                columns: new[] { "ProposalId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_proposal_lines_MaterialId",
                schema: "procurement",
                table: "proposal_lines",
                column: "MaterialId");

            migrationBuilder.CreateIndex(
                name: "IX_proposal_lines_RevisionId_Position",
                schema: "procurement",
                table: "proposal_lines",
                columns: new[] { "RevisionId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_proposal_revisions_ProposalId_Revision",
                schema: "procurement",
                table: "proposal_revisions",
                columns: new[] { "ProposalId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_proposals_ProjectId_BusinessNumber",
                schema: "procurement",
                table: "proposals",
                columns: new[] { "ProjectId", "BusinessNumber" });

            migrationBuilder.CreateIndex(
                name: "IX_proposals_ReplacesProposalId_ProjectId",
                schema: "procurement",
                table: "proposals",
                columns: new[] { "ReplacesProposalId", "ProjectId" });

            migrationBuilder.CreateIndex(
                name: "IX_quote_lines_ProposalLineId_ProposalRevisionId",
                schema: "procurement",
                table: "quote_lines",
                columns: new[] { "ProposalLineId", "ProposalRevisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_quote_lines_QuoteId_ProposalRevisionId",
                schema: "procurement",
                table: "quote_lines",
                columns: new[] { "QuoteId", "ProposalRevisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_receipt_lines_ProposalLineId_ProposalRevisionId",
                schema: "procurement",
                table: "receipt_lines",
                columns: new[] { "ProposalLineId", "ProposalRevisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_receipt_lines_ReceiptId_ProposalRevisionId",
                schema: "procurement",
                table: "receipt_lines",
                columns: new[] { "ReceiptId", "ProposalRevisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_receipts_ProposalRevisionId",
                schema: "procurement",
                table: "receipts",
                column: "ProposalRevisionId");

            migrationBuilder.CreateIndex(
                name: "IX_source_links_TargetKind_TargetId",
                schema: "procurement",
                table: "source_links",
                columns: new[] { "TargetKind", "TargetId" });

            migrationBuilder.CreateIndex(
                name: "ux_procurement_source_origin",
                schema: "procurement",
                table: "source_records",
                columns: new[] { "SourceSystem", "SourceDataset", "Generation", "Collection", "ExternalId", "SourceVersion" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_MaterialId",
                schema: "procurement",
                table: "stock_movements",
                column: "MaterialId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_ProjectId_MaterialId_BusinessDate",
                schema: "procurement",
                table: "stock_movements",
                columns: new[] { "ProjectId", "MaterialId", "BusinessDate" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_ReceiptId",
                schema: "procurement",
                table: "stock_movements",
                column: "ReceiptId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_ReversesMovementId_ProjectId",
                schema: "procurement",
                table: "stock_movements",
                columns: new[] { "ReversesMovementId", "ProjectId" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_WarehouseId_ProjectId",
                schema: "procurement",
                table: "stock_movements",
                columns: new[] { "WarehouseId", "ProjectId" });

            migrationBuilder.CreateIndex(
                name: "IX_supplier_quotes_EvaluationRevisionId",
                schema: "procurement",
                table: "supplier_quotes",
                column: "EvaluationRevisionId",
                unique: true,
                filter: "\"Selected\"");

            migrationBuilder.CreateIndex(
                name: "IX_supplier_quotes_EvaluationRevisionId_Position",
                schema: "procurement",
                table: "supplier_quotes",
                columns: new[] { "EvaluationRevisionId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_supplier_quotes_EvaluationRevisionId_ProposalRevisionId",
                schema: "procurement",
                table: "supplier_quotes",
                columns: new[] { "EvaluationRevisionId", "ProposalRevisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_supplier_quotes_SupplierId",
                schema: "procurement",
                table: "supplier_quotes",
                column: "SupplierId");

            migrationBuilder.CreateIndex(
                name: "IX_suppliers_Name",
                schema: "procurement",
                table: "suppliers",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_warehouses_ProjectId_Code",
                schema: "procurement",
                table: "warehouses",
                columns: new[] { "ProjectId", "Code" },
                unique: true);

            migrationBuilder.Sql("""
                CREATE FUNCTION procurement.reject_history_change()
                RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'Procurement history is append-only' USING ERRCODE = '23514';
                END;
                $$;
                """);

            foreach (var table in new[]
            {
                "approval_decisions", "approval_steps", "business_policies", "code_request_revisions",
                "command_receipts", "evaluation_revisions", "inspection_evidence", "inspections",
                "norm_lines", "norm_revisions", "payment_entries", "payment_postings",
                "payment_request_lines", "payment_request_revisions", "proposal_lines", "proposal_revisions",
                "quote_lines", "receipt_evidence", "receipt_lines", "receipts",
                "source_links", "source_records", "stock_movements", "supplier_quotes", "supplier_ratings"
            })
            {
                migrationBuilder.Sql($"""
                    CREATE TRIGGER procurement_append_only
                    BEFORE UPDATE OR DELETE ON procurement.{table}
                    FOR EACH ROW EXECUTE FUNCTION procurement.reject_history_change();
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "approval_decisions",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "business_policies",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "command_receipts",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "inspection_evidence",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "material_aliases",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "norm_lines",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "payment_entries",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "payment_schedules",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "project_materials",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "proposal_buyers",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "purchase_tracking",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "quote_lines",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "receipt_evidence",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "receipt_lines",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "source_links",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "stock_movements",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "supplier_aliases",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "supplier_ratings",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "approval_steps",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "inspections",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "payment_postings",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "payment_request_lines",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "supplier_quotes",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "source_records",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "receipts",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "warehouses",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "approval_rounds",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "proposal_lines",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "code_request_revisions",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "evaluation_revisions",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "norm_revisions",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "payment_request_revisions",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "materials",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "evaluations",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "proposal_revisions",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "payment_requests",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "suppliers",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "material_units",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "proposals",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "projects",
                schema: "procurement");

            migrationBuilder.Sql("DROP FUNCTION procurement.reject_history_change();");
        }
    }
}
