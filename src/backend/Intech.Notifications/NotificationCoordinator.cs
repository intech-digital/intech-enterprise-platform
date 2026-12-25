using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Microsoft.EntityFrameworkCore;

namespace Intech.Notifications;

public sealed class NotificationCoordinator(NotificationDbContext db,INotificationSource source,NotificationDevices devices,NotificationSecrets secrets,INotificationPushTransport transport,NotificationRuntime runtime,TimeProvider clock)
{
    private async Task Lock(CancellationToken ct)=>await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(906002)",ct);
    public async Task<NotificationPolicy> Policy(Guid id,Guid actor,CancellationToken ct=default)
    {
        var p=await db.Policies.AsNoTracking().SingleOrDefaultAsync(p=>p.Id==id,ct)??throw new NotificationFault(404,"policy_missing","Không tìm thấy chính sách");await source.DemandManagement(actor,p.CompanyId,p.BusinessUnitId,ct);return p;
    }
    public async Task<NotificationPolicy[]> Policies(Guid actor,CancellationToken ct=default)
    {
        var rows=await db.Policies.AsNoTracking().OrderBy(p=>p.Id).Take(101).ToArrayAsync(ct);NotificationRules.Demand(rows.Length<=100,409,"policy_limit","Tối đa100chính sách Local");var visible=new List<NotificationPolicy>();
        foreach(var row in rows)try{await source.DemandManagement(actor,row.CompanyId,row.BusinessUnitId,ct);visible.Add(row);}catch(NotificationFault f)when(f.Status==403){}return visible.ToArray();
    }
    public async Task<NotificationPolicy> Configure(Guid? id,Guid actor,PolicyInput input,long version,CancellationToken ct=default)
    {
        NotificationRules.Validate(input);await source.DemandManagement(actor,input.CompanyId,input.BusinessUnitId,ct);await using var tx=await db.Database.BeginTransactionAsync(ct);await Lock(ct);
        var row=id==null?new NotificationPolicy{CreatorId=actor,CompanyId=input.CompanyId,BusinessUnitId=input.BusinessUnitId}:await db.Policies.SingleOrDefaultAsync(p=>p.Id==id,ct)??throw new NotificationFault(404,"policy_missing","Không tìm thấy chính sách");
        if(id!=null){await source.DemandManagement(actor,row.CompanyId,row.BusinessUnitId,ct);NotificationRules.Match(version,row.Version);NotificationRules.Demand(row.CompanyId==input.CompanyId&&row.BusinessUnitId==input.BusinessUnitId,400,"policy_scope_immutable","Tạo chính sách mới khi đổi phạm vi");}
        else{NotificationRules.Demand(await db.Policies.CountAsync(ct)<100,409,"policy_limit","Tối đa100chính sách Local");db.Add(row);}
        row.Enabled=input.Enabled;row.ScanSeconds=input.ScanSeconds;row.Categories=input.Categories;row.Roles=input.Roles;row.PushEnabled=input.PushEnabled;
        Audit(actor,"notification_policy_saved",row.Id,row.CompanyId);await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return row;
    }
    public async Task<object> Initialize(Guid id,Guid actor,bool includeCurrent,bool includePush,int limit,bool confirmSynthetic,CancellationToken ct=default)
    {
        NotificationRules.Demand(runtime.Synthetic&&confirmSynthetic,403,"synthetic_initialization","Chỉ khởi tạo baseline synthetic được xác nhận");NotificationRules.Demand(limit is >=1 and <=200&&!includePush||limit is >=1 and <=200&&includeCurrent&&runtime.Mode=="SyntheticFake",400,"baseline_limit","Giới hạn1–200; push baseline chỉ qua fake được xác nhận");
        var p=await Policy(id,actor,ct);await using var tx=await db.Database.BeginTransactionAsync(ct);await Lock(ct);p=await db.Policies.SingleAsync(x=>x.Id==id,ct);if(p.InitializedAt!=null)return new{alreadyInitialized=true,created=0};
        var issues=await source.Scan(p,ct);var active=issues.Where(i=>i.Active&&p.Categories.Contains(i.Category)).ToArray();NotificationRules.Demand(!includeCurrent||active.Length<=limit,409,"baseline_limit","Số issue vượt giới hạn; thu hẹp phạm vi trước khi khởi tạo");
        var policies=await db.Policies.AsNoTracking().Where(x=>x.Enabled).ToArrayAsync(ct);var created=0;
        foreach(var issue in issues){db.Add(new IssueCursor{PolicyId=p.Id,IssueId=issue.IssueId,Episode=issue.Episode});if(includeCurrent&&issue.Active&&p.Categories.Contains(issue.Category)&&Effective(p,issue,policies))if(await Queue(p,issue,includePush,ct))created++;}
        p.InitializedAt=clock.GetUtcNow();p.NextScanAt=clock.GetUtcNow();Audit(actor,includeCurrent?"notification_synthetic_baseline_seeded":"notification_baseline_suppressed",p.Id,p.CompanyId);await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return new{alreadyInitialized=false,created};
    }
    private static bool Effective(NotificationPolicy p,IssueOccurrence issue,NotificationPolicy[] all)=>p.BusinessUnitId!=null||!all.Any(x=>x.CompanyId==p.CompanyId&&x.BusinessUnitId!=null&&x.BusinessUnitId==issue.Resource.BusinessUnitId);
    private async Task<bool> Queue(NotificationPolicy p,IssueOccurrence issue,bool allowPush,CancellationToken ct)
    {
        if(await db.Events.AnyAsync(e=>e.SourceModule==issue.Resource.Module&&e.SourceId==issue.IssueId&&e.Occurrence==issue.Episode,ct))return false;
        db.Add(new NotificationEvent{PolicyId=p.Id,SourceId=issue.IssueId,Occurrence=issue.Episode,SourceModule=issue.Resource.Module,ResourceKind=issue.Resource.Kind,ResourceId=issue.Resource.Id,CompanyId=issue.Resource.CompanyId,BusinessUnitId=issue.Resource.BusinessUnitId,OwnerId=issue.Resource.OwnerId,Category=issue.Category,Code=issue.Code,AllowPush=allowPush&&issue.Resource.Module!="procurement",CreatedAt=clock.GetUtcNow()});return true;
    }
    public async Task<int> ScanDue(Guid? requestedPolicy=null,Guid? actor=null,CancellationToken ct=default)
    {
        if(!runtime.WorkerEnabled)return 0;if(requestedPolicy!=null){NotificationRules.Demand(actor.HasValue);await Policy(requestedPolicy.Value,actor!.Value,ct);}
        var now=clock.GetUtcNow();await using var tx=await db.Database.BeginTransactionAsync(ct);await Lock(ct);
        var all=await db.Policies.AsNoTracking().Where(p=>p.Enabled).OrderBy(p=>p.Id).Take(101).ToArrayAsync(ct);NotificationRules.Demand(all.Length<=100,409,"policy_limit","Tối đa100chính sách Local");var count=0;
        foreach(var p in all.Where(p=>p.InitializedAt!=null&&(requestedPolicy==null?p.NextScanAt==null||p.NextScanAt<=now:p.Id==requestedPolicy))){
            IssueOccurrence[] issues;try{issues=await source.Scan(p,ct);}catch(NotificationFault f)when(f.Status is 403 or 404){continue;}
            var cursors=await db.Set<IssueCursor>().Where(c=>c.PolicyId==p.Id).ToDictionaryAsync(c=>c.IssueId,ct);
            foreach(var issue in issues){var fresh=!cursors.TryGetValue(issue.IssueId,out var cursor)||issue.Episode>cursor.Episode;if(cursor==null){cursor=new(){PolicyId=p.Id,IssueId=issue.IssueId,Episode=issue.Episode};db.Add(cursor);}else cursor.Episode=Math.Max(cursor.Episode,issue.Episode);
                if(fresh&&issue.Active&&p.Categories.Contains(issue.Category)&&Effective(p,issue,all))if(await Queue(p,issue,p.PushEnabled,ct))count++;}
            // Scheduler checkpoint does not change the business configuration's optimistic version.
            await db.Policies.Where(x=>x.Id==p.Id).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.NextScanAt,now.AddSeconds(p.ScanSeconds)),ct);
        }
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return count;
    }
    public async Task<bool> ProcessEvent(CancellationToken ct=default)
    {
        var now=clock.GetUtcNow();var token=Guid.NewGuid();NotificationEvent? item;
        await using(var tx=await db.Database.BeginTransactionAsync(ct)){
            item=(await db.Events.FromSqlInterpolated($"SELECT * FROM notifications.events WHERE \"State\"='Pending' OR (\"State\"='Processing' AND \"LeaseUntil\"<{now}) ORDER BY \"CreatedAt\" LIMIT 1 FOR UPDATE SKIP LOCKED").ToArrayAsync(ct)).SingleOrDefault();if(item==null)return false;
            if(item.Attempts>=3){item.State="Failed";item.ErrorCode="event_attempt_limit";await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return true;}item.State="Processing";item.LeaseToken=token;item.LeaseUntil=now.AddMinutes(2);item.Attempts++;await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        }
        db.ChangeTracker.Clear();
        try{
            await using var tx=await db.Database.BeginTransactionAsync(ct);item=await db.Events.SingleAsync(e=>e.Id==item.Id&&e.LeaseToken==token,ct);var policy=await db.Policies.AsNoTracking().SingleAsync(p=>p.Id==item.PolicyId,ct);await source.DemandManagement(policy.CreatorId,policy.CompanyId,policy.BusinessUnitId,ct);
            if(!policy.Enabled||policy.InitializedAt==null||!policy.Categories.Contains(item.Category)){item.State="Cancelled";item.ErrorCode="notification_policy_changed";}
            else{
                var recipients=await source.Recipients(item,policy,ct);
                foreach(var user in recipients){
                    var preference=await db.Preferences.AsNoTracking().SingleOrDefaultAsync(p=>p.UserId==user,ct);if(preference?.InboxEnabled==false||preference!=null&&!preference.Categories.Contains(item.Category))continue;
                    var inbox=await db.Inbox.SingleOrDefaultAsync(i=>i.EventId==item.Id&&i.UserId==user,ct);if(inbox!=null)continue;inbox=new(){EventId=item.Id,UserId=user,CreatedAt=clock.GetUtcNow()};db.Add(inbox);
                    if(!item.AllowPush||!policy.PushEnabled||preference?.PushEnabled!=true)continue;
                    var active=await db.Devices.Where(d=>d.UserId==user&&d.RevokedAt==null&&d.PushEnabled).Take(11).ToArrayAsync(ct);NotificationRules.Demand(active.Length<=10,409,"device_limit","Vượt giới hạn thiết bị");foreach(var device in active)if(await devices.Active(device,ct))db.Add(new PushDelivery{InboxId=inbox.Id,DeviceId=device.Id,NextAttemptAt=clock.GetUtcNow()});
                }
                item.State="Completed";
            }
            item.LeaseToken=null;item.LeaseUntil=null;await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        }catch(OperationCanceledException)when(ct.IsCancellationRequested){throw;}
        catch
        {
            db.ChangeTracker.Clear();
            var failed = await db.Events.SingleAsync(e=>e.Id==item!.Id,ct);
            if (failed.LeaseToken == token)
            {
                var retry = failed.SourceModule == "procurement" && failed.Attempts < 3;
                failed.State = retry ? "Processing" : "Failed";
                failed.ErrorCode = "notification_event_failed";
                failed.LeaseToken = null;
                failed.LeaseUntil = retry ? clock.GetUtcNow().AddSeconds(30 * failed.Attempts) : null;
                await db.SaveChangesAsync(ct);
            }
        }
        return true;
    }
    public async Task<bool> Dispatch(CancellationToken ct=default)
    {
        var now=clock.GetUtcNow();var token=Guid.NewGuid();PushDelivery? delivery;PushAttempt attempt;
        await using(var tx=await db.Database.BeginTransactionAsync(ct)){
            delivery=(await db.Deliveries.FromSqlInterpolated($"SELECT * FROM notifications.deliveries WHERE (\"State\" IN ('Pending','RetryScheduled') AND \"NextAttemptAt\"<={now}) OR (\"State\"='Processing' AND \"LeaseUntil\"<{now}) ORDER BY \"NextAttemptAt\" LIMIT 1 FOR UPDATE SKIP LOCKED").ToArrayAsync(ct)).SingleOrDefault();if(delivery==null)return false;
            if(delivery.State=="Processing"){delivery.State="Ambiguous";delivery.ErrorCode="push_lease_outcome_unknown";delivery.LeaseToken=null;delivery.LeaseUntil=null;var previous=await db.Attempts.SingleOrDefaultAsync(a=>a.DeliveryId==delivery.Id&&a.Number==delivery.AttemptCount,ct);if(previous!=null){previous.State="Ambiguous";previous.FinishedAt=now;previous.ErrorCode=delivery.ErrorCode;}await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return true;}
            delivery.State="Processing";delivery.LeaseToken=token;delivery.LeaseUntil=now.AddMinutes(1);delivery.AttemptCount++;attempt=new(){DeliveryId=delivery.Id,Number=delivery.AttemptCount,StartedAt=now,CorrelationId=delivery.Id.ToString("N")};db.Add(attempt);await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        }
        PushOutcome outcome;
        try{
            var inbox=await db.Inbox.AsNoTracking().SingleAsync(i=>i.Id==delivery.InboxId,ct);var item=await db.Events.AsNoTracking().SingleAsync(e=>e.Id==inbox.EventId,ct);var policy=await db.Policies.AsNoTracking().SingleAsync(p=>p.Id==item.PolicyId,ct);var device=await db.Devices.AsNoTracking().SingleAsync(d=>d.Id==delivery.DeviceId,ct);var preference=await db.Preferences.AsNoTracking().SingleOrDefaultAsync(p=>p.UserId==inbox.UserId,ct);
            await source.DemandManagement(policy.CreatorId,policy.CompanyId,policy.BusinessUnitId,ct);
            if(!policy.Enabled||!policy.PushEnabled||!policy.Categories.Contains(item.Category)||preference?.InboxEnabled==false||preference?.PushEnabled!=true||!preference.Categories.Contains(item.Category)||!await devices.Active(device,ct)||!await source.CanAccess(inbox.UserId,item.Resource(),ct)||!(await source.Recipients(item,policy,ct)).Contains(inbox.UserId))outcome=new("Cancelled","push_authorization_or_preference_changed");
            else outcome=await transport.Send(new(delivery.Id,inbox.Id,secrets.Unprotect(device.ProtectedSubscription)),ct);
        }catch(NotificationFault f)when(f.Status is 403 or 404){outcome=new("Cancelled","push_authorization_revoked");}
        catch(OperationCanceledException){outcome=new("Ambiguous","push_cancelled_outcome_unknown");}
        catch{outcome=new("Ambiguous","push_transport_outcome_unknown");}
        db.ChangeTracker.Clear();await using(var tx=await db.Database.BeginTransactionAsync()){
            delivery=await db.Deliveries.SingleAsync(d=>d.Id==delivery.Id&&d.LeaseToken==token);attempt=await db.Attempts.SingleAsync(a=>a.DeliveryId==delivery.Id&&a.Number==delivery.AttemptCount);
            delivery.State=outcome.State switch{"Accepted"=>"Accepted","Expired"=>"Expired","Cancelled"=>"Cancelled","Ambiguous"=>"Ambiguous","Retryable" when delivery.AttemptCount<5&&!(outcome.RetryAfter>TimeSpan.FromDays(7))=>"RetryScheduled",_=>"Failed"};delivery.ErrorCode=outcome.Code;delivery.LeaseToken=null;delivery.LeaseUntil=null;
            if(delivery.State=="Accepted")delivery.AcceptedAt=clock.GetUtcNow();if(delivery.State=="RetryScheduled")delivery.NextAttemptAt=clock.GetUtcNow()+DeliveryReliability.WithRetryAfter(delivery.Id,delivery.AttemptCount,outcome.RetryAfter);
            if(delivery.State=="Expired"){var device=await db.Devices.SingleAsync(d=>d.Id==delivery.DeviceId);device.RevokedAt=clock.GetUtcNow();device.RevocationReason="provider_expired";device.PushEnabled=false;device.ProtectedSubscription="";}
            attempt.State=delivery.State;attempt.ErrorCode=delivery.ErrorCode;attempt.FinishedAt=clock.GetUtcNow();await db.SaveChangesAsync();await tx.CommitAsync();
        }
        return true;
    }
    public async Task Retry(Guid id,Guid actor,long version,bool acknowledgeDuplicate,NotificationInboxService inboxService,CancellationToken ct=default)
    {
        var row=await db.Deliveries.SingleOrDefaultAsync(d=>d.Id==id,ct)??throw new NotificationFault(404,"delivery_missing","Không tìm thấy lượt push");await inboxService.Item(row.InboxId,actor,ct);NotificationRules.Match(version,row.Version);NotificationRules.Demand(row.State is "Failed" or "RetryScheduled" or "Ambiguous",409,"push_retry_state","Chỉ thử lại lỗi phù hợp");NotificationRules.Demand(row.State!="Ambiguous"||acknowledgeDuplicate,409,"push_duplicate_ack","Kết quả không rõ: cần xác nhận có thể gửi trùng");NotificationRules.Demand(row.AttemptCount<10,409,"push_retry_limit","Đã đạt10lần thử");row.State="Pending";row.NextAttemptAt=clock.GetUtcNow();row.ErrorCode=null;Audit(actor,"notification_push_retry",id,null);await db.SaveChangesAsync(ct);
    }
    private void Audit(Guid actor,string action,Guid resource,Guid? company)=>db.Set<AuditEvent>().Add(new(){ActorId=actor,Action=action,ResourceType="notification",ResourceId=resource,CompanyId=company,CorrelationId=resource.ToString("N")});
}
