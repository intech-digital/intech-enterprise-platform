using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Intech.DataMigration;

public static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--procurement-migrate")
            return ProcurementMigrationCli.Run(Console.In, Console.Out).GetAwaiter().GetResult();
        if (args.Length == 3 && args[0] is "--procurement-source-capture" or "--procurement-source-reconcile")
            return ProcurementSourceSnapshot.Run(args, Console.In, Console.Out).GetAwaiter().GetResult();
        if (args.Length == 4 && args[0] == "--procurement-identity-capture")
            return ProcurementSourceSnapshot.Run(args, Console.In, Console.Out).GetAwaiter().GetResult();
        if ((args.Length == 3 && args[0] is "--procurement-uat-preview" or "--procurement-uat-import" or "--procurement-uat-identity-import" or "--procurement-uat-recover-norms") ||
            (args.Length == 6 && args[0] is "--procurement-uat-package" or "--procurement-uat-identity-package"))
            return ProcurementUatImportCli.Run(args).GetAwaiter().GetResult();
        if (args.Length == 3 && args[0] is "--procurement-legacy-preview" or "--procurement-legacy-apply")
            return ProcurementLegacyCli.Run(args, Console.In, Console.Out).GetAwaiter().GetResult();
        if ((args.Length == 3 && args[0] == "--procurement-legacy-backup") || (args.Length == 4 && args[0] == "--procurement-legacy-restore"))
            return ProcurementLegacyCli.Run(args, Console.In, Console.Out).GetAwaiter().GetResult();
        if (args.Length == 2 && args[0] == "--packaging") return PackagingCli.Run(args[1]).GetAwaiter().GetResult();
        if (args.Length == 2 && args[0] == "--deploy-migrate") return DeploymentCli.Run(args[1]).GetAwaiter().GetResult();
        if (args.Length > 0 && args[0] == "--legacy-access") return LegacyAccessCli.Run(args, Console.Out).GetAwaiter().GetResult();
        if (args.Length > 0 && args[0] == "--phase08") return Phase08Cli.Run(args).GetAwaiter().GetResult();
        if (args.Length > 0 && args[0] == "--phase081") return Phase081Cli.Run(args).GetAwaiter().GetResult();
        try
        {
            if (args.Length == 2 && args[0] is "--prepare-demo" or "--prepare-procurement-demo")
            { DemoSetup.Prepare(args[1], includeProcurement: args[0] == "--prepare-procurement-demo").GetAwaiter().GetResult(); return 0; }
            if (args.Length == 5 && args[0] == "--sales-input" && args[2] == "--output" && args[4] == "--dry-run")
            {
                var batch = SalesImport.Map(File.ReadAllBytes(Path.GetFullPath(args[1])));
                using var reportFile = new FileStream(Path.GetFullPath(args[3]), FileMode.CreateNew, FileAccess.Write);
                JsonSerializer.Serialize(reportFile, batch.Report(), new JsonSerializerOptions { WriteIndented = true });
                Console.WriteLine(JsonSerializer.Serialize(new { Valid = batch.Issues.Count == 0, Customers = batch.Customers.Count, Opportunities = batch.Opportunities.Count, Users = batch.Users.Count, DryRun = true })); return batch.Issues.Count == 0 ? 0 : 1;
            }
            if (args.Length == 6 && args[0] == "--sales-input" && args[2] == "--owned-test-config" && args[4] == "--output")
            {
                // Explicit offline CLI only; a private configuration file keeps credentials out of command lines.
                var salesBytes = File.ReadAllBytes(Path.GetFullPath(args[1]));
                using var config = JsonDocument.Parse(File.ReadAllBytes(Path.GetFullPath(args[3])));
                using var reportFile = new FileStream(Path.GetFullPath(args[5]), FileMode.CreateNew, FileAccess.Write);
                var salesReport = SalesImport.Import(salesBytes, config.RootElement.GetProperty("connectionString").GetString()!).GetAwaiter().GetResult();
                JsonSerializer.Serialize(reportFile, salesReport, new JsonSerializerOptions { WriteIndented = true });
                Console.WriteLine(JsonSerializer.Serialize(new { salesReport.Valid, salesReport.AlreadyImported, salesReport.Customers, salesReport.Opportunities, salesReport.Users })); return salesReport.Valid ? 0 : 1;
            }
            if (args.Length != 5 || args[0] != "--input" || args[2] != "--output" || args[4] != "--dry-run")
            { Console.Error.WriteLine("Usage: --input synthetic.json --output new-report.json --dry-run"); return 2; }
            var input = Path.GetFullPath(args[1]);
            var output = Path.GetFullPath(args[3]);
            if (string.Equals(input, output, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException();
            var bytes = File.ReadAllBytes(input);
            if (bytes.Length > 20 * 1024 * 1024) throw new ArgumentException();
            var report = SnapshotValidator.Validate(bytes);
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            using var stream = new FileStream(output, FileMode.CreateNew, FileAccess.Write);
            JsonSerializer.Serialize(stream, report, new JsonSerializerOptions { WriteIndented = true });
            Console.WriteLine(JsonSerializer.Serialize(new { report.Valid, report.Customers, report.Opportunities, report.Users, Issues = report.Issues.Count, DryRun = true }));
            return report.Valid ? 0 : 1;
        }
        catch { Console.Error.WriteLine("Migration input/output failed validation; no import performed."); return 2; }
    }
}

public sealed record Mapping(string SourcePath, Guid TargetId, string Sha256);
public sealed record Reconciliation(bool Valid, string SourceSha256, int SchemaVersion, bool DryRun,
    int Customers, int Opportunities, int Users, List<string> Issues, List<Mapping> Mappings,
    List<IdentityMapping> IdentityMappings, List<Mapping> OrganizationMappings);
public sealed record IdentityMapping(Guid Id, string LegacyKey, bool Active, string Role, Guid? CompanyId, Guid? BusinessUnitId);

public static class SnapshotValidator
{
    public static Guid StableId(string sourcePath)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("intech-synthetic-v1\n" + sourcePath));
        // UUID-shaped deterministic ID; namespace/version contract is fixed by this tool version.
        hash[6] = (byte)((hash[6] & 0x0f) | 0x50);
        hash[8] = (byte)((hash[8] & 0x3f) | 0x80);
        return Guid.ParseExact(Convert.ToHexString(hash.AsSpan(0, 16)), "N");
    }

    public static Reconciliation Validate(byte[] bytes)
    {
        using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 64 });
        var root = json.RootElement;
        var issues = new List<string>();
        var maps = new List<Mapping>();
        var identityMaps = new List<IdentityMapping>(); var orgMaps = new List<Mapping>();
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("synthetic", out var synthetic) || synthetic.ValueKind != JsonValueKind.True
            || !root.TryGetProperty("schemaVersion", out var version) || !version.TryGetInt32(out var v) || v != 1
            || !root.TryGetProperty("docs", out var docs) || docs.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("Only versioned synthetic fixtures are supported.");
        foreach (var p in root.EnumerateObject())
            if (p.Name is not ("synthetic" or "schemaVersion" or "docs")) issues.Add("unknown_root_key");
        var customers = new HashSet<string>(StringComparer.Ordinal);
        var users = new HashSet<string>(StringComparer.Ordinal);
        var usernames = new HashSet<string>(StringComparer.Ordinal); var names = new HashSet<string>(StringComparer.Ordinal);
        var units = new HashSet<string>(StringComparer.Ordinal);
        foreach (var code in new[] { "ISV", "INSTI" }) orgMaps.Add(new Mapping("companies/" + code, LegacyCompanyId(code), Hash(code)));
        if (docs.TryGetProperty("cfg/units", out var org) && org.TryGetProperty("list", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var entry in list.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object || !HasText(entry, "code")) { issues.Add("invalid_organization"); continue; }
                var code = entry.GetProperty("code").GetString()!;
                var line = entry.TryGetProperty("line", out var ln) ? ln.GetString() ?? "" : ""; var loc = entry.TryGetProperty("loc", out var lc) ? lc.GetString() ?? "" : "";
                if (code is not ("ISV" or "INSTI")) issues.Add("unknown_company_mapping");
                if (line.Length > 0 || loc.Length > 0) { var key = code + "|" + line + "|" + loc; if (!units.Add(key)) issues.Add("duplicate_organization_unit"); orgMaps.Add(new Mapping("units/" + key, StableId("units/" + key), Hash(entry.GetRawText()))); }
            }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var deals = new List<JsonElement>();
        var configs = new[] { "cfg/staff", "cfg/units", "cfg/app", "cfg/targets", "cfg/mail", "cfg/careDone" };
        foreach (var property in docs.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            var p = property.Name; var data = property.Value;
            if (!seen.Add(p)) issues.Add("duplicate_document_key");
            if (data.ValueKind != JsonValueKind.Object) { issues.Add("invalid_document"); continue; }
            if (HasSensitiveKey(data)) issues.Add("forbidden_credential_field");
            if (p.StartsWith("customers/", StringComparison.Ordinal) && ValidSuffix(p))
            {
                customers.Add(p[10..]);
                if (!HasText(data, "name") || !HasText(data, "unit")) issues.Add("invalid_customer");
            }
            else if (p.StartsWith("deals/", StringComparison.Ordinal) && ValidSuffix(p))
            {
                deals.Add(data);
                if (!HasText(data, "name") || !HasText(data, "cid") || !HasText(data, "stage")) issues.Add("invalid_opportunity");
                else if (!new[] { "moi", "khao_sat", "bao_gia", "cham_soc", "thuong_thao", "ket_thuc", "trung", "mat", "khong_cs" }.Contains(data.GetProperty("stage").GetString())) issues.Add("invalid_stage");
                if (data.TryGetProperty("value", out var money) && (money.ValueKind != JsonValueKind.Number || !money.TryGetDecimal(out var amount) || amount < 0)) issues.Add("invalid_money");
            }
            else if (!configs.Contains(p)) issues.Add("unknown_document_key");
            if (p == "cfg/staff")
            {
                if (!data.TryGetProperty("members", out var members) || members.ValueKind != JsonValueKind.Array) issues.Add("invalid_staff");
                else foreach (var m in members.EnumerateArray())
                {
                    if (m.ValueKind != JsonValueKind.Object || !HasText(m, "key") || !HasText(m, "username") || !HasText(m, "role")) { issues.Add("invalid_user"); continue; }
                    if (!users.Add(m.GetProperty("key").GetString()!)) issues.Add("duplicate_user_key");
                    if (!usernames.Add(m.GetProperty("username").GetString()!.Trim().ToUpperInvariant())) issues.Add("duplicate_normalized_username");
                    if (!System.Text.RegularExpressions.Regex.IsMatch(m.GetProperty("username").GetString()!.Trim(), "^[a-zA-Z0-9_.-]{3,80}$")) issues.Add("unsupported_username_policy");
                    if (!HasText(m, "name") || !names.Add(m.GetProperty("name").GetString()!)) issues.Add("ambiguous_display_name");
                    if (!new[] { "director", "admin", "manager", "sale", "viewer" }.Contains(m.GetProperty("role").GetString())) issues.Add("invalid_role");
                    var role = m.GetProperty("role").GetString()!; var co = m.TryGetProperty("co", out var company) && company.ValueKind == JsonValueKind.String ? company.GetString() : null;
                    var bu = m.TryGetProperty("bu", out var unit) && unit.ValueKind == JsonValueKind.String ? unit.GetString() : null;
                    if (co == "BGD" && role != "director") issues.Add("bgd_policy_unresolved");
                    else if (co is not ("ISV" or "INSTI") && !(co == "BGD" && role == "director")) issues.Add("missing_company_scope");
                    if (!string.IsNullOrEmpty(bu) && (!units.Contains(bu) || !bu.StartsWith(co + "|", StringComparison.Ordinal))) issues.Add("invalid_unit_company_relationship");
                    var active = !m.TryGetProperty("active", out var ac) || ac.ValueKind != JsonValueKind.False;
                    identityMaps.Add(new IdentityMapping(StableId("users/" + m.GetProperty("key").GetString()), m.GetProperty("key").GetString()!, active, role, co is "ISV" or "INSTI" ? LegacyCompanyId(co) : null, string.IsNullOrEmpty(bu) ? null : StableId("units/" + bu)));
                    maps.Add(new Mapping("users/" + m.GetProperty("key").GetString(), StableId("users/" + m.GetProperty("key").GetString()), Hash(m.GetRawText())));
                }
            }
            maps.Add(new Mapping(p, StableId(p), Hash(data.GetRawText())));
        }
        foreach (var deal in deals)
            if (!HasText(deal, "cid") || !customers.Contains(deal.GetProperty("cid").GetString()!)) issues.Add("missing_customer_reference");
        if (customers.Count != 24 || deals.Count != 45 || users.Count != 12) issues.Add("baseline_count_mismatch");
        return new Reconciliation(issues.Count == 0, Convert.ToHexStringLower(SHA256.HashData(bytes)), 1, true, customers.Count, deals.Count, users.Count, issues, maps, identityMaps, orgMaps);
    }
    private static bool ValidSuffix(string path) => System.Text.RegularExpressions.Regex.IsMatch(path, "^[a-z]+/[A-Za-z0-9_.:@+~-]{1,120}$");
    // Explicit company mapping matches Core bootstrap without introducing DB drivers into this offline CLI.
    private static Guid LegacyCompanyId(string code) => Guid.Parse(code == "ISV" ? "10000000-0000-0000-0000-000000000001" : "10000000-0000-0000-0000-000000000002");
    private static bool HasText(JsonElement item, string key) => item.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString());
    private static string Hash(string data) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(data)));
    private static bool HasSensitiveKey(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
            return element.EnumerateObject().Any(p => new[] { "password", "token", "secret", "enc", "auth_secret", "pw", "mailcred" }.Contains(p.Name.ToLowerInvariant()) || HasSensitiveKey(p.Value));
        return element.ValueKind == JsonValueKind.Array && element.EnumerateArray().Any(HasSensitiveKey);
    }
}
