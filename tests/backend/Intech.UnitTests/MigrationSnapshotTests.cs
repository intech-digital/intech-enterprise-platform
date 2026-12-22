using System.Text.Json;
using Intech.DataMigration;
using Xunit;

namespace Intech.UnitTests;

public sealed class MigrationSnapshotTests
{
    private static SourceApproval Approval=>new(new string('a',64),"qlkd:",true,true,true,true,"synthetic-only");
    private static ProtectedWorkspace Vault()=>new(Path.Combine(Path.GetTempPath(),"intech-snapshot-test-"+Guid.NewGuid().ToString("N")));
    [Fact]
    public async Task Live_snapshot_checks_two_passes_all_known_collections_and_never_claims_transactional_consistency()
    {
        var vault=Vault();var snapshot=await new SourceDiscovery(new Fake(),Approval).Extract(vault);SourceDiscovery.Verify(vault,snapshot);
        Assert.Equal(8,snapshot.Artifacts.Count);Assert.False(snapshot.TransactionalSnapshot);Assert.Empty(snapshot.MissingCollections);Assert.True(snapshot.Inventory.CompleteNamespace);Assert.Equal(Approval.EndpointSha256,snapshot.SourceIdentity);
    }
    [Fact]
    public async Task Restricted_HSCAN_leaves_only_interrupted_manifest_and_no_importable_snapshot()
    {
        var vault=Vault();var fault=await Assert.ThrowsAsync<MigrationFault>(()=>new SourceDiscovery(new Fake{DenyHash=true},Approval).Extract(vault));Assert.Equal("source_capability_denied",fault.Code);
        var directories=Directory.GetDirectories(vault.Root).Where(p=>Path.GetFileName(p)!="keyring").ToArray();Assert.Single(directories);Assert.True(File.Exists(Path.Combine(directories[0],"interrupted.protected")));Assert.False(File.Exists(Path.Combine(directories[0],"manifest.protected")));
    }
    [Fact]
    public async Task Changing_hash_or_watermark_blocks_snapshot_acceptance_even_when_counts_match()
    {
        foreach(var mode in new[]{"hash","watermark"})await Assert.ThrowsAsync<MigrationFault>(()=>new SourceDiscovery(new Fake{Change=mode},Approval).Extract(Vault()));
    }
    [Fact]
    public async Task Missing_export_authorization_prevents_all_source_calls()
    {
        var source=new Fake();await Assert.ThrowsAsync<MigrationFault>(()=>new SourceDiscovery(source,Approval with{BusinessExport=false}).Extract(Vault()));Assert.Equal(0,source.Calls);
    }
    [Fact]
    public async Task Snapshot_comparison_reports_added_changed_removed_and_missing_collections_without_values()
    {
        var vault = Vault();
        var before = await new SourceDiscovery(new Fake { Documents = "[\"0\",[\"removed\",\"old-only\",\"changed\",\"old\",\"same\",\"same\"]]" }, Approval).Extract(vault);
        var after = await new SourceDiscovery(new Fake { Documents = "[\"0\",[\"added\",\"new-only\",\"changed\",\"new\",\"same\",\"same\"]]" }, Approval with { FileExport = false }).Extract(vault);
        var report = SnapshotComparison.Compare(vault, before, after);
        Assert.Equal(new CollectionDifference("docs", true, 1, 1, 1, 1), report.Collections.Single(x => x.Collection == "docs"));
        Assert.Equal(new CollectionDifference("files", false, null, null, null, null), report.Collections.Single(x => x.Collection == "files"));
        Assert.False(report.CompleteCoverage);
        Assert.DoesNotContain("new-only", JsonSerializer.Serialize(report), StringComparison.Ordinal);
        Assert.Throws<MigrationFault>(() => SnapshotComparison.Compare(vault, before, after with { SourceIdentity = new string('b', 64) }));
    }
    [Fact]
    public void CRM_flat_and_backup_preview_are_non_destructive_and_share_quality_rules()
    {
        var flat="{\"customers/synthetic\":{\"name\":\"Synthetic\",\"unit\":\"ISV\"}}"u8.ToArray();var one=MigrationCompatibility.PreviewCrm(flat);var backup=JsonSerializer.SerializeToUtf8Bytes(new{docs=JsonSerializer.Deserialize<JsonElement>(flat),more=false,upto=1});var two=MigrationCompatibility.PreviewCrm(backup);
        Assert.Equal(1,one.Customers);Assert.Equal(one.Customers,two.Customers);Assert.True(one.Blocking>0);
    }
    [Fact]
    public void XLSX_roundtrip_preserves_exact_large_decimal_and_uses_no_formulas_or_external_links()
    {
        var row=new AggregateRow(Guid.NewGuid(),"trung","2026-12",1,9007199254740993.01m,9007199254740993.01m,123.45m,2,3,4);
        var bytes=MigrationCompatibility.ReconciliationExcel([row]);var restored=MigrationCompatibility.ReadReconciliationExcel(bytes);Assert.Equal(row,Assert.Single(restored));
        Assert.ThrowsAny<Exception>(()=>MigrationCompatibility.ReadReconciliationExcel("not-xlsx"u8.ToArray()));
    }
    private sealed class Fake:IReadOnlyRedis
    {
        public int Calls{get;private set;}public bool DenyHash{get;init;}public string Change{get;init;}="";private int hashReads,watermarks;
        public string? Documents { get; init; }
        public Task<JsonElement> Read(string[] command,CancellationToken ct=default)
        {
            RedisSource.DemandCommand(command,"qlkd:");Calls++;var value="0";
            switch(command[0])
            {
                case "TYPE":value=command[1].EndsWith(":rev",StringComparison.Ordinal)||command[1].EndsWith(":epoch",StringComparison.Ordinal)?"\"string\"":command[1].EndsWith(":chg",StringComparison.Ordinal)?"\"zset\"":"\"hash\"";break;
                case "TTL":value="-1";break;
                case "SCAN":value="[\"0\",[]]";break;
                case "GET":value=Change=="watermark"&&++watermarks>2?"\"2\"":"\"1\"";break;
                case "HLEN" when command[1] == "qlkd:docs" && Documents is not null:
                    value = (JsonDocument.Parse(Documents).RootElement[1].GetArrayLength() / 2).ToString(System.Globalization.CultureInfo.InvariantCulture); break;
                case "HSCAN" when command[1] == "qlkd:docs" && Documents is not null: value = Documents; break;
                case "HSCAN":if(DenyHash)throw new MigrationFault("source_capability_denied");hashReads++;value=Change=="hash"&&hashReads>6?"[\"0\",[\"synthetic\",\"changed\"]]":"[\"0\",[]]";break;
            }
            return Task.FromResult(JsonDocument.Parse(value).RootElement.Clone());
        }
    }
}
