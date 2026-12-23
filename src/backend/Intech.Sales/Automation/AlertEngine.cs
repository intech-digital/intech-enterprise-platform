using System.Security.Cryptography;
using System.Text;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Application;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Intech.Sales.Automation;

public sealed class AlertThreshold : Versioned
{
    public Guid CompanyId { get; set; }
    public Guid? BusinessUnitId { get; set; }
    public int DueDays { get; set; }=3;
    public int SlowHours { get; set; }=24;
    public int StaleDays { get; set; }=30;
}
public sealed class AlertIssue
{
    public Guid Id { get; set; }
    public Guid OpportunityId { get; set; }
    public string Code { get; set; }="";
    public bool Active { get; set; }
    public int Episode { get; set; }=1;
    public DateTimeOffset FirstSeen { get; set; }
    public DateTimeOffset LastSeen { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
}
public sealed record AlertRuleInput(Guid CompanyId,Guid? BusinessUnitId,int DueDays,int SlowHours,int StaleDays);
public sealed record AlertFlags(Opportunity Record,bool OverdueFollowup,bool OverdueClose,bool Inactive,bool Stale,bool DueSoon,bool MissingPlan,bool NotEvaluated);
public sealed record AlertFinding(Guid IssueId,Guid OpportunityId,string Name,Guid OwnerId,string Stage,string Code,string Category,string Action,DateOnly? NextDate);
public static class AlertRules
{
    public const string Version="sales-alerts-v1";
    public static readonly Dictionary<string,(string Category,string Action)> Codes=new(){["overdue_followup"]=("over","Thực hiện việc đã hẹn hoặc cập nhật hạn"),["overdue_close"]=("over","Cập nhật ngày chốt hoặc kết quả"),["inactive"]=("over","Ghi nhận hoạt động chăm sóc mới"),["stale"]=("stale","Đánh giá bước tiếp theo của dự án"),["due"]=("due","Chuẩn bị thực hiện việc sắp đến hạn"),["missing_plan"]=("none","Bổ sung kế hoạch và hạn tiếp theo"),["not_evaluated"]=("none","Đánh giá theo hoặc không theo dự án"),["unassigned"]=("none","Phân công người phụ trách còn hiệu lực")};
    public static Guid Identity(Guid opportunity,string code)=>new(SHA256.HashData(Encoding.UTF8.GetBytes(opportunity+":"+code))[..16]);
    public static void Validate(ReportingSettings s){if(s.DueDays is <0 or >30||s.SlowHours is <1 or >720||s.StaleDays is <1 or >365)throw new SalesFault(400,"invalid_threshold","Ngưỡng: sắp hạn0–30ngày, chậm1–720giờ, đứng bước1–365ngày");}
    public static string[] Detect(Opportunity d,DateTimeOffset now,DateOnly today,ReportingSettings s,bool assigned=true)
    {
        if(d.Archived||!SalesRules.Open.Contains(d.Stage))return[];var codes=new List<string>();
        if((d.Stage is "moi" or "cham_soc")&&d.NextDate<today)codes.Add("overdue_followup");
        if(d.CloseDate<today)codes.Add("overdue_close");
        if((d.LastActivityAt==null||d.LastActivityAt<now.AddHours(-s.SlowHours))&&!(d.NextDate>=today))codes.Add("inactive");
        if((d.StageDate??DateOnly.FromDateTime(d.CreatedAt.UtcDateTime))<today.AddDays(-s.StaleDays))codes.Add("stale");
        if((d.Stage is "moi" or "cham_soc")&&d.NextDate>=today&&d.NextDate<=today.AddDays(s.DueDays))codes.Add("due");
        if(string.IsNullOrWhiteSpace(d.NextAction))codes.Add("missing_plan");if(d.Stage=="moi"&&d.Evaluation=="")codes.Add("not_evaluated");if(!assigned)codes.Add("unassigned");return codes.ToArray();
    }
}
public sealed class AlertEngine(SalesDbContext db,SalesService sales,TimeProvider clock)
{
    public async Task<ReportingSettings> Settings(Guid company,Guid? unit){var row=await db.Set<AlertThreshold>().AsNoTracking().Where(r=>r.CompanyId==company&&(r.BusinessUnitId==unit||r.BusinessUnitId==null)).OrderByDescending(r=>r.BusinessUnitId!=null).FirstOrDefaultAsync();return row==null?new():new(row.DueDays,row.SlowHours,row.StaleDays);}
    public async Task<AlertFinding[]> Current(SalesActor actor,Guid? company=null,Guid? unit=null,Guid? owner=null,DateOnly? asOf=null,Guid? resource=null,IReadOnlyCollection<Guid>? resources=null)
    {
        var query=sales.Opportunities(actor).AsNoTracking();if(company!=null)query=query.Where(d=>d.CompanyId==company);if(unit!=null)query=query.Where(d=>d.BusinessUnitId==unit);if(owner!=null)query=query.Where(d=>d.OwnerId==owner);
        if(resource!=null)query=query.Where(d=>d.Id==resource);
        if(resources!=null)query=query.Where(d=>resources.Contains(d.Id));
        var rows=await query.Where(d=>!d.Archived&&SalesRules.Open.Contains(d.Stage)).OrderBy(d=>d.Id).Take(5001).ToArrayAsync();if(rows.Length>5000)throw new SalesFault(409,"alert_batch_limit","Phạm vi vượt5000cơ hội; thu hẹp công ty/đơn vị trước khi báo cáo");
        var ids=rows.Select(d=>d.OwnerId).Distinct().ToArray();var active=await db.Set<CoreUser>().Where(u=>ids.Contains(u.Id)&&u.Active).Select(u=>u.Id).ToArrayAsync();var result=new List<AlertFinding>();
        foreach(var group in rows.GroupBy(d=>(d.CompanyId,d.BusinessUnitId))){var settings=await Settings(group.Key.CompanyId,group.Key.BusinessUnitId);foreach(var d in group)foreach(var code in AlertRules.Detect(d,clock.GetUtcNow(),asOf??SalesRules.VietnamDate(clock.GetUtcNow()),settings,d.OwnerId is Guid ownerId && active.Contains(ownerId))){var rule=AlertRules.Codes[code];result.Add(new(AlertRules.Identity(d.Id,code),d.Id,d.Name,d.OwnerId ?? Guid.Empty,d.Stage,code,rule.Category,rule.Action,d.NextDate));}}
        return result.ToArray();
    }
    public async Task<int> Reconcile(SalesActor actor,Guid? company=null,Guid? unit=null)
    {
        var visible=sales.Opportunities(actor);if(company!=null)visible=visible.Where(d=>d.CompanyId==company);if(unit!=null)visible=visible.Where(d=>d.BusinessUnitId==unit);
        await using var tx=await db.Database.BeginTransactionAsync();await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(905002)");
        var current=await Current(actor,company,unit);var existing=await db.Set<AlertIssue>().Where(i=>visible.Select(d=>d.Id).Contains(i.OpportunityId)).ToListAsync();var now=clock.GetUtcNow();var live=current.Select(f=>f.IssueId).ToHashSet();
        foreach(var issue in existing.Where(i=>i.Active&&!live.Contains(i.Id))){issue.Active=false;issue.ResolvedAt=now;issue.LastSeen=now;}
        foreach(var finding in current){var issue=existing.SingleOrDefault(i=>i.Id==finding.IssueId);if(issue==null){db.Add(new AlertIssue{Id=finding.IssueId,OpportunityId=finding.OpportunityId,Code=finding.Code,Active=true,FirstSeen=now,LastSeen=now});}else{if(!issue.Active)issue.Episode++;issue.Active=true;issue.ResolvedAt=null;issue.LastSeen=now;}}
        await db.SaveChangesAsync();await tx.CommitAsync();return current.Length;
    }
    public async Task<AlertThreshold> Configure(AlertRuleInput i,long version,SalesActor actor)
    {
        SalesService.Demand((actor.User.Role is "manager" or "admin" or "director")&&CorePolicy.InScope(actor.User,actor.Grants,i.CompanyId,i.BusinessUnitId));AlertRules.Validate(new(i.DueDays,i.SlowHours,i.StaleDays));
        if(!await db.Set<Company>().AnyAsync(c=>c.Id==i.CompanyId&&c.Active)||i.BusinessUnitId!=null&&!await db.Set<BusinessUnit>().AnyAsync(b=>b.Id==i.BusinessUnitId&&b.CompanyId==i.CompanyId&&b.Active))throw new SalesFault(400,"threshold_scope","Đơn vị không hợp lệ");
        var row=await db.Set<AlertThreshold>().SingleOrDefaultAsync(r=>r.CompanyId==i.CompanyId&&r.BusinessUnitId==i.BusinessUnitId);SalesService.Match(version,row?.Version??0);if(row==null){row=new(){CompanyId=i.CompanyId,BusinessUnitId=i.BusinessUnitId};db.Add(row);}row.DueDays=i.DueDays;row.SlowHours=i.SlowHours;row.StaleDays=i.StaleDays;db.Set<AuditEvent>().Add(new AuditEvent{ActorId=actor.User.Id,Action="alert_threshold_changed",ResourceType="alert_rules",ResourceId=row.Id,CompanyId=i.CompanyId,CorrelationId=actor.CorrelationId});await db.SaveChangesAsync();return row;
    }
}
