using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Application;
using Intech.Sales.Automation;
using Intech.Sales.Infrastructure;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Intech.IntegrationTests;

[Trait("Category","Docker")]
public sealed class ReportingTests:IAsyncLifetime
{
    private readonly CoreFixture f=new();
    private static readonly Guid Co=CoreBootstrap.CompanyId("ISV");
    private SalesDbContext Db()=>new(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(f.Pg.GetConnectionString(),n=>n.MigrationsHistoryTable("__SalesMigrationsHistory","sales")).Options);
    public async Task InitializeAsync(){await f.InitializeAsync();await using var db=Db();await db.Database.MigrateAsync();}public Task DisposeAsync()=>f.DisposeAsync();
    private static ReportDefinition Def(Guid person)=>new("Synthetic report",Co,null,false,[8,13],[1,2,3,4,5],"Asia/Ho_Chi_Minh",["sales","team","blocks","over","due","stale","none","service","source","company","bu"],[],[person],[],"Báo cáo {ngay} · {ten}","Tổng hợp {so_du_an} cơ hội", "Kết thúc",true,[],[new("Khối synthetic",[person])]);
    private async Task<(ReportConfiguration Row,CoreUser Admin,CoreUser Sale)> Configuration()
    {
        var admin=await f.User("admin");var sale=await f.User();using var c=await f.Client(admin.Username,f.Initial);var r=await c.PostAsJsonAsync("/api/sales/reporting/configurations",Def(sale.Id));Assert.Equal(HttpStatusCode.OK,r.StatusCode);return((await r.Content.ReadFromJsonAsync<ReportConfiguration>())!,admin,sale);
    }
    private sealed class MutableClock:TimeProvider{public DateTimeOffset Now=DateTimeOffset.Parse("2026-12-16T01:00:00Z",global::System.Globalization.CultureInfo.InvariantCulture);public override DateTimeOffset GetUtcNow()=>Now;}
    private sealed class FakeTransport(string result="Accepted"):IReportEmailTransport{public string Mode=>"SyntheticFake";public int Calls;public Task<TransportResult> Send(EmailEnvelope envelope,CancellationToken ct){Interlocked.Increment(ref Calls);return Task.FromResult(new TransportResult(result,result=="Accepted"?null:"synthetic_test_result"));}}
    private async Task<T> WithCoordinator<T>(Func<ReportCoordinator,SalesDbContext,ReportAccess,Task<T>> action,FakeTransport? transport=null,MutableClock? clock=null,bool enabled=true)
    {await using var db=Db();await using var core=f.Db();var time=clock??new MutableClock();var service=new SalesService(db,core,time);var alerts=new AlertEngine(db,service,time);var reports=new SalesReports(db,core,service,time,alerts);var access=new ReportAccess(core,db);var engine=new ReportEngine(db,service,reports,alerts,time);var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"Reporting:WorkerEnabled",enabled.ToString()}}).Build();return await action(new(db,access,engine,alerts,transport??new(),time,config),db,access);}
    [Fact]
    public async Task Preview_is_read_only_and_configuration_enforces_scope_CC_templates_and_concurrency()
    {
        var x=await Configuration();using var c=await f.Client(x.Admin.Username,f.Initial);var path="/api/sales/reporting/configurations/"+x.Row.Id;var before=await WithCoordinator((_,db,_)=>db.Set<ReportRun>().CountAsync());
        var options=await c.GetFromJsonAsync<JsonElement>("/api/sales/reporting/recipient-options?companyId="+Co);Assert.Contains(options.EnumerateArray(),o=>o.GetProperty("id").GetGuid()==f.Director);
        Assert.Equal(HttpStatusCode.OK,(await c.PostAsJsonAsync(path+"/preview",new ReportPreviewInput(x.Sale.Id,2026,12))).StatusCode);Assert.Equal(before,await WithCoordinator((_,db,_)=>db.Set<ReportRun>().CountAsync()));
        var cross=await f.User(company:CoreBootstrap.CompanyId("INSTI"));Assert.Equal(HttpStatusCode.Forbidden,(await c.PostAsJsonAsync("/api/sales/reporting/configurations",Def(x.Sale.Id) with{CcIds=[cross.Id]})).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await c.PostAsJsonAsync("/api/sales/reporting/configurations",Def(x.Sale.Id) with{Subject="Unknown {secret}"})).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await c.PostAsJsonAsync("/api/sales/reporting/configurations",Def(x.Sale.Id) with{Hours=[8,8]})).StatusCode);
        var update=Def(x.Sale.Id) with{Intro="Changed"};Assert.Equal(HttpStatusCode.OK,(await SalesPlatformTests.Command(c,HttpMethod.Put,path,update,x.Row.Version)).StatusCode);Assert.Equal(HttpStatusCode.PreconditionFailed,(await SalesPlatformTests.Command(c,HttpMethod.Put,path,update,x.Row.Version)).StatusCode);
        using var sale=await f.Client(x.Sale.Username,f.Initial);Assert.Equal(HttpStatusCode.Forbidden,(await sale.GetAsync("/api/sales/reporting/configurations")).StatusCode);
    }
    [Fact]
    public async Task Manual_execution_is_idempotent_outbox_claims_once_and_snapshot_is_immutable()
    {
        var x=await Configuration();var fake=new FakeTransport();var id=Guid.NewGuid();var run=await WithCoordinator(async(s,_,a)=>await s.Manual(x.Row.Id,id,await a.Actor(x.Admin.Id,"manual")),fake);
        await using(var setup=Db())await setup.Database.ExecuteSqlRawAsync("CREATE FUNCTION audit.reject_synthetic_manual_audit() RETURNS trigger LANGUAGE plpgsql AS 'BEGIN IF NEW.\"CorrelationId\" = ''synthetic-audit-failure'' THEN RAISE EXCEPTION ''synthetic audit unavailable''; END IF; RETURN NEW; END'; CREATE TRIGGER synthetic_report_audit_failure BEFORE INSERT ON audit.events FOR EACH ROW EXECUTE FUNCTION audit.reject_synthetic_manual_audit();");
        var rejected=Guid.NewGuid();await Assert.ThrowsAsync<DbUpdateException>(()=>WithCoordinator(async(s,_,a)=>await s.Manual(x.Row.Id,rejected,await a.Actor(x.Admin.Id,"synthetic-audit-failure")),fake));
        await using(var check=Db())Assert.False(await check.Set<ReportRun>().AnyAsync(r=>r.Slot=="manual/"+rejected.ToString("N")));
        var repeated=await WithCoordinator(async(s,_,a)=>await s.Manual(x.Row.Id,id,await a.Actor(x.Admin.Id,"retry")),fake);Assert.Equal(run.Id,repeated.Id);
        await Task.WhenAll(WithCoordinator((s,_,_)=>s.GenerateOne(),fake),WithCoordinator((s,_,_)=>s.GenerateOne(),fake));
        await Task.WhenAll(WithCoordinator((s,_,_)=>s.DispatchOne(),fake),WithCoordinator((s,_,_)=>s.DispatchOne(),fake));Assert.Equal(1,fake.Calls);
        await using var db=Db();var delivery=await db.Set<ReportDelivery>().SingleAsync(d=>d.RunId==run.Id);Assert.Equal("Sent",delivery.State);Assert.Equal(1,await db.Set<DeliveryAttempt>().CountAsync(a=>a.DeliveryId==delivery.Id));Assert.Equal("Completed",(await db.Set<ReportRun>().SingleAsync(r=>r.Id==run.Id)).State);
        await Assert.ThrowsAsync<Npgsql.PostgresException>(()=>db.Database.ExecuteSqlRawAsync("UPDATE reporting.snapshots SET \"CalculationVersion\"='forbidden'"));
        await using var core=f.Db();var sale=await core.Users.SingleAsync(u=>u.Id==x.Sale.Id);sale.Role="viewer";await core.SaveChangesAsync();
        await Assert.ThrowsAsync<Intech.Sales.Domain.SalesFault>(()=>WithCoordinator(async(s,_,a)=>await s.Snapshot(delivery.SnapshotId,await a.Actor(x.Admin.Id,"read"))));
    }
    [Theory][InlineData("Retryable","RetryScheduled")][InlineData("Rejected","Failed")][InlineData("Ambiguous","Ambiguous")]
    public async Task Delivery_failures_preserve_attempts_and_never_auto_retry_ambiguous(string outcome,string expected)
    {
        var x=await Configuration();var fake=new FakeTransport(outcome);var clock=new MutableClock();var run=await WithCoordinator(async(s,_,a)=>await s.Manual(x.Row.Id,Guid.NewGuid(),await a.Actor(x.Admin.Id,"manual")),fake,clock);await WithCoordinator((s,_,_)=>s.GenerateOne(),fake,clock);await WithCoordinator((s,_,_)=>s.DispatchOne(),fake,clock);
        await using(var db=Db()){var delivery=await db.Set<ReportDelivery>().SingleAsync(d=>d.RunId==run.Id);Assert.Equal(expected,delivery.State);if(outcome=="Ambiguous"){clock.Now=clock.Now.AddDays(1);Assert.False(await WithCoordinator((s,_,_)=>s.DispatchOne(),fake,clock));Assert.Equal(1,fake.Calls);}}
    }
    [Fact]
    public async Task Permission_revoked_before_send_cancels_without_calling_transport()
    {
        var x=await Configuration();var fake=new FakeTransport();var run=await WithCoordinator(async(s,_,a)=>await s.Manual(x.Row.Id,Guid.NewGuid(),await a.Actor(x.Admin.Id,"manual")),fake);await WithCoordinator((s,_,_)=>s.GenerateOne(),fake);
        await using(var core=f.Db()){var user=await core.Users.SingleAsync(u=>u.Id==x.Sale.Id);user.Active=false;await core.SaveChangesAsync();}await WithCoordinator((s,_,_)=>s.DispatchOne(),fake);Assert.Equal(0,fake.Calls);await using var db=Db();Assert.Equal("Cancelled",(await db.Set<ReportDelivery>().SingleAsync(d=>d.RunId==run.Id)).State);
    }
    [Fact]
    public async Task Same_name_users_and_CC_keep_separate_UUID_and_BU_scoped_snapshots()
    {
        var admin=await f.User("admin");var first=await f.User();var second=await f.User("manager");var inactive=await f.User(active:false);Guid one,two;
        await using(var core=f.Db()){
            var u1=new BusinessUnit{CompanyId=Co,Code="REPORT-A",Name="Synthetic A",Line="Test",Location="Test"};var u2=new BusinessUnit{CompanyId=Co,Code="REPORT-B",Name="Synthetic B",Line="Test",Location="Test"};core.AddRange(u1,u2);one=u1.Id;two=u2.Id;
            (await core.Memberships.SingleAsync(g=>g.UserId==first.Id)).BusinessUnitId=one;(await core.Memberships.SingleAsync(g=>g.UserId==second.Id)).BusinessUnitId=two;await core.SaveChangesAsync();
        }
        await using(var db=Db()){
            foreach(var item in new[]{(first.Id,one,111.11m),(second.Id,two,222.22m)}){
                var customer=new Intech.Sales.Domain.Customer{CompanyId=Co,BusinessUnitId=item.Item2,ScopeKey=item.Item2,OwnerId=item.Id,Name="Synthetic "+item.Item2,NormalizedName=item.Item2.ToString(),TaxCode=item.Item2==one?"9900000001":"9900000002"};db.Add(customer);db.Add(new Intech.Sales.Domain.Opportunity{CompanyId=Co,BusinessUnitId=item.Item2,ScopeKey=item.Item2,OwnerId=item.Id,CustomerId=customer.Id,Name="Synthetic "+item.Item2,Value=item.Item3,Stage="moi",CloseDate=new(2026,12,31)});
            }await db.SaveChangesAsync();
        }
        var definition=Def(first.Id) with{RecipientRoles=["sale"],CcIds=[second.Id],Blocks=[new("Both UUIDs",[first.Id,second.Id])]};
        var configuration=await WithCoordinator(async(s,_,a)=>await s.Configure(null,definition,0,await a.Actor(admin.Id,"scoped-config")));
        var run=await WithCoordinator(async(s,_,a)=>await s.Manual(configuration.Id,Guid.NewGuid(),await a.Actor(admin.Id,"manual")));await WithCoordinator((s,_,_)=>s.GenerateOne());
        await using var result=Db();var snapshots=await result.Set<ReportSnapshot>().Where(s=>s.RunId==run.Id).ToArrayAsync();Assert.Equal(2,snapshots.Length);Assert.DoesNotContain(snapshots,s=>s.RecipientId==inactive.Id);Assert.Equal(first.DisplayName,second.DisplayName);
        foreach(var snapshot in snapshots){var report=JsonSerializer.Deserialize<StructuredReport>(snapshot.Data,ReportAccess.Json)!;Assert.Single(report.Metrics.Salespeople);Assert.Equal(snapshot.RecipientId,report.Metrics.Salespeople[0].OwnerId);Assert.Equal(snapshot.RecipientId==first.Id?111.11m:222.22m,report.Metrics.ActivePipeline);Assert.Single(report.Metrics.BusinessUnits);Assert.Equal((snapshot.RecipientId==first.Id?one:two).ToString(),report.Metrics.BusinessUnits[0].Key);}
        Assert.True((await result.Set<ReportDelivery>().SingleAsync(d=>d.RunId==run.Id&&d.RecipientId==second.Id)).Copy);
    }
    [Fact]
    public async Task Scheduled_slots_are_durable_concurrent_and_no_historical_replay_occurs()
    {
        var x=await Configuration();var clock=new MutableClock();await WithCoordinator(async(s,db,a)=>{var row=await db.Set<ReportConfiguration>().SingleAsync(c=>c.Id==x.Row.Id);var d=ReportAccess.Definition(row) with{Enabled=true};await s.Configure(row.Id,d,row.Version,await a.Actor(x.Admin.Id,"enable"));row.ActivatedAt=clock.Now.AddHours(-1);await db.SaveChangesAsync();return true;},clock:clock);
        await Task.WhenAll(WithCoordinator((s,_,_)=>s.EvaluateSchedules(),clock:clock),WithCoordinator((s,_,_)=>s.EvaluateSchedules(),clock:clock));await using(var db=Db())Assert.Equal(1,await db.Set<ReportRun>().CountAsync(r=>r.ConfigurationId==x.Row.Id));
        clock.Now=clock.Now.AddHours(5);await WithCoordinator((s,_,_)=>s.EvaluateSchedules(),clock:clock);await using(var db=Db())Assert.Equal(2,await db.Set<ReportRun>().CountAsync(r=>r.ConfigurationId==x.Row.Id));
        clock.Now=clock.Now.AddDays(1).AddHours(1);await WithCoordinator((s,_,_)=>s.EvaluateSchedules(),clock:clock);await using(var db=Db())Assert.Equal(2,await db.Set<ReportRun>().CountAsync(r=>r.ConfigurationId==x.Row.Id));
    }
}
