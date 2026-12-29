using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Intech.BuildingBlocks.Migrations
{
    /// <summary>
    /// Handover and contract value become separate rights. Roles keep what they could already do:
    /// order tracking carried the handover, project administration carried the contract value.
    /// </summary>
    public partial class ErpLegacyParityRights : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE identity.scoped_roles SET "Permissions" = array_append("Permissions", 'handover.write'), "Version" = "Version" + 1
                WHERE "Module" = 'procurement' AND 'tracking.write' = ANY("Permissions") AND NOT 'handover.write' = ANY("Permissions");
                UPDATE identity.scoped_roles SET "Permissions" = array_append("Permissions", 'contract.read'), "Version" = "Version" + 1
                WHERE "Module" = 'procurement' AND 'price.read' = ANY("Permissions") AND 'project.access.manage' = ANY("Permissions")
                    AND NOT 'contract.read' = ANY("Permissions");
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE identity.scoped_roles SET "Permissions" = array_remove(array_remove("Permissions", 'handover.write'), 'contract.read'), "Version" = "Version" + 1
                WHERE "Module" = 'procurement' AND "Permissions" && ARRAY['handover.write', 'contract.read'];
                """);
        }
    }
}
