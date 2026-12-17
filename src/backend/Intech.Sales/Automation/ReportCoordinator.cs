using System.Data;
using System.Text.Json;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Application;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Intech.Sales.Automation;

public sealed class ReportCoordinator(SalesDbContext db,ReportAccess access,ReportEngine engine,AlertEngine alerts,IReportEmailTransport transport,TimeProvider clock,IConfiguration config)
{
    public string TransportMode=>transport.Mode;
    public async Task<ReportConfiguration> Configure(Guid? id,ReportDefinition definition,long version,SalesActor actor)
    {
        await access.Validate(definition,actor);var row=id==null?new ReportConfiguration{CreatorId=actor.User.Id,CreatedAt=clock.GetUtcNow()}:await access.Configuration(id.Value,actor);
        if(id!=null){SalesService.Match(version,row.Version);if(row.CompanyId!=definition.CompanyId||row.BusinessUnitId!=definition.BusinessUnitId)throw new SalesFault(400,"immutable_report_scope","Tạo cấu hình mới khi đổi phạm vi");}
        if(!row.Enabled&&definition.Enabled)row.ActivatedAt=clock.GetUtcNow();row.CompanyId=definition.CompanyId;row.BusinessUnitId=definition.BusinessUnitId;row.Enabled=definition.Enabled;row.Name=definition.Name;row.Definition=JsonSerializer.Serialize(definition,ReportAccess.Json);if(id==null)db.Add(row);
        Audit(actor,"report_configuration_saved","report_configuration",row.Id,row.CompanyId);await db.SaveChangesAsync();return row;
    }
    public async Task<object> Preview(Guid id,ReportPreviewInput input,SalesActor actor)
    {
        var row=await access.Configuration(id,actor);var definition=ReportAccess.Definition(row);if(!(await access.Recipients(definition)).Contains(input.RecipientId))throw new SalesFault(403,"preview_recipient","Chọn người nhận thuộc cấu hình hiện tại");
        var recipient=await access.Recipient(input.RecipientId,definition,actor.CorrelationId);await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);var report=await engine.Generate(definition,recipient,input.Year,input.Month);var rendered=ReportEngine.Render(report,definition,recipient.User.DisplayName);await tx.CommitAsync();return new{report,rendered};
    }
    public static bool Due(ReportDefinition d,DateTimeOffset activated,DateTimeOffset now)
    {
        var local=now.ToOffset(TimeSpan.FromHours(7));var day=local.DayOfWeek==DayOfWeek.Sunday?7:(int)local.DayOfWeek;var start=new DateTimeOffset(local.Year,local.Month,local.Day,local.Hour,0,0,local.Offset);
        return d.Enabled&&d.TimeZone=="Asia/Ho_Chi_Minh"&&d.Days.Contains(day)&&d.Hours.Contains(local.Hour)&&start>=activated;
    }
    public async Task<int> EvaluateSchedules(CancellationToken ct=default)
    {
        if(!config.GetValue<bool>("Reporting:WorkerEnabled"))return 0;var now=clock.GetUtcNow();var rows=await db.Set<ReportConfiguration>().AsNoTracking().Where(c=>c.Enabled).OrderBy(c=>c.Id).Take(101).ToArrayAsync(ct);if(rows.Length>100)throw new SalesFault(409,"schedule_batch_limit","Tối đa100lịch mỗi lượt Local");var queued=0;
        foreach(var row in rows){var definition=ReportAccess.Definition(row);if(!Due(definition,row.ActivatedAt,now))continue;try{var actor=await access.Actor(row.CreatorId,"scheduled-claim");ReportAccess.Manage(actor,row.CompanyId,row.BusinessUnitId);await Queue(row,now.ToOffset(TimeSpan.FromHours(7)).ToString("yyyy-MM-dd'T'HH':00+07:00'",System.Globalization.CultureInfo.InvariantCulture),"scheduled",row.CreatorId,ct);queued++;}catch(SalesFault e)when(e.Status is 403 or 404){}}
        return queued;
    }
    public async Task RefreshConfiguredAlerts(CancellationToken ct=default)
    {
        var rows=await db.Set<ReportConfiguration>().AsNoTracking().OrderBy(c=>c.Id).Take(100).ToArrayAsync(ct);
        foreach(var row in rows.DistinctBy(c=>(c.CompanyId,c.BusinessUnitId))){ct.ThrowIfCancellationRequested();try{var actor=await access.Actor(row.CreatorId,"alert-detection");ReportAccess.Manage(actor,row.CompanyId,row.BusinessUnitId);await alerts.Reconcile(actor,row.CompanyId,row.BusinessUnitId);}catch(SalesFault e)when(e.Status is 403 or 404){}}
    }
    public async Task<ReportRun> Manual(Guid id,Guid requestId,SalesActor actor)
    {
        if(requestId==Guid.Empty)throw new SalesFault(400,"manual_request_id","Cần UUID để chống gửi trùng khi thử lại");var row=await access.Configuration(id,actor);if(transport.Mode=="Disabled")throw new SalesFault(503,"report_transport_disabled","Vận chuyển chưa được cấu hình; dùng xem trước");await using var tx=await db.Database.BeginTransactionAsync();var run=await Queue(row,"manual/"+requestId.ToString("N"),"manual",actor.User.Id);Audit(actor,"report_manual_requested","report_run",run.Id,row.CompanyId);await db.SaveChangesAsync();await tx.CommitAsync();return run;
    }
    private async Task<ReportRun> Queue(ReportConfiguration row,string slot,string kind,Guid actor,CancellationToken ct=default)
    {
        var id=Guid.NewGuid();var now=clock.GetUtcNow();
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO reporting.runs (\"Id\",\"ConfigurationId\",\"ConfigurationVersion\",\"Definition\",\"Slot\",\"Kind\",\"State\",\"RequestedBy\",\"CreatedAt\",\"Version\",\"UpdatedAt\",\"Attempts\") VALUES ({id},{row.Id},{row.Version},{row.Definition}::jsonb,{slot},{kind},'Pending',{actor},{now},1,{now},0) ON CONFLICT (\"ConfigurationId\",\"Slot\") DO NOTHING",ct);
        return await db.Set<ReportRun>().AsNoTracking().SingleAsync(r=>r.ConfigurationId==row.Id&&r.Slot==slot,ct);
    }
    public async Task<bool> GenerateOne(CancellationToken ct=default)
    {
        var now=clock.GetUtcNow();ReportRun? run;Guid token=Guid.NewGuid();
        await using(var tx=await db.Database.BeginTransactionAsync(ct)){
            run=(await db.Set<ReportRun>().FromSqlInterpolated($"SELECT * FROM reporting.runs WHERE \"State\"='Pending' OR (\"State\"='Processing' AND \"LeaseUntil\"<{now}) ORDER BY \"CreatedAt\" LIMIT 1 FOR UPDATE SKIP LOCKED").ToArrayAsync(ct)).SingleOrDefault();if(run==null)return false;
            if(run.Attempts>=3){run.State="Failed";run.ErrorCode="generation_attempt_limit";await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return true;}run.State="Processing";run.LeaseToken=token;run.LeaseUntil=now.AddMinutes(2);run.Attempts++;await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        }
        db.ChangeTracker.Clear();
        try{
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);run=await db.Set<ReportRun>().SingleAsync(r=>r.Id==run.Id&&r.LeaseToken==token,ct);var definition=ReportAccess.Definition(run);var actor=await access.Actor(run.RequestedBy,run.Id.ToString("N"));ReportAccess.Manage(actor,definition.CompanyId,definition.BusinessUnitId);
            var configuration=await access.Configuration(run.ConfigurationId,actor);if(configuration.Version!=run.ConfigurationVersion||run.Kind=="scheduled"&&!configuration.Enabled){run.State="Cancelled";run.ErrorCode="configuration_changed";await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return true;}
            var recipients=await access.Recipients(definition);var local=(run.Kind=="scheduled"?DateTimeOffset.Parse(run.Slot,System.Globalization.CultureInfo.InvariantCulture):run.CreatedAt).ToOffset(TimeSpan.FromHours(7));
            foreach(var id in recipients){ct.ThrowIfCancellationRequested();var recipient=await access.Recipient(id,definition,run.Id.ToString("N"));var report=await engine.Generate(definition,recipient,local.Year,local.Month);var rendered=ReportEngine.Render(report,definition,recipient.User.DisplayName);var snapshot=new ReportSnapshot{RunId=run.Id,RecipientId=id,CompanyId=definition.CompanyId,BusinessUnitId=definition.BusinessUnitId,Data=JsonSerializer.Serialize(report,ReportAccess.Json),GeneratedAt=report.GeneratedAt,CalculationVersion=report.CalculationVersion,AuthorizationStamp=ReportAccess.Stamp(recipient,definition)};db.Add(snapshot);db.Add(new ReportDelivery{RunId=run.Id,SnapshotId=snapshot.Id,RecipientId=id,Copy=definition.CcIds.Contains(id),CompanyId=definition.CompanyId,BusinessUnitId=definition.BusinessUnitId,Subject=rendered.Subject,Html=rendered.Html,NextAttemptAt=clock.GetUtcNow()});}
            run.State=recipients.Length==0?"Completed":"Generated";run.LeaseToken=null;run.LeaseUntil=null;run.CompletedAt=recipients.Length==0?clock.GetUtcNow():null;await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        }catch(OperationCanceledException)when(ct.IsCancellationRequested){throw;}
        catch{db.ChangeTracker.Clear();var failed=await db.Set<ReportRun>().SingleAsync(r=>r.Id==run!.Id);if(failed.LeaseToken==token){failed.State="Failed";failed.ErrorCode="report_generation_failed";failed.LeaseToken=null;failed.LeaseUntil=null;await db.SaveChangesAsync();}}
        return true;
    }
    public static TimeSpan RetryDelay(Guid delivery,int attempt)=>Intech.BuildingBlocks.DeliveryReliability.RetryDelay(delivery,attempt);
    public async Task<bool> DispatchOne(CancellationToken ct=default)
    {
        var now=clock.GetUtcNow();ReportDelivery? delivery;DeliveryAttempt attempt;Guid token=Guid.NewGuid();
        await using(var tx=await db.Database.BeginTransactionAsync(ct)){
            delivery=(await db.Set<ReportDelivery>().FromSqlInterpolated($"SELECT * FROM reporting.deliveries WHERE (\"State\" IN ('Pending','RetryScheduled') AND \"NextAttemptAt\"<={now}) OR (\"State\"='Processing' AND \"LeaseUntil\"<{now}) ORDER BY \"NextAttemptAt\" LIMIT 1 FOR UPDATE SKIP LOCKED").ToArrayAsync(ct)).SingleOrDefault();if(delivery==null)return false;
            if(delivery.State=="Processing"){
                delivery.State="Ambiguous";delivery.ErrorCode="lease_expired_outcome_unknown";delivery.LeaseToken=null;delivery.LeaseUntil=null;var previous=await db.Set<DeliveryAttempt>().SingleOrDefaultAsync(a=>a.DeliveryId==delivery.Id&&a.Number==delivery.AttemptCount,ct);if(previous!=null){previous.Outcome="Ambiguous";previous.FinishedAt=now;previous.ErrorCode=delivery.ErrorCode;}await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);await FinishRun(delivery.RunId);return true;
            }
            delivery.State="Processing";delivery.LeaseToken=token;delivery.LeaseUntil=now.AddMinutes(1);delivery.AttemptCount++;attempt=new(){DeliveryId=delivery.Id,Number=delivery.AttemptCount,StartedAt=now,CorrelationId=delivery.Id.ToString("N")};db.Add(attempt);await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        }
        TransportResult result;
        try{
            var run=await db.Set<ReportRun>().AsNoTracking().SingleAsync(r=>r.Id==delivery.RunId,ct);var definition=ReportAccess.Definition(run);var actor=await access.Actor(run.RequestedBy,delivery.Id.ToString("N"));ReportAccess.Manage(actor,definition.CompanyId,definition.BusinessUnitId);var configuration=await access.Configuration(run.ConfigurationId,actor);
            var recipient=await access.Recipient(delivery.RecipientId,definition,delivery.Id.ToString("N"));var snapshot=await db.Set<ReportSnapshot>().AsNoTracking().SingleAsync(s=>s.Id==delivery.SnapshotId,ct);
            if(configuration.Version!=run.ConfigurationVersion||ReportAccess.Stamp(recipient,definition)!=snapshot.AuthorizationStamp||!(await access.Recipients(ReportAccess.Definition(configuration))).Contains(delivery.RecipientId))result=new("Cancelled","recipient_or_configuration_changed");
            else{ct.ThrowIfCancellationRequested();result=await transport.Send(new(delivery.Id,delivery.RecipientId.ToString("N")+"@example.invalid",delivery.Subject,delivery.Html),ct);}
        }catch(SalesFault e)when(e.Status is 403 or 404){result=new("Cancelled","authorization_revoked");}
        catch(OperationCanceledException){result=new("Ambiguous","dispatch_cancelled_outcome_unknown");}
        catch{result=new("Ambiguous","transport_outcome_unknown");}
        db.ChangeTracker.Clear();
        await using(var tx=await db.Database.BeginTransactionAsync()){
            delivery=await db.Set<ReportDelivery>().SingleAsync(d=>d.Id==delivery.Id&&d.LeaseToken==token);attempt=await db.Set<DeliveryAttempt>().SingleAsync(a=>a.DeliveryId==delivery.Id&&a.Number==delivery.AttemptCount);
            delivery.State=result.Outcome switch{"Accepted"=>"Sent","Retryable" when delivery.AttemptCount<5=>"RetryScheduled","Cancelled"=>"Cancelled","Ambiguous"=>"Ambiguous",_=>"Failed"};delivery.ErrorCode=result.ErrorCode;delivery.LeaseToken=null;delivery.LeaseUntil=null;if(delivery.State=="Sent")delivery.AcceptedAt=clock.GetUtcNow();if(delivery.State=="RetryScheduled")delivery.NextAttemptAt=clock.GetUtcNow()+RetryDelay(delivery.Id,delivery.AttemptCount);attempt.Outcome=delivery.State;attempt.ErrorCode=result.ErrorCode;attempt.FinishedAt=clock.GetUtcNow();await db.SaveChangesAsync();await tx.CommitAsync();
        }
        await FinishRun(delivery.RunId);return true;
    }
    private async Task FinishRun(Guid runId)
    {
        db.ChangeTracker.Clear();await using var tx=await db.Database.BeginTransactionAsync();var run=(await db.Set<ReportRun>().FromSqlInterpolated($"SELECT * FROM reporting.runs WHERE \"Id\"={runId} FOR UPDATE").ToArrayAsync()).Single();
        var states=await db.Set<ReportDelivery>().Where(d=>d.RunId==runId).Select(d=>d.State).ToArrayAsync();if(states.Any(s=>s is "Pending" or "Processing" or "RetryScheduled"))return;run.State=states.Contains("Ambiguous")?"Ambiguous":states.All(s=>s=="Sent")?"Completed":"CompletedWithFailures";run.CompletedAt=clock.GetUtcNow();await db.SaveChangesAsync();await tx.CommitAsync();
    }
    public async Task Retry(Guid id,long version,bool acknowledgeDuplicate,SalesActor actor)
    {
        var delivery=await db.Set<ReportDelivery>().SingleOrDefaultAsync(d=>d.Id==id)??throw new SalesFault(404,"delivery_not_found","Không tìm thấy lượt gửi");var run=await db.Set<ReportRun>().SingleAsync(r=>r.Id==delivery.RunId);await access.Configuration(run.ConfigurationId,actor);SalesService.Match(version,delivery.Version);
        if(delivery.State is not("Failed" or "RetryScheduled" or "Ambiguous")||delivery.State=="Ambiguous"&&!acknowledgeDuplicate)throw new SalesFault(409,"delivery_retry","Chỉ thử lại lỗi phù hợp; kết quả không rõ cần xác nhận có thể gửi trùng");
        if(delivery.AttemptCount>=10)throw new SalesFault(409,"manual_retry_limit","Đã đạt10lần thử; cần review vận hành");delivery.State="Pending";delivery.NextAttemptAt=clock.GetUtcNow();delivery.ErrorCode=null;Audit(actor,"report_delivery_retry","report_delivery",delivery.Id,delivery.CompanyId);run.State="Generated";run.CompletedAt=null;await db.SaveChangesAsync();
    }
    public async Task<object> Snapshot(Guid id,SalesActor actor)
    {
        var snapshot=await db.Set<ReportSnapshot>().AsNoTracking().SingleOrDefaultAsync(s=>s.Id==id)??throw new SalesFault(404,"snapshot_not_found","Không tìm thấy báo cáo");var run=await db.Set<ReportRun>().AsNoTracking().SingleAsync(r=>r.Id==snapshot.RunId);var definition=ReportAccess.Definition(run);
        if(actor.User.Id!=snapshot.RecipientId)await access.Configuration(run.ConfigurationId,actor);var recipient=await access.Recipient(snapshot.RecipientId,definition,actor.CorrelationId);if(ReportAccess.Stamp(recipient,definition)!=snapshot.AuthorizationStamp)throw new SalesFault(403,"snapshot_scope_changed","Quyền người nhận đã đổi; không mở snapshot lịch sử");return JsonSerializer.Deserialize<JsonElement>(snapshot.Data);
    }
    public async Task<int> ScanAlerts(SalesActor actor,Guid company,Guid? unit){ReportAccess.Manage(actor,company,unit);return await alerts.Reconcile(actor,company,unit);}
    private void Audit(SalesActor actor,string action,string kind,Guid id,Guid? company)=>db.Set<AuditEvent>().Add(new AuditEvent{ActorId=actor.User.Id,Action=action,ResourceType=kind,ResourceId=id,CompanyId=company,CorrelationId=actor.CorrelationId});
}
