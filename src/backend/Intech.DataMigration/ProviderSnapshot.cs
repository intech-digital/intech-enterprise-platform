using System.Text.Json;
using System.Text.RegularExpressions;

namespace Intech.DataMigration;

/// <summary>Neutral owner-provided export envelope, not a parser for undocumented provider RDB formats.</summary>
public static class ProviderSnapshot
{
    public static SourceSnapshot Ingest(ProtectedWorkspace vault,byte[] envelope)
    {
        if(envelope.Length>128*1024*1024)throw new MigrationFault("provider_export_size_budget");
        using var json=JsonDocument.Parse(envelope,new JsonDocumentOptions{MaxDepth=64});var e=json.RootElement;
        if(e.GetProperty("schemaVersion").GetInt32()!=1||!Regex.IsMatch(e.GetProperty("namespace").GetString()??"","^[a-z][a-z0-9_-]{0,31}:$")||
            !Regex.IsMatch(e.GetProperty("sourceIdentity").GetString()??"","^[a-f0-9]{64}$")||!Regex.IsMatch(e.GetProperty("providerReceipt").GetString()??"","^[a-zA-Z0-9_-]{1,80}$")||
            e.GetProperty("ownerApprovesExport").ValueKind!=JsonValueKind.True)throw new MigrationFault("provider_export_approval_invalid");
        var collections=e.GetProperty("collections");var id=vault.NewSnapshot();var started=DateTimeOffset.UtcNow;var artifacts=new List<SnapshotArtifact>();var missing=new List<string>();var metadata=new List<KeyMetadata>();
        foreach(var p in collections.EnumerateObject())
        {
            if(!RedisSource.Known.Contains(p.Name))throw new MigrationFault("provider_unknown_collection");
            var records=JsonSerializer.Deserialize<SortedDictionary<string,string>>(p.Value.GetRawText())??throw new MigrationFault("provider_collection_invalid");
            if(records.Count>10000)throw new MigrationFault("provider_export_record_budget");var bytes=JsonSerializer.SerializeToUtf8Bytes(records);var name=p.Name+".protected";
            vault.Write(id,name,bytes);artifacts.Add(new(name,records.Count,SnapshotHash.Bytes(bytes),vault.CipherChecksum(id,name)));metadata.Add(new(p.Name,p.Name is "rev" or "epoch"?"string":p.Name=="chg"?"zset":"hash",records.Count,null,"PROVIDER ENVELOPE; no direct Redis verification"));
        }
        foreach(var key in RedisSource.Known)if(!collections.TryGetProperty(key,out _))missing.Add(key);
        if(!collections.TryGetProperty("docs",out _))throw new MigrationFault("provider_docs_missing");
        var inventory=new SourceInventory("Owner-provided neutral export envelope; native provider format and key coverage independently UNVERIFIED",e.GetProperty("namespace").GetString()!,false,false,0,[],metadata);
        var manifest=new SourceSnapshot(id,"ProviderCopy",1,"phase08-v1",inventory.Namespace,started,DateTimeOffset.UtcNow,inventory,
            "Owner-provided export; transactional/complete snapshot guarantees NOT independently verified","CHECKSUMS VERIFIED; business validation pending",e.GetProperty("providerReceipt").GetString()!,artifacts,[..missing],false,e.GetProperty("sourceIdentity").GetString()!);
        vault.WriteJson(id,"manifest.protected",manifest);SourceDiscovery.Verify(vault,manifest);return manifest;
    }
}
