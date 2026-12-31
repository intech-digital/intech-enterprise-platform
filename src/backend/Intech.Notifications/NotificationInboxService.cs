using Microsoft.EntityFrameworkCore;

namespace Intech.Notifications;

public sealed class NotificationInboxService(NotificationDbContext db,INotificationSource source,TimeProvider clock)
{
    public async Task<IQueryable<NotificationInbox>> Authorized(Guid user,CancellationToken ct=default)
    {
        var ids = await source.AuthorizedResources(user, ct);
        var procurement = await source.AuthorizedProcurementSourceIds(user, ct);
        return db.Inbox.Where(i => i.UserId == user && db.Events.Any(e => e.Id == i.EventId
            && (e.SourceModule == "sales" && ids.Contains(e.ResourceId) || e.SourceModule == "procurement" && procurement.Contains(e.SourceId))));
    }
    public static IQueryable<NotificationInbox> Filter(IQueryable<NotificationInbox> q,NotificationDbContext db,InboxFilter filter)
    {
        if(filter.Category!=null){NotificationRules.Demand(NotificationRules.Categories.Contains(filter.Category),400,"inbox_category","Nhóm thông báo không hợp lệ");q=q.Where(i=>db.Events.Any(e=>e.Id==i.EventId&&e.Category==filter.Category));}
        if(filter.Read!=null)q=filter.Read.Value?q.Where(i=>i.ReadAt!=null):q.Where(i=>i.ReadAt==null);
        NotificationRules.Demand(filter.From==null||filter.To==null||filter.From<=filter.To,400,"inbox_dates","Khoảng ngày không hợp lệ");
        NotificationRules.Demand((filter.From==null||filter.From.Value.Year is >=2000 and <=2200)&&(filter.To==null||filter.To.Value.Year is >=2000 and <=2200),400,"inbox_dates","Khoảng ngày chỉ hỗ trợ năm2000–2200");
        if(filter.From!=null){var start=new DateTimeOffset(filter.From.Value.ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(7)).ToUniversalTime();q=q.Where(i=>i.CreatedAt>=start);}
        if(filter.To!=null){var end=new DateTimeOffset(filter.To.Value.AddDays(1).ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(7)).ToUniversalTime();q=q.Where(i=>i.CreatedAt<end);}
        return q;
    }
    public async Task<NotificationPage<InboxRow>> List(Guid user,int page,int size,InboxFilter filter,CancellationToken ct=default)
    {
        NotificationRules.Demand(page is >=1 and <=100000&&size is >=1 and <=100,400,"inbox_pagination","Phân trang không hợp lệ");var q=Filter(await Authorized(user,ct),db,filter).AsNoTracking();
        var rows=await(from i in q join e in db.Events on i.EventId equals e.Id orderby i.CreatedAt descending,i.Id select new{Row=new InboxRow(i.Id,e.Category,e.Code,i.CreatedAt,i.ReadAt,i.Version,null),e.SourceModule,e.SourceId}).Skip((page-1)*size).Take(size).ToArrayAsync(ct);
        var subjects=await source.Subjects(rows.Where(r=>r.SourceModule=="procurement").Select(r=>r.SourceId).ToArray(),ct);
        return new(page,size,await q.CountAsync(ct),rows.Select(r=>r.Row with{Subject=subjects.GetValueOrDefault(r.SourceId)}).ToArray());
    }
    public async Task<int> Unread(Guid user,CancellationToken ct=default)=>await(await Authorized(user,ct)).CountAsync(i=>i.ReadAt==null,ct);
    public async Task<(NotificationInbox Inbox,NotificationEvent Event)> Item(Guid id,Guid user,CancellationToken ct=default)
    {
        var item=await(await Authorized(user,ct)).SingleOrDefaultAsync(i=>i.Id==id,ct)??throw new NotificationFault(404,"notification_missing","Không tìm thấy thông báo trong phạm vi hiện tại");var e=await db.Events.AsNoTracking().SingleAsync(e=>e.Id==item.EventId,ct);return(item,e);
    }
    public async Task<object> Detail(Guid id,Guid user,CancellationToken ct=default)
    {
        var x=await Item(id,user,ct);var active=await source.IsActive(x.Event,user,ct);var row=x.Inbox;var e=x.Event;
        var deliveries=await db.Deliveries.AsNoTracking().Where(d=>d.InboxId==id).OrderBy(d=>d.Id).Select(d=>new{d.Id,d.DeviceId,d.State,d.AttemptCount,d.ErrorCode,d.NextAttemptAt,d.AcceptedAt,d.Version}).ToArrayAsync(ct);
        var url = await source.ResourceLink(e, user, ct);
        var subject = e.SourceModule == "procurement" ? (await source.Subjects([e.SourceId], ct)).GetValueOrDefault(e.SourceId) : null;
        return new{row.Id,row.CreatedAt,row.ReadAt,row.Version,e.Category,e.Code,issueId=e.SourceId,occurrence=e.Occurrence,conditionActive=active,subject,
            title=e.SourceModule == "procurement" ? "Hồ sơ mua hàng" : "Cơ hội cần xử lý",resource=new{e.ResourceKind,e.ResourceId,url},deliveries};
    }
    public async Task MarkRead(Guid id,Guid user,CancellationToken ct=default)
    {
        var x=await Item(id,user,ct);var now=clock.GetUtcNow();await db.Inbox.Where(i=>i.Id==x.Inbox.Id&&i.UserId==user&&i.ReadAt==null).ExecuteUpdateAsync(s=>s.SetProperty(i=>i.ReadAt,now).SetProperty(i=>i.Version,i=>i.Version+1).SetProperty(i=>i.UpdatedAt,now),ct);
    }
    public async Task<int> MarkAllRead(Guid user,InboxFilter filter,CancellationToken ct=default)
    {
        var q=Filter(await Authorized(user,ct),db,filter).Where(i=>i.ReadAt==null);var now=clock.GetUtcNow();return await q.ExecuteUpdateAsync(s=>s.SetProperty(i=>i.ReadAt,now).SetProperty(i=>i.Version,i=>i.Version+1).SetProperty(i=>i.UpdatedAt,now),ct);
    }
    public async Task<object> Preferences(Guid user,CancellationToken ct=default)
    {
        var p=await db.Preferences.AsNoTracking().SingleOrDefaultAsync(p=>p.UserId==user,ct);return new{version=p?.Version??0,inboxEnabled=p?.InboxEnabled??true,pushEnabled=p?.PushEnabled??false,categories=p?.Categories??NotificationRules.Categories};
    }
    public async Task<object> SavePreferences(Guid user,PreferenceInput input,long version,CancellationToken ct=default)
    {
        NotificationRules.ValidateCategories(input.Categories);var p=await db.Preferences.SingleOrDefaultAsync(p=>p.UserId==user,ct);NotificationRules.Match(version,p?.Version??0);if(p==null){p=new(){UserId=user};db.Add(p);}p.InboxEnabled=input.InboxEnabled;p.PushEnabled=input.PushEnabled;p.Categories=input.Categories;await db.SaveChangesAsync(ct);return await Preferences(user,ct);
    }
}
