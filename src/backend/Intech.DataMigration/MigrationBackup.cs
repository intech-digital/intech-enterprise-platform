using System.Diagnostics;
using System.Text.Json;
using Npgsql;

namespace Intech.DataMigration;

public sealed record BackupReport(string BackupId,bool Encrypted,bool CipherChecksumVerified,bool RestoreCreatedNewDatabase,
    bool LogicalTablesMatch,int TablesVerified,bool SchemaCompatible,string Source="Verified isolated Migration database only",string ObjectStorage="BLOCKED; not included",string Recovery="Same Windows identity/keyring required; cross-host key recovery NOT VERIFIED");
public static class MigrationBackup
{
    private static async Task<byte[]> Docker(string[] args,byte[]? input=null,CancellationToken ct=default)
    {
        var start=new ProcessStartInfo("docker"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true};foreach(var arg in args)start.ArgumentList.Add(arg);
        using var process=Process.Start(start)??throw new MigrationFault("backup_process_unavailable");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(60));
        try
        {
            // Error text can contain database object/record values. Drain and discard, never log it.
            var error=process.StandardError.BaseStream.CopyToAsync(Stream.Null,timeout.Token);
            var writer=Task.Run(async()=>{try{if(input!=null)await process.StandardInput.BaseStream.WriteAsync(input,timeout.Token);}finally{process.StandardInput.Close();}},timeout.Token);
            using var output=new MemoryStream();var buffer=new byte[16384];int length;
            while((length=await process.StandardOutput.BaseStream.ReadAsync(buffer,timeout.Token))>0){if(output.Length+length>128*1024*1024)throw new MigrationFault("backup_size_budget");output.Write(buffer,0,length);}
            await Task.WhenAll(error,writer);await process.WaitForExitAsync(timeout.Token);if(process.ExitCode!=0)throw new MigrationFault("backup_process_failed");return output.ToArray();
        }
        catch{if(!process.HasExited)process.Kill(entireProcessTree:true);throw new MigrationFault("backup_process_failed");}
    }
    public static async Task VerifyContainer(MigrationTarget target,CancellationToken ct=default)
    {
        MigrationPipeline.Guard(target);if(target.Container!="intech-migration-"+target.InstanceId.ToString("N"))throw new MigrationFault("backup_container_denied");
        var bytes=await Docker(["inspect","--format","{{json .}}",target.Container],ct:ct);using var json=JsonDocument.Parse(bytes);var root=json.RootElement;
        var labels=root.GetProperty("Config").GetProperty("Labels");
        if(labels.GetProperty("com.intech.migration.instance").GetString()!=target.InstanceId.ToString("N")||labels.GetProperty("com.intech.migration.profile").GetString()!="migration"||labels.GetProperty("com.intech.project").GetString()!="intech-enterprise-platform")throw new MigrationFault("backup_container_denied");
        var ports=root.GetProperty("HostConfig").GetProperty("PortBindings").GetProperty("5432/tcp");if(ports.GetArrayLength()!=1||ports[0].GetProperty("HostIp").GetString()!="127.0.0.1")throw new MigrationFault("backup_container_denied");
    }
    public static async Task<Dictionary<string,string>> Fingerprints(string connection,CancellationToken ct=default)
    {
        await using var c=new NpgsqlConnection(connection);await c.OpenAsync(ct);var tables=new List<(string Schema,string Table)>();
        await using(var list=new NpgsqlCommand("SELECT schemaname,tablename FROM pg_tables WHERE schemaname NOT IN ('pg_catalog','information_schema') ORDER BY 1,2",c))
        await using(var reader=await list.ExecuteReaderAsync(ct))while(await reader.ReadAsync(ct))tables.Add((reader.GetString(0),reader.GetString(1)));
        var result=new Dictionary<string,string>();
        foreach(var (schema,table)in tables)
        {
            // Database identifiers are quoted, never interpolated as SQL literals or shell commands.
            var qualified=new NpgsqlCommandBuilder().QuoteIdentifier(schema)+"."+new NpgsqlCommandBuilder().QuoteIdentifier(table);
            await using var command=new NpgsqlCommand("SELECT md5(coalesce(string_agg(value,',' ORDER BY value),'')) FROM (SELECT to_jsonb(t)::text AS value FROM "+qualified+" t) s",c);
            result.Add(schema+"."+table,(string)(await command.ExecuteScalarAsync(ct))!);
        }
        return result;
    }
    public static async Task<BackupReport> Rehearse(ProtectedWorkspace vault,MigrationTarget target,CancellationToken ct=default)
    {
        await MigrationPipeline.VerifyTarget(target,ct);await VerifyContainer(target,ct);
        var builder=new NpgsqlConnectionStringBuilder(target.ConnectionString);var database=builder.Database!;
        var before=await Fingerprints(target.ConnectionString,ct);
        var dump=await Docker(["exec",target.Container,"pg_dump","-U","intech_migration","-d",database,"--format=custom","--no-owner","--no-acl"],ct:ct);
        var id=vault.NewSnapshot();vault.Write(id,"postgres.protected",dump);var cipher=vault.CipherChecksum(id,"postgres.protected");
        vault.WriteJson(id,"backup-manifest.protected",new{id,createdAt=DateTimeOffset.UtcNow,sha256=SnapshotHash.Bytes(dump),cipherSha256=cipher,instance=target.InstanceId,sourceTables=before});
        var restoredBytes=vault.Read(id,"postgres.protected");if(SnapshotHash.Bytes(restoredBytes)!=SnapshotHash.Bytes(dump)||vault.CipherChecksum(id,"postgres.protected")!=cipher)throw new MigrationFault("backup_checksum_mismatch");
        if(!(await Fingerprints(target.ConnectionString,ct)).OrderBy(p=>p.Key).SequenceEqual(before.OrderBy(p=>p.Key)))throw new MigrationFault("backup_source_changed");
        var restore="intech_restore_"+Guid.NewGuid().ToString("N");
        await using(var connection=new NpgsqlConnection(target.ConnectionString))
        {
            await connection.OpenAsync(ct);await using var create=new NpgsqlCommand("CREATE DATABASE "+new NpgsqlCommandBuilder().QuoteIdentifier(restore),connection);await create.ExecuteNonQueryAsync(ct);
        }
        await Docker(["exec","-i",target.Container,"pg_restore","-U","intech_migration","-d",restore,"--no-owner","--no-acl","--exit-on-error"],restoredBytes,ct);
        builder.Database=restore;var after=await Fingerprints(builder.ConnectionString,ct);var matches=before.OrderBy(p=>p.Key).SequenceEqual(after.OrderBy(p=>p.Key));if(!matches)throw new MigrationFault("restore_reconciliation_failed");
        await using(var connection=new NpgsqlConnection(builder.ConnectionString))
        {
            await connection.OpenAsync(ct);await using var harden=new NpgsqlCommand("REVOKE ALL ON SCHEMA migration FROM PUBLIC; REVOKE ALL ON ALL TABLES IN SCHEMA migration FROM PUBLIC",connection);await harden.ExecuteNonQueryAsync(ct);
        }
        var report=new BackupReport(id,true,true,true,matches,after.Count,true);vault.WriteJson(id,"restore-evidence.protected",new{report,restoredDatabase=restore});return report;
    }
}
