using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Notifications;
using Intech.Sales.Application;
using Intech.Sales.Automation;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Intech.IntegrationTests;

[Trait("Category","Docker")]
public sealed class NotificationPlatformTests:IAsyncLifetime
{
    private readonly CoreFixture f=new();private readonly Clock clock=new();private readonly FakePush push=new();private static readonly Guid Co=CoreBootstrap.CompanyId("ISV");private int tax=970000;
    private sealed class Clock:TimeProvider{public DateTimeOffset Now=DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());public override DateTimeOffset GetUtcNow()=>Now;}
    private sealed class FakePush:INotificationPushTransport{public string Mode=>"SyntheticFake";public string Result="Accepted";public int Calls;public Task<PushOutcome> Send(PushEnvelope envelope,CancellationToken ct){Interlocked.Increment(ref Calls);return Task.FromResult(new PushOutcome(Result,Result=="Accepted"?null:"synthetic_test",Result=="Retryable"?TimeSpan.FromSeconds(120):null));}}
    private IConfiguration Config()=>new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"ConnectionStrings:Postgres",f.Pg.GetConnectionString()},{"Notifications:Transport","SyntheticFake"},{"Notifications:WorkerEnabled","true"}}).Build();
    private NotificationDbContext Db()=>new(new DbContextOptionsBuilder<NotificationDbContext>().UseNpgsql(f.Pg.GetConnectionString(),n=>n.MigrationsHistoryTable("__NotificationMigrationsHistory","notifications")).Options);
    private SalesDbContext Sales()=>new(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(f.Pg.GetConnectionString(),n=>n.MigrationsHistoryTable("__SalesMigrationsHistory","sales")).Options);
    public async Task InitializeAsync(){await f.InitializeAsync();await using var sales=Sales();await sales.Database.MigrateAsync();await using var db=Db();await db.Database.MigrateAsync();}
    public Task DisposeAsync()=>f.DisposeAsync();
    private async Task<T> Use<T>(Func<NotificationCoordinator,NotificationDbContext,Task<T>> action)
    {
        await using var db=Db();await using var salesDb=Sales();await using var core=f.Db();var service=new SalesService(salesDb,core,clock);var alerts=new AlertEngine(salesDb,service,clock);var source=new SalesNotificationSource(salesDb,service,new ReportAccess(core,salesDb),alerts,core);var runtime=new NotificationRuntime(Config(),"Test");var secrets=new NotificationSecrets(runtime);var device=new NotificationDevices(db,runtime,secrets,clock);return await action(new(db,source,device,secrets,push,runtime,clock),db);
    }
    private async Task<HttpClient> Client(CoreUser user)
    {
        var factory=f.Factory.WithWebHostBuilder(b=>b.ConfigureAppConfiguration((_,c)=>c.AddConfiguration(Config())).ConfigureServices(s=>{s.RemoveAll<TimeProvider>();s.AddSingleton<TimeProvider>(clock);}));var c=factory.CreateClient(new WebApplicationFactoryClientOptions{AllowAutoRedirect=false});await CoreFixture.Csrf(c);Assert.Equal(HttpStatusCode.OK,(await c.PostAsJsonAsync("/api/auth/login",new{username=user.Username,password=f.Initial})).StatusCode);await CoreFixture.Csrf(c);return c;
    }
    private async Task<(Opportunity Row,OpportunityInput Input)> Opportunity(CoreUser owner,DateOnly? close=null)
    {
        using var c=await Client(owner);var customerInput=SalesPlatformTests.CustomerInput(owner.Id) with{TaxCode=Interlocked.Increment(ref tax).ToString("D10",global::System.Globalization.CultureInfo.InvariantCulture)};var response=await c.PostAsJsonAsync("/api/sales/customers",customerInput);Assert.Equal(HttpStatusCode.OK,response.StatusCode);var customer=(await response.Content.ReadFromJsonAsync<Customer>())!;
        var input=SalesPlatformTests.OpportunityInput(customer,owner.Id) with{CloseDate=close??DateOnly.FromDateTime(clock.Now.UtcDateTime).AddDays(-1),NextAction="Synthetic follow-up",NextDate=null};response=await c.PostAsJsonAsync("/api/sales/opportunities",input);Assert.Equal(HttpStatusCode.OK,response.StatusCode);return((await response.Content.ReadFromJsonAsync<Opportunity>())!,input);
    }
    private Task<NotificationPolicy> Policy(CoreUser manager,bool pushEnabled=false)=>Use(async(s,_)=>await s.Configure(null,manager.Id,new(Co,null,true,30,["over","due","stale"],["sale","manager","director"],pushEnabled),0));
    private async Task Initialize(NotificationPolicy policy,CoreUser manager,bool include=false)=>_ =await Use(async(s,_)=>await s.Initialize(policy.Id,manager.Id,include,false,200,true));
    private async Task Drain(){for(var i=0;i<10;i++)if(!await Use((s,_)=>s.ProcessEvent()))break;}
    private static SubscriptionInput Subscription()=>new("https://push.example.invalid/subscriptions/"+Guid.NewGuid().ToString("N"),PublicKey(),Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)).TrimEnd('=').Replace('+','-').Replace('/','_'),"Synthetic browser",true);
    private static string PublicKey(){using var k=ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);var p=k.ExportParameters(false);return Convert.ToBase64String(new byte[]{4}.Concat(p.Q.X!).Concat(p.Q.Y!).ToArray()).TrimEnd('=').Replace('+','-').Replace('/','_');}
    private static async Task<JsonElement> Register(HttpClient c,SubscriptionInput input){Assert.Equal(HttpStatusCode.NoContent,(await c.PostAsync("/api/notifications/devices/browser",null)).StatusCode);var r=await c.PostAsJsonAsync("/api/notifications/devices",input);Assert.Equal(HttpStatusCode.OK,r.StatusCode);return await r.Content.ReadFromJsonAsync<JsonElement>();}
    [Fact]
    public async Task Controlled_scan_updates_only_checkpoint_and_issue_observation_without_business_or_configuration_version_changes()
    {
        var manager=await f.User("manager");var sale=await f.User();var opportunity=await Opportunity(sale);var policy=await Policy(manager);await Initialize(policy,manager);
        string businessBefore;long version;DateTimeOffset? lastSeen;
        await using(var sales=Sales()){businessBefore=Intech.DataMigration.LegacyApplicationImport.TargetHash(await sales.Opportunities.AsNoTracking().SingleAsync(o=>o.Id==opportunity.Row.Id));lastSeen=await sales.Set<AlertIssue>().Where(i=>i.OpportunityId==opportunity.Row.Id).MaxAsync(i=>(DateTimeOffset?)i.LastSeen);}
        await using(var db=Db())version=(await db.Policies.AsNoTracking().SingleAsync(p=>p.Id==policy.Id)).Version;
        clock.Now=clock.Now.AddMinutes(2);await Use((s,_)=>s.ScanDue(policy.Id,manager.Id));
        await using(var sales=Sales()){Assert.Equal(businessBefore,Intech.DataMigration.LegacyApplicationImport.TargetHash(await sales.Opportunities.AsNoTracking().SingleAsync(o=>o.Id==opportunity.Row.Id)));Assert.True(await sales.Set<AlertIssue>().Where(i=>i.OpportunityId==opportunity.Row.Id).AnyAsync(i=>i.LastSeen>lastSeen));}
        await using(var db=Db()){var current=await db.Policies.AsNoTracking().SingleAsync(p=>p.Id==policy.Id);Assert.Equal(version,current.Version);Assert.Equal(clock.Now.AddSeconds(current.ScanSeconds),current.NextScanAt);Assert.Equal(0,await db.Events.CountAsync());}
    }
    [Fact]
    public async Task Concurrent_scans_resolve_recur_and_keep_inbox_read_state_independent_with_role_and_UUID_isolation()
    {
        var manager=await f.User("manager");var sale=await f.User();var director=await f.User("director");var admin=await f.User("admin");var viewer=await f.User("viewer");var other=await f.User(company:CoreBootstrap.CompanyId("INSTI"));var inactive=await f.User(active:false);var policy=await Policy(manager);await Initialize(policy,manager);var opportunity=await Opportunity(sale);
        await Task.WhenAll(Use((s,_)=>s.ScanDue(policy.Id,manager.Id)),Use((s,_)=>s.ScanDue(policy.Id,manager.Id)));await Drain();await using(var db=Db()){Assert.Equal(1,await db.Events.CountAsync());var users=await db.Inbox.Select(i=>i.UserId).ToArrayAsync();Assert.Equal(3,users.Length);Assert.Contains(sale.Id,users);Assert.Contains(manager.Id,users);Assert.Contains(director.Id,users);Assert.DoesNotContain(f.Director,users);Assert.DoesNotContain(admin.Id,users);Assert.DoesNotContain(viewer.Id,users);Assert.DoesNotContain(other.Id,users);Assert.DoesNotContain(inactive.Id,users);}
        using var saleClient=await Client(sale);using var managerClient=await Client(manager);var list=await saleClient.GetFromJsonAsync<NotificationPage<InboxRow>>("/api/notifications");var id=list!.Items.Single().Id;
        Assert.Equal(HttpStatusCode.NotFound,(await managerClient.GetAsync("/api/notifications/"+id)).StatusCode);Assert.Equal(HttpStatusCode.NoContent,(await saleClient.PostAsync("/api/notifications/"+id+"/read",null)).StatusCode);Assert.Equal(HttpStatusCode.NoContent,(await saleClient.PostAsync("/api/notifications/"+id+"/read",null)).StatusCode);
        Assert.Equal(0,(await saleClient.GetFromJsonAsync<JsonElement>("/api/notifications/unread-count")).GetProperty("count").GetInt32());Assert.Equal(1,(await managerClient.GetFromJsonAsync<JsonElement>("/api/notifications/unread-count")).GetProperty("count").GetInt32());
        await using(var sales=Sales())Assert.True(await sales.Set<AlertIssue>().AnyAsync(i=>i.Code=="overdue_close"&&i.Active));
        Assert.Equal(HttpStatusCode.OK,(await SalesPlatformTests.Command(saleClient,HttpMethod.Put,"/api/sales/opportunities/"+opportunity.Row.Id,opportunity.Input with{CloseDate=DateOnly.FromDateTime(clock.Now.UtcDateTime).AddDays(10)},opportunity.Row.Version)).StatusCode);await Use((s,_)=>s.ScanDue(policy.Id,manager.Id));
        var detail=await saleClient.GetFromJsonAsync<JsonElement>("/api/notifications/"+id);Assert.False(detail.GetProperty("conditionActive").GetBoolean());Assert.NotEqual(JsonValueKind.Null,detail.GetProperty("readAt").ValueKind);
        await using(var sales=Sales()){var row=await sales.Opportunities.SingleAsync(o=>o.Id==opportunity.Row.Id);row.CloseDate=DateOnly.FromDateTime(clock.Now.UtcDateTime).AddDays(-1);await sales.SaveChangesAsync();}
        await Use((s,_)=>s.ScanDue(policy.Id,manager.Id));await Drain();await using(var db=Db()){Assert.Equal(2,await db.Events.CountAsync());Assert.Equal(6,await db.Inbox.CountAsync());Assert.Equal(2,await db.Events.MaxAsync(e=>e.Occurrence));}
        Assert.Equal(0,await Use((s,_)=>s.ScanDue(policy.Id,manager.Id)));await saleClient.PostAsJsonAsync("/api/notifications/read-all",new InboxFilter());Assert.Equal(0,(await saleClient.GetFromJsonAsync<JsonElement>("/api/notifications/unread-count")).GetProperty("count").GetInt32());Assert.Equal(2,(await managerClient.GetFromJsonAsync<JsonElement>("/api/notifications/unread-count")).GetProperty("count").GetInt32());
    }
    [Fact]
    public async Task Baseline_is_explicit_idempotent_and_does_not_replay_historical_issues_or_drafts()
    {
        var manager=await f.User("manager");var sale=await f.User();await Opportunity(sale);var p=await Policy(manager);Assert.Equal(0,await Use((s,_)=>s.ScanDue()));await Drain();await using(var db=Db())Assert.Equal(0,await db.Inbox.CountAsync());await Initialize(p,manager);await Use((s,_)=>s.ScanDue(p.Id,manager.Id));await Drain();await using(var db=Db())Assert.Equal(0,await db.Events.CountAsync());await Initialize(p,manager,true);await using(var db=Db())Assert.Equal(0,await db.Events.CountAsync());
        using var c=await Client(sale);await c.PostAsJsonAsync("/api/sales/drafts",new DraftInput(null,null,new(){{"name","Synthetic draft excluded"}}));await Use((s,_)=>s.ScanDue(p.Id,manager.Id));await Drain();await using(var db=Db())Assert.Equal(0,await db.Inbox.CountAsync());
    }
    [Fact]
    public async Task Subscription_binding_renewal_revocation_logout_and_redaction_are_enforced()
    {
        var a=await f.User();var b=await f.User();using var first=await Client(a);using var other=await Client(b);var input=Subscription();var registered=await Register(first,input);var id=registered.GetProperty("id").GetGuid();await other.PostAsync("/api/notifications/devices/browser",null);
        Assert.Equal(HttpStatusCode.Conflict,(await other.PostAsJsonAsync("/api/notifications/devices",input with{Endpoint=input.Endpoint.Replace("push.example.invalid","PUSH.EXAMPLE.INVALID",StringComparison.Ordinal)})).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await SalesPlatformTests.Command(other,HttpMethod.Delete,"/api/notifications/devices/"+id,null,1)).StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionRequired,(await first.PostAsJsonAsync("/api/notifications/devices",input)).StatusCode);Assert.Equal(HttpStatusCode.OK,(await SalesPlatformTests.Command(first,HttpMethod.Post,"/api/notifications/devices",input,1)).StatusCode);
        var publicList=await first.GetStringAsync("/api/notifications/devices");Assert.True(!publicList.Contains(input.Endpoint,StringComparison.Ordinal)&&!publicList.Contains(input.Auth,StringComparison.Ordinal)&&!publicList.Contains(input.P256dh,StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.BadRequest,(await first.PostAsJsonAsync("/api/notifications/devices",input with{Endpoint="http://127.0.0.1/internal"})).StatusCode);Assert.Equal(HttpStatusCode.NoContent,(await first.PostAsync("/api/auth/logout",null)).StatusCode);await using var db=Db();var device=await db.Devices.SingleAsync(d=>d.Id==id);Assert.NotNull(device.RevokedAt);Assert.Empty(device.ProtectedSubscription);Assert.False(device.PushEnabled);
    }
    [Theory][InlineData("Accepted","Accepted")][InlineData("Retryable","RetryScheduled")][InlineData("Expired","Expired")][InlineData("Failed","Failed")][InlineData("Ambiguous","Ambiguous")]
    public async Task Durable_push_dispatch_handles_provider_states_and_concurrent_claims(string outcome,string state)
    {
        var manager=await f.User("manager");var sale=await f.User();using var c=await Client(sale);await Register(c,Subscription());Assert.Equal(HttpStatusCode.OK,(await SalesPlatformTests.Command(c,HttpMethod.Put,"/api/notifications/preferences",new PreferenceInput(true,true,["over","due","stale"]),0)).StatusCode);var p=await Policy(manager,true);await Initialize(p,manager);await Opportunity(sale);await Use((s,_)=>s.ScanDue(p.Id,manager.Id));await Drain();push.Result=outcome;
        await Task.WhenAll(Use((s,_)=>s.Dispatch()),Use((s,_)=>s.Dispatch()));Assert.Equal(1,push.Calls);await using var db=Db();var delivery=await db.Deliveries.SingleAsync();Assert.Equal(state,delivery.State);Assert.Equal(1,await db.Attempts.CountAsync());if(state=="Expired"){Assert.NotNull((await db.Devices.SingleAsync()).RevokedAt);Assert.Empty((await db.Devices.SingleAsync()).ProtectedSubscription);}if(state=="RetryScheduled")Assert.True(delivery.NextAttemptAt>=clock.Now.AddSeconds(120));if(state=="Ambiguous"){clock.Now=clock.Now.AddMinutes(3);Assert.False(await Use((s,_)=>s.Dispatch()));Assert.Equal(1,push.Calls);}
    }
    [Fact]
    public async Task Leases_retry_limit_manual_ambiguity_and_partial_device_failure_preserve_other_devices()
    {
        var manager=await f.User("manager");var sale=await f.User();using var c=await Client(sale);await Register(c,Subscription());await Register(c,Subscription());await SalesPlatformTests.Command(c,HttpMethod.Put,"/api/notifications/preferences",new PreferenceInput(true,true,["over"]),0);var p=await Policy(manager,true);await Initialize(p,manager);await Opportunity(sale);await Use((s,_)=>s.ScanDue(p.Id,manager.Id));
        await using(var db=Db()){var item=await db.Events.SingleAsync();item.State="Processing";item.Attempts=1;item.LeaseToken=Guid.NewGuid();item.LeaseUntil=clock.Now.AddMinutes(-1);await db.SaveChangesAsync();}
        await Drain();await using(var db=Db()){Assert.Equal(2,(await db.Events.SingleAsync()).Attempts);Assert.Equal(2,await db.Deliveries.CountAsync());}
        push.Result="Expired";await Use((s,_)=>s.Dispatch());push.Result="Accepted";await Use((s,_)=>s.Dispatch());await using(var db=Db()){Assert.Equal(1,await db.Deliveries.CountAsync(d=>d.State=="Expired"));Assert.Equal(1,await db.Deliveries.CountAsync(d=>d.State=="Accepted"));}
        // Explicitly emulate a crashed attempt after dispatch claim. Recovery must not guess that nothing was sent.
        Guid deliveryId;await using(var db=Db()){var delivery=await db.Deliveries.SingleAsync(d=>d.State=="Accepted");deliveryId=delivery.Id;delivery.State="Processing";delivery.LeaseToken=Guid.NewGuid();delivery.LeaseUntil=clock.Now.AddSeconds(-1);await db.SaveChangesAsync();}
        Assert.True(await Use((s,_)=>s.Dispatch()));Assert.Equal(2,push.Calls);await using(var db=Db())Assert.Equal("Ambiguous",(await db.Deliveries.SingleAsync(d=>d.Id==deliveryId)).State);
        long version;await using(var db=Db())version=(await db.Deliveries.SingleAsync(d=>d.Id==deliveryId)).Version;
        Assert.Equal(HttpStatusCode.Conflict,(await SalesPlatformTests.Command(c,HttpMethod.Post,"/api/notifications/deliveries/"+deliveryId+"/retry",new{acknowledgePossibleDuplicate=false},version)).StatusCode);Assert.Equal(HttpStatusCode.NoContent,(await SalesPlatformTests.Command(c,HttpMethod.Post,"/api/notifications/deliveries/"+deliveryId+"/retry",new{acknowledgePossibleDuplicate=true},version)).StatusCode);
        push.Result="Retryable";for(var i=0;i<4;i++){Assert.True(await Use((s,_)=>s.Dispatch()));clock.Now=clock.Now.AddHours(1);}await using(var db=Db()){var delivery=await db.Deliveries.SingleAsync(d=>d.Id==deliveryId);Assert.Equal("Failed",delivery.State);Assert.Equal(5,delivery.AttemptCount);Assert.Equal(5,await db.Attempts.CountAsync(a=>a.DeliveryId==deliveryId));}
    }
    [Fact]
    public async Task Same_name_BU_recipients_and_duplicate_grants_are_scoped_and_archived_terminal_records_are_excluded()
    {
        var manager=await f.User("manager");var a=await f.User();var b=await f.User("manager");var p=await Policy(manager);await Initialize(p,manager);var opportunity=await Opportunity(a);Guid unit;
        await using(var core=f.Db()){var bu=new BusinessUnit{CompanyId=Co,Code="PUSH-BU",Name="Synthetic notification BU",Line="Test",Location="Test"};core.Add(bu);unit=bu.Id;(await core.Memberships.SingleAsync(g=>g.UserId==b.Id)).BusinessUnitId=unit;core.Memberships.Add(new(){UserId=manager.Id,CompanyId=Co,BusinessUnitId=unit});await core.SaveChangesAsync();}
        await Use((s,_)=>s.ScanDue(p.Id,manager.Id));await Drain();await using(var db=Db()){Assert.Equal(2,await db.Inbox.CountAsync());Assert.False(await db.Inbox.AnyAsync(i=>i.UserId==b.Id));Assert.Equal(1,await db.Inbox.CountAsync(i=>i.UserId==manager.Id));}
        await using(var db=Sales()){var row=await db.Opportunities.SingleAsync(o=>o.Id==opportunity.Row.Id);row.Archived=true;await db.SaveChangesAsync();}await Use((s,_)=>s.ScanDue(p.Id,manager.Id));await using(var db=Sales())Assert.False(await db.Set<AlertIssue>().AnyAsync(i=>i.Active));
        await using(var db=Sales()){var row=await db.Opportunities.SingleAsync(o=>o.Id==opportunity.Row.Id);row.Archived=false;row.Stage="trung";await db.SaveChangesAsync();}await Use((s,_)=>s.ScanDue(p.Id,manager.Id));await Drain();await using(var db=Db())Assert.Equal(1,await db.Events.CountAsync());
    }
    [Fact]
    public async Task Revoked_resource_authorization_blocks_history_deep_links_and_pending_push()
    {
        var manager=await f.User("manager");var sale=await f.User();using var c=await Client(sale);await Register(c,Subscription());await SalesPlatformTests.Command(c,HttpMethod.Put,"/api/notifications/preferences",new PreferenceInput(true,true,["over"]),0);var p=await Policy(manager,true);await Initialize(p,manager);await Opportunity(sale);await Use((s,_)=>s.ScanDue(p.Id,manager.Id));await Drain();Guid inbox;await using(var db=Db())inbox=await db.Inbox.Where(i=>i.UserId==sale.Id).Select(i=>i.Id).SingleAsync();
        await using(var core=f.Db()){core.Memberships.RemoveRange(await core.Memberships.Where(g=>g.UserId==sale.Id).ToArrayAsync());core.Memberships.Add(new(){UserId=sale.Id,CompanyId=CoreBootstrap.CompanyId("INSTI")});await core.SaveChangesAsync();}
        Assert.Equal(HttpStatusCode.NotFound,(await c.GetAsync("/api/notifications/"+inbox)).StatusCode);await Use((s,_)=>s.Dispatch());Assert.Equal(0,push.Calls);await using(var db=Db())Assert.Equal("Cancelled",(await db.Deliveries.SingleAsync()).State);
    }
}
