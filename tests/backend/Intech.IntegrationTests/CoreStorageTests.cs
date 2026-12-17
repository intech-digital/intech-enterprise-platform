using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Intech.IntegrationTests;

[Trait("Category", "Docker")]
public sealed class CoreStorageTests(CoreFixture f) : IClassFixture<CoreFixture>
{
    private static readonly Guid Co1 = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid Co2 = Guid.Parse("10000000-0000-0000-0000-000000000002");
    private static readonly byte[] Pdf = "%PDF-1.4\nSynthetic fixture\n%%EOF"u8.ToArray();
    private async Task<HttpClient> Client(WebApplicationFactory<Program> factory, string? username = null, string? password = null)
    {
        var c = factory.CreateClient(); await CoreFixture.Csrf(c);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/auth/login", new { username = username ?? "fixture-director", password = password ?? f.Changed })).StatusCode); await CoreFixture.Csrf(c); return c;
    }
    private static HttpRequestMessage Upload(Guid company, byte[] bytes, string type = "application/pdf")
    {
        var r = new HttpRequestMessage(HttpMethod.Post, "/api/core/files?companyId=" + company) { Content = new ByteArrayContent(bytes) };
        r.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(type); r.Headers.Add("X-File-Name", "synthetic.pdf"); return r;
    }
    [Fact]
    public async Task Upload_download_checksum_archive_cross_scope_and_viewer_denial()
    {
        var storage = new FakeStorage(); await using var host = f.Factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => { s.RemoveAll<IObjectStorage>(); s.AddSingleton<IObjectStorage>(storage); }));
        using var c = await Client(host); var response = await c.SendAsync(Upload(Co1, Pdf)); Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var file = await response.Content.ReadFromJsonAsync<JsonElement>(); var id = file.GetProperty("id").GetGuid(); var version = file.GetProperty("version").GetInt64();
        Assert.True(file.GetProperty("sha256").GetString() == Convert.ToHexStringLower(SHA256.HashData(Pdf))); Assert.False(file.TryGetProperty("objectKey", out _));
        Assert.Equal(Pdf, await c.GetByteArrayAsync("/api/core/files/" + id + "/content"));
        var admin = await f.User("admin", Co2); using var other = await Client(host, admin.Username, f.Initial);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync("/api/core/files/" + id + "/content")).StatusCode);
        var viewer = await f.User("viewer"); using var readOnly = await Client(host, viewer.Username, f.Initial);
        Assert.Equal(HttpStatusCode.Forbidden, (await readOnly.SendAsync(Upload(Co1, Pdf))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.SendAsync(Upload(Co1, "invalid"u8.ToArray()))).StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await c.SendAsync(Upload(Co1, new byte[3 * 1024 * 1024 + 1]))).StatusCode);
        storage.Corrupt = true; Assert.Equal(HttpStatusCode.Conflict, (await c.GetAsync("/api/core/files/" + id + "/content")).StatusCode); storage.Corrupt = false;
        var delete = new HttpRequestMessage(HttpMethod.Delete, "/api/core/files/" + id); delete.Headers.TryAddWithoutValidation("If-Match", version.ToString()); Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(delete)).StatusCode); Assert.Empty(storage.Objects);
        Assert.Equal(HttpStatusCode.Conflict, (await c.GetAsync("/api/core/files/" + id + "/content")).StatusCode);
        await using var db = f.Db(); Assert.True(await db.Files.AnyAsync(x => x.Id == id && x.State == "Archived")); Assert.DoesNotContain(db.Model.FindEntityType(typeof(StoredFile))!.GetProperties(), p => p.ClrType == typeof(byte[]));
    }
    [Fact]
    public async Task Storage_and_database_failures_preserve_reconcilable_metadata()
    {
        var storage = new FakeStorage { FailPut = true, FailDelete = true }; var failure = new FailReadyOnce();
        await using var host = f.Factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => { s.RemoveAll<IObjectStorage>(); s.AddSingleton<IObjectStorage>(storage); s.AddDbContext<FoundationDbContext>(o => o.AddInterceptors(failure)); }));
        using var c = await Client(host);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await c.SendAsync(Upload(Co1, Pdf))).StatusCode);
        await using (var db = f.Db()) { var orphan = await db.Files.SingleAsync(x => x.State == "Orphaned"); storage.FailDelete = false; var repair = new HttpRequestMessage(HttpMethod.Post, "/api/core/files/" + orphan.Id + "/reconcile"); repair.Headers.TryAddWithoutValidation("If-Match", orphan.Version.ToString()); Assert.Equal(HttpStatusCode.NoContent, (await c.SendAsync(repair)).StatusCode); }
        storage.FailPut = false; failure.Enabled = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await c.SendAsync(Upload(Co1, Pdf))).StatusCode); Assert.Empty(storage.Objects);
        await using var final = f.Db(); Assert.True(await final.Files.AnyAsync(x => x.State == "Failed"));
    }
    [Fact]
    public async Task Settings_are_typed_scoped_audited_and_versioned()
    {
        using var c = await f.Client("fixture-director", f.Changed);
        var read = await c.GetFromJsonAsync<JsonElement>("/api/core/settings/file-policy"); var version = read.GetProperty("version").GetInt64();
        var put = new HttpRequestMessage(HttpMethod.Put, "/api/core/settings/file-policy") { Content = JsonContent.Create(new { maxUploadBytes = 2000000, allowedTypes = new[] { "application/pdf" } }) }; put.Headers.TryAddWithoutValidation("If-Match", version.ToString());
        Assert.Equal(HttpStatusCode.OK, (await c.SendAsync(put)).StatusCode);
        var extra = new HttpRequestMessage(HttpMethod.Put, "/api/core/settings/file-policy") { Content = JsonContent.Create(new { maxUploadBytes = 2000000, allowedTypes = new[] { "application/pdf" }, secret = "synthetic-not-a-real-secret" }) }; extra.Headers.TryAddWithoutValidation("If-Match", "1"); Assert.Equal(HttpStatusCode.BadRequest, (await c.SendAsync(extra)).StatusCode);
        var invalid = new HttpRequestMessage(HttpMethod.Put, "/api/core/settings/file-policy") { Content = JsonContent.Create(new { maxUploadBytes = 9000000, allowedTypes = new[] { "text/html" } }) }; invalid.Headers.TryAddWithoutValidation("If-Match", "1"); Assert.Equal(HttpStatusCode.BadRequest, (await c.SendAsync(invalid)).StatusCode);
        var admin = await f.User("admin"); using var scoped = await f.Client(admin.Username, f.Initial);
        Assert.Equal(HttpStatusCode.Forbidden, (await scoped.GetAsync("/api/core/settings/file-policy")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await scoped.GetAsync("/api/core/settings/file-policy?companyId=" + Co2)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await scoped.GetAsync("/api/core/settings/file-policy?companyId=" + Co1)).StatusCode);
        var companyPolicy = new HttpRequestMessage(HttpMethod.Put, "/api/core/settings/file-policy?companyId=" + Co2) { Content = JsonContent.Create(new { maxUploadBytes = 3145728, allowedTypes = new[] { "image/png" } }) }; companyPolicy.Headers.TryAddWithoutValidation("If-Match", "0"); Assert.Equal(HttpStatusCode.OK, (await c.SendAsync(companyPolicy)).StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await c.SendAsync(Upload(Co2, new byte[] { 137,80,78,71,13,10,26,10 }, "image/png"))).StatusCode);
        await using var db = f.Db(); Assert.True(await db.AuditEvents.AnyAsync(e => e.Action == "file_policy_updated"));
    }
    private sealed class FakeStorage : IObjectStorage
    {
        public Dictionary<string, byte[]> Objects { get; } = [];
        public bool FailPut { get; set; } public bool FailDelete { get; set; } public bool Corrupt { get; set; }
        public async Task PutAsync(string key, Stream content, string contentType, CancellationToken ct) { using var m = new MemoryStream(); await content.CopyToAsync(m, ct); Objects[key] = m.ToArray(); if (FailPut) throw new IOException("Synthetic storage failure"); }
        public async Task CopyToAsync(string key, Stream destination, CancellationToken ct) => await destination.WriteAsync(Corrupt ? new byte[Objects[key].Length] : Objects[key], ct);
        public Task DeleteAsync(string key, CancellationToken ct) { if (FailDelete) throw new IOException("Synthetic cleanup failure"); Objects.Remove(key); return Task.CompletedTask; }
    }
    private sealed class FailReadyOnce : SaveChangesInterceptor
    {
        public bool Enabled { get; set; }
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Enabled && eventData.Context!.ChangeTracker.Entries<StoredFile>().Any(e => e.Entity.State == "Ready")) { Enabled = false; throw new InvalidOperationException("Synthetic DB failure after object write"); }
            return ValueTask.FromResult(result);
        }
    }
}
