using System.Security.Cryptography;
using System.Text.Json;

namespace Intech.DataMigration;

public static class ProcurementLegacyBackup
{
    private const string Payload = "procurement-source.protected";
    private const string Manifest = "procurement-backup.protected";

    public sealed record Receipt(string SnapshotId, string MappingVersion, string OriginalSha256, string RestoreSha256,
        string CipherSha256, int ExcludedCredentials);

    public static Receipt Create(ProtectedWorkspace vault, byte[] source)
    {
        var snapshot = ProcurementLegacyFormat.Read(source);
        using var document = JsonDocument.Parse(source);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (var name in new[] { "app", "version", "exportedAt" })
                document.RootElement.GetProperty(name).WriteProperty(writer, name);
            writer.WriteStartObject("docs");
            foreach (var entry in document.RootElement.GetProperty("docs").EnumerateObject())
                if (!entry.Name.StartsWith("auth/", StringComparison.Ordinal)) entry.WriteTo(writer);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }
        var payload = stream.ToArray();
        var id = vault.NewSnapshot();
        vault.Write(id, Payload, payload);
        var receipt = new Receipt(id, ProcurementLegacyFormat.MappingVersion, snapshot.Sha256, Hash(payload),
            vault.CipherChecksum(id, Payload), snapshot.Entries.Count(row => row.Collection == "auth"));
        vault.WriteJson(id, Manifest, receipt);
        return receipt;
    }

    public static byte[] Read(ProtectedWorkspace vault, string id, string reviewedSha256)
    {
        var receipt = vault.ReadJson<Receipt>(id, Manifest);
        if (receipt.SnapshotId != id || receipt.MappingVersion != ProcurementLegacyFormat.MappingVersion || receipt.RestoreSha256 != reviewedSha256 ||
            receipt.CipherSha256 != vault.CipherChecksum(id, Payload)) throw new InvalidDataException();
        var payload = vault.Read(id, Payload);
        if (Hash(payload) != reviewedSha256 || ProcurementLegacyFormat.Read(payload).Entries.Any(row => row.Collection == "auth"))
            throw new InvalidDataException();
        return payload;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static void WriteProperty(this JsonElement value, Utf8JsonWriter writer, string name)
    {
        writer.WritePropertyName(name);
        value.WriteTo(writer);
    }
}
