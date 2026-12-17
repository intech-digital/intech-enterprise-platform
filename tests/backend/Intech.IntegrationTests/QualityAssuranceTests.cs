using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Notifications;
using Intech.Sales.Application;
using Intech.Sales.Automation;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace Intech.IntegrationTests;

[Trait("Category","Docker")]
public sealed class QualityAssuranceTests(CoreFixture f):IClassFixture<CoreFixture>,IAsyncLifetime
{
    private static readonly Guid Co=CoreBootstrap.CompanyId("ISV");
    private SalesDbContext Sales(DbCommandInterceptor? counter=null)
    {var b=new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(f.Pg.GetConnectionString(),n=>n.MigrationsHistoryTable("__SalesMigrationsHistory","sales"));if(counter!=null)b.AddInterceptors(counter);return new(b.Options);}
    public async Task InitializeAsync(){await using var db=Sales();await db.Database.MigrateAsync();await using var notification=new NotificationDbContext(new DbContextOptionsBuilder<NotificationDbContext>().UseNpgsql(f.Pg.GetConnectionString(),n=>n.MigrationsHistoryTable("__NotificationMigrationsHistory","notifications")).Options);await notification.Database.MigrateAsync();}
    public Task DisposeAsync()=>Task.CompletedTask;
    [Fact]
    public async Task Null_membership_element_is_validation_error_and_never_partially_creates_user()
    {
        using var c=await f.Client("fixture-director",f.Changed);var name="qa-"+Guid.NewGuid().ToString("N");
        var r=await c.PostAsJsonAsync("/api/core/users",new{username=name,displayName="QA synthetic",role="sale",active=true,memberships=new object?[]{null},initialPassword=f.Initial});
        Assert.Equal(HttpStatusCode.BadRequest,r.StatusCode);await using var db=f.Db();Assert.False(await db.Users.AnyAsync(u=>u.Username==name));
    }
    [Fact]
    public async Task Unknown_properties_invalid_JSON_and_search_injection_cannot_bypass_scope_or_write_data()
    {
        var u=await f.User();using var c=await f.Client(u.Username,f.Initial);
        using(var body=new StringContent("{invalid",System.Text.Encoding.UTF8,"application/json"))Assert.Equal(HttpStatusCode.BadRequest,(await c.PostAsync("/api/sales/customers",body)).StatusCode);
        var input=JsonSerializer.SerializeToNode(SalesPlatformTests.CustomerInput(u.Id),new JsonSerializerOptions(JsonSerializerDefaults.Web))!.AsObject();input["role"]="director";
        Assert.Equal(HttpStatusCode.BadRequest,(await c.PostAsJsonAsync("/api/sales/customers",input)).StatusCode);
        var list=await c.GetFromJsonAsync<JsonElement>("/api/sales/customers?search="+Uri.EscapeDataString("' OR 1=1; SELECT pg_sleep(1); --"));Assert.Equal(0,list.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest,(await c.GetAsync("/api/sales/customers?page=-1")).StatusCode);Assert.Equal(HttpStatusCode.BadRequest,(await c.GetAsync("/api/sales/opportunities?size=100000")).StatusCode);
    }
    [Fact]
    public async Task Login_rate_limiter_bounds_unknown_account_attempts_without_creating_sessions()
    {
        using var c=await f.Client();var codes=new List<HttpStatusCode>();for(var i=0;i<21;i++)codes.Add((await c.PostAsJsonAsync("/api/auth/login",new{username="qa-absent-account",password="synthetic-invalid"})).StatusCode);
        Assert.Equal(20,codes.Count(s=>s==HttpStatusCode.Unauthorized));Assert.Equal(HttpStatusCode.TooManyRequests,codes.Last());
    }
    private sealed class Counter:DbCommandInterceptor
    {public int Reads;public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,CommandEventData data,InterceptionResult<DbDataReader> result,CancellationToken ct=default){Reads++;return ValueTask.FromResult(result);}}
    [Fact]
    public async Task Notification_recipient_resolution_is_bounded_SQL_with_current_roles_owners_and_explicit_grants()
    {
        var owner=await f.User();var manager=await f.User("manager");var director=await f.User("director");var admin=await f.User("admin");var viewer=await f.User("viewer");var unrelated=await f.User();var cross=await f.User(company:CoreBootstrap.CompanyId("INSTI"));
        await using var core=f.Db();await using(var db=Sales()){var s=new SalesService(db,core,TimeProvider.System);var a=new SalesActor(owner,await core.Memberships.Where(m=>m.UserId==owner.Id).ToArrayAsync(),"qa-notification");var customer=await s.CreateCustomer(SalesPlatformTests.CustomerInput(owner.Id),a);var opportunity=await s.CreateOpportunity(SalesPlatformTests.OpportunityInput(customer,owner.Id),a);
            var count=new Counter();await using var measured=Sales(count);var service=new SalesService(measured,core,TimeProvider.System);var source=new SalesNotificationSource(measured,service,new ReportAccess(core,measured),new AlertEngine(measured,service,TimeProvider.System),core);
            var policy=new NotificationPolicy{CreatorId=manager.Id,CompanyId=Co,Roles=["director","manager","sale","admin","viewer"]};var item=new NotificationEvent{ResourceKind="opportunity",SourceModule="sales",ResourceId=opportunity.Id,CompanyId=Co,OwnerId=owner.Id};
            var result=await source.Recipients(item,policy);Assert.Contains(owner.Id,result);Assert.Contains(manager.Id,result);Assert.Contains(director.Id,result);foreach(var denied in new[]{admin.Id,viewer.Id,unrelated.Id,cross.Id,f.Director})Assert.DoesNotContain(denied,result);
            Assert.True(count.Reads<=3,"Recipient selection must use bounded set-based reads, not one user lookup and resource query per candidate.");
        }
    }
    [Fact]
    public async Task SQL_audit_trigger_rejects_update_and_delete_even_when_EF_guard_is_bypassed()
    {
        await using var db=f.Db();var id=(await db.AuditEvents.FirstAsync()).Id;
        await Assert.ThrowsAsync<Npgsql.PostgresException>(()=>db.Database.ExecuteSqlInterpolatedAsync($"UPDATE audit.events SET \"Outcome\"='changed' WHERE \"Id\"={id}"));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(()=>db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM audit.events WHERE \"Id\"={id}"));Assert.True(await db.AuditEvents.AnyAsync(a=>a.Id==id));
    }
}
