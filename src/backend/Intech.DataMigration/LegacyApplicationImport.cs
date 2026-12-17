using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Intech.DataMigration;

public sealed record ApplicationApproval(string SnapshotChecksum,string MappingVersion,string PlanChecksum,Guid TargetInstance,
    string ApprovalStatus,string ApprovalReference,bool AllowPartial,bool AllowInactiveViewerIdentities,bool PreserveQuarantine,bool CredentialsApproved=false);
public sealed record ApplicationTarget(MigrationTarget Database,Guid ProtectedStagingInstance,string Purpose);
public sealed record ApplicationImportReport(string State,bool AlreadyImported,int Checkpoint,LegacyPlanSummary Counts,int ActiveUsers,int Credentials,int Schedules,int Notifications);
public static class LegacyApplicationImport
{
    public static LegacyApplicationDbContext Context(string connection)=>new(new DbContextOptionsBuilder<LegacyApplicationDbContext>().UseNpgsql(connection,n=>n.MigrationsHistoryTable("__LegacyApplicationMigrationsHistory","migration_application")).Options);
    public static string PlanChecksum(LegacyImportPlan plan)=>SnapshotHash.Bytes(JsonSerializer.SerializeToUtf8Bytes(new{plan.SnapshotChecksum,version=LegacyMappingEvidence.Version,summary=plan.Summary(),origins=plan.Origins,files=plan.Files,configurations=plan.Configurations.OrderBy(p=>p.Key)}));
    public static void ValidateApproval(LegacyImportPlan plan,ApplicationApproval approval,ApplicationTarget target)
    {
        MigrationPipeline.Guard(target.Database);
        if(target.Purpose!="LegacyApplicationImport"||target.ProtectedStagingInstance==Guid.Empty||target.ProtectedStagingInstance==target.Database.InstanceId)throw new MigrationFault("application_target_not_separate");
        if(approval.ApprovalStatus!="APPROVED"||approval.SnapshotChecksum!=plan.SnapshotChecksum||approval.MappingVersion!=LegacyMappingEvidence.Version||approval.PlanChecksum!=PlanChecksum(plan)||approval.TargetInstance!=target.Database.InstanceId||
            !approval.AllowInactiveViewerIdentities||!approval.PreserveQuarantine||approval.CredentialsApproved||!approval.AllowPartial&&!plan.Summary().Complete||
            !System.Text.RegularExpressions.Regex.IsMatch(approval.ApprovalReference,"^[a-zA-Z0-9_-]{1,120}$"))throw new MigrationFault("application_approval_invalid");
        if(plan.Batch.Users.Any(u=>u.Active||u.Role!="viewer")||plan.Batch.Users.Select(u=>u.Id).Distinct().Count()!=plan.Batch.Users.Count)throw new MigrationFault("application_identity_policy_invalid");
    }
    public static async Task Migrate(ApplicationTarget target,CancellationToken ct=default)
    {
        if(target.Purpose!="LegacyApplicationImport"||target.ProtectedStagingInstance==target.Database.InstanceId)throw new MigrationFault("application_target_not_separate");
        await MigrationPipeline.Migrate(target.Database,ct);await using var db=Context(target.Database.ConnectionString);await db.Database.MigrateAsync(ct);
        await db.Database.ExecuteSqlRawAsync("REVOKE ALL ON SCHEMA migration_application FROM PUBLIC; REVOKE ALL ON ALL TABLES IN SCHEMA migration_application FROM PUBLIC",ct);
    }
    private sealed record Work(string Kind,Guid Reference,object Entity,bool Core);
    private static Work[] WorkItems(LegacyImportPlan p)=>p.Batch.Companies.Select(x=>new Work("company",x.Id,x,true))
        .Concat(p.Units.Select(x=>new Work("unit",x.Id,x,true))).Concat(p.Batch.Users.Select(x=>new Work("user",x.Id,x,true))).Concat(p.Batch.Memberships.Select(x=>new Work("membership",x.Id,x,true)))
        .Concat(p.Batch.Customers.Select(x=>new Work("customer",x.Id,x,false))).Concat(p.Batch.Opportunities.Select(x=>new Work("opportunity",x.Id,x,false)))
        .Concat(p.Batch.Intakes.Select(x=>new Work("intake",x.OpportunityId,x,false))).Concat(p.Batch.Quotes.Select(x=>new Work("quote",x.Id,x,false)))
        .Concat(p.Batch.Cares.Select(x=>new Work("care",x.Id,x,false))).Concat(p.Batch.History.Select(x=>new Work("history",x.Id,x,false))).Concat(p.Batch.Targets.Select(x=>new Work("target",x.Id,x,false))).ToArray();
    public static string TargetHash(object value)
    {
        var fields=new SortedDictionary<string,string?>(StringComparer.Ordinal);foreach(var property in value.GetType().GetProperties(BindingFlags.Public|BindingFlags.Instance))
        {
            var v=property.GetValue(value);fields[property.Name]=v switch{null=>null,decimal m=>m.ToString("G29",CultureInfo.InvariantCulture),DateTimeOffset t=>t.ToUniversalTime().ToString("O",CultureInfo.InvariantCulture),_=>Convert.ToString(v,CultureInfo.InvariantCulture)};
        }
        return SnapshotHash.Bytes(JsonSerializer.SerializeToUtf8Bytes(fields));
    }
    private static Type EntityType(string kind)=>kind switch{"company"=>typeof(Company),"unit"=>typeof(BusinessUnit),"user"=>typeof(CoreUser),"membership"=>typeof(Membership),"customer"=>typeof(Customer),"opportunity"=>typeof(Opportunity),"intake"=>typeof(Intake),"quote"=>typeof(QuoteRound),"care"=>typeof(CareActivity),"history"=>typeof(SalesHistory),"target"=>typeof(SalesTarget),_=>throw new MigrationFault("application_entity_kind_invalid")};
    private static bool IsCore(string kind)=>kind is "company" or "unit" or "user" or "membership";
    private static async Task CheckExisting(LegacyApplicationDbContext db,FoundationDbContext core,SalesDbContext sales,Guid execution,CancellationToken ct)
    {
        foreach(var stored in await db.ImportedRows.AsNoTracking().Where(r=>r.ExecutionId==execution).ToArrayAsync(ct))
        {
            var context=(DbContext)(IsCore(stored.Kind)?core:sales);var row=await context.FindAsync(EntityType(stored.Kind),[stored.Reference],ct);
            if(row==null||TargetHash(row)!=stored.TargetChecksum)throw new MigrationFault("application_target_changed_conflict");
        }
    }
    public static async Task<ApplicationImportReport> Import(ProtectedWorkspace vault,LegacyImportPlan plan,ApplicationApproval approval,ApplicationTarget target,int failBeforeBatchCommit=0,CancellationToken ct=default)
    {
        ValidateApproval(plan,approval,target);SourceDiscovery.Verify(vault,plan.Snapshot);await MigrationPipeline.VerifyTarget(target.Database,ct);
        await using var connection=new NpgsqlConnection(target.Database.ConnectionString);await connection.OpenAsync(ct);await using var lease=new NpgsqlCommand("SELECT pg_advisory_lock(908101)",connection);await lease.ExecuteNonQueryAsync(ct);
        try
        {
            await using var core=new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(connection).Options);
            await using var sales=new SalesDbContext(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(connection,n=>n.MigrationsHistoryTable("__SalesMigrationsHistory","sales")).Options);
            await using var db=new LegacyApplicationDbContext(new DbContextOptionsBuilder<LegacyApplicationDbContext>().UseNpgsql(connection,n=>n.MigrationsHistoryTable("__LegacyApplicationMigrationsHistory","migration_application")).Options);
            var id=Guid.ParseExact(plan.Snapshot.Id,"N");var approvalHash=SnapshotHash.Bytes(JsonSerializer.SerializeToUtf8Bytes(approval));var execution=await db.Executions.SingleOrDefaultAsync(x=>x.Id==id,ct);var already=execution?.State is "Completed" or "CompletedPartial";
            if(execution==null)
            {
                if(await core.Users.AnyAsync(ct)||await sales.Customers.AnyAsync(ct)||await sales.Opportunities.AnyAsync(ct)||await db.Executions.AnyAsync(ct))throw new MigrationFault("application_requires_empty_dedicated_target");
                execution=new(){Id=id,SnapshotChecksum=plan.SnapshotChecksum,MappingVersion=LegacyMappingEvidence.Version,PlanChecksum=PlanChecksum(plan),ApprovalChecksum=approvalHash};db.Executions.Add(execution);await db.SaveChangesAsync(ct);
            }
            if(execution.PlanChecksum!=PlanChecksum(plan)||execution.ApprovalChecksum!=approvalHash||execution.SnapshotChecksum!=plan.SnapshotChecksum)throw new MigrationFault("application_binding_conflict");
            await CheckExisting(db,core,sales,id,ct);var work=WorkItems(plan);var batches=0;
            while(execution.Checkpoint<work.Length)
            {
                await using var transaction=await db.Database.BeginTransactionAsync(ct);await core.Database.UseTransactionAsync(transaction.GetDbTransaction(),ct);await sales.Database.UseTransactionAsync(transaction.GetDbTransaction(),ct);
                var end=Math.Min(execution.Checkpoint+25,work.Length);var batch=work[execution.Checkpoint..end];
                foreach(var item in batch)
                {
                    var context=(DbContext)(item.Core?core:sales);var existing=await context.FindAsync(EntityType(item.Kind),[item.Reference],ct);
                    if(existing!=null)
                    {
                        if(item.Kind!="company")throw new MigrationFault("application_existing_row_conflict");
                        // Only first-run catalog placeholders created by the unchanged Core migrations may be initialized.
                        var company=(Company)existing;var source=(Company)item.Entity;if(company.Code!=source.Code)throw new MigrationFault("application_company_seed_conflict");company.Name=source.Name;
                    }
                    else context.Add(item.Entity);
                }
                await core.SaveChangesAsync(ct);await sales.SaveChangesAsync(ct);
                foreach(var item in batch)
                {
                    var context=(DbContext)(item.Core?core:sales);var entity=await context.FindAsync(EntityType(item.Kind),[item.Reference],ct)??throw new MigrationFault("application_row_missing_after_write");await context.Entry(entity).ReloadAsync(ct);
                    db.ImportedRows.Add(new(){ExecutionId=id,Kind=item.Kind,Reference=item.Reference,TargetChecksum=TargetHash(entity)});
                }
                execution.Checkpoint=end;await db.SaveChangesAsync(ct);if(failBeforeBatchCommit>0&&++batches==failBeforeBatchCommit)throw new MigrationFault("synthetic_application_interruption");await transaction.CommitAsync(ct);
                await core.Database.UseTransactionAsync(null,ct);await sales.Database.UseTransactionAsync(null,ct);
            }
            if(!already)
            {
                await using var transaction=await db.Database.BeginTransactionAsync(ct);
                foreach(var origin in plan.Origins)db.Origins.Add(new(){ExecutionId=id,Reference=origin.Reference,Category=origin.Category,State=origin.State,HistoricalCreatedAt=origin.HistoricalCreatedAt,CreationProvenance=origin.CreationProvenance,ImportedAt=execution.ImportedAt,ProtectedOriginal=vault.SealRecord(JsonSerializer.SerializeToUtf8Bytes(new{origin,raw=plan.Evidence.Records.GetValueOrDefault(origin.SourcePath)}))});
                foreach(var (key,raw)in plan.Configurations)db.Configurations.Add(new(){ExecutionId=id,Key=key,Enabled=false,ProtectedConfiguration=vault.SealRecord(Encoding.UTF8.GetBytes(raw))});
                foreach(var file in plan.Files)db.Files.Add(new(){ExecutionId=id,Reference=file.Reference,State="BlockedStorage",ProtectedMetadata=vault.SealRecord(JsonSerializer.SerializeToUtf8Bytes(file))});
                execution.State=plan.Summary().Complete?"Completed":"CompletedPartial";await db.SaveChangesAsync(ct);await transaction.CommitAsync(ct);
            }
            await CheckExisting(db,core,sales,id,ct);
            var active=await core.Users.CountAsync(u=>u.Active,ct);var credentials=await core.Credentials.CountAsync(ct);
            var schedules=await sales.Set<Intech.Sales.Automation.ReportConfiguration>().CountAsync(ct);
            await using var notification=new NpgsqlCommand("SELECT count(*) FROM notifications.events",connection);var notifications=Convert.ToInt32(await notification.ExecuteScalarAsync(ct),CultureInfo.InvariantCulture);
            if(active!=0||credentials!=0||schedules!=0||notifications!=0)throw new MigrationFault("application_dispatch_or_identity_not_suppressed");
            return new(execution.State,already,execution.Checkpoint,plan.Summary(),active,credentials,schedules,notifications);
        }
        finally{await using var release=new NpgsqlCommand("SELECT pg_advisory_unlock(908101)",connection);await release.ExecuteNonQueryAsync(CancellationToken.None);}
    }
}
