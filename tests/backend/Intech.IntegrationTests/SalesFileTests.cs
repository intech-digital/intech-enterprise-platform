using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Application;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Intech.IntegrationTests;

[Trait("Category", "Docker")]
public sealed class SalesFileTests(CoreFixture f) : IClassFixture<CoreFixture>, IAsyncLifetime
{
    private SalesDbContext Db() => new(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(f.Pg.GetConnectionString(), n => n.MigrationsHistoryTable("__SalesMigrationsHistory", "sales")).Options);
    public async Task InitializeAsync() { await using var db = Db(); await db.Database.MigrateAsync(); }
    public Task DisposeAsync() => Task.CompletedTask;
    private async Task<HttpClient> Client(WebApplicationFactory<Program> host, CoreUser u)
    { var c = host.CreateClient(); await CoreFixture.Csrf(c); Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/auth/login", new { username = u.Username, password = f.Initial })).StatusCode); await CoreFixture.Csrf(c); return c; }
    private async Task<(Opportunity Deal, QuoteRound Quote)> Prepare(HttpClient c, CoreUser u)
    {
        var i = SalesPlatformTests.CustomerInput(u.Id) with { TaxCode = "000000" + Random.Shared.Next(1000, 9999) };
        var customer = (await (await c.PostAsJsonAsync("/api/sales/customers", i)).Content.ReadFromJsonAsync<Customer>())!;
        var d = (await (await c.PostAsJsonAsync("/api/sales/opportunities", SalesPlatformTests.OpportunityInput(customer, u.Id))).Content.ReadFromJsonAsync<Opportunity>())!;
        var path = "/api/sales/opportunities/" + d.Id;
        var response = await SalesPlatformTests.Command(c, HttpMethod.Post, path + "/quotes", new QuoteInput("SYN-Q", new(2026, 12, 1), 100, "", ""), d.Version); Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        d = (await response.Content.ReadFromJsonAsync<Opportunity>())!; await using var db = Db(); return (d, await db.Quotes.SingleAsync(q => q.OpportunityId == d.Id));
    }
    private static string PathFor(Opportunity d, QuoteRound q) => "/api/sales/opportunities/" + d.Id + "/quotes/" + q.Id + "/files";
    private static HttpRequestMessage Upload(string path, long version, bool invalid = false)
    { var r = new HttpRequestMessage(HttpMethod.Post, path) { Content = new ByteArrayContent(invalid ? "invalid"u8.ToArray() : "%PDF-1.4\nSynthetic file\n%%EOF"u8.ToArray()) }; r.Content.Headers.ContentType = new("application/pdf"); r.Headers.TryAddWithoutValidation("If-Match", version.ToString()); r.Headers.Add("X-File-Name", "synthetic.pdf"); return r; }
    [Fact]
    public async Task Exact_opportunity_quote_authorization_checksum_and_Core_bypass_denial()
    {
        var fake = new Fake(); await using var host = f.Factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => { s.RemoveAll<IObjectStorage>(); s.AddSingleton<IObjectStorage>(fake); }));
        var user = await f.User(); using var c = await Client(host, user); var (d, q) = await Prepare(c, user); var path = PathFor(d, q);
        var response = await c.SendAsync(Upload(path, d.Version)); Assert.Equal(HttpStatusCode.OK, response.StatusCode); var file = await response.Content.ReadFromJsonAsync<JsonElement>(); var id = file.GetProperty("id").GetGuid(); var version = file.GetProperty("opportunityVersion").GetInt64();
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync(path + "/" + id + "/content")).StatusCode);
        var other = await f.User(); using var otherClient = await Client(host, other); var (otherD, otherQ) = await Prepare(otherClient, other);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(PathFor(otherD, otherQ) + "/" + id + "/content")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(PathFor(d, otherQ))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await otherClient.SendAsync(Upload(path, version))).StatusCode);
        var cross = await f.User(company: CoreBootstrap.CompanyId("INSTI")); using var cc = await Client(host, cross); Assert.Equal(HttpStatusCode.NotFound, (await cc.GetAsync(path)).StatusCode);
        var viewer = await f.User("viewer"); using var readOnly = await Client(host, viewer); Assert.Equal(HttpStatusCode.OK, (await readOnly.GetAsync(path)).StatusCode); Assert.Equal(HttpStatusCode.Forbidden, (await readOnly.SendAsync(Upload(path, version))).StatusCode);
        using var director = await f.Client("fixture-director", f.Changed); Assert.Equal(HttpStatusCode.NotFound, (await director.GetAsync("/api/core/files/" + id + "/content")).StatusCode); Assert.DoesNotContain(id.ToString(), await director.GetStringAsync("/api/core/files"), StringComparison.Ordinal);
        fake.Corrupt = true; Assert.Equal(HttpStatusCode.Conflict, (await c.GetAsync(path + "/" + id + "/content")).StatusCode); fake.Corrupt = false;
        Assert.Equal(HttpStatusCode.BadRequest, (await c.SendAsync(Upload(path, version, true))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SalesPlatformTests.Command(c, HttpMethod.Delete, path + "/" + id, null, version)).StatusCode); Assert.Empty(fake.Data);
    }
    [Fact]
    public async Task Disabled_runtime_fails_closed_and_fake_failure_preserves_scoped_recovery_metadata()
    {
        var user = await f.User(); using var runtime = await f.Client(user.Username, f.Initial); var (d, q) = await Prepare(runtime, user); var path = PathFor(d, q);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await runtime.SendAsync(Upload(path, d.Version))).StatusCode);
        await using (var db = Db()) Assert.False(await db.QuoteFiles.AnyAsync(x => x.OpportunityId == d.Id));
        var fake = new Fake { Fail = true }; await using var host = f.Factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => { s.RemoveAll<IObjectStorage>(); s.AddSingleton<IObjectStorage>(fake); })); using var c = await Client(host, user);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await c.SendAsync(Upload(path, d.Version))).StatusCode);
        await using var verify = Db(); var row = await (from r in verify.QuoteFiles join f in verify.Set<StoredFile>() on r.FileId equals f.Id where r.OpportunityId == d.Id select f).SingleAsync(); Assert.Equal("Orphaned", row.State);
        fake.Fail = false; var current = await verify.Opportunities.SingleAsync(x => x.Id == d.Id);
        Assert.Equal(HttpStatusCode.OK, (await SalesPlatformTests.Command(c, HttpMethod.Post, path + "/" + row.Id + "/reconcile", null, current.Version)).StatusCode); Assert.Empty(fake.Data);
    }
    private sealed class Fake : IObjectStorage
    {
        public Dictionary<string, byte[]> Data { get; } = []; public bool Fail { get; set; } public bool Corrupt { get; set; }
        public async Task PutAsync(string key, Stream stream, string type, CancellationToken ct) { using var m = new MemoryStream(); await stream.CopyToAsync(m, ct); Data[key] = m.ToArray(); if (Fail) throw new IOException(); }
        public Task CopyToAsync(string key, Stream output, CancellationToken ct) => output.WriteAsync(Corrupt ? new byte[Data[key].Length] : Data[key], ct).AsTask();
        public Task DeleteAsync(string key, CancellationToken ct) { if (Fail) throw new IOException(); Data.Remove(key); return Task.CompletedTask; }
    }
}
