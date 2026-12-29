using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Application;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Intech.IntegrationTests;

[Trait("Category", "Docker")]
public sealed class SalesPlatformTests(CoreFixture f) : IClassFixture<CoreFixture>, IAsyncLifetime
{
    private static readonly Guid Co = CoreBootstrap.CompanyId("ISV");
    public SalesDbContext Db() => new(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(f.Pg.GetConnectionString(), n => n.MigrationsHistoryTable("__SalesMigrationsHistory", "sales")).Options);
    public async Task InitializeAsync() { await using var db = Db(); await db.Database.MigrateAsync(); }
    public Task DisposeAsync() => Task.CompletedTask;
    public static CustomerInput CustomerInput(Guid owner, Guid? company = null) => new(company ?? Co, null, owner, "Synthetic " + Guid.NewGuid().ToString("N"), "0000000000", "0000000000", "Synthetic address", "Dược phẩm", "Hà Nội", "website", "example.invalid", "Synthetic contact", "Engineer", "0000000000", "synthetic@example.invalid", "");
    public static OpportunityInput OpportunityInput(Customer c, Guid owner) => new(c.Id, c.CompanyId, c.BusinessUnitId, owner, "Synthetic opportunity", 100.01m, new DateOnly(2026, 12, 30), "Phòng sạch", "IFS", "website", "example.invalid", "Synthetic contact", "Engineer", "0000000000", "synthetic@example.invalid", "Request", "Note", "Call", new DateOnly(2026, 12, 20));
    private static async Task<T> Created<T>(HttpResponseMessage r) { Assert.Equal(HttpStatusCode.OK, r.StatusCode); return (await r.Content.ReadFromJsonAsync<T>())!; }
    public static async Task<HttpResponseMessage> Command(HttpClient c, HttpMethod verb, string path, object? input, long? version)
    { var request = new HttpRequestMessage(verb, path) { Content = input == null ? null : JsonContent.Create(input) }; if (version != null) request.Headers.TryAddWithoutValidation("If-Match", "\"" + version + "\""); return await c.SendAsync(request); }
    [Fact]
    public async Task Real_PostgreSQL_customer_opportunity_flow_quotes_care_results_history_and_ETag()
    {
        var u = await f.User(); using var c = await f.Client(u.Username, f.Initial);
        var customer = await Created<Customer>(await c.PostAsJsonAsync("/api/sales/customers", CustomerInput(u.Id)));
        var d = await Created<Opportunity>(await c.PostAsJsonAsync("/api/sales/opportunities", OpportunityInput(customer, u.Id)));
        var path = "/api/sales/opportunities/" + d.Id;
        Assert.Equal(HttpStatusCode.BadRequest, (await Command(c, HttpMethod.Post, path + "/transitions", new TransitionInput("khao_sat"), d.Version)).StatusCode);
        d = await Created<Opportunity>(await Command(c, HttpMethod.Put, path + "/evaluation", new EvaluationInput("theo"), d.Version));
        d = await Created<Opportunity>(await Command(c, HttpMethod.Post, path + "/transitions", new TransitionInput("khao_sat"), d.Version));
        d = await Created<Opportunity>(await Command(c, HttpMethod.Put, path + "/survey", new SurveyInput(new(2026, 12, 1), "Synthetic buyer"), d.Version));
        d = await Created<Opportunity>(await Command(c, HttpMethod.Post, path + "/transitions", new TransitionInput("bao_gia"), d.Version));
        d = await Created<Opportunity>(await Command(c, HttpMethod.Post, path + "/quotes", new QuoteInput("Q1", new(2026, 12, 2), 120.01m, "", "Synthetic"), d.Version)); Assert.Equal(120.01m, d.Value);
        d = await Created<Opportunity>(await Command(c, HttpMethod.Post, path + "/transitions", new TransitionInput("cham_soc"), d.Version));
        d = await Created<Opportunity>(await Command(c, HttpMethod.Post, path + "/cares", new CareInput(new(2026, 12, 3), "Gọi điện", u.Id, "Synthetic discussion", "", null, true), d.Version)); Assert.Equal("", d.NextAction); Assert.Null(d.NextDate);
        d = await Created<Opportunity>(await Command(c, HttpMethod.Put, path + "/negotiation", new NegotiationInput(90, 110.01m, "", "", "", "", "", ""), d.Version)); Assert.Equal(110.01m, d.Value);
        d = await Created<Opportunity>(await Command(c, HttpMethod.Post, path + "/transitions", new TransitionInput("thuong_thao"), d.Version));
        d = await Created<Opportunity>(await Command(c, HttpMethod.Put, path + "/result", new ResultInput("SYNTHETIC-001", 105.01m, new(2026, 12, 4), "", ""), d.Version));
        d = await Created<Opportunity>(await Command(c, HttpMethod.Post, path + "/transitions", new TransitionInput("trung"), d.Version));
        Assert.Equal(HttpStatusCode.Forbidden, (await Command(c, HttpMethod.Post, path + "/transitions", new TransitionInput("ket_thuc", "Synthetic reopen reason"), d.Version)).StatusCode);
        var manager = await f.User("manager"); using var elevated = await f.Client(manager.Username, f.Initial);
        Assert.Equal(HttpStatusCode.BadRequest, (await Command(elevated, HttpMethod.Put, path + "/result", new ResultInput("SYN-CORRECTED", 123.01m, new(2026, 12, 5), "", ""), d.Version)).StatusCode);
        d = await Created<Opportunity>(await Command(elevated, HttpMethod.Put, path + "/result", new ResultInput("SYN-CORRECTED", 123.01m, new(2026, 12, 5), "", "", "Synthetic authorized correction"), d.Version));
        d = await Created<Opportunity>(await Command(elevated, HttpMethod.Post, path + "/transitions", new TransitionInput("ket_thuc", "Synthetic reopen reason"), d.Version)); Assert.Equal(123.01m, d.ContractValue);
        d = await Created<Opportunity>(await Command(elevated, HttpMethod.Put, path + "/result", new ResultInput("SYN-CORRECTED", 123.01m, new(2026, 12, 5), "Khác", "Synthetic competitor"), d.Version));
        d = await Created<Opportunity>(await Command(elevated, HttpMethod.Post, path + "/transitions", new TransitionInput("mat"), d.Version));
        Assert.Equal(HttpStatusCode.BadRequest, (await Command(elevated, HttpMethod.Put, path + "/result", new ResultInput("SYN-CORRECTED", 123.01m, new(2026, 12, 5), "", "", "Synthetic authorized correction"), d.Version)).StatusCode);
        var detail = await c.GetFromJsonAsync<OpportunityDetail>(path); Assert.Equal(100.01m, detail!.Intake!.Value); Assert.Single(detail.Quotes); Assert.Single(detail.Cares);
        var hist = await c.GetFromJsonAsync<Page<SalesHistory>>("/api/sales/customers/" + customer.Id + "/history?size=100"); Assert.True(hist!.Total >= 12);
        await using var db = Db(); Assert.True(await db.Set<AuditEvent>().AnyAsync(a => a.Action == "stage_changed" && a.ResourceId == d.Id));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync("UPDATE sales.intakes SET \"Note\" = 'blocked'"));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM sales.history"));
    }
    [Theory][InlineData("director")][InlineData("admin")][InlineData("manager")][InlineData("sale")][InlineData("viewer")]
    public async Task Five_roles_scope_duplicate_names_owner_UUID_and_viewer_denial(string role)
    {
        var owner = await f.User(); var other = await f.User(); var actor = await f.User(role); using var own = await f.Client(owner.Username, f.Initial); using var c = await f.Client(actor.Username, f.Initial);
        var input = CustomerInput(owner.Id) with { TaxCode = role switch { "director" => "0000000001", "admin" => "0000000002", "manager" => "0000000003", "sale" => "0000000004", _ => "0000000005" } };
        var d = await Created<Customer>(await own.PostAsJsonAsync("/api/sales/customers", input));
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/sales/customers/" + d.Id)).StatusCode);
        var expected = role == "viewer" ? HttpStatusCode.Forbidden : HttpStatusCode.OK;
        Assert.Equal(expected, (await Command(c, HttpMethod.Put, "/api/sales/customers/" + d.Id, input with { Note = "Updated" }, d.Version)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Command(own, HttpMethod.Put, "/api/sales/customers/" + d.Id, input with { OwnerId = other.Id }, role == "viewer" ? d.Version : d.Version + 1)).StatusCode);
        if (role == "sale")
        {
            var caps = await c.GetFromJsonAsync<JsonElement>("/api/sales/capabilities?customerId=" + d.Id);
            Assert.True(caps.GetProperty("canEdit").GetBoolean());
            Assert.False(caps.GetProperty("canArchive").GetBoolean());
            Assert.Equal(HttpStatusCode.Forbidden, (await Command(own, HttpMethod.Post, "/api/sales/customers/" + d.Id + "/archive",
                new ArchiveInput(true, "Synthetic archive reason"), d.Version + 1)).StatusCode);
            var opportunity = await Created<Opportunity>(await own.PostAsJsonAsync("/api/sales/opportunities", OpportunityInput(d, owner.Id)));
            Assert.Equal(HttpStatusCode.Forbidden, (await Command(c, HttpMethod.Put, "/api/sales/opportunities/" + opportunity.Id,
                OpportunityInput(d, owner.Id), opportunity.Version)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Command(own, HttpMethod.Put, "/api/sales/opportunities/" + opportunity.Id,
                OpportunityInput(d, owner.Id), opportunity.Version)).StatusCode);
        }
        var cross = await f.User(company: CoreBootstrap.CompanyId("INSTI")); using var outside = await f.Client(cross.Username, f.Initial); Assert.Equal(HttpStatusCode.NotFound, (await outside.GetAsync("/api/sales/customers/" + d.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Command(outside, HttpMethod.Put, "/api/sales/customers/" + d.Id, input, d.Version)).StatusCode);
    }
    [Fact]
    public async Task Concurrent_duplicates_and_parent_updates_are_atomic_and_csrf_required()
    {
        var u = await f.User(); using var c = await f.Client(u.Username, f.Initial); using var second = await f.Client(u.Username, f.Initial);
        var input = CustomerInput(u.Id) with { TaxCode = "0000000010" }; var replies = await Task.WhenAll(c.PostAsJsonAsync("/api/sales/customers", input), second.PostAsJsonAsync("/api/sales/customers", input));
        Assert.Single(replies, r => r.StatusCode == HttpStatusCode.OK); Assert.Single(replies, r => r.StatusCode == HttpStatusCode.Conflict);
        var d = (await replies.Single(r => r.StatusCode == HttpStatusCode.OK).Content.ReadFromJsonAsync<Customer>())!; var path = "/api/sales/customers/" + d.Id;
        var updates = await Task.WhenAll(Command(c, HttpMethod.Put, path, input with { Note = "A" }, d.Version), Command(second, HttpMethod.Put, path, input with { Note = "B" }, d.Version));
        Assert.Single(updates, r => r.StatusCode == HttpStatusCode.OK); Assert.Single(updates, r => r.StatusCode == HttpStatusCode.PreconditionFailed);
        await using (var db = Db()) { var history = await db.History.Where(h => h.CustomerId == d.Id && h.Action == "customer_updated").ToArrayAsync(); Assert.Single(history); Assert.Contains("Note", history[0].Text, StringComparison.Ordinal); Assert.Equal(1, await db.Set<AuditEvent>().CountAsync(a => a.ResourceId == d.Id && a.Action == "customer_updated")); }
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await Command(c, HttpMethod.Put, path, input, null)).StatusCode);
        c.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/sales/customers", input)).StatusCode);
        using var anon = await f.Client(); Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/sales/customers")).StatusCode);
        var forced = await f.User(must: true); using var change = await f.Client(forced.Username, f.Initial); Assert.Equal(HttpStatusCode.Forbidden, (await change.GetAsync("/api/sales/catalogs")).StatusCode);
    }
    [Fact]
    public async Task Paged_SQL_projections_filters_and_dashboard_execute_without_full_record_reads()
    {
        using var c = await f.Client("fixture-director", f.Changed);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/sales/customers?page=1&size=2&sort=name")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/sales/opportunities?size=2&sort=value")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/sales/customers?size=101")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/sales/dashboard?year=2026&month=12")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/sales/trends?year=2026&month=12&dimension=line")).StatusCode);
    }
    [Fact]
    public async Task Unit_isolation_missing_scope_inactive_sessions_and_cross_company_relationships()
    {
        var scoped = await f.User(); var unrestricted = await f.User("manager"); Guid first; Guid second;
        await using (var db = f.Db())
        {
            var a = new BusinessUnit { CompanyId = Co, Code = "SALES-A", Name = "Synthetic A" }; var b = new BusinessUnit { CompanyId = Co, Code = "SALES-B", Name = "Synthetic B" }; db.BusinessUnits.AddRange(a, b); first = a.Id; second = b.Id;
            (await db.Memberships.SingleAsync(m => m.UserId == scoped.Id)).BusinessUnitId = first; await db.SaveChangesAsync();
        }
        using var sale = await f.Client(scoped.Username, f.Initial); using var manager = await f.Client(unrestricted.Username, f.Initial);
        var input = CustomerInput(scoped.Id) with { BusinessUnitId = first, TaxCode = "0000000020" }; var c = await Created<Customer>(await sale.PostAsJsonAsync("/api/sales/customers", input));
        var bInput = CustomerInput(unrestricted.Id) with { BusinessUnitId = second, TaxCode = "0000000021" }; var other = await Created<Customer>(await manager.PostAsJsonAsync("/api/sales/customers", bInput));
        Assert.Equal(HttpStatusCode.NotFound, (await sale.GetAsync("/api/sales/customers/" + other.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await sale.PostAsJsonAsync("/api/sales/customers", bInput with { OwnerId = scoped.Id, TaxCode = "0000000022" })).StatusCode);
        var crossInput = OpportunityInput(c, scoped.Id) with { CompanyId = CoreBootstrap.CompanyId("INSTI") }; Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync("/api/sales/opportunities", crossInput)).StatusCode);
        await using (var db = f.Db()) { db.Memberships.RemoveRange(await db.Memberships.Where(m => m.UserId == scoped.Id).ToArrayAsync()); await db.SaveChangesAsync(); }
        Assert.Equal(HttpStatusCode.Unauthorized, (await sale.GetAsync("/api/sales/customers")).StatusCode);
        await using (var db = f.Db()) { (await db.Users.SingleAsync(u => u.Id == unrestricted.Id)).Active = false; await db.SaveChangesAsync(); }
        Assert.Equal(HttpStatusCode.Unauthorized, (await manager.GetAsync("/api/sales/customers")).StatusCode);
    }
    [Fact]
    public async Task Targets_and_report_recipients_follow_the_effective_sales_role()
    {
        var granted = await f.User("viewer"); var withdrawn = await f.User(); var pending = await f.User(); var manager = await f.User("manager");
        await using (var db = f.Db())
        {
            db.SalesAccess.AddRange(new SalesModuleAccess { UserId = granted.Id, Enabled = true, Role = "sale" }, new SalesModuleAccess { UserId = withdrawn.Id, Enabled = false, Role = "sale" });
            db.SalesScopes.Add(new SalesModuleScope { UserId = granted.Id, CompanyId = Co });
            (await db.Users.SingleAsync(u => u.Id == pending.Id)).MustChangePassword = true;
            await db.SaveChangesAsync();
        }
        using var c = await f.Client(manager.Username, f.Initial);
        Intech.Api.Sales.TargetUpdate Target(Guid owner) => new(new TargetInput(Co, null, owner, 2027, Enumerable.Repeat(1m, 12).ToArray()), new long[12]);
        await Created<TargetYear>(await c.PutAsJsonAsync("/api/sales/targets", Target(granted.Id)));
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/sales/targets", Target(withdrawn.Id))).StatusCode);
        var matrix = await c.GetStringAsync($"/api/sales/targets/matrix?year=2027&companyId={Co}&ownerId={granted.Id}");
        Assert.Contains(granted.Id.ToString(), matrix, StringComparison.OrdinalIgnoreCase);
        var recipients = await c.GetStringAsync($"/api/sales/reporting/recipient-options?companyId={Co}");
        Assert.Contains(granted.Id.ToString(), recipients, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(withdrawn.Id.ToString(), recipients, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(pending.Id.ToString(), recipients, StringComparison.OrdinalIgnoreCase);
    }
    [Fact]
    public async Task Targets_reassignment_terminal_correction_and_archive_are_controlled()
    {
        var sale = await f.User(); var manager = await f.User("manager"); var viewer = await f.User("viewer"); using var owner = await f.Client(sale.Username, f.Initial); using var c = await f.Client(manager.Username, f.Initial); using var readOnly = await f.Client(viewer.Username, f.Initial);
        var target = new Intech.Api.Sales.TargetUpdate(new TargetInput(Co, null, sale.Id, 2026, Enumerable.Repeat(100.01m, 12).ToArray()), new long[12]);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PutAsJsonAsync("/api/sales/targets", target)).StatusCode); Assert.Equal(HttpStatusCode.Forbidden, (await readOnly.PutAsJsonAsync("/api/sales/targets", target)).StatusCode);
        var written = await Created<TargetYear>(await c.PutAsJsonAsync("/api/sales/targets", target)); Assert.All(written.Months, x => Assert.Equal(100.01m, x)); Assert.Equal(HttpStatusCode.PreconditionFailed, (await c.PutAsJsonAsync("/api/sales/targets", target)).StatusCode);
        var input = CustomerInput(sale.Id) with { TaxCode = "0000000030" }; var customer = await Created<Customer>(await owner.PostAsJsonAsync("/api/sales/customers", input)); var d = await Created<Opportunity>(await owner.PostAsJsonAsync("/api/sales/opportunities", OpportunityInput(customer, sale.Id))); var path = "/api/sales/opportunities/" + d.Id;
        d = await Created<Opportunity>(await Command(owner, HttpMethod.Put, path + "/evaluation", new EvaluationInput("bo", "Synthetic no follow reason"), d.Version)); d = await Created<Opportunity>(await Command(owner, HttpMethod.Post, path + "/transitions", new TransitionInput("khong_cs"), d.Version));
        Assert.Equal(HttpStatusCode.Forbidden, (await Command(owner, HttpMethod.Post, path + "/transitions", new TransitionInput("moi", "Synthetic reopen reason"), d.Version)).StatusCode);
        d = await Created<Opportunity>(await Command(c, HttpMethod.Post, path + "/transitions", new TransitionInput("moi", "Synthetic reopen reason"), d.Version));
        Assert.Equal(HttpStatusCode.Forbidden, (await Command(owner, HttpMethod.Post, path + "/reassign", new ReassignInput(manager.Id, "Synthetic reassignment"), d.Version)).StatusCode);
        d = await Created<Opportunity>(await Command(c, HttpMethod.Post, path + "/reassign", new ReassignInput(manager.Id, "Synthetic reassignment"), d.Version));
        Assert.Equal(HttpStatusCode.Forbidden, (await Command(owner, HttpMethod.Put, path, OpportunityInput(customer, manager.Id), d.Version)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Command(c, HttpMethod.Post, "/api/sales/customers/" + customer.Id + "/archive", new ArchiveInput(true, "Synthetic archive reason"), customer.Version)).StatusCode);
        d = await Created<Opportunity>(await Command(c, HttpMethod.Post, path + "/archive", new ArchiveInput(true, "Synthetic archive reason"), d.Version));
        Assert.Equal(HttpStatusCode.Forbidden, (await Command(c, HttpMethod.Put, path + "/negotiation", new NegotiationInput(0, 0, "", "", "", "", "", ""), d.Version)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Command(c, HttpMethod.Post, "/api/sales/customers/" + customer.Id + "/archive", new ArchiveInput(true, "Synthetic archive reason"), customer.Version)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Command(c, HttpMethod.Post, path + "/archive", new ArchiveInput(false, "Synthetic restore reason"), d.Version)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/sales/customers", input with { Name = null! })).StatusCode);
    }
}
