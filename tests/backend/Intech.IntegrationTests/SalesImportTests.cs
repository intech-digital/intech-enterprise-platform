using System.Text.Json;
using System.Text.Json.Nodes;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.DataMigration;
using Intech.Sales.Application;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace Intech.IntegrationTests;

[Trait("Category", "Docker")]
public sealed class SalesImportTests(CoreFixture f) : IClassFixture<CoreFixture>
{
    private static byte[] Fixture() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "sales.synthetic.json"));
    private async Task<string> EmptyDatabase()
    {
        var builder = new NpgsqlConnectionStringBuilder(f.Pg.GetConnectionString()); var name = "intech_test_" + Guid.NewGuid().ToString("N");
        await using var conn = new NpgsqlConnection(builder.ConnectionString); await conn.OpenAsync(); await using var command = new NpgsqlCommand("CREATE DATABASE \"" + name + "\"", conn); await command.ExecuteNonQueryAsync(); builder.Database = name; return builder.ConnectionString;
    }
    private static SalesDbContext Db(string connection) => new(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(connection, n => n.MigrationsHistoryTable("__SalesMigrationsHistory", "sales")).Options);
    [Fact]
    public async Task Actual_synthetic_import_preserves_all_entities_exact_money_stable_ids_and_idempotency()
    {
        var connection = await EmptyDatabase(); var bytes = Fixture(); var mapped = SalesImport.Map(bytes); Assert.Empty(mapped.Issues);
        var report = await SalesImport.Import(bytes, connection); Assert.True(report.Valid); Assert.False(report.AlreadyImported); Assert.Equal(24, report.Customers); Assert.Equal(45, report.Opportunities); Assert.Equal(12, report.Users);
        var again = await SalesImport.Import(bytes, connection); Assert.True(again.AlreadyImported);
        await using var db = Db(connection); Assert.Equal(24, await db.Customers.CountAsync()); Assert.Equal(45, await db.Opportunities.CountAsync()); Assert.Equal(9, await db.Opportunities.Select(d => d.Stage).Distinct().CountAsync());
        Assert.Equal(mapped.Quotes.Count, await db.Quotes.CountAsync()); Assert.Equal(mapped.Cares.Count, await db.Cares.CountAsync()); Assert.Equal(mapped.History.Count, await db.History.CountAsync()); Assert.Equal(216, await db.Targets.CountAsync());
        Assert.Equal(mapped.Opportunities.Select(d => d.Id).Order(), (await db.Opportunities.Select(d => d.Id).ToArrayAsync()).Order());
        Assert.Equal(mapped.Opportunities.Sum(d => d.Value), await db.Opportunities.SumAsync(d => d.Value)); Assert.Equal(mapped.Opportunities.Sum(d => d.ContractValue), await db.Opportunities.SumAsync(d => d.ContractValue));
        Assert.Equal(45, await db.Intakes.CountAsync()); Assert.False(await db.Opportunities.AnyAsync(d => !db.Customers.Any(c => c.Id == d.CustomerId && c.CompanyId == d.CompanyId)));
        await using var core = new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(connection).Options); Assert.Equal(12, await core.Users.CountAsync()); Assert.Equal(0, await core.Credentials.CountAsync()); Assert.False((await core.Users.SingleAsync(u => u.LegacyKey == "admin-demo")).Active);
        var changed = JsonNode.Parse(bytes)!; changed["docs"]!["customers/seed-kh-001"]!["note"] = "Changed fixture";
        await Assert.ThrowsAsync<InvalidOperationException>(() => SalesImport.Import(JsonSerializer.SerializeToUtf8Bytes(changed), connection));
        Assert.Equal(1, await db.Imports.CountAsync());
    }
    [Fact]
    public async Task Golden_MailTpl_monthly_YTD_pipeline_and_near_values_match_SQL_for_all_salespeople()
    {
        var connection = await EmptyDatabase(); var bytes = Fixture(); Assert.True((await SalesImport.Import(bytes, connection)).Valid);
        await using var db = Db(connection); await using var core = new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(connection).Options);
        var users = await core.Users.ToArrayAsync(); var director = users.Single(u => u.Role == "director"); var actor = new SalesActor(director, [], "golden-fixture");
        var clock = new FrozenClock(); var service = new SalesService(db, core, clock); var reports = new SalesReports(db, core, service, clock);
        using var golden = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "sales-kpi.golden.json")));
        foreach (var period in golden.RootElement.GetProperty("periods").EnumerateArray())
        {
            var date = DateOnly.Parse(period.GetProperty("asOf").GetString()!, System.Globalization.CultureInfo.InvariantCulture); var dashboard = await reports.Dashboard(actor, date.Year, date.Month, null, null, null);
            foreach (var row in period.GetProperty("team").EnumerateArray())
            {
                var id = users.Single(u => u.DisplayName == row.GetProperty("name").GetString()).Id; var actual = dashboard.Salespeople.Single(r => r.OwnerId == id);
                Assert.Equal(row.GetProperty("mAct").GetDecimal(), actual.MonthActual); Assert.Equal(row.GetProperty("yAct").GetDecimal(), actual.YtdActual); Assert.Equal(row.GetProperty("mTg").GetDecimal(), actual.MonthTarget); Assert.Equal(row.GetProperty("yTg").GetDecimal(), actual.YtdTarget);
                Assert.Equal(row.GetProperty("open").GetInt32(), actual.Open); Assert.Equal(row.GetProperty("openVal").GetDecimal(), actual.Pipeline); Assert.Equal(row.GetProperty("nearVal").GetDecimal(), actual.NearValue);
                Assert.Equal(row.GetProperty("slow").GetInt32(), actual.Slow); Assert.Equal(row.GetProperty("idle").GetDecimal(), actual.Idle); Assert.Equal(row.GetProperty("risk").GetString(), actual.Risk); Assert.Equal(row.GetProperty("load").GetString(), actual.Load); Assert.Equal(row.GetProperty("avg").GetDecimal(), actual.AverageOpen);
            }
            Assert.Equal(24, dashboard.Stages.Where(s => SalesRules.Open.Contains(s.Key)).Sum(s => s.Count)); Assert.Equal(24, dashboard.CustomerCount);
            foreach (var expected in period.GetProperty("blocks").EnumerateArray().Where(e => !e.TryGetProperty("total", out _)))
            {
                var block = dashboard.Blocks.Single(b => b.CompanyId == CoreBootstrap.CompanyId(expected.GetProperty("name").GetString()!));
                Assert.Equal(expected.GetProperty("n").GetInt32(), block.Salespeople); Assert.Equal(expected.GetProperty("open").GetInt32(), block.Open); Assert.Equal(expected.GetProperty("openVal").GetDecimal(), block.Pipeline); Assert.Equal(expected.GetProperty("slow").GetInt32(), block.Slow);
                Assert.Equal(expected.GetProperty("mAct").GetDecimal(), block.MonthActual); Assert.Equal(expected.GetProperty("mTg").GetDecimal(), block.MonthTarget); Assert.Equal(expected.GetProperty("yAct").GetDecimal(), block.YtdActual); Assert.Equal(expected.GetProperty("yTg").GetDecimal(), block.YtdTarget); Assert.Equal(expected.GetProperty("nearVal").GetDecimal(), block.NearValue); Assert.Equal(expected.GetProperty("risk").GetString(), block.Risk);
            }
            var until = new DateTimeOffset(date.Year, date.Month, 1, 0, 0, 0, TimeSpan.Zero).AddMonths(1); var since = until.AddMonths(-12);
            var expectedCustomerCount = SalesImport.Map(bytes).Customers.Count(c => c.CreatedAt >= since && c.CreatedAt < until);
            foreach (var dimension in new[] { "source", "industry", "region", "company", "line", "location" }) Assert.Equal(expectedCustomerCount, (await reports.Trends(actor, date.Year, date.Month, dimension, null, null)).Sum(t => t.Count));
        }
    }
    [Fact]
    public async Task Fresh_and_Phase02_upgrade_keep_applied_five_migrations_and_existing_storage_metadata()
    {
        var connection = await EmptyDatabase(); await using var core = new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(connection).Options);
        await core.GetService<IMigrator>().MigrateAsync("20261216034142_AuditRelationships"); var before = (await core.Database.GetAppliedMigrationsAsync()).ToArray(); Assert.Equal(5, before.Length);
        await core.Database.MigrateAsync(); await using var db = Db(connection);
        await db.GetService<IMigrator>().MigrateAsync("20261216065900_SalesReportingAutomation");
        var priorSales = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
        Assert.Equal(6, priorSales.Length);
        await db.Database.MigrateAsync(); await core.Database.MigrateAsync(); await db.Database.MigrateAsync();
        var appliedCore = (await core.Database.GetAppliedMigrationsAsync()).ToArray();
        Assert.Equal(core.Database.GetMigrations(), appliedCore);
        Assert.Contains("20261228013809_ErpOrganizationDirectory", appliedCore);
        Assert.Equal("20261229044213_ErpLegacyParityRights", appliedCore[^1]);
        Assert.True(before.SequenceEqual(appliedCore.Take(5)));
        Assert.Equal(priorSales.Concat(["20261223012945_LegacyOptionalRelations", "20261223083742_OpportunityAttachments", "20261224020530_SalesFormDrafts"]),
            await db.Database.GetAppliedMigrationsAsync());
        Assert.False(db.Database.HasPendingModelChanges()); Assert.False(core.Database.HasPendingModelChanges());
        var script = core.GetService<IMigrator>().GenerateScript(before.Last()); Assert.Contains("core-admin", script, StringComparison.Ordinal);
    }
    [Fact]
    public async Task Unknown_fields_orphans_invalid_money_and_unsafe_targets_refuse_without_merges()
    {
        foreach (var mode in new[] { "unknown", "orphan", "precision" })
        {
            var root = JsonNode.Parse(Fixture())!; var deal = root["docs"]!["deals/seed-ch-001"]!;
            if (mode == "unknown") deal["unmappedField"] = true; if (mode == "orphan") deal["cid"] = "missing"; if (mode == "precision") deal["value"] = .001m;
            Assert.False(SalesImport.Map(JsonSerializer.SerializeToUtf8Bytes(root)).Report().Valid);
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => SalesImport.Import(Fixture(), "Host=127.0.0.1;Database=intech_foundation"));
        var root2 = JsonNode.Parse(Fixture())!; root2["docs"]!["customers/seed-kh-002"]!["taxCode"] = "0000000001"; var connection = await EmptyDatabase();
        await Assert.ThrowsAsync<DbUpdateException>(() => SalesImport.Import(JsonSerializer.SerializeToUtf8Bytes(root2), connection));
        await using var db = Db(connection); Assert.Equal(0, await db.Customers.CountAsync()); await using var core = new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(connection).Options); Assert.Equal(0, await core.Users.CountAsync());
    }
    [Fact]
    public async Task Decimal_beyond_JS_safe_integer_roundtrips_and_missing_won_date_uses_legacy_fallback_only_in_revenue()
    {
        var connection = await EmptyDatabase(); var bytes = Fixture(); Assert.True((await SalesImport.Import(bytes, connection)).Valid);
        await using var db = Db(connection); await using var core = new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(connection).Options);
        var d = await db.Opportunities.FirstAsync(d => d.Stage == "trung"); d.Value = 9007199254740993.01m; d.ContractValue = 0; d.WonDate = null; d.StageDate = new(2026, 6, 30); await db.SaveChangesAsync();
        db.ChangeTracker.Clear(); Assert.Equal(9007199254740993.01m, (await db.Opportunities.SingleAsync(x => x.Id == d.Id)).Value);
        var actor = new SalesActor(await core.Users.SingleAsync(u => u.Role == "director"), [], "fallback-test"); var service = new SalesService(db, core, new FrozenClock()); var reports = new SalesReports(db, core, service, new FrozenClock());
        var dashboard = await reports.Dashboard(actor, 2026, 6, null, null, null); var all = await db.Opportunities.AsNoTracking().ToArrayAsync();
        Assert.Equal(all.Where(o => o.Stage == "trung" && SalesRules.WonDate(o).Year == 2026 && SalesRules.WonDate(o).Month == 6).Sum(SalesRules.WonValue), dashboard.WonValue);
        Assert.Equal(all.Where(o => o.Stage == "trung" && o.WonDate?.Year == 2026).Sum(SalesRules.WonValue), dashboard.ExplicitWonYear);
        Assert.True(dashboard.WonValue > dashboard.ExplicitWonYear);
        var bySource = all.GroupBy(o => (SalesImport.Map(bytes).Customers.Single(c => c.Id == o.CustomerId)).Source);
        foreach (var group in bySource) { var row = dashboard.SourceStats.Single(r => r.Key == group.Key); Assert.Equal(group.Count(o => SalesRules.Open.Take(5).Contains(o.Stage)), row.Open); Assert.Equal(group.Where(o => o.Stage == "trung").Sum(SalesRules.WonValue), row.WonValue); }
    }
    public sealed class FrozenClock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2026, 12, 16, 1, 0, 0, TimeSpan.Zero); }
}
