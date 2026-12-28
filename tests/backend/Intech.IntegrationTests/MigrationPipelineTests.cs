using System.Text.Json;
using Intech.DataMigration;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Intech.IntegrationTests;

public sealed class MigrationFixture:IAsyncLifetime
{
    public Guid Instance { get; }=Guid.NewGuid();
    public PostgreSqlContainer Pg { get; }
    public MigrationTarget Target=>new(Pg.GetConnectionString(),Instance,true,true,"intech-migration-"+Instance.ToString("N"));
    public MigrationFixture()
    {
        Pg=new PostgreSqlBuilder("postgres:17.9-alpine@sha256:c7526c0f6c3f30260a563d7bcf8ad778effac59a44f8ffa86678c35418338609")
            .WithDatabase("intech_migration_"+Instance.ToString("N")).WithUsername("intech_migration").WithPassword(Guid.NewGuid().ToString("N"))
            .WithName("intech-migration-"+Instance.ToString("N")).WithLabel("com.intech.project","intech-enterprise-platform")
            .WithLabel("com.intech.migration.instance",Instance.ToString("N")).WithLabel("com.intech.migration.profile","migration")
            .WithCreateParameterModifier(p=>{foreach(var ports in p.HostConfig!.PortBindings!.Values)foreach(var b in ports)b.HostIP="127.0.0.1";}).Build();
    }
    public async Task InitializeAsync()
    {
        await Pg.StartAsync();await using var c=new NpgsqlConnection(Pg.GetConnectionString());await c.OpenAsync();await using var command=new NpgsqlCommand("COMMENT ON DATABASE \"intech_migration_"+Instance.ToString("N")+"\" IS 'intech-migration-v1:"+Instance.ToString("N")+"'",c);await command.ExecuteNonQueryAsync();
        await MigrationPipeline.Migrate(Target);
    }
    public Task DisposeAsync()=>Pg.DisposeAsync().AsTask();
}

[Trait("Category","Docker")]
public sealed class MigrationPipelineTests(MigrationFixture f):IClassFixture<MigrationFixture>
{
    private static (ProtectedWorkspace Vault,SourceSnapshot Manifest) Snapshot(int count)
    {
        var vault=new ProtectedWorkspace(Path.Combine(Path.GetTempPath(),"intech-migration-test-"+Guid.NewGuid().ToString("N")));
        var docs=new SortedDictionary<string,string>();for(var i=0;i<count;i++)docs["customers/synthetic-"+i]="{\"name\":\"Synthetic Customer\",\"unit\":\"ISV\"}";
        var envelope=JsonSerializer.SerializeToUtf8Bytes(new{schemaVersion=1,@namespace="qlkd:",sourceIdentity=new string('a',64),providerReceipt="synthetic-only",ownerApprovesExport=true,collections=new{docs}});
        return(vault,ProviderSnapshot.Ingest(vault,envelope));
    }
    [Fact]
    public async Task Fresh_and_repeated_migrations_preserve_module_histories_and_restrict_staging()
    {
        await MigrationPipeline.Migrate(f.Target);await using var db=MigrationPipeline.Context(f.Target.ConnectionString);Assert.False(db.Database.HasPendingModelChanges());Assert.Single(await db.Database.GetAppliedMigrationsAsync());
        await using var c=new NpgsqlConnection(f.Target.ConnectionString);await c.OpenAsync();
        await using var command=new NpgsqlCommand("SELECT (SELECT count(*) FROM public.\"__EFMigrationsHistory\"),(SELECT count(*) FROM sales.\"__SalesMigrationsHistory\"),(SELECT count(*) FROM notifications.\"__NotificationMigrationsHistory\"),(SELECT count(*) FROM identity.users),(SELECT count(*) FROM reporting.configurations),(SELECT count(*) FROM notifications.policies),(SELECT count(*) FROM sales.form_drafts)",c);
        await using var reader=await command.ExecuteReaderAsync();Assert.True(await reader.ReadAsync());Assert.Equal(10,reader.GetInt64(0));Assert.Equal(9,reader.GetInt64(1));Assert.Equal(1,reader.GetInt64(2));Assert.Equal(0,reader.GetInt64(3));Assert.Equal(0,reader.GetInt64(4));Assert.Equal(0,reader.GetInt64(5));Assert.Equal(0,reader.GetInt64(6));
    }
    [Fact]
    public async Task Interrupted_batch_rolls_back_and_resume_rerun_preserve_exact_records_without_duplicates()
    {
        var (vault,manifest)=Snapshot(61);
        await Assert.ThrowsAsync<MigrationFault>(()=>MigrationPipeline.Stage(vault,manifest,f.Target,failAfterBatches:2));
        await using(var db=MigrationPipeline.Context(f.Target.ConnectionString)){var run=await db.Runs.SingleAsync(r=>r.SnapshotId==manifest.Id);Assert.Equal(25,run.Checkpoint);Assert.Equal(25,await db.Records.CountAsync(r=>r.RunId==run.Id));}
        var report=await MigrationPipeline.Stage(vault,manifest,f.Target);Assert.True(report.Resumed);Assert.Equal(61,report.Staged);Assert.True(report.ChecksumsMatch);Assert.True(report.BlockingExceptions>0);
        var again=await MigrationPipeline.Stage(vault,manifest,f.Target);Assert.True(again.AlreadyStaged);Assert.Equal(61,again.Staged);
        await using(var db=MigrationPipeline.Context(f.Target.ConnectionString)){var rows=await db.Records.Where(r=>r.RunId==Guid.ParseExact(manifest.Id,"N")).ToArrayAsync();Assert.All(rows,r=>Assert.DoesNotContain("Synthetic Customer",System.Text.Encoding.UTF8.GetString(r.Ciphertext),StringComparison.Ordinal));}
    }
    [Fact]
    public async Task Concurrent_runs_and_changed_snapshot_do_not_overwrite_the_first_source_or_checkpoint()
    {
        var (vault,manifest)=Snapshot(27);var reports=await Task.WhenAll(MigrationPipeline.Stage(vault,manifest,f.Target),MigrationPipeline.Stage(vault,manifest,f.Target));Assert.All(reports,r=>Assert.Equal(27,r.Staged));
        await Assert.ThrowsAsync<MigrationFault>(()=>MigrationPipeline.Stage(vault,manifest with{ApprovalReference="changed-receipt"},f.Target));
        await using var db=MigrationPipeline.Context(f.Target.ConnectionString);Assert.Equal(27,await db.Records.CountAsync(r=>r.RunId==Guid.ParseExact(manifest.Id,"N")));
    }
    [Fact]
    public async Task Backup_is_encrypted_and_restores_all_logical_tables_into_a_new_database()
    {
        var (vault,manifest)=Snapshot(3);await MigrationPipeline.Stage(vault,manifest,f.Target);var report=await MigrationBackup.Rehearse(vault,f.Target);
        Assert.True(report.Encrypted);Assert.True(report.CipherChecksumVerified);Assert.True(report.RestoreCreatedNewDatabase);Assert.True(report.LogicalTablesMatch);Assert.True(report.TablesVerified>=43);Assert.True(report.SchemaCompatible);
    }
    [Fact]
    public async Task Source_Demo_Foundation_unsafe_flags_and_forged_ownership_are_rejected_before_import()
    {
        foreach(var database in new[]{"intech_foundation","intech_demo_"+f.Instance.ToString("N"),"intech_test_"+f.Instance.ToString("N")})
        {var c=new NpgsqlConnectionStringBuilder(f.Target.ConnectionString){Database=database};Assert.Throws<MigrationFault>(()=>MigrationPipeline.Guard(f.Target with{ConnectionString=c.ConnectionString}));}
        Assert.Throws<MigrationFault>(()=>MigrationPipeline.Guard(f.Target with{IntegrationsDisabled=false}));Assert.Throws<MigrationFault>(()=>MigrationPipeline.Guard(f.Target with{SignInDisabled=false}));
        await Assert.ThrowsAsync<MigrationFault>(()=>MigrationBackup.VerifyContainer(f.Target with{Container="unrelated-container"}));
    }
}
