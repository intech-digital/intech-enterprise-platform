using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Intech.BuildingBlocks.Migrations;

[DbContext(typeof(FoundationDbContext))]
[Migration("20261216031300_AuditAppendOnly")]
public sealed class AuditAppendOnly : Migration
{
    protected override void Up(MigrationBuilder m) => m.Sql("""
        CREATE FUNCTION audit.reject_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN RAISE EXCEPTION 'Audit is append-only'; END; $$;
        CREATE TRIGGER append_only BEFORE UPDATE OR DELETE ON audit.events
        FOR EACH ROW EXECUTE FUNCTION audit.reject_mutation();
        """);
    protected override void Down(MigrationBuilder m) => m.Sql("DROP TRIGGER append_only ON audit.events; DROP FUNCTION audit.reject_mutation();");
}
