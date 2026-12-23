using System.Security.Claims;
using System.Security.Cryptography;
using Intech.BuildingBlocks.Core;
using Intech.Notifications;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Notifications;

public sealed record InitializeNotifications(bool IncludeCurrent,bool IncludePush,int Limit,bool ConfirmSynthetic);
public sealed record DevicePreference(bool PushEnabled);
public sealed record PushRetry(bool AcknowledgePossibleDuplicate);
public static class NotificationEndpoints
{
    private const string DeviceCookie="intech.notification-device";
    private static Guid User(HttpContext c)=>Guid.Parse(c.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private static Guid Session(HttpContext c)=>Guid.Parse(c.User.FindFirstValue("sid")!);
    private static string Browser(HttpContext c)=>c.Request.Cookies[DeviceCookie]??"";
    private static long Version(HttpContext c,bool optional=false)
    {
        if(long.TryParse(c.Request.Headers.IfMatch.ToString().Trim('"'),out var value)&&value>=0)return value;
        if(optional&&c.Request.Headers.IfMatch.Count==0)return -1;throw new NotificationFault(428,"notification_version","Cần If-Match hợp lệ;0khi chưa có cấu hình");
    }
    public static void MapNotifications(this WebApplication app)
    {
        var g=app.MapGroup("/api/notifications").RequireAuthorization().WithTags("Notifications");
        g.MapGet("/status",async(NotificationRuntime r,ApplePilotPush pilot,HttpContext c)=>Results.Ok(new{status=r.PublicStatus(await pilot.Available(User(c),c.RequestAborted)),canManage=c.User.IsInRole("director")||c.User.IsInRole("manager")||c.User.IsInRole("admin")}));
        g.MapGet("/public-key",async(NotificationRuntime r,ApplePilotPush pilot,HttpContext c)=>
        {
            var allowed=await pilot.Available(User(c),c.RequestAborted);
            return Results.Ok(new{publicKey=allowed||r.Synthetic?r.PublicKey():null,externalPushAuthorized=allowed});
        });
        g.MapGet("",async(NotificationInboxService service,HttpContext c,string? category=null,bool? read=null,DateOnly? from=null,DateOnly? to=null,int page=1,int size=20)=>Results.Ok(await service.List(User(c),page,size,new(category,read,from,to),c.RequestAborted)));
        g.MapGet("/unread-count",async(NotificationInboxService service,HttpContext c)=>Results.Ok(new{count=await service.Unread(User(c),c.RequestAborted)}));
        g.MapGet("/{id:guid}",async(Guid id,NotificationInboxService service,HttpContext c)=>Results.Ok(await service.Detail(id,User(c),c.RequestAborted)));
        g.MapPost("/{id:guid}/read",async(Guid id,NotificationInboxService service,HttpContext c)=>{await service.MarkRead(id,User(c),c.RequestAborted);return Results.NoContent();});
        g.MapPost("/read-all",async(InboxFilter filter,NotificationInboxService service,HttpContext c)=>Results.Ok(new{updated=await service.MarkAllRead(User(c),filter,c.RequestAborted)}));
        g.MapGet("/preferences",async(NotificationInboxService service,HttpContext c)=>Results.Ok(await service.Preferences(User(c),c.RequestAborted)));
        g.MapPut("/preferences",async(PreferenceInput input,NotificationInboxService service,HttpContext c)=>Results.Ok(await service.SavePreferences(User(c),input,Version(c),c.RequestAborted)));
        g.MapPost("/devices/browser",(HttpContext c)=>{if(Browser(c).Length<40)c.Response.Cookies.Append(DeviceCookie,Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),new(){HttpOnly=true,Secure=c.Request.IsHttps,SameSite=SameSiteMode.Strict,IsEssential=true,Path="/api"});return Results.NoContent();});
        g.MapGet("/devices",async(NotificationDevices service,HttpContext c)=>Results.Ok(await service.List(User(c),Browser(c),Session(c),c.RequestAborted)));
        g.MapPost("/devices",async(SubscriptionInput input,NotificationDevices service,HttpContext c)=>{var v=Version(c,true);return Results.Ok(await service.Register(User(c),Session(c),Browser(c),input,v<0?null:v,c.RequestAborted));});
        g.MapPost("/devices/{id:guid}/test",async(Guid id,ApplePilotPush pilot,HttpContext c)=>
        {
            await pilot.SendTest(User(c),Session(c),Browser(c),id,c.RequestAborted);
            return Results.NoContent();
        });
        g.MapGet("/devices/tests/{id:guid}",async(Guid id,ApplePilotPush pilot,HttpContext c)=>
        {
            await pilot.ConfirmTest(User(c),Session(c),Browser(c),id,c.RequestAborted);
            return Results.NoContent();
        });
        g.MapPut("/devices/{id:guid}",async(Guid id,DevicePreference input,NotificationDevices service,HttpContext c)=>{await service.SetEnabled(id,User(c),input.PushEnabled,Version(c),c.RequestAborted);return Results.NoContent();});
        g.MapDelete("/devices/{id:guid}",async(Guid id,NotificationDevices service,HttpContext c)=>{await service.Revoke(id,User(c),Version(c),c.RequestAborted);return Results.NoContent();});
        g.MapGet("/deliveries/{id:guid}/attempts",async(Guid id,NotificationDbContext db,NotificationInboxService inbox,HttpContext c)=>{var delivery=await db.Deliveries.AsNoTracking().SingleOrDefaultAsync(d=>d.Id==id,c.RequestAborted)??throw new NotificationFault(404,"delivery_missing","Không tìm thấy lượt push");await inbox.Item(delivery.InboxId,User(c),c.RequestAborted);return Results.Ok(await db.Attempts.AsNoTracking().Where(a=>a.DeliveryId==id).OrderBy(a=>a.Number).ToArrayAsync(c.RequestAborted));});
        g.MapPost("/deliveries/{id:guid}/retry",async(Guid id,PushRetry input,NotificationCoordinator service,NotificationInboxService inbox,HttpContext c)=>{await service.Retry(id,User(c),Version(c),input.AcknowledgePossibleDuplicate,inbox,c.RequestAborted);return Results.NoContent();});
        g.MapGet("/policies",async(NotificationCoordinator service,HttpContext c)=>{NotificationRules.Demand(c.User.IsInRole("director")||c.User.IsInRole("manager")||c.User.IsInRole("admin"));return Results.Ok(await service.Policies(User(c),c.RequestAborted));});
        g.MapPost("/policies",async(PolicyInput input,NotificationCoordinator service,HttpContext c)=>Results.Ok(await service.Configure(null,User(c),input,0,c.RequestAborted)));
        g.MapPut("/policies/{id:guid}",async(Guid id,PolicyInput input,NotificationCoordinator service,HttpContext c)=>Results.Ok(await service.Configure(id,User(c),input,Version(c),c.RequestAborted)));
        g.MapPost("/policies/{id:guid}/initialize",async(Guid id,InitializeNotifications input,NotificationCoordinator service,HttpContext c)=>Results.Ok(await service.Initialize(id,User(c),input.IncludeCurrent,input.IncludePush,input.Limit,input.ConfirmSynthetic,c.RequestAborted)));
        g.MapPost("/policies/{id:guid}/scan",async(Guid id,NotificationCoordinator service,HttpContext c)=>Results.Ok(new{created=await service.ScanDue(id,User(c),c.RequestAborted)}));
        g.MapGet("/policies/{id:guid}/events",async(Guid id,NotificationCoordinator service,NotificationDbContext db,HttpContext c,int page=1,int size=20)=>{await service.Policy(id,User(c),c.RequestAborted);NotificationRules.Demand(page is >=1 and <=100000&&size is >=1 and <=100,400,"event_page","Phân trang không hợp lệ");var q=db.Events.AsNoTracking().Where(e=>e.PolicyId==id);return Results.Ok(new NotificationPage<object>(page,size,await q.CountAsync(c.RequestAborted),await q.OrderByDescending(e=>e.CreatedAt).Skip((page-1)*size).Take(size).Select(e=>(object)new{e.Id,e.SourceId,e.Occurrence,e.State,e.Attempts,e.ErrorCode,e.CreatedAt}).ToArrayAsync(c.RequestAborted)));});
    }
}
