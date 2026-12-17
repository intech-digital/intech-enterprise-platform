using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Intech.DataMigration;

public sealed record SourceRequest(SourceCredentials Credentials, SourceApproval Approval);
public static class Phase08Cli
{
    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = false, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    public static async Task<int> Run(string[] args)
    {
        try
        {
            if (args.Length < 4 || args[0] != "--phase08") throw new MigrationFault("migration_arguments_invalid");
            var command = args[1]; var options = new Dictionary<string,string>(StringComparer.Ordinal);
            for (var i=2;i<args.Length;i+=2)
                if (i+1>=args.Length || !args[i].StartsWith("--",StringComparison.Ordinal) || !options.TryAdd(args[i],args[i+1])) throw new MigrationFault("migration_arguments_invalid");
            var allowed = new[] { "--root", "--namespace", "--output", "--snapshot", "--input", "--config" };
            if (options.Keys.Any(k=>!allowed.Contains(k)) || !options.TryGetValue("--root",out var root)) throw new MigrationFault("migration_arguments_invalid");
            var vault = new ProtectedWorkspace(root);
            if (command == "init") { Console.WriteLine("PASS: restricted migration staging initialized; no source access."); return 0; }
            if(command=="source-provider")
            {
                var input=Path.GetFullPath(options["--input"]);if(!input.StartsWith(vault.Root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||new FileInfo(input).Length>128*1024*1024)throw new MigrationFault("provider_input_outside_private_staging");
                var snapshot=ProviderSnapshot.Ingest(vault,File.ReadAllBytes(input));SafeReport(options,new{snapshot.Id,snapshot.SourceType,snapshot.Consistency,snapshot.MissingCollections});Console.WriteLine(JsonSerializer.Serialize(new{snapshot.Id,snapshot.Consistency}));return 0;
            }
            if (command is "source-inventory" or "source-extract")
            {
                // Only this explicit command reads the dedicated pipe; no env probing, file dump, or RW credential fallback.
                var text = new StringBuilder(); var buffer = new char[1024]; int n;
                while ((n=await Console.In.ReadAsync(buffer))>0) { text.Append(buffer,0,n); if(text.Length>8192)throw new MigrationFault("source_configuration_budget"); }
                var request = JsonSerializer.Deserialize<SourceRequest>(text.ToString(),Json) ?? throw new MigrationFault("source_configuration_invalid");
                if (!options.TryGetValue("--namespace",out var prefix) || prefix != request.Approval.Namespace) throw new MigrationFault("source_namespace_mismatch");
                using var redis = new RedisSource(request.Credentials,request.Approval); var discovery = new SourceDiscovery(redis,request.Approval);
                if(command=="source-inventory")
                {
                    var inventory=await discovery.Inventory(); SafeReport(options,inventory);
                    Console.WriteLine(JsonSerializer.Serialize(new{status="PARTIAL",actualConnectivity="PASS",knownKeys=inventory.Keys.Count,inventory.CompleteNamespace,inventory.UnknownKeyCount,inventory.RestrictedCapabilities,requests=redis.Requests,commands=redis.CommandCounts}));
                }
                else
                {
                    var snapshot=await discovery.Extract(vault); SourceDiscovery.Verify(vault,snapshot);
                    SafeReport(options,new{snapshot.Id,snapshot.SourceType,snapshot.Namespace,snapshot.StartedAt,snapshot.EndedAt,snapshot.Consistency,snapshot.Validation,snapshot.MissingCollections,snapshot.Inventory.CompleteNamespace,collections=snapshot.Artifacts.Select(a=>new{a.Name,a.Count}),requests=redis.Requests,commands=redis.CommandCounts});
                    Console.WriteLine(JsonSerializer.Serialize(new{status="PARTIAL",snapshot.Id,collections=snapshot.Artifacts.Count,snapshot.Consistency,requests=redis.Requests,commands=redis.CommandCounts}));
                }
                return 0;
            }
            if(command=="verify")
            {
                var manifest=vault.ReadJson<SourceSnapshot>(options["--snapshot"],"manifest.protected");SourceDiscovery.Verify(vault,manifest);
                Console.WriteLine("PASS: snapshot checksums/counts and encrypted envelope verified; consistency remains as recorded.");return 0;
            }
            if(command=="profile")
            {
                var manifest=vault.ReadJson<SourceSnapshot>(options["--snapshot"],"manifest.protected");SourceDiscovery.Verify(vault,manifest);
                var profile=LegacyProfile.Analyze(vault.ReadJson<SortedDictionary<string,string>>(manifest.Id,"docs.protected"),manifest.Namespace);
                SafeReport(options,profile);Console.WriteLine(JsonSerializer.Serialize(new{status=profile.Blocking==0?"PARTIAL":"BLOCKED",profile.Documents,profile.Customers,profile.Opportunities,profile.Users,profile.Blocking,exceptions=profile.Exceptions.Count}));return 0;
            }
            if(command=="files")
            {
                var manifest=vault.ReadJson<SourceSnapshot>(options["--snapshot"],"manifest.protected");SourceDiscovery.Verify(vault,manifest);
                var files=MigrationFiles.Analyze(vault.ReadJson<SortedDictionary<string,string>>(manifest.Id,"files.protected"),vault.ReadJson<SortedDictionary<string,string>>(manifest.Id,"docs.protected"),manifest.Namespace);
                SafeReport(options,files);Console.WriteLine(JsonSerializer.Serialize(new{files.Entries,files.Valid,files.Invalid,files.MissingReferences,files.Orphans,files.Runtime}));return 0;
            }
            if(command=="analyze")
            {
                var manifest=vault.ReadJson<SourceSnapshot>(options["--snapshot"],"manifest.protected");var report=MigrationAnalysis.Analyze(vault,manifest);SafeReport(options,report);
                Console.WriteLine(JsonSerializer.Serialize(new{report.Identity,sourceAggregateGroups=report.SourceAggregates.Count,report.ConfigurationDocuments,report.EnabledLegacySchedules,report.UnknownSourceFields,report.RecordsWithoutCreationTimestamp,report.DanglingChanges,report.DocumentsMissingChangeIndex,report.Reconciliation}));return 0;
            }
            if(command=="preview-crm")
            {
                var input=Path.GetFullPath(options["--input"]);if(!input.StartsWith(vault.Root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||new FileInfo(input).Length>20*1024*1024)throw new MigrationFault("crm_input_outside_private_staging");
                var report=MigrationCompatibility.PreviewCrm(File.ReadAllBytes(input));SafeReport(options,report);Console.WriteLine(JsonSerializer.Serialize(new{report.Documents,report.Customers,report.Opportunities,report.Blocking,dryRun=true,completeRedisBackup=false}));return 0;
            }
            if(command=="excel-reconcile")
            {
                var manifest=vault.ReadJson<SourceSnapshot>(options["--snapshot"],"manifest.protected");var rows=MigrationAnalysis.Analyze(vault,manifest).SourceAggregates;
                var bytes=MigrationCompatibility.ReconciliationExcel(rows);var again=MigrationCompatibility.ReadReconciliationExcel(bytes);if(!rows.SequenceEqual(again))throw new MigrationFault("excel_reconciliation_mismatch");
                var id=vault.NewSnapshot();vault.Write(id,"reconciliation-xlsx.protected",bytes);SafeReport(options,new{protectedArtifactId=id,rows=rows.Count,roundtrip="PASS exact decimal text",scope="Redacted reconciliation workbook only; full legacy Excel templates NOT VERIFIED"});Console.WriteLine("PASS: protected reconciliation XLSX roundtrip; full legacy workbook parity NOT VERIFIED.");return 0;
            }
            if(command is "migrate-target" or "stage" or "backup-rehearse")
            {
                var config=Path.GetFullPath(options["--config"]);if(!config.StartsWith(vault.Root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new MigrationFault("migration_config_outside_private_root");
                var target=JsonSerializer.Deserialize<MigrationTarget>(File.ReadAllBytes(config),Json)??throw new MigrationFault("migration_target_invalid");
                if(command=="migrate-target"){await MigrationPipeline.Migrate(target);Console.WriteLine("PASS: explicit additive schema installation in verified Migration database only.");return 0;}
                if(command=="backup-rehearse"){var backup=await MigrationBackup.Rehearse(vault,target);SafeReport(options,backup);Console.WriteLine(JsonSerializer.Serialize(backup));return 0;}
                var manifest=vault.ReadJson<SourceSnapshot>(options["--snapshot"],"manifest.protected");var result=await MigrationPipeline.Stage(vault,manifest,target);SafeReport(options,result);Console.WriteLine(JsonSerializer.Serialize(result));return 0;
            }
            throw new MigrationFault("migration_command_unknown");
        }
        catch (MigrationFault e) { Console.Error.WriteLine("BLOCKED: "+e.Code+"; source is unchanged. No raw error, command arguments or record values emitted.");return 2; }
        catch (Exception e) { Console.Error.WriteLine("BLOCKED: migration_operation_failed; type="+e.GetType().Name+"; code="+e.HResult+"; source unchanged; no exception message or record values emitted.");return 2; }
    }
    public static void SafeReport<T>(Dictionary<string,string> options,T report)
    {
        if(!options.TryGetValue("--output",out var output))return;
        using var file=new FileStream(Path.GetFullPath(output),FileMode.CreateNew,FileAccess.Write,FileShare.None);JsonSerializer.Serialize(file,report,Json);
    }
}
