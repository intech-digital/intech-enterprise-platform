using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Intech.DataMigration;

internal static class ProcurementLegacyFormat
{
    internal const string MappingVersion = "procurement-legacy-v1";
    internal const int MaxBytes = 16 * 1024 * 1024;

    internal static Snapshot Read(byte[] bytes)
    {
        if (bytes.Length is 0 or > MaxBytes) throw new InvalidDataException();
        using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 48 });
        var root = json.RootElement;
        Unique(root);
        if (Text(root, "app", 40) != "kiem-soat-mua-hang" || Number(root, "version") != 1 ||
            Timestamp(root, "exportedAt") is not { } exported)
            throw new InvalidDataException();
        var docs = Field(root, "docs");
        Unique(docs);
        var entries = new List<Entry>();
        foreach (var property in docs.EnumerateObject())
        {
            if (entries.Count >= 10000) throw new InvalidDataException();
            var parts = property.Name.Split('/');
            if (parts.Length != 2 || parts[0].Length is 0 or > 24 || parts[1].Length is 0 or > 400 ||
                parts[0].Any(c => !char.IsAsciiLetterLower(c)) || parts[1].Any(char.IsControl))
                throw new InvalidDataException();
            // Credential verifiers are excluded before inspecting the document body or hashing individual fields.
            if (parts[0] == "auth")
            {
                entries.Add(new(parts[0], parts[1], default, "excluded_credential", null));
                continue;
            }
            UniqueRecursively(property.Value);
            var status = parts[0] switch
            {
                "projects" or "proposals" or "track" or "suppliers" or "evals" => "candidate",
                "files" or "photos" or "sigs" => "manifest_only",
                "cfg" when parts[1] == "staff" => "identity_mapping_required",
                _ => "mapping_required"
            };
            var attachment = status == "manifest_only" ? Asset(property.Value, parts[0]) : null;
            if (status == "manifest_only" && attachment is null) status = "invalid_attachment";
            entries.Add(new(parts[0], parts[1], status == "manifest_only" || status == "invalid_attachment" ? default : property.Value.Clone(), status, attachment));
        }
        if (entries.Count == 0) throw new InvalidDataException();
        return new Snapshot(Convert.ToHexStringLower(SHA256.HashData(bytes)), exported, entries.ToArray());
    }

    internal static string? Text(JsonElement row, string name, int limit) => Text(Field(row, name), limit);

    internal static string? Text(JsonElement value, int limit)
    {
        if (value.ValueKind != JsonValueKind.String) return null;
        var result = value.GetString()?.Trim();
        return result is { Length: > 0 } && result.Length <= limit && !result.Contains('\0') ? result : null;
    }

    internal static JsonElement Field(JsonElement row, string name)
        => row.ValueKind == JsonValueKind.Object && row.TryGetProperty(name, out var value) ? value : default;

    internal static decimal? Number(JsonElement row, string name)
        => Amount(Field(row, name));

    internal static decimal? Amount(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out var result) ||
            result is < -9999999999999999m or > 9999999999999999m || decimal.Round(result, 8) != result)
            return null;
        return result;
    }

    internal static int? Integer(JsonElement row, string name)
    {
        var value = Field(row, name);
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;
    }

    internal static bool? Boolean(JsonElement row, string name) => Field(row, name).ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null
    };

    internal static DateOnly? Date(JsonElement row, string name)
        => DateOnly.TryParseExact(Text(row, name, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    internal static DateTimeOffset? Timestamp(JsonElement row, string name)
    {
        var input = Text(row, name, 40);
        if (input is null || !input.Contains('T') || !(input.EndsWith('Z') || input.LastIndexOf('+') > 10 || input.LastIndexOf('-') > 10))
            return null;
        return DateTimeOffset.TryParse(input, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time.ToUniversalTime() : null;
    }

    internal static JsonElement[] Items(JsonElement row, string name) => Field(row, name) is { ValueKind: JsonValueKind.Array } values
        ? values.EnumerateArray().ToArray() : [];

    internal static string Reference(Entry item)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(item.Collection + "/" + item.Key)));

    private static void Unique(JsonElement row)
    {
        if (row.ValueKind != JsonValueKind.Object) throw new InvalidDataException();
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (row.EnumerateObject().Any(property => !names.Add(property.Name))) throw new InvalidDataException();
    }

    private static void UniqueRecursively(JsonElement row)
    {
        if (row.ValueKind == JsonValueKind.Object)
        {
            Unique(row);
            foreach (var property in row.EnumerateObject()) UniqueRecursively(property.Value);
        }
        else if (row.ValueKind == JsonValueKind.Array)
            foreach (var item in row.EnumerateArray()) UniqueRecursively(item);
    }

    private static Attachment? Asset(JsonElement row, string collection)
    {
        var encoded = Text(row, collection == "files" ? "data" : "img", 5 * 1024 * 1024);
        if (encoded is null || !encoded.StartsWith("data:", StringComparison.Ordinal)) return null;
        var split = encoded.IndexOf(";base64,", StringComparison.Ordinal);
        if (split < 0) return null;
        var mime = encoded[5..split];
        if (mime is not ("image/png" or "image/jpeg" or "application/pdf")) return null;
        try
        {
            var bytes = Convert.FromBase64String(encoded[(split + 8)..]);
            if (bytes.Length is 0 or > 3 * 1024 * 1024) return null;
            var valid = mime switch
            {
                "application/pdf" => bytes.AsSpan().StartsWith("%PDF-"u8),
                "image/png" => bytes.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
                "image/jpeg" => bytes.AsSpan().StartsWith(new byte[] { 255, 216, 255 }),
                _ => false
            };
            return valid ? new Attachment(mime, bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes))) : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    internal sealed record Snapshot(string Sha256, DateTimeOffset ExportedAt, Entry[] Entries);
    internal sealed record Entry(string Collection, string Key, JsonElement Body, string Status, Attachment? Attachment);
    internal sealed record Attachment(string ContentType, int Length, string Sha256);
}
