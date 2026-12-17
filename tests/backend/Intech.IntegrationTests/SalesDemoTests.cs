using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.DataMigration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using System.Text.Json;
using Xunit;

namespace Intech.IntegrationTests;

[Trait("Category", "Docker")]
public sealed class SalesDemoTests(CoreFixture f) : IClassFixture<CoreFixture>
{
    [Fact]
    public async Task Demo_setup_is_isolated_and_idempotent_without_password_reset()
    {
        var name = "intech_demo_" + Guid.NewGuid().ToString("N"); var connection = new NpgsqlConnectionStringBuilder(f.Pg.GetConnectionString());
        await using (var admin = new NpgsqlConnection(connection.ConnectionString)) { await admin.OpenAsync(); await using var create = new NpgsqlCommand("CREATE DATABASE \"" + name + "\"", admin); await create.ExecuteNonQueryAsync(); }
        connection.Database = name; var fixture = Path.Combine(AppContext.BaseDirectory, "sales.synthetic.json"); var mapped = SalesImport.Map(await File.ReadAllBytesAsync(fixture));
        var accounts = mapped.Users.Select(u => new DemoAccount(u.Username, Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N"))).ToArray(); var manifest = new DemoManifest(true, name, connection.ConnectionString, fixture, accounts);
        var file = Path.Combine(Path.GetTempPath(), "intech-owned-demo-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            await File.WriteAllBytesAsync(file, JsonSerializer.SerializeToUtf8Bytes(manifest, new JsonSerializerOptions(JsonSerializerDefaults.Web))); await DemoSetup.Prepare(file);
            await using var db = new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(connection.ConnectionString).Options);
            Assert.Equal(12, await db.Credentials.CountAsync()); var adminUser = await db.Users.SingleAsync(u => u.LegacyKey == "admin-demo"); Assert.True(adminUser.Active); Assert.True(await db.Memberships.AnyAsync(m => m.UserId == adminUser.Id && m.CompanyId == CoreBootstrap.CompanyId("ISV")));
            var saved = (await db.Credentials.SingleAsync(c => c.UserId == adminUser.Id)).Hash; await DemoSetup.Prepare(file); db.ChangeTracker.Clear(); Assert.True(saved == (await db.Credentials.SingleAsync(c => c.UserId == adminUser.Id)).Hash);
            await Assert.ThrowsAsync<InvalidOperationException>(async () => { await SalesImport.Import(await File.ReadAllBytesAsync(fixture), connection.ConnectionString); });
        }
        finally { File.Delete(file); }
        await using var original = f.Db(); Assert.True(await original.Users.AnyAsync(u => u.Id == f.Director));
    }
    [Theory][InlineData("intech_foundation")][InlineData("intech_demo")][InlineData("other")]
    public void Demo_startup_refuses_an_unowned_database(string database)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Postgres"] = "Host=127.0.0.1;Database=" + database }).Build();
        Assert.Throws<InvalidOperationException>(() => LocalSafety.Validate(config, "Demo"));
    }
}
