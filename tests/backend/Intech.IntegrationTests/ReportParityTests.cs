using System.Text.Json;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.DataMigration;
using Intech.Sales.Application;
using Intech.Sales.Automation;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Intech.IntegrationTests;

[Trait("Category","Docker")]
public sealed class ReportParityTests(CoreFixture f):IClassFixture<CoreFixture>
{
    [Fact]
    public async Task Structured_reports_match_MailTpl_golden_in_each_company_and_month_without_name_keys()
    {
        var connection=new NpgsqlConnectionStringBuilder(f.Pg.GetConnectionString());
        await using(var server=new NpgsqlConnection(connection.ConnectionString)){await server.OpenAsync();connection.Database="intech_test_"+Guid.NewGuid().ToString("N");await using var command=new NpgsqlCommand("CREATE DATABASE \""+connection.Database+"\"",server);await command.ExecuteNonQueryAsync();}
        Assert.True((await SalesImport.Import(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"sales.synthetic.json")),connection.ConnectionString)).Valid);
        await using var db=new SalesDbContext(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(connection.ConnectionString,n=>n.MigrationsHistoryTable("__SalesMigrationsHistory","sales")).Options);
        await using var core=new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(connection.ConnectionString).Options);
        var clock=new SalesImportTests.FrozenClock();var sales=new SalesService(db,core,clock);var alerts=new AlertEngine(db,sales,clock);var reports=new SalesReports(db,core,sales,clock,alerts);var engine=new ReportEngine(db,sales,reports,alerts,clock);
        var users=await core.Users.ToArrayAsync();var actor=new SalesActor(users.Single(u=>u.Role=="director"),[],"structured-golden");
        using var golden=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"sales-kpi.golden.json")));
        foreach(var period in golden.RootElement.GetProperty("periods").EnumerateArray())
        foreach(var co in await core.Companies.ToArrayAsync())
        {
            var members=await core.Memberships.Where(g=>g.CompanyId==co.Id).Select(g=>g.UserId).Distinct().ToArrayAsync();
            var definition=new ReportDefinition("Golden",co.Id,null,false,[8,13],[1,2,3,4,5],"Asia/Ho_Chi_Minh",["sales","blocks","over","due","stale","none"],[],[actor.User.Id],[],"Báo cáo {ngay}","<unsafe>","",true,[],[new(co.Code,members)]);
            var date=DateOnly.Parse(period.GetProperty("asOf").GetString()!,global::System.Globalization.CultureInfo.InvariantCulture);var actual=await engine.Generate(definition,actor,date.Year,date.Month);
            Assert.Equal(1,actual.SchemaVersion);Assert.Equal(64,actual.SourceWatermark.Length);Assert.Equal(ReportEngine.Version,actual.CalculationVersion);
            foreach(var row in actual.Metrics.Salespeople)
            {
                var expected=period.GetProperty("team").EnumerateArray().Single(r=>r.GetProperty("name").GetString()==users.Single(u=>u.Id==row.OwnerId).DisplayName);
                Assert.Equal(expected.GetProperty("mAct").GetDecimal(),row.MonthActual);Assert.Equal(expected.GetProperty("yAct").GetDecimal(),row.YtdActual);Assert.Equal(expected.GetProperty("mTg").GetDecimal(),row.MonthTarget);Assert.Equal(expected.GetProperty("yTg").GetDecimal(),row.YtdTarget);
                Assert.Equal(expected.GetProperty("open").GetInt32(),row.Open);Assert.Equal(expected.GetProperty("openVal").GetDecimal(),row.Pipeline);Assert.Equal(expected.GetProperty("nearVal").GetDecimal(),row.NearValue);Assert.Equal(expected.GetProperty("slow").GetInt32(),row.Slow);Assert.Equal(expected.GetProperty("risk").GetString(),row.Risk);
            }
            var total=actual.Blocks.Single(b=>b.Total);Assert.Equal(actual.Metrics.Salespeople.Sum(r=>r.MonthActual),total.MonthActual);Assert.Equal(actual.Metrics.Salespeople.Sum(r=>r.YtdTarget),total.YtdTarget);
            var rendered=ReportEngine.Render(actual,definition,"Synthetic <recipient>");Assert.Contains("&lt;unsafe&gt;",rendered.Html,StringComparison.Ordinal);Assert.DoesNotContain("<unsafe>",rendered.Html,StringComparison.Ordinal);
            Assert.All(actual.Alerts,a=>Assert.True(db.Opportunities.Any(o=>o.Id==a.OpportunityId&&o.CompanyId==co.Id)));
        }
    }
}
