using System.Text.Json;

namespace Intech.DataMigration;

public static class Phase081Cli
{
    public static async Task<int> Run(string[] args)
    {
        await Task.CompletedTask;
        try
        {
            if(args.Length<4||args[0]!="--phase081")throw new MigrationFault("mapping_arguments_invalid");
            var options=new Dictionary<string,string>();for(var i=2;i<args.Length;i+=2)if(i+1>=args.Length||!options.TryAdd(args[i],args[i+1]))throw new MigrationFault("mapping_arguments_invalid");
            if(options.Keys.Any(k=>!new[]{"--root","--snapshot","--previous","--packet","--policy","--reference","--approval","--repository","--backup","--output"}.Contains(k)))throw new MigrationFault("mapping_arguments_invalid");
            var vault=new ProtectedWorkspace(options["--root"]);var snapshot=vault.ReadJson<SourceSnapshot>(options["--snapshot"],"manifest.protected");
            if (args[1] == "compare-snapshots")
            {
                var previous = vault.ReadJson<SourceSnapshot>(options["--previous"], "manifest.protected");
                var comparison = SnapshotComparison.Compare(vault, previous, snapshot);
                Phase08Cli.SafeReport(options, comparison);
                Console.WriteLine(JsonSerializer.Serialize(comparison));
                return 0;
            }
            if (options.ContainsKey("--previous")) throw new MigrationFault("mapping_arguments_invalid");
            SourceDiscovery.Verify(vault,snapshot);
            if(args[1]=="review"){PrivateMappingReview.Open(vault,options["--packet"]);return 0;}
            if(args[1] is "migrate-application" or "record-user-approval" or "import" or "backup-application" or "configure" or "reconcile" or "reconcile-restore" or "validate")
            {
                var database=JsonSerializer.Deserialize<MigrationTarget>(File.ReadAllBytes(Path.Combine(vault.Root,"application-target.json")),Phase08Cli.Json)??throw new MigrationFault("application_config_invalid");
                using var binding=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(vault.Root,"application-binding.json")));
                if(binding.RootElement.GetProperty("ApplicationInstance").GetString()!=database.InstanceId.ToString("N"))throw new MigrationFault("application_binding_invalid");
                var target=new ApplicationTarget(database,binding.RootElement.GetProperty("ProtectedStagingInstance").GetGuid(),binding.RootElement.GetProperty("Purpose").GetString()!);
                if(args[1]=="migrate-application"){await LegacyApplicationImport.Migrate(target);Console.WriteLine("PASS: additive application-import schema applied only to separate verified target.");return 0;}
                if(args[1]=="backup-application"){var report=await MigrationBackup.Rehearse(vault,database);Phase08Cli.SafeReport(options,report);Console.WriteLine(JsonSerializer.Serialize(report));return 0;}
                var plan=LegacyPlanBuilder.Build(vault,snapshot);
                if(args[1]=="record-user-approval")
                {
                    // This explicit operator command records an actual user decision; analyze/dry-run never approve anything.
                    if(options.GetValueOrDefault("--policy")!="partial-inactive-viewer-quarantine")throw new MigrationFault("application_policy_invalid");
                    var approval=new ApplicationApproval(plan.SnapshotChecksum,LegacyMappingEvidence.Version,LegacyApplicationImport.PlanChecksum(plan),database.InstanceId,"APPROVED",options["--reference"],true,true,true);
                    LegacyApplicationImport.ValidateApproval(plan,approval,target);var id=vault.NewSnapshot();vault.WriteJson(id,"mapping-approval.protected",approval);Console.WriteLine(JsonSerializer.Serialize(new{approvalId=id,policy="partial-inactive-viewer-quarantine",noCredentialImport=true}));return 0;
                }
                var approved=vault.ReadJson<ApplicationApproval>(options["--approval"],"mapping-approval.protected");
                if(args[1]=="validate")
                {
                    LegacyApplicationImport.ValidateApproval(plan,approved,target);await MigrationPipeline.VerifyTarget(database);
                    var validation=await LegacyApplicationValidation.Verify(vault,plan,database.ConnectionString);Phase08Cli.SafeReport(options,validation);Console.WriteLine(JsonSerializer.Serialize(validation));return 0;
                }
                if(args[1] is "reconcile" or "reconcile-restore")
                {
                    LegacyApplicationImport.ValidateApproval(plan,approved,target);await MigrationPipeline.VerifyTarget(database);
                    var connection=database.ConnectionString;
                    if(args[1]=="reconcile-restore")
                    {
                        var backupId=options["--backup"];using var manifest=JsonDocument.Parse(vault.Read(backupId,"backup-manifest.protected"));
                        if(manifest.RootElement.GetProperty("instance").GetGuid()!=database.InstanceId)throw new MigrationFault("restore_instance_mismatch");
                        using var restored=JsonDocument.Parse(vault.Read(backupId,"restore-evidence.protected"));var name=restored.RootElement.GetProperty("restoredDatabase").GetString();
                        if(!System.Text.RegularExpressions.Regex.IsMatch(name??"","^intech_restore_[a-f0-9]{32}$"))throw new MigrationFault("restore_database_invalid");
                        var builder=new Npgsql.NpgsqlConnectionStringBuilder(connection){Database=name};connection=builder.ConnectionString;
                        var fingerprints=await MigrationBackup.Fingerprints(connection);var expected=manifest.RootElement.GetProperty("sourceTables").Deserialize<Dictionary<string,string>>()!;
                        if(!fingerprints.OrderBy(p=>p.Key).SequenceEqual(expected.OrderBy(p=>p.Key)))throw new MigrationFault("restore_fingerprint_changed");
                    }
                    var comparison=await LegacyReconciliation.Compare(vault,plan,connection,options["--repository"],snapshot.EndedAt);
                    Phase08Cli.SafeReport(options,comparison);Console.WriteLine(JsonSerializer.Serialize(comparison));return comparison.MappingOrFinancialDifferences==0?0:2;
                }
                if(args[1]=="configure"){var mapped=await LegacyConfigurationMapping.Apply(vault,plan,approved,target);Phase08Cli.SafeReport(options,mapped);Console.WriteLine(JsonSerializer.Serialize(mapped));return 0;}
                var result=await LegacyApplicationImport.Import(vault,plan,approved,target);Phase08Cli.SafeReport(options,result);Console.WriteLine(JsonSerializer.Serialize(result));return 0;
            }
            if(args[1]=="dry-run")
            {
                var plan=LegacyPlanBuilder.Build(vault,snapshot);var id=vault.NewSnapshot();vault.WriteJson(id,"import-plan.protected",new{summary=plan.Summary(),origins=plan.Origins,files=plan.Files,configurations=plan.Configurations});
                Phase08Cli.SafeReport(options,plan.Summary());Console.WriteLine(JsonSerializer.Serialize(new{planId=id,summary=plan.Summary()}));return 0;
            }
            if(args[1]=="diagnostics")
            {
                var evidence=new LegacyMappingEvidence(vault.ReadJson<SortedDictionary<string,string>>(snapshot.Id,"docs.protected"),snapshot.SourceIdentity+":"+snapshot.Namespace);
                Console.WriteLine(JsonSerializer.Serialize(evidence.Diagnostics()));return 0;
            }
            if(args[1]=="analyze")
            {
                var records=vault.ReadJson<SortedDictionary<string,string>>(snapshot.Id,"docs.protected");var evidence=new LegacyMappingEvidence(records,snapshot.SourceIdentity+":"+snapshot.Namespace);var id=vault.NewSnapshot();var result=evidence.Analyze(snapshot,id);
                vault.WriteJson(id,"mapping-packet.protected",result.Packet);Phase08Cli.SafeReport(options,result.Summary);Console.WriteLine(JsonSerializer.Serialize(result.Summary));return 0;
            }
            throw new MigrationFault("mapping_command_unknown");
        }
        catch(MigrationFault e){Console.Error.WriteLine("BLOCKED: "+e.Code+"; protected source unchanged.");return 2;}
        catch(Exception e){Console.Error.WriteLine("BLOCKED: mapping_failed; type="+e.GetType().Name+"; no source values emitted.");return 2;}
    }
}
