using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.Procurement.Migrations
{
    /// <summary>
    /// Copies the handover right to people who held order tracking and the contract value right to people
    /// who administer a project and read its prices. Existing grants are left as they are.
    /// </summary>
    public partial class ProcurementLegacyParityRights : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO procurement.project_action_grants ("Id", "UserId", "ProjectId", "CompanyId", "BusinessUnitId", "Action", "Reach", "GrantedBy", "GrantedAt", "Version")
                SELECT gen_random_uuid(), held."UserId", held."ProjectId", held."CompanyId", held."BusinessUnitId", 'HandoverWrite', held."Reach", held."GrantedBy", held."GrantedAt", 0
                FROM procurement.project_action_grants held
                WHERE held."Action" = 'TrackingWrite' AND held."RevokedAt" IS NULL
                ON CONFLICT DO NOTHING;
                INSERT INTO procurement.project_action_grants ("Id", "UserId", "ProjectId", "CompanyId", "BusinessUnitId", "Action", "Reach", "GrantedBy", "GrantedAt", "Version")
                SELECT gen_random_uuid(), held."UserId", held."ProjectId", held."CompanyId", held."BusinessUnitId", 'ContractValueRead', held."Reach", held."GrantedBy", held."GrantedAt", 0
                FROM procurement.project_action_grants held
                WHERE held."Action" = 'PriceRead' AND held."RevokedAt" IS NULL AND held."Reach" = 'Project'
                    AND EXISTS (SELECT 1 FROM procurement.project_action_grants manager WHERE manager."UserId" = held."UserId" AND manager."ProjectId" = held."ProjectId"
                        AND manager."Action" = 'ProjectAccessManage' AND manager."Reach" = 'Project' AND manager."RevokedAt" IS NULL)
                ON CONFLICT DO NOTHING;
                UPDATE procurement.project_creation_grants SET "InitialProjectActions" = array_append("InitialProjectActions", 'handover.write')
                WHERE 'tracking.write' = ANY("InitialProjectActions") AND NOT 'handover.write' = ANY("InitialProjectActions");
                UPDATE procurement.project_creation_grants SET "InitialProjectActions" = array_append("InitialProjectActions", 'contract.read')
                WHERE 'price.read' = ANY("InitialProjectActions") AND 'project.access.manage' = ANY("InitialProjectActions")
                    AND NOT 'contract.read' = ANY("InitialProjectActions");
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM procurement.project_action_grants WHERE "Action" IN ('HandoverWrite', 'ContractValueRead');
                UPDATE procurement.project_creation_grants SET "InitialProjectActions" = array_remove(array_remove("InitialProjectActions", 'handover.write'), 'contract.read')
                WHERE "InitialProjectActions" && ARRAY['handover.write', 'contract.read'];
                """);
        }
    }
}
