using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Application;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Intech.IntegrationTests;

[Trait("Category", "Docker")]
public sealed class SalesWorkspaceTests(CoreFixture f) : IClassFixture<CoreFixture>, IAsyncLifetime
{
    private static int sequence = 100;
    private static readonly Guid Co = CoreBootstrap.CompanyId("ISV");
    private SalesDbContext Db() => new(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(f.Pg.GetConnectionString(), n => n.MigrationsHistoryTable("__SalesMigrationsHistory", "sales")).Options);
    public async Task InitializeAsync() { await using var db = Db(); await db.Database.MigrateAsync(); }
    public Task DisposeAsync() => Task.CompletedTask;
    private static CustomerInput Input(Guid owner) => SalesPlatformTests.CustomerInput(owner) with { TaxCode = Interlocked.Increment(ref sequence).ToString("D10", System.Globalization.CultureInfo.InvariantCulture) };
    [Fact]
    public async Task Lookup_uses_business_unit_scope_and_includes_eligible_company_wide_owners_and_directors()
    {
        var manager = await f.User("manager", Co);
        var eligible = await f.User(company: Co);
        var sibling = await f.User(company: Co);
        var wideOwner = await f.User(company: Co);
        var otherCompany = await f.User(company: CoreBootstrap.CompanyId("INSTI"));
        var unit = new BusinessUnit { CompanyId = Co, Code = "TEAM-A", Name = "Synthetic Unit A" };
        var siblingUnit = new BusinessUnit { CompanyId = Co, Code = "TEAM-B", Name = "Synthetic Unit B" };
        await using (var db = f.Db())
        {
            db.BusinessUnits.AddRange(unit, siblingUnit);
            var ids = new[] { manager.Id, eligible.Id, sibling.Id };
            foreach (var grant in await db.Memberships.Where(row => ids.Contains(row.UserId)).ToArrayAsync())
                grant.BusinessUnitId = grant.UserId == sibling.Id ? siblingUnit.Id : unit.Id;
            Assert.False(await db.Memberships.AnyAsync(row => row.UserId == f.Director));
            await db.SaveChangesAsync();
        }

        using var client = await f.Client(manager.Username, f.Initial);
        var lookup = await client.GetFromJsonAsync<JsonElement>("/api/sales/lookups");
        Assert.Equal(unit.Id, Assert.Single(lookup.GetProperty("units").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(0, lookup.GetProperty("currentUser").GetProperty("companyWideIds").GetArrayLength());
        var people = lookup.GetProperty("people").EnumerateArray().ToDictionary(row => row.GetProperty("id").GetGuid());
        Assert.Contains(manager.Id, people.Keys);
        Assert.Contains(eligible.Id, people.Keys);
        Assert.Contains(wideOwner.Id, people.Keys);
        Assert.Equal(JsonValueKind.Null, people[f.Director].GetProperty("businessUnitId").ValueKind);
        Assert.DoesNotContain(sibling.Id, people.Keys);
        Assert.DoesNotContain(otherCompany.Id, people.Keys);

        var input = Input(eligible.Id) with { BusinessUnitId = unit.Id };
        var response = await client.PostAsJsonAsync("/api/sales/customers", input);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var customer = (await response.Content.ReadFromJsonAsync<Customer>())!;
        var opportunity = SalesPlatformTests.OpportunityInput(customer, f.Director) with { BusinessUnitId = unit.Id };
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/sales/opportunities", opportunity)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/sales/customers", Input(sibling.Id) with { BusinessUnitId = unit.Id })).StatusCode);
        using var sale = await f.Client(eligible.Username, f.Initial);
        var handed = await sale.PostAsJsonAsync("/api/sales/customers", Input(wideOwner.Id) with { BusinessUnitId = unit.Id });
        Assert.Equal(HttpStatusCode.OK, handed.StatusCode);
        var given = (await handed.Content.ReadFromJsonAsync<Customer>())!;
        Assert.Equal(wideOwner.Id, given.OwnerId); Assert.Equal(eligible.Id, given.CreatedBy);
        // The creator still reads it, but only the owner may change it afterwards.
        Assert.Equal(HttpStatusCode.OK, (await sale.GetAsync("/api/sales/customers/" + given.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SalesPlatformTests.Command(sale, HttpMethod.Put, "/api/sales/customers/" + given.Id, Input(wideOwner.Id) with { BusinessUnitId = unit.Id, TaxCode = given.TaxCode }, given.Version)).StatusCode);
        foreach (var refused in new[] { sibling, otherCompany })
            Assert.Equal(HttpStatusCode.BadRequest, (await sale.PostAsJsonAsync("/api/sales/customers", Input(refused.Id) with { BusinessUnitId = unit.Id })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await sale.PostAsJsonAsync("/api/sales/customers", Input(sibling.Id) with { BusinessUnitId = siblingUnit.Id })).StatusCode);
    }

    [Fact]
    public async Task Historical_owner_names_are_visible_in_scope_without_becoming_assignable()
    {
        var owner = await f.User(active: false);
        var outsider = await f.User(company: CoreBootstrap.CompanyId("INSTI"), active: false);
        var unused = await f.User(active: false);
        var manager = await f.User("manager");
        await using var db = Db();
        db.Opportunities.AddRange(
            new Opportunity { LegacyId = "deals/synthetic-owned", Name = "Synthetic owned", CompanyId = Co, OwnerId = owner.Id },
            new Opportunity { LegacyId = "deals/synthetic-outside", Name = "Synthetic outside", CompanyId = CoreBootstrap.CompanyId("INSTI"), OwnerId = outsider.Id });
        await db.SaveChangesAsync();

        using var director = await f.Client("fixture-director", f.Changed);
        using var scoped = await f.Client(manager.Username, f.Initial);
        const string path = "/api/sales/lookups";
        var all = await director.GetFromJsonAsync<JsonElement>(path);
        var allowed = await scoped.GetFromJsonAsync<JsonElement>(path);
        var people = allowed.GetProperty("people").EnumerateArray();
        Assert.DoesNotContain(people, row => row.GetProperty("id").GetGuid() == owner.Id);
        var historical = Assert.Single(allowed.GetProperty("historicalPeople").EnumerateArray());
        Assert.Equal(owner.Id, historical.GetProperty("id").GetGuid());
        Assert.Equal(owner.DisplayName, historical.GetProperty("displayName").GetString());
        Assert.False(historical.TryGetProperty("username", out _));
        var allHistory = all.GetProperty("historicalPeople").EnumerateArray();
        Assert.Contains(allHistory, row => row.GetProperty("id").GetGuid() == outsider.Id);
        Assert.DoesNotContain(allHistory, row => row.GetProperty("id").GetGuid() == unused.Id);
        Assert.Equal(HttpStatusCode.BadRequest, (await scoped.PostAsJsonAsync("/api/sales/customers", Input(owner.Id))).StatusCode);
    }

    [Fact]
    public async Task Legacy_reconciliation_is_director_only_and_keeps_exact_values()
    {
        const string path = "/api/sales/legacy-reconciliation";
        using var anonymous = await f.Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(path)).StatusCode);
        using var director = await f.Client("fixture-director", f.Changed);
        var empty = await director.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal(0, empty.GetProperty("total").GetInt32());

        await using var db = Db();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE VIEW sales.legacy_reconciliation AS
            SELECT '00000000-0000-0000-0000-000000000001'::uuid AS id, 'opportunity'::text AS category,
                   'Synthetic reconciliation'::text AS name, 'ISV'::text AS company, ''::text AS owner_label,
                   ''::text AS customer_label, 'moi'::text AS stage, '9007199254740993.01'::text AS amount,
                   ARRAY['owner_unassigned_or_ambiguous']::text[] AS reasons,
                   jsonb_build_object('Note', 'Synthetic detail') AS details
            """);
        foreach (var role in new[] { "admin", "manager", "sale", "viewer" })
        {
            var user = await f.User(role);
            using var denied = await f.Client(user.Username, f.Initial);
            Assert.Equal(HttpStatusCode.Forbidden, (await denied.GetAsync(path)).StatusCode);
        }
        var page = await director.GetFromJsonAsync<JsonElement>(path);
        var entry = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal("9007199254740993.01", entry.GetProperty("amount").GetString());
        Assert.Equal("Synthetic detail", entry.GetProperty("details").GetProperty("Note").GetString());
        Assert.False(entry.GetProperty("imported").GetBoolean());
        db.Opportunities.Add(new Opportunity
        {
            Id = entry.GetProperty("id").GetGuid(), CompanyId = Co,
            LegacyId = "deals/synthetic-reconciled", Name = "Synthetic reconciliation"
        });
        await db.SaveChangesAsync();
        var moved = await director.GetFromJsonAsync<JsonElement>(path);
        Assert.True(Assert.Single(moved.GetProperty("items").EnumerateArray()).GetProperty("imported").GetBoolean());
        var beyond = await director.GetFromJsonAsync<JsonElement>(path + "?page=2");
        Assert.Equal(1, beyond.GetProperty("total").GetInt32());
        Assert.Empty(beyond.GetProperty("items").EnumerateArray());
        Assert.Equal(HttpStatusCode.BadRequest, (await director.GetAsync(path + "?size=101")).StatusCode);
    }

    [Fact]
    public async Task Reviewed_opportunity_with_missing_relations_appears_in_reports_with_company_scope()
    {
        await using var db = Db();
        var opportunity = new Opportunity
        {
            LegacyId = "deals/synthetic-reviewed", Name = "Synthetic reviewed opportunity",
            CompanyId = Co, Value = 125_000_001.23m, CreatedAt = new DateTimeOffset(2026, 11, 10, 1, 0, 0, TimeSpan.Zero)
        };
        db.Opportunities.Add(opportunity);
        await db.SaveChangesAsync();

        using var director = await f.Client("fixture-director", f.Changed);
        var listed = await director.GetFromJsonAsync<JsonElement>("/api/sales/opportunities?ownerId=" + Guid.Empty);
        var row = Assert.Single(listed.GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("ownerId").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("customerId").ValueKind);
        var dashboard = await director.GetAsync("/api/sales/dashboard?year=2026&month=12");
        dashboard.EnsureSuccessStatusCode();
        Assert.Equal(125_000_001.23m, (await dashboard.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("activePipeline").GetDecimal());
        var activity = await director.GetFromJsonAsync<JsonElement>("/api/sales/sales-activity");
        Assert.Contains(activity.EnumerateArray(), item => item.GetProperty("ownerId").GetGuid() == Guid.Empty && item.GetProperty("open").GetInt32() == 1);

        var otherSale = await f.User(company: CoreBootstrap.CompanyId("INSTI"));
        using var denied = await f.Client(otherSale.Username, f.Initial);
        Assert.Equal(HttpStatusCode.NotFound, (await denied.GetAsync("/api/sales/opportunities/" + opportunity.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await director.PostAsJsonAsync("/api/sales/customers", Input(otherSale.Id) with { OwnerId = null })).StatusCode);
    }

    [Theory][InlineData("director")][InlineData("admin")][InlineData("manager")][InlineData("sale")][InlineData("viewer")]
    public async Task Lookups_and_capabilities_use_server_scope_and_stable_owner_ID(string role)
    {
        var user = await f.User(role); var cross = await f.User(company: CoreBootstrap.CompanyId("INSTI")); using var c = await f.Client(user.Username, f.Initial);
        var lookup = await c.GetFromJsonAsync<JsonElement>("/api/sales/lookups"); Assert.Equal(role == "director" ? 2 : 1, lookup.GetProperty("companies").GetArrayLength());
        if (role != "director") Assert.DoesNotContain(lookup.GetProperty("people").EnumerateArray(), p => p.GetProperty("id").GetGuid() == cross.Id);
        var caps = await c.GetFromJsonAsync<JsonElement>("/api/sales/capabilities"); Assert.Equal(role != "viewer", caps.GetProperty("canCreate").GetBoolean()); Assert.Equal(role is "director" or "admin" or "manager", caps.GetProperty("canManageTargets").GetBoolean());
        Assert.False(lookup.ToString().Contains("password", StringComparison.OrdinalIgnoreCase)); Assert.False(lookup.ToString().Contains("username", StringComparison.OrdinalIgnoreCase));
        var owner = await f.User(); using var writer = await f.Client(owner.Username, f.Initial); var customer = (await (await writer.PostAsJsonAsync("/api/sales/customers", Input(owner.Id))).Content.ReadFromJsonAsync<Customer>())!;
        var d = (await (await writer.PostAsJsonAsync("/api/sales/opportunities", SalesPlatformTests.OpportunityInput(customer, owner.Id))).Content.ReadFromJsonAsync<Opportunity>())!;
        var resource = await c.GetFromJsonAsync<JsonElement>("/api/sales/capabilities?opportunityId=" + d.Id);
        Assert.Equal(role is "director" or "admin" or "manager", resource.GetProperty("canEdit").GetBoolean());
        if (role is "director" or "admin" or "manager") Assert.All(resource.GetProperty("transitions").EnumerateArray(), t => Assert.False(t.GetProperty("allowed").GetBoolean()));
        var storage = await c.GetFromJsonAsync<JsonElement>("/api/sales/storage-status"); Assert.False(storage.GetProperty("available").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/sales/actions?kind=all&page=1&size=2")).StatusCode);
    }
    [Fact]
    public async Task Sales_staff_can_assign_a_new_opportunity_to_a_colleague_only_inside_their_scope()
    {
        var user = await f.User(); var colleague = await f.User(); var viewer = await f.User("viewer");
        var outsider = await f.User(company: CoreBootstrap.CompanyId("INSTI")); var inactive = await f.User(active: false);
        using var c = await f.Client(user.Username, f.Initial); using var readOnly = await f.Client(viewer.Username, f.Initial);
        var customer = (await (await c.PostAsJsonAsync("/api/sales/customers", Input(user.Id))).Content.ReadFromJsonAsync<Customer>())!;
        const string path = "/api/sales/opportunities";
        var response = await c.PostAsJsonAsync(path, SalesPlatformTests.OpportunityInput(customer, colleague.Id));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<Opportunity>())!;
        Assert.Equal(colleague.Id, created.OwnerId); Assert.Equal(user.Id, created.CreatedBy);
        // The creator still reads it, but only the owner may change it afterwards.
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync(path + "/" + created.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SalesPlatformTests.Command(c, HttpMethod.Put, path + "/" + created.Id, SalesPlatformTests.OpportunityInput(customer, colleague.Id), created.Version)).StatusCode);
        foreach (var owner in new[] { outsider, inactive, viewer })
            Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync(path, SalesPlatformTests.OpportunityInput(customer, owner.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await readOnly.PostAsJsonAsync(path, SalesPlatformTests.OpportunityInput(customer, user.Id))).StatusCode);
    }

    [Fact]
    public async Task Exact_decimal_strings_are_accepted_and_roundtrip_without_number_conversion()
    {
        var user = await f.User(); using var c = await f.Client(user.Username, f.Initial); var customer = (await (await c.PostAsJsonAsync("/api/sales/customers", Input(user.Id))).Content.ReadFromJsonAsync<Customer>())!;
        var input = SalesPlatformTests.OpportunityInput(customer, user.Id); var json = JsonSerializer.SerializeToElement(input, new JsonSerializerOptions(JsonSerializerDefaults.Web)); var dict = json.EnumerateObject().ToDictionary(p => p.Name, p => (object)p.Value); dict["value"] = "9007199254740993.01";
        var r = await c.PostAsJsonAsync("/api/sales/opportunities", dict); Assert.Equal(HttpStatusCode.OK, r.StatusCode); var d = (await r.Content.ReadFromJsonAsync<Opportunity>())!; Assert.Equal(9007199254740993.01m, d.Value);
        dict["value"] = "0.001"; Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/sales/opportunities", dict)).StatusCode);
    }
    [Fact]
    public async Task Synthetic_transfer_previews_and_imports_atomically_without_duplicate_merges()
    {
        var admin = await f.User("admin"); var sale = await f.User(); using var c = await f.Client(admin.Username, f.Initial); using var denied = await f.Client(sale.Username, f.Initial);
        var body = new { synthetic = true, schemaVersion = 1, customers = new[] { Input(sale.Id), Input(sale.Id) } };
        Assert.Equal(HttpStatusCode.Forbidden, (await denied.PostAsJsonAsync("/api/sales/transfer/import", body)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/sales/transfer/preview", body)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/sales/transfer/import", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync("/api/sales/transfer/import", body)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/sales/transfer/preview", new { synthetic = false, schemaVersion = 1, customers = body.customers })).StatusCode);
        var exported = await c.GetFromJsonAsync<JsonElement>("/api/sales/transfer/customers?size=100"); Assert.Equal(2, exported.GetProperty("customers").EnumerateArray().Count(r => body.customers.Any(i => i.Name == r.GetProperty("name").GetString()))); Assert.False(exported.ToString().Contains("Hash", StringComparison.Ordinal));
    }
    [Fact]
    public async Task Assistant_is_fail_closed_and_fake_provider_is_test_only_with_quota_and_consent()
    {
        var user = await f.User(); using var c = await f.Client(user.Username, f.Initial);
        var body = new AssistantInput([new("user", "Synthetic message")], true);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await c.PostAsJsonAsync("/api/sales/assistant/chat", body)).StatusCode);
        var provider = new FakeAssistant(); await using var host = f.Factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => { s.RemoveAll<ISalesAssistantProvider>(); s.AddSingleton<ISalesAssistantProvider>(provider); }));
        using var enabled = host.CreateClient(); await CoreFixture.Csrf(enabled); Assert.Equal(HttpStatusCode.OK, (await enabled.PostAsJsonAsync("/api/auth/login", new { username = user.Username, password = f.Initial })).StatusCode); await CoreFixture.Csrf(enabled);
        Assert.Equal(HttpStatusCode.BadRequest, (await enabled.PostAsJsonAsync("/api/sales/assistant/chat", body with { Consent = false })).StatusCode);
        for (var i = 0; i < SalesAssistantLimits.Daily; i++) Assert.Equal(HttpStatusCode.OK, (await enabled.PostAsJsonAsync("/api/sales/assistant/chat", body)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await enabled.PostAsJsonAsync("/api/sales/assistant/chat", body)).StatusCode); Assert.Equal(SalesAssistantLimits.Daily, provider.Calls);
        await using var db = Db(); Assert.Equal(SalesAssistantLimits.Daily, (await db.AssistantUsage.SingleAsync(u => u.UserId == user.Id)).Calls); var auditDetails = await db.Set<AuditEvent>().Where(a => a.ActorId == user.Id).Select(a => a.Details).ToArrayAsync(); Assert.DoesNotContain(auditDetails, text => text.Contains("Synthetic message", StringComparison.Ordinal));
    }
    [Fact]
    public async Task Summary_consent_privacy_and_append_only_history_are_verified()
    {
        var user = await f.User(); var other = await f.User(); using var c = await f.Client(user.Username, f.Initial); using var isolated = await f.Client(other.Username, f.Initial);
        var input = new SummaryInput(Co, null, "Synthetic reviewed summary", false); Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/sales/assistant/summaries", input)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/sales/assistant/summaries", input with { Consent = true })).StatusCode);
        Assert.Equal(0, (await isolated.GetFromJsonAsync<Page<CareSummary>>("/api/sales/assistant/summaries"))!.Total);
        var admin = await f.User("admin"); using var scoped = await f.Client(admin.Username, f.Initial); Assert.Equal(1, (await scoped.GetFromJsonAsync<Page<CareSummary>>("/api/sales/assistant/summaries"))!.Total);
        await using var db = Db(); await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync("UPDATE sales.care_summaries SET \"Text\"='blocked'"));
    }
    [Fact]
    public async Task Snapshot_exports_only_scoped_parents_and_children_without_credentials_or_object_keys()
    {
        var owner = await f.User(); var cross = await f.User(company: CoreBootstrap.CompanyId("INSTI")); var admin = await f.User("admin");
        using var sale = await f.Client(owner.Username, f.Initial); using var other = await f.Client(cross.Username, f.Initial); using var c = await f.Client(admin.Username, f.Initial);
        var customer = (await (await sale.PostAsJsonAsync("/api/sales/customers", Input(owner.Id))).Content.ReadFromJsonAsync<Customer>())!;
        var foreignInput = Input(cross.Id) with { CompanyId = CoreBootstrap.CompanyId("INSTI") };
        var foreign = (await (await other.PostAsJsonAsync("/api/sales/customers", foreignInput)).Content.ReadFromJsonAsync<Customer>())!;
        var d = (await (await sale.PostAsJsonAsync("/api/sales/opportunities", SalesPlatformTests.OpportunityInput(customer, owner.Id))).Content.ReadFromJsonAsync<Opportunity>())!;
        var result = await c.GetFromJsonAsync<JsonElement>("/api/sales/transfer/snapshot?resource=customers&size=50");
        Assert.Contains(result.GetProperty("customers").EnumerateArray(), row => row.GetProperty("id").GetGuid() == customer.Id);
        Assert.DoesNotContain(result.GetProperty("customers").EnumerateArray(), row => row.GetProperty("id").GetGuid() == foreign.Id);
        var opportunities = await c.GetFromJsonAsync<JsonElement>("/api/sales/transfer/snapshot?resource=opportunities&size=50");
        Assert.Contains(opportunities.GetProperty("intakes").EnumerateArray(), row => row.GetProperty("opportunityId").GetGuid() == d.Id);
        Assert.Contains(opportunities.GetProperty("history").EnumerateArray(), row => row.GetProperty("opportunityId").ValueKind != JsonValueKind.Null && row.GetProperty("opportunityId").GetGuid() == d.Id);
        Assert.False(opportunities.ToString().Contains("password", StringComparison.OrdinalIgnoreCase)); Assert.False(opportunities.ToString().Contains("objectKey", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(HttpStatusCode.Forbidden, (await sale.GetAsync("/api/sales/transfer/snapshot")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/sales/transfer/snapshot?size=51")).StatusCode);
    }

    [Fact]
    public async Task Catalog_regions_and_trends_respect_company_and_owner_with_bounded_windows()
    {
        var user = await f.User(); var cross = await f.User(company: CoreBootstrap.CompanyId("INSTI")); using var c = await f.Client(user.Username, f.Initial); using var other = await f.Client(cross.Username, f.Initial);
        await c.PostAsJsonAsync("/api/sales/customers", Input(user.Id) with { Region = "Synthetic scoped region" });
        await other.PostAsJsonAsync("/api/sales/customers", Input(cross.Id) with { CompanyId = CoreBootstrap.CompanyId("INSTI"), Region = "Synthetic foreign region" });
        var catalogs = await c.GetFromJsonAsync<JsonElement>("/api/sales/catalogs"); Assert.Contains(catalogs.GetProperty("regions").EnumerateArray(), r => r.GetString() == "Synthetic scoped region"); Assert.DoesNotContain(catalogs.GetProperty("regions").EnumerateArray(), r => r.GetString() == "Synthetic foreign region");
        var today = SalesRules.VietnamDate(DateTimeOffset.UtcNow);
        foreach (var months in new[] { 6, 12, 24 }) Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/api/sales/trends?year={today.Year}&month={today.Month}&months={months}&ownerId={cross.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/sales/trends?year=2026&month=12&months=25")).StatusCode);
    }
    private sealed class FakeAssistant : ISalesAssistantProvider { public bool Available => true; public int Calls { get; private set; } public Task<string> Reply(AssistantMessage[] messages, CancellationToken ct) { Calls++; return Task.FromResult("Isolated test reply"); } }
}
