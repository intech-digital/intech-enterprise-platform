using Intech.BuildingBlocks.Core;
using Intech.Notifications;
using Intech.Sales.Application;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Intech.Sales.Automation;

public sealed class SalesNotificationSource(SalesDbContext db,SalesService sales,ReportAccess access,AlertEngine alerts,Intech.BuildingBlocks.FoundationDbContext core):INotificationSource
{
    public async Task DemandManagement(Guid actor,Guid company,Guid? unit,CancellationToken ct=default)
    {
        try{var a=await access.Actor(actor,"notification-policy");ReportAccess.Manage(a,company,unit);}catch(Intech.Sales.Domain.SalesFault f){throw new NotificationFault(f.Status,"notification_scope","Không có quyền quản lý phạm vi");}
        if(!await db.Set<Company>().AnyAsync(c=>c.Id==company&&c.Active,ct)||unit!=null&&!await db.Set<BusinessUnit>().AnyAsync(b=>b.Id==unit&&b.CompanyId==company&&b.Active,ct))throw new NotificationFault(400,"notification_scope","Đơn vị không hợp lệ");
    }
    private async Task<SalesActor?> Audience(Guid user)
    {
        try{var a=await access.Actor(user,"notification-resource");return NotificationRules.Roles.Contains(a.User.Role)?a:null;}catch(Intech.Sales.Domain.SalesFault f)when(f.Status is 403 or 404){return null;}
    }
    private IQueryable<Intech.Sales.Domain.Opportunity> Visible(SalesActor a)
    {
        // Notifications deliberately require explicit director grants; Core's wider Sales read stays unchanged.
        var wide=a.Grants.Where(g=>g.BusinessUnitId==null).Select(g=>g.CompanyId).ToArray();var units=a.Grants.Where(g=>g.BusinessUnitId!=null).Select(g=>g.BusinessUnitId!.Value).ToArray();
        var q=sales.Opportunities(a).AsNoTracking().Where(o=>wide.Contains(o.CompanyId)||o.BusinessUnitId!=null&&units.Contains(o.BusinessUnitId.Value));return a.User.Role=="sale"?q.Where(o=>o.OwnerId==a.User.Id):q;
    }
    public async Task<Guid[]> AuthorizedResources(Guid user,CancellationToken ct=default)
    {
        var a=await Audience(user);if(a==null||a.Grants.Length==0)return[];var ids=await Visible(a).OrderBy(o=>o.Id).Select(o=>o.Id).Take(5001).ToArrayAsync(ct);NotificationRules.Demand(ids.Length<=5000,409,"notification_resource_limit","Phạm vi trên5000hồ sơ; cần bộ lọc tổ chức trước khi mở rộng");return ids;
    }
    public async Task<bool> CanAccess(Guid user,BusinessResource resource,CancellationToken ct=default)
    {if(resource.Module!="sales"||resource.Kind!="opportunity")return false;var a=await Audience(user);return a!=null&&a.Grants.Length>0&&await Visible(a).AnyAsync(o=>o.Id==resource.Id,ct);}
    public async Task<IssueOccurrence[]> Scan(NotificationPolicy policy,CancellationToken ct=default)
    {
        await DemandManagement(policy.CreatorId,policy.CompanyId,policy.BusinessUnitId,ct);var actor=await access.Actor(policy.CreatorId,"notification-scan");await alerts.Reconcile(actor,policy.CompanyId,policy.BusinessUnitId);
        var q=sales.Opportunities(actor).Where(o=>o.CompanyId==policy.CompanyId);if(policy.BusinessUnitId!=null)q=q.Where(o=>o.BusinessUnitId==policy.BusinessUnitId);
        var rows=await(from issue in db.Set<AlertIssue>().AsNoTracking() join o in q on issue.OpportunityId equals o.Id orderby issue.Id select new{Issue=issue,Resource=new BusinessResource("sales","opportunity",o.Id,o.CompanyId,o.BusinessUnitId,o.OwnerId ?? Guid.Empty)}).Take(5001).ToArrayAsync(ct);
        NotificationRules.Demand(rows.Length<=5000,409,"notification_issue_limit","Phạm vi trên5000issue; thu hẹp công ty/BU");return rows.Select(r=>new IssueOccurrence(r.Issue.Id,r.Issue.Episode,r.Resource,AlertRules.Codes[r.Issue.Code].Category,r.Issue.Code,r.Issue.Active)).ToArray();
    }
    public async Task<bool> IsActive(NotificationEvent item,Guid user,CancellationToken ct=default)
    {
        if(!await CanAccess(user,item.Resource(),ct))return false;var a=await access.Actor(user,"notification-condition");return(await alerts.Current(a,item.CompanyId,item.BusinessUnitId,null,null,item.ResourceId)).Any(f=>f.Code==item.Code);
    }
    public async Task<Guid[]> Recipients(NotificationEvent item,NotificationPolicy policy,CancellationToken ct=default)
    {
        if(item.SourceModule!="sales"||item.ResourceKind!="opportunity")return[];
        // Resolve the current record scope, not historical event scope. Two bounded reads replace per-candidate lookups.
        var resource=await db.Opportunities.AsNoTracking().Where(o=>o.Id==item.ResourceId&&db.Set<Company>().Any(c=>c.Id==o.CompanyId&&c.Active)&&(o.BusinessUnitId==null||db.Set<BusinessUnit>().Any(b=>b.Id==o.BusinessUnitId&&b.Active))).Select(o=>new{o.CompanyId,o.BusinessUnitId,o.OwnerId}).SingleOrDefaultAsync(ct);
        if(resource==null)return[];
        var ids=await core.Users.AsNoTracking().Where(u=>u.Active&&policy.Roles.Contains(u.Role)&&NotificationRules.Roles.Contains(u.Role)
            &&(u.Role!="sale"||u.Id==resource.OwnerId)
            &&core.Memberships.Any(g=>g.UserId==u.Id&&g.CompanyId==resource.CompanyId&&(g.BusinessUnitId==null||g.BusinessUnitId==resource.BusinessUnitId)))
            .OrderBy(u=>u.Id).Select(u=>u.Id).Take(501).ToArrayAsync(ct);
        NotificationRules.Demand(ids.Length<=500,409,"notification_audience_limit","Tối đa500người nhận trong phạm vi Local");return ids;
    }
}
