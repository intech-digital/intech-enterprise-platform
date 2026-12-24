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
public sealed class SalesDraftTests(CoreFixture f) : IClassFixture<CoreFixture>, IAsyncLifetime
{
    private static int sequence=9000;
    private static CustomerInput Customer(Guid owner)=>SalesPlatformTests.CustomerInput(owner) with{TaxCode=Interlocked.Increment(ref sequence).ToString("D10",System.Globalization.CultureInfo.InvariantCulture)};
    private SalesDbContext Db() => new(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(f.Pg.GetConnectionString(), n => n.MigrationsHistoryTable("__SalesMigrationsHistory", "sales")).Options);
    public async Task InitializeAsync(){await using var db=Db();await db.Database.MigrateAsync();}
    public Task DisposeAsync()=>Task.CompletedTask;
    private static DraftInput Partial(string name="Synthetic partial") => new(null,null,new(){{"name",name}});
    internal static DraftInput Full(OpportunityInput input) => new(input.CompanyId,input.BusinessUnitId,JsonSerializer.SerializeToElement(input,new JsonSerializerOptions(JsonSerializerDefaults.Web)).EnumerateObject().Where(p=>p.Name!="draftId").ToDictionary(p=>p.Name,p=>p.Value.ValueKind==JsonValueKind.Null?"":p.Value.ToString()));
    [Fact]
    public async Task Customer_form_drafts_resume_privately_and_create_one_customer_on_concurrent_promotion()
    {
        const string path = "/api/sales/customer-drafts";
        var owner = await f.User();
        var other = await f.User("admin");
        using var client = await f.Client(owner.Username, f.Initial);
        using var otherClient = await f.Client(other.Username, f.Initial);
        var customer = Customer(owner.Id);
        var partial = new DraftInput(customer.CompanyId, null,
            new() { ["companyId"] = customer.CompanyId.ToString(), ["name"] = customer.Name }, Guid.NewGuid());
        var response = await client.PostAsJsonAsync(path, partial);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var draft = (await response.Content.ReadFromJsonAsync<SalesFormDraftView>())!;
        Assert.Equal(draft.Id, (await client.GetFromJsonAsync<SalesFormDraftView>(path + "/latest"))!.Id);
        Assert.Equal(draft.Id, (await (await client.PostAsJsonAsync(path, partial)).Content.ReadFromJsonAsync<SalesFormDraftView>())!.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync(path + "/" + draft.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await otherClient.GetAsync(path + "/latest")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SalesPlatformTests.Command(client, HttpMethod.Post,
            path + "/" + draft.Id + "/promote", new { }, draft.Version)).StatusCode);
        await using var db = Db();
        Assert.False(await db.Customers.AnyAsync(row => row.TaxCode == customer.TaxCode));

        var fields = JsonSerializer.SerializeToElement(customer, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            .EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind == JsonValueKind.Null ? "" : p.Value.ToString());
        var full = new DraftInput(customer.CompanyId, customer.BusinessUnitId, fields);
        var update = await SalesPlatformTests.Command(client, HttpMethod.Put, path + "/" + draft.Id, full, draft.Version);
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var saved = (await update.Content.ReadFromJsonAsync<SalesFormDraftView>())!;
        Assert.Equal(HttpStatusCode.PreconditionFailed,
            (await SalesPlatformTests.Command(client, HttpMethod.Put, path + "/" + draft.Id, full, draft.Version)).StatusCode);
        var promoted = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => SalesPlatformTests.Command(
            client, HttpMethod.Post, path + "/" + draft.Id + "/promote", new { }, saved.Version)));
        Assert.All(promoted, item => Assert.Equal(HttpStatusCode.OK, item.StatusCode));
        var ids = await Task.WhenAll(promoted.Select(async item => (await item.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid()));
        Assert.Single(ids.Distinct());
        Assert.Equal(1, await db.Customers.CountAsync(row => row.TaxCode == customer.TaxCode));
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync(path + "/latest")).StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<SalesFormDraftView>(path + "/" + draft.Id))!.Fields);
    }
    [Fact]
    public async Task Partial_drafts_persist_stale_autosave_conflicts_and_owner_only_visibility()
    {
        var u=await f.User();var admin=await f.User("admin");using var c=await f.Client(u.Username,f.Initial);using var other=await f.Client(admin.Username,f.Initial);
        var draft=(await(await c.PostAsJsonAsync("/api/sales/drafts",Partial())).Content.ReadFromJsonAsync<DraftView>())!;
        Assert.Equal("Synthetic partial",(await c.GetFromJsonAsync<DraftView>("/api/sales/drafts/"+draft.Id))!.Fields["name"]);
        Assert.Equal(HttpStatusCode.NotFound,(await other.GetAsync("/api/sales/drafts/"+draft.Id)).StatusCode);
        var request=()=>SalesPlatformTests.Command(c,HttpMethod.Put,"/api/sales/drafts/"+draft.Id,Partial("changed"),draft.Version);
        var responses=await Task.WhenAll(request(),request());Assert.Single(responses,r=>r.StatusCode==HttpStatusCode.OK);Assert.Single(responses,r=>r.StatusCode==HttpStatusCode.PreconditionFailed);
        var saved=(await c.GetFromJsonAsync<DraftView>("/api/sales/drafts/"+draft.Id))!;Assert.Equal("changed",saved.Fields["name"]);
        Assert.Equal(HttpStatusCode.BadRequest,(await SalesPlatformTests.Command(c,HttpMethod.Post,"/api/sales/drafts/"+draft.Id+"/promote",new{},saved.Version)).StatusCode);
        Assert.Equal("changed",(await c.GetFromJsonAsync<DraftView>("/api/sales/drafts/"+draft.Id))!.Fields["name"]);
        Assert.Equal(HttpStatusCode.NoContent,(await SalesPlatformTests.Command(c,HttpMethod.Delete,"/api/sales/drafts/"+draft.Id,null,saved.Version)).StatusCode);
        Assert.Equal(0,(await c.GetFromJsonAsync<Page<DraftView>>("/api/sales/drafts"))!.Total);
    }
    [Fact]
    public async Task Drafts_never_count_as_business_and_promotion_is_atomic_idempotent_under_concurrency()
    {
        var u=await f.User();using var c=await f.Client(u.Username,f.Initial);var customer=(await(await c.PostAsJsonAsync("/api/sales/customers",Customer(u.Id))).Content.ReadFromJsonAsync<Customer>())!;
        var input=SalesPlatformTests.OpportunityInput(customer,u.Id) with {Classification="urgent"};
        var before=(await c.GetFromJsonAsync<JsonElement>("/api/sales/dashboard?year=2026&month=12")).GetProperty("activePipeline").GetDecimal();
        var savedDraft=await c.PostAsJsonAsync("/api/sales/drafts",Full(input));Assert.Equal(HttpStatusCode.OK,savedDraft.StatusCode);var draft=(await savedDraft.Content.ReadFromJsonAsync<DraftView>())!;
        Assert.Equal(before,(await c.GetFromJsonAsync<JsonElement>("/api/sales/dashboard?year=2026&month=12")).GetProperty("activePipeline").GetDecimal());
        var results=await Task.WhenAll(Enumerable.Range(0,3).Select(_=>SalesPlatformTests.Command(c,HttpMethod.Post,"/api/sales/drafts/"+draft.Id+"/promote",new{},draft.Version)));
        Assert.All(results,r=>Assert.Equal(HttpStatusCode.OK,r.StatusCode));var ids=await Task.WhenAll(results.Select(async r=>(await r.Content.ReadFromJsonAsync<Opportunity>())!.Id));Assert.Single(ids.Distinct());
        await using var db=Db();Assert.Equal(1,await db.Opportunities.CountAsync(d=>d.CustomerId==customer.Id));Assert.Equal("urgent",(await db.Opportunities.SingleAsync(d=>d.Id==ids[0])).Classification);
        Assert.Equal(HttpStatusCode.Conflict,(await SalesPlatformTests.Command(c,HttpMethod.Put,"/api/sales/drafts/"+draft.Id,Full(input),(await c.GetFromJsonAsync<DraftView>("/api/sales/drafts/"+draft.Id))!.Version)).StatusCode);
    }
    [Theory][InlineData(null)][InlineData("urgent")][InlineData("potential")][InlineData("not_urgent")]
    public async Task Classification_nullable_enum_filter_and_history_use_existing_concurrency(string? value)
    {
        var u=await f.User();using var c=await f.Client(u.Username,f.Initial);var customer=(await(await c.PostAsJsonAsync("/api/sales/customers",Customer(u.Id))).Content.ReadFromJsonAsync<Customer>())!;var input=SalesPlatformTests.OpportunityInput(customer,u.Id) with{Classification=value};
        var r=await c.PostAsJsonAsync("/api/sales/opportunities",input);Assert.Equal(HttpStatusCode.OK,r.StatusCode);var opportunity=(await r.Content.ReadFromJsonAsync<Opportunity>())!;Assert.Equal(value,opportunity.Classification);
        var filtered=await c.GetFromJsonAsync<Page<OpportunityRow>>("/api/sales/opportunities?classification="+(value??"unclassified"));Assert.Contains(filtered!.Items,d=>d.Id==opportunity.Id);
        Assert.Equal(HttpStatusCode.BadRequest,(await c.PostAsJsonAsync("/api/sales/opportunities",input with {Classification="invalid"})).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await SalesPlatformTests.Command(c,HttpMethod.Put,"/api/sales/opportunities/"+opportunity.Id,input with{Classification="potential"},opportunity.Version)).StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed,(await SalesPlatformTests.Command(c,HttpMethod.Put,"/api/sales/opportunities/"+opportunity.Id,input,opportunity.Version)).StatusCode);
        if(value!="potential")Assert.Contains((await c.GetFromJsonAsync<Page<SalesHistory>>("/api/sales/opportunities/"+opportunity.Id+"/history"))!.Items,h=>h.Text.Contains("Classification",StringComparison.Ordinal));
    }
    [Fact]
    public async Task Viewer_cross_company_and_unknown_draft_fields_are_rejected()
    {
        var viewer=await f.User("viewer");using var v=await f.Client(viewer.Username,f.Initial);Assert.Equal(HttpStatusCode.Forbidden,(await v.PostAsJsonAsync("/api/sales/drafts",Partial())).StatusCode);
        var u=await f.User();using var c=await f.Client(u.Username,f.Initial);Assert.Equal(HttpStatusCode.Forbidden,(await c.PostAsJsonAsync("/api/sales/drafts",new DraftInput(CoreBootstrap.CompanyId("INSTI"),null,new(){{"companyId",CoreBootstrap.CompanyId("INSTI").ToString()}}))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await c.PostAsJsonAsync("/api/sales/drafts",new DraftInput(null,null,new(){{"attachments","not-permitted"}}))).StatusCode);
    }
}
