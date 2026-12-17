using Intech.BuildingBlocks.Core;
using Intech.Sales.Application;
using Intech.Sales.Automation;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Intech.IntegrationTests;

[Trait("Category","Docker")]
public sealed class AutomationRecoveryTests:IAsyncLifetime
{
    private readonly CoreFixture f=new();private readonly Clock clock=new();private readonly Transport transport=new();private Guid configuration;private Guid admin;private Guid recipient;
    private sealed class Clock:TimeProvider{public DateTimeOffset Now=DateTimeOffset.Parse("2026-12-16T01:00:00Z",global::System.Globalization.CultureInfo.InvariantCulture);public override DateTimeOffset GetUtcNow()=>Now;}
    private sealed class Transport:IReportEmailTransport{public string Mode=>"SyntheticFake";public string Result="Accepted";public int Calls;public Task<TransportResult> Send(EmailEnvelope e,CancellationToken ct){Calls++;return Task.FromResult(new TransportResult(Result));}}
    private SalesDbContext Db()=>new(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(f.Pg.GetConnectionString(),n=>n.MigrationsHistoryTable("__SalesMigrationsHistory","sales")).Options);
    private async Task<T> Use<T>(Func<ReportCoordinator,SalesDbContext,ReportAccess,AlertEngine,SalesService,Task<T>> action){await using var db=Db();await using var core=f.Db();var sales=new SalesService(db,core,clock);var alerts=new AlertEngine(db,sales,clock);var reports=new SalesReports(db,core,sales,clock,alerts);var access=new ReportAccess(core,db);var engine=new ReportEngine(db,sales,reports,alerts,clock);return await action(new(db,access,engine,alerts,transport,clock,new ConfigurationBuilder().Build()),db,access,alerts,sales);}
    public async Task InitializeAsync(){await f.InitializeAsync();await using(var db=Db())await db.Database.MigrateAsync();admin=(await f.User("admin")).Id;recipient=(await f.User()).Id;configuration=await Use(async(s,_,access,_,_)=>{var d=new ReportDefinition("Recovery",CoreBootstrap.CompanyId("ISV"),null,false,[8],[1,2,3,4,5],"Asia/Ho_Chi_Minh",["over","sales"],[],[recipient],[],"Báo cáo","Mở đầu","Kết",true,[],[]);return(await s.Configure(null,d,0,await access.Actor(admin,"setup"))).Id;});}
    public Task DisposeAsync()=>f.DisposeAsync();
    private Task<ReportRun> Queue()=>Use(async(s,_,a,_,_)=>await s.Manual(configuration,Guid.NewGuid(),await a.Actor(admin,"queue")));
    [Fact]
    public async Task Expired_generation_lease_recovers_and_expired_delivery_lease_becomes_ambiguous()
    {
        var run=await Queue();await using(var db=Db()){var row=await db.Set<ReportRun>().SingleAsync(r=>r.Id==run.Id);row.State="Processing";row.LeaseToken=Guid.NewGuid();row.LeaseUntil=clock.Now.AddMinutes(-1);row.Attempts=1;await db.SaveChangesAsync();}
        Assert.True(await Use((s,_,_,_,_)=>s.GenerateOne()));Guid id;
        await using(var db=Db()){var delivery=await db.Set<ReportDelivery>().SingleAsync(d=>d.RunId==run.Id);id=delivery.Id;delivery.State="Processing";delivery.LeaseToken=Guid.NewGuid();delivery.LeaseUntil=clock.Now.AddMinutes(-1);delivery.AttemptCount=1;db.Add(new DeliveryAttempt{DeliveryId=id,Number=1,StartedAt=clock.Now.AddMinutes(-2),CorrelationId="synthetic-crash"});await db.SaveChangesAsync();}
        Assert.True(await Use((s,_,_,_,_)=>s.DispatchOne()));Assert.Equal(0,transport.Calls);await using(var db=Db())Assert.Equal("Ambiguous",(await db.Set<ReportDelivery>().SingleAsync(d=>d.Id==id)).State);
        await Assert.ThrowsAsync<SalesFault>(()=>Use(async(s,db,a,_,_)=>{var d=await db.Set<ReportDelivery>().SingleAsync(d=>d.Id==id);await s.Retry(id,d.Version,false,await a.Actor(admin,"retry"));return true;}));
        await Use(async(s,db,a,_,_)=>{var d=await db.Set<ReportDelivery>().SingleAsync(d=>d.Id==id);await s.Retry(id,d.Version,true,await a.Actor(admin,"reviewed-retry"));return true;});Assert.True(await Use((s,_,_,_,_)=>s.DispatchOne()));Assert.Equal(1,transport.Calls);
    }
    [Fact]
    public async Task Retryable_delivery_uses_persisted_backoff_and_reaches_terminal_limit()
    {
        transport.Result="Retryable";var run=await Queue();await Use((s,_,_,_,_)=>s.GenerateOne());for(var i=0;i<5;i++){Assert.True(await Use((s,_,_,_,_)=>s.DispatchOne()));if(i<4)Assert.False(await Use((s,_,_,_,_)=>s.DispatchOne()));clock.Now=clock.Now.AddDays(1);}
        await using var db=Db();var delivery=await db.Set<ReportDelivery>().SingleAsync(d=>d.RunId==run.Id);Assert.Equal("Failed",delivery.State);Assert.Equal(5,delivery.AttemptCount);Assert.Equal(5,await db.Set<DeliveryAttempt>().CountAsync(a=>a.DeliveryId==delivery.Id));
    }
    [Fact]
    public async Task Stable_alert_issue_resolves_and_recurs_without_duplicate_rows_or_draft_inclusion()
    {
        var id=await Use(async(_,db,a,_,sales)=>{var actor=await a.Actor(recipient,"create");var customer=await sales.CreateCustomer(SalesPlatformTests.CustomerInput(recipient),actor);var opportunity=await sales.CreateOpportunity(SalesPlatformTests.OpportunityInput(customer,recipient) with{NextAction="",NextDate=null},actor);return opportunity.Id;});
        await Use(async(_,_,a,alerts,_)=>await alerts.Reconcile(await a.Actor(admin,"scan")));Guid issueId;
        await using(var db=Db()){var issue=await db.Set<AlertIssue>().SingleAsync(i=>i.OpportunityId==id&&i.Code=="missing_plan");issueId=issue.Id;Assert.True(issue.Active);var d=await db.Opportunities.SingleAsync(d=>d.Id==id);d.NextAction="Now planned";await db.SaveChangesAsync();}
        await Use(async(_,_,a,alerts,_)=>await alerts.Reconcile(await a.Actor(admin,"scan")));await using(var db=Db()){Assert.False((await db.Set<AlertIssue>().SingleAsync(i=>i.Id==issueId)).Active);var d=await db.Opportunities.SingleAsync(d=>d.Id==id);d.NextAction="";await db.SaveChangesAsync();}
        await Task.WhenAll(Use(async(_,_,a,alerts,_)=>await alerts.Reconcile(await a.Actor(admin,"scan"))),Use(async(_,_,a,alerts,_)=>await alerts.Reconcile(await a.Actor(admin,"scan"))));await using(var db=Db()){var issue=await db.Set<AlertIssue>().SingleAsync(i=>i.Id==issueId);Assert.True(issue.Active);Assert.Equal(2,issue.Episode);Assert.Equal(1,await db.Set<AlertIssue>().CountAsync(i=>i.OpportunityId==id&&i.Code=="missing_plan"));}
    }
}
