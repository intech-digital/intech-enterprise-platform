using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Intech.BuildingBlocks;
using Intech.Notifications;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Intech.DataMigration;

public sealed record MigrationTarget(string ConnectionString,Guid InstanceId,bool IntegrationsDisabled,bool SignInDisabled,string Container="");
public sealed record StageReport(string SnapshotId,int Expected,int Staged,bool ChecksumsMatch,int BlockingExceptions,string ApplicationImport,bool Resumed,bool AlreadyStaged);
public static class MigrationPipeline
{
    public static void Guard(MigrationTarget target)
    {
        var c=new NpgsqlConnectionStringBuilder(target.ConnectionString);
        if(!LocalSafety.IsLoopback(c.Host)||!Regex.IsMatch(c.Database??"","^intech_migration_[a-f0-9]{32}$")||
            c.Database!="intech_migration_"+target.InstanceId.ToString("N")||c.Username!="intech_migration"||!target.IntegrationsDisabled||!target.SignInDisabled)
            throw new MigrationFault("migration_target_denied");
    }
    public static MigrationDbContext Context(string connection)=>new(new DbContextOptionsBuilder<MigrationDbContext>()
        .UseNpgsql(connection,n=>n.MigrationsHistoryTable("__MigrationMigrationsHistory","migration")).Options);
    public static async Task VerifyTarget(MigrationTarget target,CancellationToken ct=default)
    {
        Guard(target);await using var c=new NpgsqlConnection(target.ConnectionString);await c.OpenAsync(ct);
        await using var command=new NpgsqlCommand("SELECT shobj_description(oid,'pg_database') FROM pg_database WHERE datname=current_database()",c);
        if(await command.ExecuteScalarAsync(ct) is not string receipt||receipt!="intech-migration-v1:"+target.InstanceId.ToString("N"))throw new MigrationFault("migration_ownership_receipt_missing");
    }
    public static async Task Migrate(MigrationTarget target,CancellationToken ct=default)
    {
        await VerifyTarget(target,ct);
        await using var core=new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(target.ConnectionString).Options);await core.Database.MigrateAsync(ct);
        await using var sales=new SalesDbContext(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(target.ConnectionString,n=>n.MigrationsHistoryTable("__SalesMigrationsHistory","sales")).Options);await sales.Database.MigrateAsync(ct);
        await using var notifications=new NotificationDbContext(new DbContextOptionsBuilder<NotificationDbContext>().UseNpgsql(target.ConnectionString,n=>n.MigrationsHistoryTable("__NotificationMigrationsHistory","notifications")).Options);await notifications.Database.MigrateAsync(ct);
        await using var db=Context(target.ConnectionString);await db.Database.MigrateAsync(ct);
        await db.Database.ExecuteSqlRawAsync("REVOKE ALL ON SCHEMA migration FROM PUBLIC; REVOKE ALL ON ALL TABLES IN SCHEMA migration FROM PUBLIC;",ct);
    }
    public static async Task<StageReport> Stage(ProtectedWorkspace vault,SourceSnapshot manifest,MigrationTarget target,int failAfterBatches=0,CancellationToken ct=default)
    {
        SourceDiscovery.Verify(vault,manifest);await VerifyTarget(target,ct);
        var records=vault.ReadJson<SortedDictionary<string,string>>(manifest.Id,"docs.protected");var profile=LegacyProfile.Analyze(records,manifest.Namespace);
        await using var db=Context(target.ConnectionString);await using var connection=new NpgsqlConnection(target.ConnectionString);await connection.OpenAsync(ct);
        // Session lock spans bounded transactions; no two runs can race the same checkpoint.
        await using var lease=new NpgsqlCommand("SELECT pg_advisory_lock(908001)",connection);await lease.ExecuteNonQueryAsync(ct);
        try
        {
            var sha=SnapshotHash.Bytes(JsonSerializer.SerializeToUtf8Bytes(manifest));var run=await db.Runs.SingleOrDefaultAsync(r=>r.SnapshotId==manifest.Id,ct);var resumed=run?.Checkpoint>0;var already=run?.State is "Staged" or "Blocked" or "Completed";
            if(run==null){run=new(){Id=Guid.ParseExact(manifest.Id,"N"),SnapshotId=manifest.Id,ManifestSha256=sha,RecordCount=records.Count,BlockingExceptions=profile.Blocking};db.Runs.Add(run);await db.SaveChangesAsync(ct);}
            if(run.ManifestSha256!=sha||run.RecordCount!=records.Count)throw new MigrationFault("snapshot_changed_after_plan");
            var ordered=records.ToArray();var batches=0;
            while(run.Checkpoint<ordered.Length)
            {
                await using var tx=await db.Database.BeginTransactionAsync(ct);
                var end=Math.Min(run.Checkpoint+25,ordered.Length);
                for(var i=run.Checkpoint;i<end;i++)
                {
                    var (key,raw)=ordered[i];var reference=SnapshotHash.Id(manifest.SourceIdentity+":"+manifest.Namespace,key);var hash=SnapshotHash.Text(raw);
                    var prior=await db.Records.FindAsync([run.Id,reference],ct);
                    if(prior!=null){if(prior.SourceSha256!=hash)throw new MigrationFault("staging_record_conflict");continue;}
                    db.Records.Add(new(){RunId=run.Id,Reference=reference,Category=Category(key),SourceSha256=hash,Ciphertext=vault.SealRecord(Encoding.UTF8.GetBytes(raw))});
                }
                run.Checkpoint=end;await db.SaveChangesAsync(ct);
                if(failAfterBatches>0&&++batches==failAfterBatches)throw new MigrationFault("synthetic_interruption_before_commit");
                await tx.CommitAsync(ct);
            }
            var stored=await db.Records.AsNoTracking().Where(r=>r.RunId==run.Id).ToArrayAsync(ct);
            if(stored.Length!=records.Count)throw new MigrationFault("staging_reconciliation_count");
            foreach(var record in stored)if(SnapshotHash.Bytes(vault.OpenRecord(record.Ciphertext))!=record.SourceSha256)throw new MigrationFault("staging_reconciliation_checksum");
            run.State=profile.Blocking>0?"Blocked":"Staged";run.CompletedAt=DateTimeOffset.UtcNow;await db.SaveChangesAsync(ct);
            return new(manifest.Id,records.Count,stored.Length,true,profile.Blocking,"NOT RUN: explicit application plan and resolved blocking exceptions required",resumed,already);
        }
        finally {await using var release=new NpgsqlCommand("SELECT pg_advisory_unlock(908001)",connection);await release.ExecuteNonQueryAsync(CancellationToken.None);}
    }
    private static string Category(string key)=>key.StartsWith("customers/",StringComparison.Ordinal)?"customer":key.StartsWith("deals/",StringComparison.Ordinal)?"opportunity":key.StartsWith("cfg/",StringComparison.Ordinal)?"configuration":"unknown";
}
