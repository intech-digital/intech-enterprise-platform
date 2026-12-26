using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Intech.DataMigration;

public static class ProcurementSourceSnapshot
{
    private const string Prefix = "kmh:";
    private const string Docs = Prefix + "docs";
    private const int MaxDocuments = 10000;
    private const int BatchSize = 8;
    private const string Payload = "procurement-capture.protected";
    private const string Manifest = "procurement-capture-receipt.protected";
    internal const string Verifiers = "procurement-identity-verifiers.protected";
    private static readonly JsonSerializerOptions PipeJson = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    public sealed record Receipt(string SnapshotId, string SourceSha256, string CipherSha256, long Revision, long Epoch,
        int ActiveDocuments, int ExcludedVerifiers, int ChangeIndexEntries, IdentityCoverage? Identity = null);
    public sealed record IdentityCoverage(int Staff, int StaffWithVerifier, int StaffWithoutVerifier,
        int OrphanVerifiers, int MissingExplicitUsernames, int CollidingExplicitUsernames, int InvalidOrDuplicateStaffKeys);
    public sealed record Group(string Collection, string Status, int Count);
    public sealed record Coverage(Receipt Receipt, Group[] Records);
    public sealed record IdentityCapture(int Expected, int Compatible, int RequiresReset);
    internal sealed record ProtectedVerifier(string StaffKey, string Username, string Hash, bool MustChangePassword);
    internal sealed record ProtectedIdentity(string SourceSha256, long Revision, long Epoch, ProtectedVerifier[] Verifiers);
    private sealed record Head(long Revision, long Epoch, int Documents, int Changes);

    internal static async Task<int> Run(string[] args, TextReader input, TextWriter output)
    {
        try
        {
            if (args[0] is "--procurement-source-capture" or "--procurement-identity-capture")
            {
                if (ReferenceEquals(input, Console.In) && !Console.IsInputRedirected)
                    throw new MigrationFault("source_pipe_required");
                var line = await input.ReadLineAsync();
                var credentials = line is { Length: > 0 and <= 4096 } ? JsonSerializer.Deserialize<SourceCredentials>(line, PipeJson) : null;
                if (credentials is null) throw new MigrationFault("source_configuration_denied");
                var approval = new SourceApproval(args[2], Prefix, true, true, false, true, "procurement-owner-request");
                var vault = new ProtectedWorkspace(args[1]);
                if (args[0] == "--procurement-identity-capture")
                {
                    var captured = await CaptureIdentity(vault, args[3], demand => new RedisSource(credentials, approval, demand));
                    await output.WriteLineAsync(JsonSerializer.Serialize(captured));
                }
                else
                {
                    using var source = new RedisSource(credentials, approval, DemandCommand);
                    await output.WriteLineAsync(JsonSerializer.Serialize(await Capture(source, vault)));
                }
            }
            else
            {
                var report = Reconcile(new ProtectedWorkspace(args[1]), args[2]);
                await output.WriteLineAsync(JsonSerializer.Serialize(report));
            }
            return 0;
        }
        catch (MigrationFault fault) { await output.WriteLineAsync(fault.Code); }
        catch { await output.WriteLineAsync("procurement_source_operation_rejected"); }
        return 1;
    }

    internal static async Task<IdentityCapture> CaptureIdentity(ProtectedWorkspace vault, string id,
        Func<Action<string[], string>, RedisSource> openSource, CancellationToken ct = default)
    {
        var receipt = Reconcile(vault, id).Receipt;
        if (receipt.Identity is not { Staff: > 0 and <= 1000, StaffWithVerifier: > 0, StaffWithoutVerifier: 0,
            OrphanVerifiers: 0, MissingExplicitUsernames: 0, CollidingExplicitUsernames: 0, InvalidOrDuplicateStaffKeys: 0 })
            throw new MigrationFault("procurement_identity_inventory_invalid");
        if (File.Exists(Path.Combine(vault.Root, id, Verifiers))) throw new MigrationFault("procurement_identity_already_captured");

        var snapshot = ProcurementLegacyFormat.Read(vault.Read(id, Payload));
        var document = snapshot.Entries.Single(row => row.Collection == "cfg" && row.Key == "staff");
        var staff = ProcurementLegacyFormat.Items(document.Body, "members").ToDictionary(
            row => "auth/" + ProcurementLegacyFormat.Text(row, "key", 400),
            row => ProcurementLegacyFormat.Text(row, "username", 120)!, StringComparer.Ordinal);
        if (staff.Count != receipt.ExcludedVerifiers || staff.Keys.Any(field => !IsDocumentPath(field)))
            throw new MigrationFault("procurement_identity_inventory_invalid");

        using var source = openSource((command, prefix) => DemandIdentityCommand(command, prefix, staff.Keys));
        var expected = new Head(receipt.Revision, receipt.Epoch, receipt.ActiveDocuments, receipt.ChangeIndexEntries);
        if (await ReadHead(source, ct) != expected) throw new MigrationFault("procurement_source_changed");
        var compatible = new List<ProtectedVerifier>(staff.Count);
        foreach (var batch in staff.Keys.Order(StringComparer.Ordinal).Chunk(BatchSize))
        {
            var values = (await source.Read(["HMGET", Docs, .. batch], ct)).EnumerateArray().ToArray();
            if (values.Length != batch.Length) throw Invalid();
            for (var index = 0; index < batch.Length; index++)
            {
                if (values[index].ValueKind != JsonValueKind.String || values[index].GetString() is not { Length: > 0 and <= 4096 } json)
                    throw new MigrationFault("procurement_source_changed");
                using var verifier = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
                var root = verifier.RootElement;
                if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().GroupBy(field => field.Name, StringComparer.Ordinal).Any(group => group.Count() > 1))
                    continue;
                if (ProcurementLegacyCredential.ConvertVerifier(root) is { } converted)
                {
                    var field = batch[index];
                    compatible.Add(new ProtectedVerifier(field[5..], staff[field], converted.Hash, converted.MustChangePassword));
                }
            }
        }
        if (await ReadHead(source, ct) != expected) throw new MigrationFault("procurement_source_changed");

        var bytes = JsonSerializer.SerializeToUtf8Bytes(new ProtectedIdentity(receipt.SourceSha256, receipt.Revision, receipt.Epoch, compatible.ToArray()));
        try { vault.Write(id, Verifiers, bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
        return new IdentityCapture(staff.Count, compatible.Count, staff.Count - compatible.Count);
    }

    public static void DemandIdentityCommand(string[] command, string prefix, IReadOnlyCollection<string> allowedFields)
    {
        if (prefix == Prefix && command.Length is >= 3 and <= BatchSize + 2 && command[0] == "HMGET" && command[1] == Docs &&
            command.Skip(2).All(field => IsVerifier(field) && allowedFields.Contains(field, StringComparer.Ordinal))) return;
        if (command.Length == 2 && (command[0] == "GET" && command[1] is Prefix + "rev" or Prefix + "epoch" ||
            command[0] == "HLEN" && command[1] == Docs || command[0] == "ZCARD" && command[1] == Prefix + "chg"))
        {
            DemandCommand(command, prefix);
            return;
        }
        throw new MigrationFault("redis_command_denied");
    }

    public static async Task<Receipt> Capture(IReadOnlyRedis source, ProtectedWorkspace vault, CancellationToken ct = default)
    {
        var before = await ReadHead(source, ct);
        var fields = (await source.Read(["HKEYS", Docs], ct)).EnumerateArray()
            .Select(item => item.GetString() ?? throw Invalid()).ToArray();
        if (fields.Length != before.Documents || fields.Any(field => !IsDocumentPath(field)) ||
            fields.Distinct(StringComparer.Ordinal).Count() != fields.Length)
            throw Invalid();

        var excluded = fields.Count(IsVerifier);
        var ordered = fields.Where(field => !IsVerifier(field)).Order(StringComparer.Ordinal).ToArray();
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("app", "kiem-soat-mua-hang");
            writer.WriteNumber("version", 1);
            writer.WriteString("exportedAt", DateTimeOffset.UtcNow);
            writer.WriteStartObject("docs");
            // Legacy allows large image and PDF data URLs. Read known media one record at a time.
            foreach (var batch in ordered.Where(field => !IsMedia(field)).Chunk(BatchSize))
                await WriteDocuments(source, writer, batch, ct);
            foreach (var field in ordered.Where(IsMedia))
                await WriteDocuments(source, writer, [field], ct);
            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.Flush();
        }

        if (before != await ReadHead(source, ct)) throw new MigrationFault("procurement_source_changed");
        var bytes = buffer.ToArray();
        var snapshot = ProcurementLegacyFormat.Read(bytes);
        var identity = InspectIdentity(snapshot, fields.Where(IsVerifier).Select(field => field[5..]));
        var id = vault.NewSnapshot();
        vault.Write(id, Payload, bytes);
        var receipt = new Receipt(id, snapshot.Sha256, vault.CipherChecksum(id, Payload), before.Revision, before.Epoch,
            before.Documents, excluded, before.Changes, identity);
        vault.WriteJson(id, Manifest, receipt);
        return receipt;
    }

    public static Coverage Reconcile(ProtectedWorkspace vault, string id)
    {
        var receipt = vault.ReadJson<Receipt>(id, Manifest);
        var bytes = vault.Read(id, Payload);
        var preview = ProcurementLegacyImport.Preview(bytes);
        if (receipt.SnapshotId != id || receipt.SourceSha256 != preview.SourceSha256 ||
            receipt.CipherSha256 != vault.CipherChecksum(id, Payload) ||
            preview.Records.Length + receipt.ExcludedVerifiers != receipt.ActiveDocuments ||
            preview.Records.Any(record => record.Collection == "auth"))
            throw new MigrationFault("procurement_capture_integrity_failed");
        return new Coverage(receipt, preview.Records
            .GroupBy(record => (Collection: KnownCollection(record.Collection), record.Status))
            .OrderBy(group => group.Key.Collection, StringComparer.Ordinal).ThenBy(group => group.Key.Status, StringComparer.Ordinal)
            .Select(group => new Group(group.Key.Collection, group.Key.Status, group.Count())).ToArray());
    }

    public static void DemandCommand(string[] command, string prefix)
    {
        if (prefix != Prefix || command.Length < 2) throw new MigrationFault("redis_command_denied");
        var op = command[0];
        var key = command[1];
        if (command.Length == 2 && (op == "GET" && key is Prefix + "rev" or Prefix + "epoch" ||
            key == Docs && op is "HLEN" or "HKEYS" || op == "ZCARD" && key == Prefix + "chg")) return;
        if (op == "HMGET" && key == Docs && command.Length is >= 3 and <= BatchSize + 2 &&
            command.Skip(2).All(field => IsDocumentPath(field) && !IsVerifier(field))) return;
        throw new MigrationFault("redis_command_denied");
    }

    private static async Task<Head> ReadHead(IReadOnlyRedis source, CancellationToken ct)
    {
        var revision = RequireInteger(await source.Read(["GET", Prefix + "rev"], ct));
        var epochValue = await source.Read(["GET", Prefix + "epoch"], ct);
        var epoch = epochValue.ValueKind == JsonValueKind.Null ? 1 : RequireInteger(epochValue);
        var documents = RequireInteger(await source.Read(["HLEN", Docs], ct));
        var changes = RequireInteger(await source.Read(["ZCARD", Prefix + "chg"], ct));
        if (revision < 1 || epoch < 1 || documents is < 1 or > MaxDocuments || changes < documents || changes > int.MaxValue)
            throw Invalid();
        return new Head(revision, epoch, (int)documents, (int)changes);
    }

    private static async Task WriteDocuments(IReadOnlyRedis source, Utf8JsonWriter writer, string[] fields, CancellationToken ct)
    {
        var values = (await source.Read(["HMGET", Docs, .. fields], ct)).EnumerateArray().ToArray();
        if (values.Length != fields.Length) throw Invalid();
        for (var i = 0; i < fields.Length; i++)
        {
            if (values[i].ValueKind != JsonValueKind.String || values[i].GetString() is not { Length: > 0 } json)
                throw new MigrationFault("procurement_source_changed");
            writer.WritePropertyName(fields[i]);
            writer.WriteRawValue(json);
            if (writer.BytesCommitted + writer.BytesPending > ProcurementLegacyFormat.MaxBytes)
                throw new MigrationFault("procurement_snapshot_size_budget");
        }
    }

    private static long RequireInteger(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number)) return number;
        if (value.ValueKind == JsonValueKind.String && long.TryParse(value.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out number))
            return number;
        throw Invalid();
    }

    private static IdentityCoverage InspectIdentity(ProcurementLegacyFormat.Snapshot snapshot, IEnumerable<string> credentialKeys)
    {
        var document = snapshot.Entries.SingleOrDefault(row => row.Collection == "cfg" && row.Key == "staff");
        var staff = document is null ? [] : ProcurementLegacyFormat.Items(document.Body, "members");
        var keys = staff.Select(row => ProcurementLegacyFormat.Text(row, "key", 400)).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var usernames = staff.Select(row => ProcurementLegacyFormat.Text(row, "username", 120)).OfType<string>().ToArray();
        var verifiers = credentialKeys.ToHashSet(StringComparer.Ordinal);
        return new IdentityCoverage(staff.Length, keys.Count(verifiers.Contains), keys.Count(key => !verifiers.Contains(key)),
            verifiers.Count(key => !keys.Contains(key)), staff.Length - usernames.Length,
            usernames.GroupBy(name => name, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1).Sum(group => group.Count()),
            staff.Length - keys.Count);
    }

    private static bool IsDocumentPath(string field)
    {
        var slash = field.IndexOf('/');
        return slash is > 0 and <= 24 && field.Length - slash is > 1 and <= 401 &&
            field.Take(slash).All(char.IsAsciiLetterLower) && field.IndexOf('/', slash + 1) < 0 && !field.Any(char.IsControl);
    }

    private static bool IsVerifier(string field) => field.StartsWith("auth/", StringComparison.Ordinal);
    private static bool IsMedia(string field) => field.StartsWith("files/", StringComparison.Ordinal) ||
        field.StartsWith("photos/", StringComparison.Ordinal) || field.StartsWith("sigs/", StringComparison.Ordinal);
    private static string KnownCollection(string collection) => collection is
        "projects" or "proposals" or "evals" or "track" or "sigs" or "approvals" or "usage" or "stock" or "audit" or "photos" or
        "files" or "payments" or "payreqs" or "suppliers" or "ratings" or "codes" or "codereqs" or "dmreqs" or "quyuoc" or "cfg"
        ? collection : "other";
    private static MigrationFault Invalid() => new("procurement_source_inventory_invalid");
}
