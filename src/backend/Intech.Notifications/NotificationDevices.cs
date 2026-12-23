using Intech.BuildingBlocks.Core;
using Microsoft.EntityFrameworkCore;

namespace Intech.Notifications;

public sealed class NotificationDevices(NotificationDbContext db,NotificationRuntime runtime,NotificationSecrets secrets,TimeProvider clock)
{
    public async Task<object> Register(Guid user,Guid session,string browser,SubscriptionInput input,long? version,CancellationToken ct=default)
    {
        var synthetic=runtime.Synthetic&&runtime.Mode!="Disabled";
        NotificationRules.Demand(synthetic||runtime.ApplePilotUserId==user,503,"push_disabled","Đăng ký push đang tắt trong môi trường này");
        NotificationRules.Demand(browser.Length>=40&&!string.IsNullOrWhiteSpace(input.Name)&&input.Name.Length<=100&&!input.Name.Any(char.IsControl),400,"device_name","Tên thiết bị1–100ký tự");
        var account=await db.Set<CoreUser>().AsNoTracking().SingleAsync(u=>u.Id==user,ct);var active=await db.Set<CoreSession>().AnyAsync(s=>s.Id==session&&s.UserId==user&&!s.Revoked&&s.ExpiresAt>clock.GetUtcNow(),ct);NotificationRules.Demand(active&&account.Active);
        NotificationRules.Demand(synthetic||ApplePilotPush.Allows(runtime,account));
        var endpoint=(synthetic?PushEndpointPolicy.Validate(input.Endpoint,true):ApplePilotPushTransport.ValidateEndpoint(input.Endpoint)).AbsoluteUri;
        NotificationRules.SubscriptionKeys(input.P256dh,input.Auth);
        var hash=NotificationRules.Hash(endpoint);await using var tx=await db.Database.BeginTransactionAsync(ct);await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({hash},906001))",ct);
        var row=await db.Devices.SingleOrDefaultAsync(d=>d.EndpointHash==hash,ct);
        if(row!=null){NotificationRules.Demand(row.UserId==user&&row.BrowserHash==NotificationRules.Hash(browser),409,"subscription_bound","Đăng ký đã gắn với người dùng hoặc trình duyệt khác; hủy đăng ký ở trình duyệt rồi đăng ký mới");NotificationRules.Demand(row.RevokedAt==null,409,"subscription_revoked","Đăng ký đã bị thu hồi; tạo đăng ký trình duyệt mới");NotificationRules.Demand(version.HasValue,428,"device_version","Cần phiên bản để gia hạn");NotificationRules.Match(version!.Value,row.Version);}
        else{NotificationRules.Demand(await db.Devices.CountAsync(d=>d.UserId==user&&d.RevokedAt==null,ct)<10,409,"device_limit","Tối đa10thiết bị hoạt động");row=new(){UserId=user,EndpointHash=hash,BrowserHash=NotificationRules.Hash(browser),CreatedAt=clock.GetUtcNow()};db.Add(row);}
        row.SessionId=session;row.SessionVersion=account.SessionVersion;row.Name=input.Name;row.PushEnabled=input.PushEnabled;row.ProtectedSubscription=secrets.Protect(new(endpoint,input.P256dh,input.Auth));Audit(user,"push_subscription_saved",row.Id);await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return View(row,browser,session);
    }
    private static object View(PushDevice d,string browser,Guid session)=>new{d.Id,d.Name,d.PushEnabled,d.Version,d.CreatedAt,d.UpdatedAt,d.RevokedAt,d.RevocationReason,currentBrowser=d.BrowserHash==NotificationRules.Hash(browser),currentSession=d.SessionId==session};
    public async Task<object[]> List(Guid user,string browser,Guid session,CancellationToken ct=default)
    {
        var rows=await db.Devices.AsNoTracking().Where(d=>d.UserId==user).OrderByDescending(d=>d.CreatedAt).Take(101).ToArrayAsync(ct);NotificationRules.Demand(rows.Length<=100,409,"device_history_limit","Thu hẹp lịch sử thiết bị với vận hành");return rows.Select(d=>View(d,browser,session)).ToArray();
    }
    public async Task Revoke(Guid id,Guid user,long version,CancellationToken ct=default)
    {
        var row=await db.Devices.SingleOrDefaultAsync(d=>d.Id==id&&d.UserId==user,ct)??throw new NotificationFault(404,"device_missing","Không tìm thấy thiết bị của bạn");NotificationRules.Match(version,row.Version);if(row.RevokedAt==null){row.RevokedAt=clock.GetUtcNow();row.RevocationReason="user_revoked";row.PushEnabled=false;row.ProtectedSubscription="";Audit(user,"push_subscription_revoked",id);await db.SaveChangesAsync(ct);}
    }
    public async Task SetEnabled(Guid id,Guid user,bool enabled,long version,CancellationToken ct=default)
    {
        var row=await db.Devices.SingleOrDefaultAsync(d=>d.Id==id&&d.UserId==user,ct)??throw new NotificationFault(404,"device_missing","Không tìm thấy thiết bị của bạn");NotificationRules.Match(version,row.Version);NotificationRules.Demand(row.RevokedAt==null,409,"device_revoked","Thiết bị đã bị thu hồi");row.PushEnabled=enabled;Audit(user,"push_device_preference",id);await db.SaveChangesAsync(ct);
    }
    public async Task RevokeSession(Guid user,Guid session,CancellationToken ct=default)
    {
        // Older Core-only test databases have no notification schema; never auto-migrate them.
        if(!await db.SchemaExists(ct))return;
        var rows=await db.Devices.Where(d=>d.UserId==user&&d.SessionId==session&&d.RevokedAt==null).ToArrayAsync(ct);
        foreach(var row in rows){row.RevokedAt=clock.GetUtcNow();row.RevocationReason="logout";row.PushEnabled=false;row.ProtectedSubscription="";}
        if(rows.Length>0){Audit(user,"push_logout_revoked",session);await db.SaveChangesAsync(ct);}
    }
    public async Task<bool> Active(PushDevice d,CancellationToken ct=default)=>d.RevokedAt==null&&d.PushEnabled&&await db.Set<CoreUser>().AnyAsync(u=>u.Id==d.UserId&&u.Active&&u.SessionVersion==d.SessionVersion,ct)&&await db.Set<CoreSession>().AnyAsync(s=>s.Id==d.SessionId&&s.UserId==d.UserId&&!s.Revoked&&s.ExpiresAt>clock.GetUtcNow(),ct);
    private void Audit(Guid actor,string action,Guid resource)=>db.Set<AuditEvent>().Add(new(){ActorId=actor,Action=action,ResourceType="push_device",ResourceId=resource,CorrelationId=resource.ToString("N")});
}
