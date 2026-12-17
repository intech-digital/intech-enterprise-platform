using System.Text.Json;
using System.Text.Json.Nodes;
using Intech.Sales.Application;
using Intech.Sales.Automation;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Intech.DataMigration;

public sealed record ConfigurationMappingReport(int ConfigurationsAccounted,int ThresholdScopes,int DisabledReportDefinitions,int FilesMetadataPreserved,int UnresolvedRecipients,bool DispatchEnabled=false);
public static class LegacyConfigurationMapping
{
    public static ReportingSettings EffectiveSettings(JsonElement app)
    {
        int Value(string name,int fallback)
        {
            if(!app.TryGetProperty(name,out var e))return fallback;
            if(!decimal.TryParse(e.ToString(),System.Globalization.NumberStyles.Number,System.Globalization.CultureInfo.InvariantCulture,out var value)||value==0)return fallback;
            if(value!=decimal.Truncate(value)||value>int.MaxValue||value<int.MinValue)throw new MigrationFault("legacy_threshold_not_integer");return(int)value;
        }
        var settings=new ReportingSettings(Value("dueDays",3),Value("slowHours",24),Value("staleDays",30));AlertRules.Validate(settings);return settings;
    }
    public static async Task<ConfigurationMappingReport> Apply(ProtectedWorkspace vault,LegacyImportPlan plan,ApplicationApproval approval,ApplicationTarget target,CancellationToken ct=default)
    {
        LegacyApplicationImport.ValidateApproval(plan,approval,target);await MigrationPipeline.VerifyTarget(target.Database,ct);
        await using var connection=new Npgsql.NpgsqlConnection(target.Database.ConnectionString);await connection.OpenAsync(ct);
        await using var db=new LegacyApplicationDbContext(new DbContextOptionsBuilder<LegacyApplicationDbContext>().UseNpgsql(connection,n=>n.MigrationsHistoryTable("__LegacyApplicationMigrationsHistory","migration_application")).Options);
        await using var sales=new SalesDbContext(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(connection,n=>n.MigrationsHistoryTable("__SalesMigrationsHistory","sales")).Options);
        var id=Guid.ParseExact(plan.Snapshot.Id,"N");var run=await db.Executions.SingleAsync(e=>e.Id==id,ct);
        if(run.State is not("CompletedPartial" or "Completed")||run.ApprovalChecksum!=SnapshotHash.Bytes(JsonSerializer.SerializeToUtf8Bytes(approval)))throw new MigrationFault("configuration_import_not_approved");
        var app=plan.Evidence.Docs.GetValueOrDefault("cfg/app");var settings=app.ValueKind==JsonValueKind.Object?EffectiveSettings(app):new ReportingSettings();
        await using var transaction=await db.Database.BeginTransactionAsync(ct);await sales.Database.UseTransactionAsync(transaction.GetDbTransaction(),ct);
        foreach(var company in plan.Batch.Companies)
        {
            var threshold=await sales.Set<AlertThreshold>().SingleOrDefaultAsync(t=>t.CompanyId==company.Id&&t.BusinessUnitId==null,ct);
            if(threshold==null){threshold=new(){Id=plan.Evidence.Id("alert-threshold/"+company.Code),CompanyId=company.Id,DueDays=settings.DueDays,SlowHours=settings.SlowHours,StaleDays=settings.StaleDays};sales.Add(threshold);}
            else if(threshold.DueDays!=settings.DueDays||threshold.SlowHours!=settings.SlowHours||threshold.StaleDays!=settings.StaleDays)throw new MigrationFault("target_threshold_conflict");
        }
        var unresolved=0;var disabled=0;
        if(plan.Evidence.Docs.TryGetValue("cfg/mail",out var mail))
        {
            var recipients=LegacyProfile.A(mail,"recips").Select(r=>r.GetString()??"").ToArray();var mapped=recipients.Select(r=>plan.Evidence.Identity(r)).ToArray();unresolved=mapped.Count(m=>m==null);
            var normalized=new{mappingVersion=LegacyMappingEvidence.Version,enabled=false,hours=LegacyProfile.A(mail,"hours").Select(h=>h.ToString()).ToArray(),days=LegacyProfile.A(mail,"days").Select(d=>d.ToString()).ToArray(),recipientIds=mapped.Where(m=>m!=null).Select(m=>plan.Evidence.Id("users/"+LegacyProfile.S(m!.Value,"key"))).ToArray(),unresolvedRecipients=unresolved,original=mail,activation="REQUIRES SEPARATE APPROVAL; NO REPLAY"};
            var configuration=await db.Configurations.SingleAsync(c=>c.ExecutionId==id&&c.Key=="cfg/mail",ct);configuration.ProtectedConfiguration=vault.SealRecord(JsonSerializer.SerializeToUtf8Bytes(normalized));disabled=1;
        }
        if(plan.Snapshot.Artifacts.Any(a=>a.Name=="files.protected"))
        {
            var files=vault.ReadJson<SortedDictionary<string,string>>(plan.Snapshot.Id,"files.protected");
            foreach(var file in plan.Files)
            {
                var meta=JsonNode.Parse(files[file.LegacyId])!.AsObject();meta.Remove("data");var reference=plan.Evidence.Id("files/"+file.LegacyId);
                if(!await db.Origins.AnyAsync(o=>o.ExecutionId==id&&o.Reference==reference,ct))db.Origins.Add(new(){ExecutionId=id,Reference=reference,Category="file_metadata",State="BlockedStorage",CreationProvenance="original-file-metadata-no-bytes",ImportedAt=run.ImportedAt,ProtectedOriginal=vault.SealRecord(JsonSerializer.SerializeToUtf8Bytes(new{file,originalMetadata=meta}))});
            }
        }
        await sales.SaveChangesAsync(ct);await db.SaveChangesAsync(ct);await transaction.CommitAsync(ct);
        return new(plan.Configurations.Count,plan.Batch.Companies.Count,disabled,plan.Files.Count,unresolved);
    }
}
