using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Intech.DataMigration;
using Xunit;
using static Intech.DataMigration.AccessInventory;

namespace Intech.UnitTests;

public sealed class LegacyAccessPlanTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid Alpha = Guid.NewGuid(), Beta = Guid.NewGuid(), New = Guid.NewGuid();
    private static readonly string[] Reads = ["project.read", "proposal.read", "norm.read", "catalog.read"];
    private static readonly string[] Buyer = [.. Reads, "price.read", "supplier.write", "norm.price", "evaluation.write", "tracking.write",
        "attachment.write", "delivery.confirm", "handover.write", "catalog.request"];

    [Fact]
    public void Each_account_gets_one_of_the_six_results()
    {
        var staff = new object[]
        {
            new { key = "match", username = "match", role = "buyer", co = "ISV", projects = new[] { "a" } },
            new { key = "missing", username = "missing", role = "buyer", co = "ISV", projects = new[] { "a" } },
            new { key = "excess", username = "excess", role = "design", co = "ISV", projects = new[] { "a" } },
            new { key = "scope", username = "scope", role = "design", co = "ISV", projects = new[] { "a", "b" } },
            new { key = "conflict", username = "conflict", role = "design", co = "ISV", projects = new[] { "a" } },
            new { key = "unknown", username = "unknown", role = "design", co = "ISV", projects = new[] { "a" } },
        };
        string[] design = [.. Reads, "proposal.write", "catalog.request", "norm.write"];
        var report = Compare(staff, null,
            Account("match", Rights((Alpha, Buyer))),
            Account("missing", Rights((Alpha, Buyer.Except(["handover.write"]).ToArray()))),
            Account("excess", Rights((Alpha, [.. design, "price.read"]))),
            Account("scope", Rights((Alpha, design))),
            Account("conflict", Rights((Alpha, design))) with { LegacyKey = "someone-else" });

        Assert.Equal(AccessClass.MATCH, Result("match").Class);
        Assert.Empty(Result("match").Findings);
        Assert.Equal((AccessClass.MISSING_PERMISSION, "handover.write"), (Result("missing").Class, Result("missing").Findings.Single().Permission));
        Assert.Equal((AccessClass.EXCESS_PERMISSION, "price.read"), (Result("excess").Class, Result("excess").Findings.Single().Permission));
        Assert.Equal(AccessClass.SCOPE_MISMATCH, Result("scope").Class);
        Assert.All(Result("scope").Findings, finding => Assert.Equal([Beta], finding.Grant!));
        Assert.Equal(AccessClass.IDENTITY_CONFLICT, Result("conflict").Class);
        Assert.Equal(AccessClass.UNRESOLVED_MAPPING, Result("unknown").Class);
        Assert.True(report.DryRun);
        Assert.Equal("REFERENCE_ONLY", report.Status);

        LegacyAccessPlan.Account Result(string key) => report.Accounts.Single(row => row.LegacyKey == key);
    }

    [Fact]
    public void Board_members_need_every_project_but_only_the_rights_of_their_role()
    {
        string[] rights = [.. Reads, "proposal.write", "catalog.request", "norm.write", "project.access.manage", "contract.read"];
        var staff = new object[] { new { key = "board", username = "board", role = "design", co = "BGD" } };
        var enumerated = Compare(staff, null, Account("board", Rights((Alpha, rights), (Beta, rights)))).Accounts.Single();
        Assert.All(enumerated.Findings, row => Assert.Equal((AccessClass.SCOPE_MISMATCH, "new_projects_not_covered"), (row.Class, row.Code)));
        Assert.Equal(AccessClass.MATCH, Compare(staff, null, Account("board", new(rights, []))).Accounts.Single().Class);
    }

    [Fact]
    public void Role_overrides_inherited_roles_and_project_price_lists_are_applied()
    {
        var staff = new object[]
        {
            new { key = "override", username = "override", role = "design", co = "ISV", projects = new[] { "a" }, priceProjects = new[] { "a" }, signProjects = new[] { "a" } },
            new { key = "custom", username = "custom", role = "nguoi-moi", co = "ISV", projects = new[] { "a" } },
            new { key = "orphan", username = "orphan", role = "khong-ro", co = "ISV", projects = new[] { "a" } },
        };
        string[] design = [.. Reads, "proposal.write", "catalog.request"];
        var report = Compare(staff, new { roles = new { design = new { dmPropose = false } } },
            Account("override", Rights((Alpha, [.. design, "price.read"]))), Account("custom", Rights((Alpha, design))), Account("orphan", Rights((Alpha, design))));
        var changed = report.Accounts.Single(row => row.LegacyKey == "override");
        Assert.Equal(AccessClass.MATCH, changed.Class);
        Assert.Contains("signing_list_needs_step_review:1", changed.Notes);
        Assert.Equal(AccessClass.MATCH, report.Accounts.Single(row => row.LegacyKey == "custom").Class);
        Assert.Equal(AccessClass.UNRESOLVED_MAPPING, report.Accounts.Single(row => row.LegacyKey == "orphan").Class);
    }

    [Fact]
    public void Inactive_accounts_are_reported_and_never_proposed_for_activation()
    {
        var staff = new object[] { new { key = "match", username = "match", role = "buyer", co = "ISV", projects = new[] { "a" } } };
        var row = Compare(staff, null, Account("match", Rights((Alpha, Buyer))) with { Active = false }).Accounts.Single();
        Assert.Equal(AccessClass.MATCH, row.Class);
        Assert.Contains("erp_inactive_needs_owner_decision", row.Notes);
    }

    [Fact]
    public void Sales_role_and_scope_are_compared_through_the_linked_login()
    {
        var staff = JsonSerializer.SerializeToElement(new { members = new object[]
        {
            new { key = "s1", username = "seller", role = "sale", co = "ISV" },
            new { key = "s2", username = "lead", role = "manager", co = "ISV", bu = "ISV|HVAC|HN" },
            new { key = "s3", username = "root", role = "admin", co = "ISV" },
            new { key = "s4", username = "promoted", role = "sale", co = "ISV" },
        } });
        var linked = Account("erp-name", null) with { Aliases = [new("sales", "SELLER")], Sales = new("sale", false, ["ISV"]) };
        var report = LegacyAccessPlan.Compare(null, staff, Now, new(Now, [linked,
            Account("lead", null) with { LegacyKey = null, Sales = new("manager", false, ["ISV"]) },
            Account("root", null) with { LegacyKey = null, Sales = new("admin", true, []) },
            Account("promoted", null) with { LegacyKey = null, Sales = new("manager", false, ["ISV"]) }], []), Now);
        Assert.Equal([("lead", AccessClass.SCOPE_MISMATCH), ("promoted", AccessClass.EXCESS_PERMISSION), ("root", AccessClass.MATCH), ("seller", AccessClass.MATCH)],
            report.Accounts.Select(row => (row.Username, row.Class)));
        Assert.Equal("linked_login", report.Accounts.Single(row => row.Username == "seller").Evidence);
    }

    private static LegacyAccessPlan.Report Compare(object[] staff, object? permissions, params ErpAccount[] accounts)
    {
        var docs = new Dictionary<string, object>
        {
            ["cfg/staff"] = new { members = staff },
            ["cfg/org"] = new { roles = new Dictionary<string, object> { ["nguoi-moi"] = new { label = "Vai trò mới", @base = "design" } } },
            ["projects/a"] = new { name = "A", code = "ISV.A", co = "ISV" }, ["projects/b"] = new { name = "B", code = "IST.B" },
        };
        if (permissions is not null) docs["cfg/perms"] = permissions;
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new { app = "kiem-soat-mua-hang", version = 1, exportedAt = Now, docs });
        return LegacyAccessPlan.Compare(bytes, null, null, new(Now, accounts,
            [new(Alpha, "ISV", Reference("projects/a")), new(Beta, "INSTI", Reference("projects/b")), new(New, "ISV", null)]), Now);
    }

    private static ErpAccount Account(string key, ProcurementRights? rights) => new(Guid.NewGuid(), key, key, true, false, [], null, rights);
    private static ProcurementRights Rights(params (Guid Project, string[] Actions)[] rows) => new([], rows.ToDictionary(row => row.Project, row => row.Actions));
    private static string Reference(string path) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(path)));
}
