using System.Text.Json;
using Intech.Procurement.Domain;
using static Intech.DataMigration.ProcurementLegacyFormat;

namespace Intech.DataMigration;

public enum AccessClass { MATCH, MISSING_PERMISSION, EXCESS_PERMISSION, SCOPE_MISMATCH, IDENTITY_CONFLICT, UNRESOLVED_MAPPING }

public sealed record AccessInventory(DateTimeOffset AsOf, AccessInventory.ErpAccount[] Accounts, AccessInventory.ErpProject[] Projects)
{
    public sealed record ErpProject(Guid Id, string Company, string? LegacyReference);
    public sealed record ErpAlias(string Source, string Username);
    public sealed record SalesRights(string Role, bool AllCompanies, string[] Scopes);
    /// <summary>Configured rights, whether or not the account can sign in right now.</summary>
    public sealed record ProcurementRights(string[] Everywhere, Dictionary<Guid, string[]> Projects);
    public sealed record ErpAccount(Guid Id, string Username, string? LegacyKey, bool Active, bool FullAuthority,
        ErpAlias[] Aliases, SalesRights? Sales, ProcurementRights? Procurement);
}

/// <summary>
/// Compares the rights of each Legacy account with its ERP account. It only reads and never proposes
/// activating an account, changing a password or writing back to Legacy.
/// </summary>
public static class LegacyAccessPlan
{
    public sealed record Finding(AccessClass Class, string Code, string? Permission = null, int Expected = 0, int Actual = 0,
        Guid[]? Grant = null, Guid[]? Review = null);
    public sealed record Account(string Module, string LegacyKey, string Username, Guid? ErpUserId, string Evidence,
        bool LegacyActive, bool? ErpActive, AccessClass Class, Finding[] Findings, string[] Notes);
    public sealed record Report(string Status, bool DryRun, DateTimeOffset InventoryAsOf, DateTimeOffset? ProcurementAsOf, DateTimeOffset? SalesAsOf,
        Dictionary<string, Dictionary<string, int>> Summary, Account[] Accounts, Guid[] ErpOnly);

    private static readonly string[] Baseline = Keys(ProcurementAction.ProjectRead, ProcurementAction.ProposalRead,
        ProcurementAction.NormRead, ProcurementAction.CatalogRead);
    // Legacy permission names are the ones in the PERMS table of the Legacy application.
    private static readonly Dictionary<string, string[]> Actions = new(StringComparer.Ordinal)
    {
        ["manageStaff"] = Keys(ProcurementAction.ProjectAccessManage), ["assignProj"] = Keys(ProcurementAction.ProjectAccessManage),
        ["importTH"] = Keys(ProcurementAction.NormWrite), ["dmPropose"] = Keys(ProcurementAction.NormWrite),
        ["importDX"] = Keys(ProcurementAction.ProposalWrite), ["propose"] = Keys(ProcurementAction.ProposalWrite),
        ["assign"] = Keys(ProcurementAction.ProposalAssign), ["dxRevoke"] = Keys(ProcurementAction.ProposalArchive),
        ["pdg"] = Keys(ProcurementAction.EvaluationWrite), ["pdgApprove"] = Keys(ProcurementAction.EvaluationApprove),
        ["delPdg"] = Keys(ProcurementAction.EvaluationArchive), ["order"] = Keys(ProcurementAction.TrackingWrite),
        ["docQuote"] = Keys(ProcurementAction.AttachmentWrite), ["deliver"] = Keys(ProcurementAction.DeliveryConfirm),
        ["docHandover"] = Keys(ProcurementAction.HandoverWrite), ["viewPrice"] = Keys(ProcurementAction.PriceRead),
        ["siteUse"] = Keys(ProcurementAction.InventoryWrite), ["audit"] = Keys(ProcurementAction.InspectionWrite),
        ["auditApprove"] = Keys(ProcurementAction.InspectionApprove), ["supplier"] = Keys(ProcurementAction.SupplierWrite),
        ["payment"] = Keys(ProcurementAction.PaymentRead, ProcurementAction.PaymentWrite, ProcurementAction.PaymentPost),
        ["newCode"] = Keys(ProcurementAction.CatalogRequest), ["codeLib"] = Keys(ProcurementAction.CatalogMaintain),
        ["quyUoc"] = Keys(ProcurementAction.CatalogMaintain), ["dmPrice"] = Keys(ProcurementAction.NormPrice),
        ["signCHT"] = Keys(ProcurementAction.ProposalSignSiteLead),
    };
    private static readonly string[] Unmapped = ["manageOrg", "stockFlag", "staleAlert", "priceHist", "dmEditCode"];
    private static readonly string ContractValue = Keys(ProcurementAction.ContractValueRead)[0];
    private static readonly string PriceRead = Keys(ProcurementAction.PriceRead)[0];
    private static readonly HashSet<string> Compared = [.. Baseline, .. Actions.Values.SelectMany(row => row), ContractValue];

    private static readonly string[] Lead = ["signCHT", "importDX", "siteUse", "stockFlag", "propose", "audit", "staleAlert", "newCode", "dmPropose"];
    private static readonly string[] Technician = ["deliver", "siteUse", "propose", "staleAlert", "newCode"];
    private static readonly string[] Buyer = ["dmEditCode", "viewPrice", "priceHist", "supplier", "dmPrice", "pdg", "order", "docQuote", "deliver", "docHandover", "newCode"];
    private static readonly Dictionary<string, HashSet<string>> Defaults = new(StringComparer.Ordinal)
    {
        ["admin"] = [.. Actions.Keys, .. Unmapped.Except(["manageOrg"]), "viewAll"],
        ["build"] = [.. Lead], ["maintLead"] = [.. Lead], ["testLead"] = [.. Lead],
        ["design"] = ["importDX", "stockFlag", "propose", "newCode", "dmPropose"],
        ["buyer"] = [.. Buyer], ["buyerLead"] = [.. Buyer, "viewAll", "assign", "pdgApprove", "payment", "staleAlert"],
        ["supervisor"] = ["deliver", "docHandover", "siteUse", "propose", "audit", "staleAlert", "newCode", "dmPropose"],
        ["maintTech"] = [.. Technician], ["testTech"] = [.. Technician],
    };

    public static Report Compare(byte[]? procurement, JsonElement? salesStaff, DateTimeOffset? salesAsOf, AccessInventory erp, DateTimeOffset now)
    {
        var accounts = new List<Account>();
        DateTimeOffset? procurementAsOf = null;
        if (procurement is not null)
        {
            var snapshot = Read(procurement);
            procurementAsOf = snapshot.ExportedAt;
            accounts.AddRange(Procurement(snapshot, erp));
        }
        if (salesStaff is { } staff) accounts.AddRange(Sales(staff, erp));

        // One ERP account may serve a person in both modules, never two people of the same module.
        accounts = accounts.GroupBy(row => (row.Module, row.ErpUserId)).SelectMany(group => group.Key.ErpUserId is null || group.Count() == 1 ? group
            : group.Select(row => row with { Class = AccessClass.IDENTITY_CONFLICT,
                Findings = [new(AccessClass.IDENTITY_CONFLICT, "erp_account_shared"), .. row.Findings] })).ToList();
        var used = accounts.Where(row => row.ErpUserId.HasValue).Select(row => row.ErpUserId!.Value).ToHashSet();
        var summary = accounts.GroupBy(row => row.Module).ToDictionary(group => group.Key,
            group => Enum.GetValues<AccessClass>().ToDictionary(item => item.ToString(), item => group.Count(row => row.Class == item)));
        DateTimeOffset?[] sources = [erp.AsOf, procurementAsOf, salesAsOf];
        var current = procurement is not null && salesStaff is not null && sources.All(at => at is { } time && now - time <= TimeSpan.FromHours(24));
        return new(current ? "CURRENT" : "REFERENCE_ONLY", true, erp.AsOf, procurementAsOf, salesAsOf, summary,
            accounts.OrderBy(row => row.Module, StringComparer.Ordinal).ThenBy(row => row.Username, StringComparer.Ordinal).ToArray(),
            erp.Accounts.Where(row => !used.Contains(row.Id)).Select(row => row.Id).ToArray());
    }

    private static IEnumerable<Account> Procurement(Snapshot snapshot, AccessInventory erp)
    {
        JsonElement Config(string key) => snapshot.Entries.SingleOrDefault(row => row.Collection == "cfg" && row.Key == key)?.Body ?? default;
        var staff = Items(Config("staff"), "members");
        var overrides = Field(Config("perms"), "roles");
        var customRoles = Field(Config("org"), "roles");
        var companies = Field(Config("org"), "companies") is { ValueKind: JsonValueKind.Object } added
            ? added.EnumerateObject().Select(row => row.Name).Where(name => name != "BGD").ToHashSet(StringComparer.Ordinal) : [];
        var linked = erp.Projects.Where(row => row.LegacyReference is not null).ToLookup(row => row.LegacyReference!, StringComparer.Ordinal);
        var projects = snapshot.Entries.Where(row => row.Collection == "projects")
            .Select(row => (row.Key, Company: CompanyOf(row.Body, companies), Erp: linked[Reference(row)].Take(2).ToArray())).ToArray();
        var actors = erp.Accounts.ToDictionary(row => row.Id);

        bool? Permission(string role, string key)
        {
            if (Defaults.TryGetValue(role, out var defaults)) return Boolean(Field(overrides, role), key) ?? Scoped(role, key) ?? defaults.Contains(key);
            var parent = Text(Field(customRoles, role), "base", 64);
            return Boolean(Field(overrides, role), key) ?? Scoped(role, key)
                ?? (parent is not null && Defaults.ContainsKey(parent) ? Permission(parent, key) : null);
        }
        // "own" limited a buyer to assigned records. The approved rule opens every record of a granted project.
        bool? Scoped(string role, string key) => Text(Field(overrides, role), key, 8) == "own" ? true : null;

        foreach (var member in staff)
        {
            var (match, evidence) = Match(member, "procurement", staff, erp);
            var findings = new List<Finding>();
            var notes = new List<string>();
            var role = Text(member, "role", 64) switch { "tech" => "build", "viewer" => "supervisor", var value => value ?? "" };
            var employers = Items(member, "cos").Select(row => Text(row, 64)).OfType<string>().ToArray();
            if (employers.Length == 0 && Text(member, "co", 64) is { } primary) employers = [primary];
            var board = Boolean(member, "owner") == true || employers.Contains("BGD", StringComparer.Ordinal);
            var director = role == "director" || Boolean(member, "owner") == true;
            if (match is null) findings.Add(Identity(evidence));
            else if (!director && Permission(role, "viewAll") is null) findings.Add(new(AccessClass.UNRESOLVED_MAPPING, "legacy_role_unknown"));
            else
            {
                var account = actors[match.Value];
                bool Has(string key) => director || Permission(role, key) == true;
                var own = Strings(member, "projects");
                var signs = Field(member, "signProjects").ValueKind == JsonValueKind.Array ? Strings(member, "signProjects") : null;
                var prices = Field(member, "priceProjects").ValueKind == JsonValueKind.Array ? Strings(member, "priceProjects") : null;
                var everywhere = director || board;
                var rights = Actions.Where(row => Has(row.Key)).SelectMany(row => row.Value).ToHashSet(StringComparer.Ordinal);
                if (board) rights.UnionWith(Actions["manageStaff"]);
                if (director || board || role == "admin") rights.Add(ContractValue);
                rights.UnionWith(Baseline);
                var expected = new Dictionary<string, HashSet<Guid>>(StringComparer.Ordinal);
                var unlinked = 0;
                foreach (var project in projects)
                {
                    var sees = everywhere || own.Contains(project.Key)
                        || (employers.Length == 0 || employers.Contains(project.Company, StringComparer.Ordinal)) && Has("viewAll");
                    if (!sees) continue;
                    if (project.Erp.Length != 1) { unlinked++; continue; }
                    foreach (var right in prices?.Contains(project.Key) == true ? rights.Append(PriceRead) : rights)
                    {
                        if (!expected.TryGetValue(right, out var set)) expected[right] = set = [];
                        set.Add(project.Erp[0].Id);
                    }
                }
                if (unlinked > 0) findings.Add(new(AccessClass.UNRESOLVED_MAPPING, "legacy_project_not_linked", Expected: unlinked));
                findings.AddRange(Differences(expected, everywhere ? rights : [], account, erp.Projects));
                if (signs is not null) notes.Add("signing_list_needs_step_review:" + signs.Count);
                notes.AddRange(Unmapped.Where(Has).Select(key => "legacy_flag_without_project_right:" + key));
            }
            yield return Row("procurement", member, match is { } id ? actors[id] : null, evidence, findings, notes);
        }
    }

    private static IEnumerable<Finding> Differences(Dictionary<string, HashSet<Guid>> expected, HashSet<string> everywhere,
        AccessInventory.ErpAccount account, AccessInventory.ErpProject[] projects)
    {
        var all = projects.Select(row => row.Id).ToArray();
        var broad = account.Procurement?.Everywhere.ToHashSet(StringComparer.Ordinal) ?? [];
        foreach (var right in Compared.Order(StringComparer.Ordinal))
        {
            var want = expected.GetValueOrDefault(right) ?? [];
            var have = account.FullAuthority || broad.Contains(right) ? all.ToHashSet()
                : account.Procurement?.Projects.Where(row => row.Value.Contains(right, StringComparer.Ordinal)).Select(row => row.Key).ToHashSet() ?? [];
            // Projects created in the ERP have no Legacy counterpart, so holding rights there is not a deviation.
            var known = projects.Where(row => row.LegacyReference is not null).Select(row => row.Id).ToHashSet();
            var missing = want.Except(have).ToArray();
            var extra = have.Where(id => known.Contains(id) && !want.Contains(id)).ToArray();
            if (missing.Length > 0 || extra.Length > 0)
            {
                var kind = have.Count == 0 ? AccessClass.MISSING_PERMISSION : want.Count == 0 ? AccessClass.EXCESS_PERMISSION : AccessClass.SCOPE_MISMATCH;
                yield return new(kind, "project_right", right, want.Count, have.Count, missing, extra);
            }
            else if (everywhere.Contains(right) && !account.FullAuthority && !broad.Contains(right))
                yield return new(AccessClass.SCOPE_MISMATCH, "new_projects_not_covered", right, want.Count, have.Count);
        }
    }

    private static readonly string[] SalesRoles = ["viewer", "sale", "manager", "admin", "director"];

    private static IEnumerable<Account> Sales(JsonElement document, AccessInventory erp)
    {
        var staff = Items(document, "members");
        var actors = erp.Accounts.ToDictionary(row => row.Id);
        foreach (var member in staff)
        {
            var (match, evidence) = Match(member, "sales", staff, erp);
            var findings = new List<Finding>();
            var role = Text(member, "role", 64) ?? "";
            var company = Text(member, "co", 64);
            var everywhere = role is "director" or "admin" || company == "BGD";
            if (match is null) findings.Add(Identity(evidence));
            else if (!SalesRoles.Contains(role) || !everywhere && company is null) findings.Add(new(AccessClass.UNRESOLVED_MAPPING, "legacy_role_or_company_unknown"));
            else if (actors[match.Value] is var account && account.Sales is null && !account.FullAuthority)
                findings.Add(new(AccessClass.MISSING_PERMISSION, "sales_module"));
            else
            {
                var actual = account.FullAuthority ? "director" : account.Sales!.Role;
                var difference = Array.IndexOf(SalesRoles, actual) - Array.IndexOf(SalesRoles, role);
                if (difference != 0) findings.Add(new(difference < 0 ? AccessClass.MISSING_PERMISSION : AccessClass.EXCESS_PERMISSION, "sales_role", role + ">" + actual));
                var broad = account.FullAuthority || account.Sales!.AllCompanies;
                var unit = Text(member, "bu", 160);
                var scopes = broad ? [] : account.Sales!.Scopes;
                if (everywhere != broad || !everywhere && !scopes.SequenceEqual([unit ?? company!], StringComparer.Ordinal))
                    findings.Add(new(AccessClass.SCOPE_MISMATCH, "sales_scope", everywhere ? "*" : unit ?? company));
            }
            yield return Row("sales", member, match is { } id ? actors[id] : null, evidence, findings, []);
        }
    }

    private static (Guid? User, string Evidence) Match(JsonElement member, string source, JsonElement[] staff, AccessInventory erp)
    {
        var key = Text(member, "key", 400);
        var username = Text(member, "username", 120)?.ToUpperInvariant();
        if (key is null || username is null) return (null, "legacy_identity_incomplete");
        if (staff.Count(row => Text(row, "key", 400) == key || Text(row, "username", 120)?.ToUpperInvariant() == username) > 1) return (null, "legacy_identity_duplicated");
        var linked = erp.Accounts.Where(row => row.Aliases.Any(alias => alias.Source == source && alias.Username == username)).ToArray();
        if (linked.Length == 1) return (linked[0].Id, "linked_login");
        if (linked.Length > 1) return (null, "several_linked_accounts");
        var candidates = erp.Accounts.Where(row => row.LegacyKey == key || row.Username.ToUpperInvariant() == username).ToArray();
        if (candidates.Length == 0) return (null, "erp_account_not_found");
        if (candidates.Length > 1) return (null, "several_candidate_accounts");
        // The same username alone does not prove that two accounts belong to one person.
        if (candidates[0].LegacyKey is { } other && other != key) return (null, "username_belongs_to_other_identity");
        return (candidates[0].Id, candidates[0].LegacyKey == key ? "legacy_key" : "username_only");
    }

    private static Finding Identity(string evidence) => new(evidence is "erp_account_not_found" or "legacy_identity_incomplete"
        ? AccessClass.UNRESOLVED_MAPPING : AccessClass.IDENTITY_CONFLICT, evidence);

    private static Account Row(string module, JsonElement member, AccessInventory.ErpAccount? account, string evidence, List<Finding> findings, List<string> notes)
    {
        var legacyActive = Boolean(member, "active") != false && Boolean(member, "disabled") != true;
        if (account is not null && legacyActive != account.Active) notes.Add(legacyActive ? "erp_inactive_needs_owner_decision" : "legacy_inactive_erp_active_needs_review");
        if (evidence == "username_only") notes.Add("identity_needs_owner_confirmation");
        AccessClass[] order = [AccessClass.IDENTITY_CONFLICT, AccessClass.UNRESOLVED_MAPPING, AccessClass.MISSING_PERMISSION,
            AccessClass.SCOPE_MISMATCH, AccessClass.EXCESS_PERMISSION];
        var primary = order.Cast<AccessClass?>().FirstOrDefault(item => findings.Any(row => row.Class == item)) ?? AccessClass.MATCH;
        return new(module, Text(member, "key", 400) ?? "", Text(member, "username", 120) ?? "", account?.Id, evidence, legacyActive, account?.Active,
            primary, findings.ToArray(), notes.ToArray());
    }

    // Same order as the Legacy screen: the stored company, then the code prefix.
    private static string CompanyOf(JsonElement project, HashSet<string> added)
    {
        if (Text(project, "co", 64) is { } stored && (stored is "ISV" or "INSTI" || added.Contains(stored))) return stored;
        var code = Text(project, "code", 200)?.ToUpperInvariant() ?? "";
        return added.FirstOrDefault(name => code.StartsWith(name.ToUpperInvariant() + ".", StringComparison.Ordinal))
            ?? (code.StartsWith("IST.", StringComparison.Ordinal) ? "INSTI" : code.StartsWith("ISV.", StringComparison.Ordinal) ? "ISV" : "");
    }

    private static HashSet<string> Strings(JsonElement row, string name) => Items(row, name).Select(item => Text(item, 400)).OfType<string>().ToHashSet(StringComparer.Ordinal);
    private static string[] Keys(params ProcurementAction[] actions) => actions.Select(action => ProcurementPermissions.Catalog.Single(row => row.Action == action).Key).ToArray();
}
