using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Intech.DataMigration;

public static class SnapshotHash
{
    public static string Bytes(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    public static string Text(string value) => Bytes(Encoding.UTF8.GetBytes(value));
    public static string Records(SortedDictionary<string, string> records) => Bytes(JsonSerializer.SerializeToUtf8Bytes(records));
    public static Guid Id(string source, string key)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes("intech-legacy-v1\n" + source + "\n" + key));
        bytes[6] = (byte)((bytes[6] & 15) | 80); bytes[8] = (byte)((bytes[8] & 63) | 128);
        return Guid.ParseExact(Convert.ToHexString(bytes.AsSpan(0,16)), "N");
    }
}
public sealed record KeyMetadata(string Key, string Type, long? Count, long? Ttl, string Status);
public sealed record SourceInventory(string Evidence, string Namespace, bool KnownKeysInspected, bool CompleteNamespace,
    int UnknownKeyCount, List<string> RestrictedCapabilities, List<KeyMetadata> Keys);
public sealed record SnapshotArtifact(string Name, int Count, string PlainSha256, string CipherSha256);
public sealed record SourceSnapshot(string Id, string SourceType, int SchemaVersion, string ToolVersion, string Namespace,
    DateTimeOffset StartedAt, DateTimeOffset EndedAt, SourceInventory Inventory, string Consistency, string Validation,
    string ApprovalReference, List<SnapshotArtifact> Artifacts, string[] MissingCollections, bool TransactionalSnapshot,string SourceIdentity="UNVERIFIED_OLD_MANIFEST");

public sealed class SourceDiscovery(IReadOnlyRedis source, SourceApproval approval)
{
    private readonly string prefix = approval.Namespace;
    private readonly List<string> restricted = [];
    private async Task<JsonElement?> Try(string[] command, CancellationToken ct)
    {
        try { return await source.Read(command, ct); }
        catch (MigrationFault e) when (e.Code == "source_capability_denied") { if (!restricted.Contains(command[0])) restricted.Add(command[0]); return null; }
    }
    public async Task<SourceInventory> Inventory(CancellationToken ct = default)
    {
        var keys = new List<KeyMetadata>();
        foreach (var key in RedisSource.Known)
        {
            var type = (await Try(["TYPE", prefix + key], ct))?.GetString() ?? "unverified";
            var ttlResult = await Try(["TTL", prefix + key], ct); long? ttl = ttlResult is { ValueKind: JsonValueKind.Number } ? ttlResult.Value.GetInt64() : null;
            var op = type switch { "hash" => "HLEN", "string" => "STRLEN", "zset" => "ZCARD", _ => null };
            var value = op == null ? null : await Try([op, prefix + key], ct); long? count = value is { ValueKind: JsonValueKind.Number } ? value.Value.GetInt64() : null;
            if (count is > 10000) throw new MigrationFault("source_record_budget");
            keys.Add(new(key, type, count, ttl, type == "unverified" ? "NOT VERIFIED" : "VERIFIED ACTUAL REDIS"));
        }
        var known = RedisSource.Known.Select(k => prefix + k).ToHashSet(); var discovered = new HashSet<string>(); var cursor = "0"; var complete = false;
        for (var page = 0; page < 100; page++)
        {
            var result = await Try(["SCAN", cursor, "MATCH", prefix + "*", "COUNT", "20"], ct); if (result == null) break;
            cursor = result.Value[0].ToString();
            foreach (var key in result.Value[1].EnumerateArray()) { var name = key.GetString()!; if (!name.StartsWith(prefix, StringComparison.Ordinal)) throw new MigrationFault("source_namespace_mismatch"); discovered.Add(name); }
            if (discovered.Count > 10000) throw new MigrationFault("source_record_budget");
            if (cursor == "0") { complete = true; break; }
        }
        return new("Actual Redis metadata; values and identifiers excluded", prefix, keys.All(k => k.Type != "unverified"), complete,
            discovered.Count(k => !known.Contains(k)), [.. restricted], keys);
    }
    public async Task<SortedDictionary<string,string>> Hash(string key, CancellationToken ct = default)
    {
        var records = new SortedDictionary<string,string>(StringComparer.Ordinal); string cursor = "0"; long bytes = 0;
        for (var page = 0; page < 500; page++)
        {
            var response = await source.Read(["HSCAN", prefix + key, cursor, "COUNT", "20"], ct);
            cursor = response[0].ToString(); var fields = response[1].EnumerateArray().ToArray();
            if (fields.Length % 2 != 0) throw new MigrationFault("source_hash_shape_invalid");
            for (var i = 0; i < fields.Length; i += 2)
            {
                var name = fields[i].GetString() ?? throw new MigrationFault("source_hash_shape_invalid"); var value = fields[i+1].GetString() ?? throw new MigrationFault("source_hash_shape_invalid");
                if (records.TryGetValue(name, out var previous) && previous != value) throw new MigrationFault("source_changed_during_scan");
                if (!records.ContainsKey(name)) bytes += Encoding.UTF8.GetByteCount(value) + Encoding.UTF8.GetByteCount(name);
                records[name] = value; if (records.Count > 10000 || bytes > 120 * 1024 * 1024) throw new MigrationFault("source_record_budget");
            }
            if (cursor == "0") return records;
        }
        throw new MigrationFault("source_cursor_budget");
    }
    private async Task<string> Watermark(CancellationToken ct)
    {
        var result = new List<long?>(); foreach (var key in new[] { "rev", "epoch" })
        {
            var value = await source.Read(["GET", prefix + key], ct);
            if (value.ValueKind == JsonValueKind.Null) result.Add(null);
            else if (long.TryParse(value.ToString(), out var n) && n >= 0) result.Add(n);
            else throw new MigrationFault("source_watermark_invalid");
        }
        return JsonSerializer.Serialize(result);
    }
    public async Task<SortedDictionary<string,string>> Changes(CancellationToken ct=default)
    {
        var records=new SortedDictionary<string,string>(StringComparer.Ordinal);
        var count=(await source.Read(["ZCARD",prefix+"chg"],ct)).GetInt64();if(count>10000)throw new MigrationFault("source_record_budget");
        for(var offset=0;offset<count;offset+=20)
        {
            var pairs=(await source.Read(["ZRANGE",prefix+"chg",offset.ToString(System.Globalization.CultureInfo.InvariantCulture),(offset+19).ToString(System.Globalization.CultureInfo.InvariantCulture),"WITHSCORES"],ct)).EnumerateArray().ToArray();
            if(pairs.Length%2!=0)throw new MigrationFault("source_zset_shape_invalid");
            for(var i=0;i<pairs.Length;i+=2)records[pairs[i].ToString()]=pairs[i+1].ToString();
        }
        if(records.Count!=count)throw new MigrationFault("source_count_changed");return records;
    }
    public async Task<SourceSnapshot> Extract(ProtectedWorkspace vault, CancellationToken ct = default)
    {
        if (!approval.BusinessExport) throw new MigrationFault("source_export_not_authorized");
        var start = DateTimeOffset.UtcNow; var id = vault.NewSnapshot(); var artifacts = new List<SnapshotArtifact>(); var missing = new List<string>(); SourceInventory? inventory = null;
        try
        {
            inventory = await Inventory(ct); var before = await Watermark(ct);
            foreach (var key in new[] { "docs", "pw", "files", "mailcred", "mailrun", "care" })
            {
                if ((key is "pw" or "mailcred" or "care") && !approval.RestrictedExport || key == "files" && !approval.FileExport) { missing.Add(key + ":authorization"); continue; }
                if (inventory.Keys.Single(k => k.Key == key).Type is not ("hash" or "none")) { missing.Add(key + ":type_or_permission"); continue; }
                var records = await Hash(key, ct); var bytes = JsonSerializer.SerializeToUtf8Bytes(records); var name = key + ".protected";
                vault.Write(id, name, bytes); artifacts.Add(new(name, records.Count, SnapshotHash.Bytes(bytes), vault.CipherChecksum(id,name)));
                var finalCount = await source.Read(["HLEN", prefix + key], ct);
                if (finalCount.GetInt64() != records.Count) throw new MigrationFault("source_count_changed");
            }
            var changes=await Changes(ct);var changeBytes=JsonSerializer.SerializeToUtf8Bytes(changes);vault.Write(id,"chg.protected",changeBytes);
            artifacts.Add(new("chg.protected",changes.Count,SnapshotHash.Bytes(changeBytes),vault.CipherChecksum(id,"chg.protected")));
            // A second complete pass checks every included collection after all initial reads.
            foreach(var artifact in artifacts)
            {
                var collection=artifact.Name.Replace(".protected","",StringComparison.Ordinal);var second=collection=="chg"?await Changes(ct):await Hash(collection,ct);
                if(SnapshotHash.Records(second)!=artifact.PlainSha256)throw new MigrationFault("source_changed_between_passes");
            }
            if(!inventory.CompleteNamespace)missing.Add("unknown_namespace_keys:enumeration_unavailable");
            if(inventory.UnknownKeyCount>0)missing.Add("unknown_or_aiq_keys:not_extracted");
            if (before != await Watermark(ct)) throw new MigrationFault("source_watermark_changed");
            vault.WriteJson(id, "watermarks.protected", new { before, after = before });
            var watermarkBytes=vault.Read(id,"watermarks.protected");artifacts.Add(new("watermarks.protected",2,SnapshotHash.Bytes(watermarkBytes),vault.CipherChecksum(id,"watermarks.protected")));
            var manifest = new SourceSnapshot(id,"LiveReadOnly",1,"phase08-v1",prefix,start,DateTimeOffset.UtcNow,inventory,
                "BestEffortStableObserved; two passes per hash; NOT a transactional snapshot", "CHECKSUMS VERIFIED; business validation pending",
                approval.ApprovalReference,artifacts,[.. missing],false,approval.EndpointSha256);
            vault.WriteJson(id,"manifest.protected",manifest); return manifest;
        }
        catch
        {
            vault.WriteJson(id,"interrupted.protected",new { id, startedAt=start, endedAt=DateTimeOffset.UtcNow, completedArtifacts=artifacts.Count, consistency="INCOMPLETE; NOT IMPORTABLE", inventory }); throw;
        }
    }
    public static void Verify(ProtectedWorkspace vault, SourceSnapshot manifest)
    {
        if (manifest.SchemaVersion != 1 || manifest.Artifacts.Count == 0 || manifest.Validation.StartsWith("INCOMPLETE",StringComparison.Ordinal)) throw new MigrationFault("snapshot_manifest_invalid");
        foreach (var artifact in manifest.Artifacts)
        {
            if (vault.CipherChecksum(manifest.Id,artifact.Name) != artifact.CipherSha256 || SnapshotHash.Bytes(vault.Read(manifest.Id,artifact.Name)) != artifact.PlainSha256) throw new MigrationFault("snapshot_checksum_mismatch");
            if(artifact.Name!="watermarks.protected"){var records = vault.ReadJson<SortedDictionary<string,string>>(manifest.Id,artifact.Name); if (records.Count != artifact.Count) throw new MigrationFault("snapshot_count_mismatch");}
        }
    }
}
