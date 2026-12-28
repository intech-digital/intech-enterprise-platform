using System.Text.Json;
using System.Text.Json.Nodes;
using Intech.DataMigration;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Intech.IntegrationTests;

[Trait("Category","Docker")]
public sealed class LegacyApplicationImportTests(MigrationFixture f):IClassFixture<MigrationFixture>
{
    public static (ProtectedWorkspace Vault,SourceSnapshot Snapshot) SyntheticSnapshot(Action<JsonObject>? modify=null)
    {
        var source=JsonNode.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"sales.synthetic.json")))!.AsObject();var docs=source["docs"]!.AsObject();
        var keep=docs.Where(p=>p.Key.StartsWith("customers/",StringComparison.Ordinal)).Take(2).Select(p=>p.Key[10..]).ToHashSet();
        foreach(var key in docs.Select(p=>p.Key).Where(k=>k.StartsWith("customers/",StringComparison.Ordinal)&&!keep.Contains(k[10..])||k.StartsWith("deals/",StringComparison.Ordinal)&&!keep.Contains(docs[k]!["cid"]!.GetValue<string>())).ToArray())docs.Remove(key);
        modify?.Invoke(docs);var records=new SortedDictionary<string,string>();foreach(var (key,value)in docs)records.Add(key,value!.ToJsonString());
        var vault=new ProtectedWorkspace(Path.Combine(Path.GetTempPath(),"intech-application-synthetic-"+Guid.NewGuid().ToString("N")));
        var envelope=JsonSerializer.SerializeToUtf8Bytes(new{schemaVersion=1,@namespace="qlkd:",sourceIdentity=new string('a',64),providerReceipt="synthetic-only",ownerApprovesExport=true,collections=new{docs=records}});
        return(vault,ProviderSnapshot.Ingest(vault,envelope));
    }
    private async Task<ApplicationTarget> Target()
    {
        var id=Guid.NewGuid();var builder=new NpgsqlConnectionStringBuilder(f.Target.ConnectionString);await using var c=new NpgsqlConnection(builder.ConnectionString);await c.OpenAsync();var name="intech_migration_"+id.ToString("N");
        await using(var create=new NpgsqlCommand("CREATE DATABASE \""+name+"\"",c))await create.ExecuteNonQueryAsync();await using(var receipt=new NpgsqlCommand("COMMENT ON DATABASE \""+name+"\" IS 'intech-migration-v1:"+id.ToString("N")+"'",c))await receipt.ExecuteNonQueryAsync();
        builder.Database=name;var target=new ApplicationTarget(new(builder.ConnectionString,id,true,true),f.Instance,"LegacyApplicationImport");await LegacyApplicationImport.Migrate(target);return target;
    }
    public static ApplicationApproval Approve(LegacyImportPlan plan,ApplicationTarget target)=>new(plan.SnapshotChecksum,LegacyMappingEvidence.Version,LegacyApplicationImport.PlanChecksum(plan),target.Database.InstanceId,"APPROVED","synthetic-test-only",true,true,true);
    private static SalesDbContext Sales(string connection)=>new(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(connection,n=>n.MigrationsHistoryTable("__SalesMigrationsHistory","sales")).Options);
    [Fact]
    public async Task Generic_import_accepts_non_baseline_cardinality_exact_money_and_disables_identity_dispatch()
    {
        var (vault,snapshot)=SyntheticSnapshot();var plan=LegacyPlanBuilder.Build(vault,snapshot);Assert.Equal(2,plan.Batch.Customers.Count);Assert.NotEqual(45,plan.Batch.Opportunities.Count);Assert.True(plan.Summary().Complete);
        var target=await Target();var approval=Approve(plan,target);var result=await LegacyApplicationImport.Import(vault,plan,approval,target);Assert.Equal("Completed",result.State);Assert.Equal(0,result.ActiveUsers);Assert.Equal(0,result.Credentials);Assert.Equal(0,result.Schedules);Assert.Equal(0,result.Notifications);
        Assert.True((await LegacyApplicationImport.Import(vault,LegacyPlanBuilder.Build(vault,snapshot),approval,target)).AlreadyImported);
        await using var db=Sales(target.Database.ConnectionString);Assert.Equal(plan.Batch.Opportunities.Sum(o=>o.Value),await db.Opportunities.SumAsync(o=>o.Value));Assert.Equal(plan.Batch.History.Count,await db.History.CountAsync());
    }
    [Fact]
    public async Task Unassigned_unknown_and_cross_scope_records_are_quarantined_with_dependencies_and_raw_values_preserved()
    {
        var (vault,snapshot)=SyntheticSnapshot(docs=>{var first=docs.First(p=>p.Key.StartsWith("customers/",StringComparison.Ordinal));first.Value!["sale"]="";first.Value["UnreviewedSyntheticField"]="keep this original";});var plan=LegacyPlanBuilder.Build(vault,snapshot);Assert.Equal(1,plan.Summary().QuarantinedCustomers);Assert.True(plan.Summary().QuarantinedOpportunities>0);
        var target=await Target();await LegacyApplicationImport.Import(vault,plan,Approve(plan,target),target);await using var db=LegacyApplicationImport.Context(target.Database.ConnectionString);var original=await db.Origins.FirstAsync(o=>o.Category=="customer"&&o.State=="Quarantined");Assert.Contains("UnreviewedSyntheticField",System.Text.Encoding.UTF8.GetString(vault.OpenRecord(original.ProtectedOriginal)),StringComparison.Ordinal);
        var validation=await LegacyApplicationValidation.Verify(vault,plan,target.Database.ConnectionString);Assert.True(validation.ExactOriginalSourceChecksums);Assert.True(validation.NoQuarantinedBusinessRows);Assert.Equal(1,validation.QuarantinedCustomers);
    }
    [Fact]
    public async Task Reviewed_relations_preserve_unassigned_records_and_the_original_company()
    {
        string customerPath = "", dealPath = "";
        var (vault, snapshot) = SyntheticSnapshot(docs =>
        {
            var customer = docs.First(row => row.Key.StartsWith("customers/", StringComparison.Ordinal));
            customerPath = customer.Key;
            customer.Value!["sale"] = "";
            var deal = docs.First(row => row.Key.StartsWith("deals/", StringComparison.Ordinal)
                && row.Value!["cid"]!.GetValue<string>() == customer.Key[10..]);
            dealPath = deal.Key;
            var worker = docs["cfg/staff"]!["members"]!.AsArray().First(person =>
                person!["co"]!.GetValue<string>() != deal.Value!["unit"]!.GetValue<string>() && person["co"]!.GetValue<string>() != "BGD")!;
            deal.Value!["unit"] = worker["co"]!.DeepClone();
            deal.Value["bu"] = worker["bu"]!.DeepClone();
            deal.Value["sale"] = worker["name"]!.DeepClone();
        });
        var ordinary = LegacyPlanBuilder.Build(vault, snapshot);
        Assert.DoesNotContain(ordinary.Batch.Customers, row => row.LegacyId == customerPath);
        var reviewed = LegacyPlanBuilder.Build(vault, snapshot, preserveUnresolvedRelations: true);
        var customer = Assert.Single(reviewed.Batch.Customers, row => row.LegacyId == customerPath);
        var deal = Assert.Single(reviewed.Batch.Opportunities, row => row.LegacyId == dealPath);
        Assert.Null(customer.OwnerId);
        Assert.Null(deal.CustomerId);
        Assert.NotEqual(customer.CompanyId, deal.CompanyId);
        Assert.Contains("customer_scope_unapproved", Assert.Single(reviewed.Origins, row => row.SourcePath == dealPath).Reasons);

        var target = await Target();
        await LegacyApplicationImport.Import(vault, reviewed, Approve(reviewed, target), target);
        await using var db = Sales(target.Database.ConnectionString);
        Assert.Null((await db.Customers.SingleAsync(row => row.Id == customer.Id)).OwnerId);
        Assert.Null((await db.Opportunities.SingleAsync(row => row.Id == deal.Id)).CustomerId);
        Assert.All(reviewed.Batch.Users, user => Assert.False(user.Active));
    }
    [Fact]
    public async Task Approval_is_bound_to_exact_snapshot_version_plan_target_and_explicit_restrictive_policy()
    {
        var (vault,snapshot)=SyntheticSnapshot();var plan=LegacyPlanBuilder.Build(vault,snapshot);var target=await Target();var approval=Approve(plan,target);
        foreach(var invalid in new[]{approval with{ApprovalStatus="PENDING"},approval with{MappingVersion="other"},approval with{SnapshotChecksum=new string('0',64)},approval with{TargetInstance=Guid.NewGuid()},approval with{AllowInactiveViewerIdentities=false},approval with{CredentialsApproved=true}})await Assert.ThrowsAsync<MigrationFault>(()=>LegacyApplicationImport.Import(vault,plan,invalid,target));
        await using var db=Sales(target.Database.ConnectionString);Assert.Equal(0,await db.Customers.CountAsync());
    }
    [Fact]
    public async Task Batch_rollback_resume_and_newer_target_business_changes_are_not_silently_overwritten()
    {
        var (vault,snapshot)=SyntheticSnapshot();var plan=LegacyPlanBuilder.Build(vault,snapshot);var target=await Target();var approval=Approve(plan,target);
        await Assert.ThrowsAsync<MigrationFault>(()=>LegacyApplicationImport.Import(vault,plan,approval,target,failBeforeBatchCommit:2));await using(var ledger=LegacyApplicationImport.Context(target.Database.ConnectionString)){var run=await ledger.Executions.SingleAsync();Assert.Equal(25,run.Checkpoint);}
        var resumed=await LegacyApplicationImport.Import(vault,LegacyPlanBuilder.Build(vault,snapshot),approval,target);Assert.True(resumed.Checkpoint>25);
        await using(var db=Sales(target.Database.ConnectionString)){var customer=await db.Customers.FirstAsync();customer.Note="Newer target business edit";await db.SaveChangesAsync();}
        var failure=await Assert.ThrowsAsync<MigrationFault>(()=>LegacyApplicationImport.Import(vault,LegacyPlanBuilder.Build(vault,snapshot),approval,target));Assert.Equal("application_target_changed_conflict",failure.Code);
    }
    [Fact]
    public async Task Unknown_creation_and_cross_company_customer_are_explicit_quarantine_without_fake_values()
    {
        var (vault,snapshot)=SyntheticSnapshot(docs=>{
            var entry=docs.First(p=>p.Key.StartsWith("customers/",StringComparison.Ordinal));var customer=entry.Value!.AsObject();customer.Remove("createdAt");customer["log"]=new JsonArray();
            var deal=docs.First(p=>p.Key.StartsWith("deals/",StringComparison.Ordinal)&&p.Value!["cid"]!.GetValue<string>()!=entry.Key[10..]).Value!.AsObject();var other=docs["cfg/staff"]!["members"]!.AsArray().First(m=>m!["co"]!.GetValue<string>()!=deal["unit"]!.GetValue<string>()&&m["co"]!.GetValue<string>()!="BGD")!;deal["unit"]=other["co"]!.DeepClone();deal["bu"]=other["bu"]!.DeepClone();deal["sale"]=other["name"]!.DeepClone();
        });var plan=LegacyPlanBuilder.Build(vault,snapshot);Assert.True(plan.Summary().UnknownHistoricalCreation>0);Assert.Contains(plan.Origins,o=>o.State=="Quarantined"&&o.Reasons.Contains("customer_scope_unapproved"));
        var target=await Target();await LegacyApplicationImport.Import(vault,plan,Approve(plan,target),target);await using var db=LegacyApplicationImport.Context(target.Database.ConnectionString);
        var row=await db.Origins.FirstAsync(o=>o.Category=="customer"&&o.HistoricalCreatedAt==null);Assert.Equal("Quarantined",row.State);Assert.Equal("unknown-preserved",row.CreationProvenance);Assert.True(row.ImportedAt> DateTimeOffset.MinValue);
    }
    [Fact]
    public async Task Configuration_promotion_remains_disabled_idempotent_and_conflicting_threshold_edits_are_rejected()
    {
        var (vault,snapshot)=SyntheticSnapshot();var plan=LegacyPlanBuilder.Build(vault,snapshot);var target=await Target();var approval=Approve(plan,target);await LegacyApplicationImport.Import(vault,plan,approval,target);
        var mapped=await LegacyConfigurationMapping.Apply(vault,plan,approval,target);Assert.False(mapped.DispatchEnabled);Assert.Equal(plan.Configurations.Count,mapped.ConfigurationsAccounted);
        await LegacyConfigurationMapping.Apply(vault,plan,approval,target);await using(var ledger=LegacyApplicationImport.Context(target.Database.ConnectionString))Assert.All(await ledger.Configurations.ToArrayAsync(),c=>Assert.False(c.Enabled));
        await using(var db=Sales(target.Database.ConnectionString)){var row=await db.Set<Intech.Sales.Automation.AlertThreshold>().FirstAsync();row.SlowHours++;await db.SaveChangesAsync();}
        Assert.Equal("target_threshold_conflict",(await Assert.ThrowsAsync<MigrationFault>(()=>LegacyConfigurationMapping.Apply(vault,plan,approval,target))).Code);
    }
    private static string Repository()
    {
        var path=new DirectoryInfo(AppContext.BaseDirectory);while(path!=null&&!File.Exists(Path.Combine(path.FullName,"Intech.slnx")))path=path.Parent;return path?.FullName??throw new InvalidOperationException("synthetic repository unavailable");
    }
    [Fact]
    public async Task Actual_legacy_offline_formulas_detect_changed_money_instead_of_merely_matching_mapper_output()
    {
        var (vault,snapshot)=SyntheticSnapshot(docs=>{foreach(var p in docs.Where(p=>p.Key.StartsWith("deals/",StringComparison.Ordinal))){p.Value!["value"]=1234567890123.45m;p.Value["contractValue"]=987654321012.34m;}});var plan=LegacyPlanBuilder.Build(vault,snapshot);var target=await Target();var approval=Approve(plan,target);await LegacyApplicationImport.Import(vault,plan,approval,target);await LegacyConfigurationMapping.Apply(vault,plan,approval,target);
        var compared=await LegacyReconciliation.Compare(vault,plan,target.Database.ConnectionString,Repository(),new DateTimeOffset(2026,12,16,9,0,0,TimeSpan.Zero),onlyReferencePeriod:true);Assert.True(compared.LegacyOfflineExecuted);Assert.True(compared.VerifiedChecks>100);Assert.Equal(0,compared.MappingOrFinancialDifferences);
        await using(var db=Sales(target.Database.ConnectionString)){var row=await db.Opportunities.FirstAsync();row.Value+=0.01m;await db.SaveChangesAsync();}
        var changed=await LegacyReconciliation.Compare(vault,plan,target.Database.ConnectionString,Repository(),new DateTimeOffset(2026,12,16,9,0,0,TimeSpan.Zero),onlyReferencePeriod:true);Assert.False(changed.ExactRowMoneyMatch);Assert.True(changed.MappingOrFinancialDifferences>0);
    }
    [Fact]
    public async Task Application_backup_restores_business_ledger_and_offline_financial_outputs_in_new_database()
    {
        // This fixture owns this container/database; use its verified instance for the backup guard.
        var target=new ApplicationTarget(f.Target,Guid.NewGuid(),"LegacyApplicationImport");await LegacyApplicationImport.Migrate(target);var (vault,snapshot)=SyntheticSnapshot();var plan=LegacyPlanBuilder.Build(vault,snapshot);var approval=Approve(plan,target);await LegacyApplicationImport.Import(vault,plan,approval,target);await LegacyConfigurationMapping.Apply(vault,plan,approval,target);
        var backup=await MigrationBackup.Rehearse(vault,f.Target);Assert.True(backup.LogicalTablesMatch);Assert.Equal(59,backup.TablesVerified);
        using var evidence=JsonDocument.Parse(vault.Read(backup.BackupId,"restore-evidence.protected"));var connection=new NpgsqlConnectionStringBuilder(f.Target.ConnectionString){Database=evidence.RootElement.GetProperty("restoredDatabase").GetString()};
        var restoredTables = await MigrationBackup.Fingerprints(connection.ConnectionString);
        Assert.Contains("organization.directory_entries", restoredTables.Keys);
        Assert.Contains("organization.employee_affiliations", restoredTables.Keys);
        Assert.Contains("identity.scoped_roles", restoredTables.Keys);
        Assert.Contains("identity.scoped_role_assignments", restoredTables.Keys);
        await using(var db=LegacyApplicationImport.Context(connection.ConnectionString)){Assert.Equal(plan.Origins.Count,await db.Origins.CountAsync());Assert.All(await db.Configurations.ToArrayAsync(),c=>Assert.False(c.Enabled));Assert.Single(await db.Executions.ToArrayAsync());}
        var comparison=await LegacyReconciliation.Compare(vault,plan,connection.ConnectionString,Repository(),new DateTimeOffset(2026,12,16,9,0,0,TimeSpan.Zero),onlyReferencePeriod:true);Assert.Equal(0,comparison.MappingOrFinancialDifferences);
    }
}
