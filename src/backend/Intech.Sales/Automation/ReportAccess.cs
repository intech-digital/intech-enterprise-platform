using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Application;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Intech.Sales.Automation;

public sealed class ReportAccess(FoundationDbContext core,SalesDbContext db)
{
    public static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
    public static ReportDefinition Definition(ReportConfiguration c)=>JsonSerializer.Deserialize<ReportDefinition>(c.Definition,Json)!;
    public static ReportDefinition Definition(ReportRun r)=>JsonSerializer.Deserialize<ReportDefinition>(r.Definition,Json)!;
    public async Task<SalesActor> Actor(Guid id, string correlation)
    {
        var user = await core.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id && u.Active);
        var actor = user is null ? null : await SalesIdentity.Resolve(core, user, correlation, inheritedAccess: true);
        return actor ?? throw new SalesFault(403, "report_actor_inactive", user is { MustChangePassword: true }
            ? $"{user.DisplayName} cần đổi mật khẩu lần đầu trước khi nhận báo cáo" : "Tài khoản không còn hiệu lực");
    }
    public static void Manage(SalesActor a,Guid company,Guid? unit)=>SalesService.Demand((a.User.Role is "director" or "admin" or "manager")&&CorePolicy.InScope(a.User,a.Grants,company,unit));
    public IQueryable<ReportConfiguration> Configurations(SalesActor a)
    {
        var companies=a.Grants.Where(g=>g.BusinessUnitId==null).Select(g=>g.CompanyId).ToArray();var units=a.Grants.Where(g=>g.BusinessUnitId!=null).Select(g=>g.BusinessUnitId!.Value).ToArray();
        return db.Set<ReportConfiguration>().Where(c=>db.Set<Company>().Any(co=>co.Id==c.CompanyId&&co.Active)&&(c.BusinessUnitId==null||db.Set<BusinessUnit>().Any(b=>b.Id==c.BusinessUnitId&&b.Active))&&(a.User.Role=="director"||companies.Contains(c.CompanyId)||c.BusinessUnitId!=null&&units.Contains(c.BusinessUnitId.Value)));
    }
    public async Task<ReportConfiguration> Configuration(Guid id,SalesActor a){var c=await Configurations(a).SingleOrDefaultAsync(c=>c.Id==id)??throw new SalesFault(404,"report_config_not_found","Không tìm thấy cấu hình trong phạm vi");Manage(a,c.CompanyId,c.BusinessUnitId);return c;}
    public async Task<SalesActor> Recipient(Guid id,ReportDefinition d,string correlation)
    {
        var a=await Actor(id,correlation);SalesService.Demand(a.User.Role!="viewer"&&(a.User.Role=="director"||a.Grants.Any(g=>g.CompanyId==d.CompanyId&&(d.BusinessUnitId==null||g.BusinessUnitId==null||g.BusinessUnitId==d.BusinessUnitId))));return a;
    }
    public async Task<Guid[]> Recipients(ReportDefinition d)
    {
        var ids=await core.Users.Where(u=>u.Active&&(d.RecipientIds.Contains(u.Id)||d.CcIds.Contains(u.Id)||u.Role=="director"&&d.RecipientRoles.Contains(u.Role)||SalesIdentity.Seats(core).Any(s=>s.UserId==u.Id&&d.RecipientRoles.Contains(s.Role)))).Select(u=>u.Id).Take(501).ToArrayAsync();if(ids.Length>500)throw new SalesFault(409,"recipient_limit","Tối đa500người nhận; thu hẹp cấu hình");
        var valid=new List<Guid>();foreach(var id in ids){try{await Recipient(id,d,"recipient-selection");valid.Add(id);}catch(SalesFault f)when(f.Status==403){}}
        return valid.Distinct().ToArray();
    }
    public async Task<object[]> RecipientOptions(Guid company,Guid? unit,SalesActor actor)
    {
        Manage(actor,company,unit);
        if(!await core.Companies.AnyAsync(c=>c.Id==company&&c.Active)||unit!=null&&!await core.BusinessUnits.AnyAsync(b=>b.Id==unit&&b.CompanyId==company&&b.Active))throw new SalesFault(400,"report_scope","Đơn vị không hợp lệ");
        var seats=SalesIdentity.Seats(core).Where(s=>s.Role!="viewer"&&s.CompanyId==company&&(unit==null||s.BusinessUnitId==null||s.BusinessUnitId==unit));
        var rows=await core.Users.AsNoTracking().Where(u=>u.Active&&!u.MustChangePassword&&(u.Role=="director"||seats.Any(s=>s.UserId==u.Id))).OrderBy(u=>u.DisplayName).ThenBy(u=>u.Id).Select(u=>new{u.Id,u.DisplayName,Role=u.Role=="director"?u.Role:seats.Where(s=>s.UserId==u.Id).Select(s=>s.Role).First()}).Take(501).ToArrayAsync();
        if(rows.Length>500)throw new SalesFault(409,"recipient_limit","Thu hẹp phạm vi; tối đa500người nhận Local");return rows.Cast<object>().ToArray();
    }
    public static string Stamp(SalesActor actor,ReportDefinition d)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new{actor.User.Id,actor.User.Role,actor.User.SessionVersion,d.CompanyId,d.BusinessUnitId,grants=actor.Grants.OrderBy(g=>g.CompanyId).ThenBy(g=>g.BusinessUnitId).Select(g=>new{g.CompanyId,g.BusinessUnitId})},Json))));
    public async Task Validate(ReportDefinition d,SalesActor a)
    {
        Manage(a,d.CompanyId,d.BusinessUnitId);
        if(string.IsNullOrWhiteSpace(d.Name)||d.Name.Length>150||d.TimeZone!="Asia/Ho_Chi_Minh"||d.Hours==null||d.Hours.Length is <1 or >24||d.Hours.Distinct().Count()!=d.Hours.Length||d.Hours.Any(h=>h is <0 or >23)||d.Days==null||d.Days.Length is <1 or >7||d.Days.Distinct().Count()!=d.Days.Length||d.Days.Any(day=>day is <1 or >7))throw new SalesFault(400,"report_schedule","Chọn giờ0–23, ngày1–7 không trùng, múi giờ Asia/Ho_Chi_Minh");
        if(d.ContentTypes==null||d.ContentTypes.Length==0||d.ContentTypes.Any(t=>!new[]{"over","due","stale","none","sales","team","blocks","service","source","company","bu"}.Contains(t))||d.RecipientRoles==null||d.RecipientRoles.Any(r=>r is not("sale" or "manager" or "director"))||d.RecipientIds==null||d.CcIds==null||d.TeamIds==null||d.Blocks==null||d.RecipientIds.Length+d.CcIds.Length>200||d.TeamIds.Length>200||d.Blocks.Length>20||d.Blocks.Any(b=>b is null))throw new SalesFault(400,"report_content","Nội dung/người nhận/khối không hợp lệ");
        if(d.RecipientRoles.Length+d.RecipientIds.Length+d.CcIds.Length==0)throw new SalesFault(400,"report_recipient","Chọn ít nhất một nhóm hoặc người nhận");
        foreach(var text in new[]{d.Subject,d.Intro,d.Outro})if(text==null||text.Length>4000)throw new SalesFault(400,"report_template","Mẫu nội dung quá dài");
        if(d.Subject.Length is <1 or >250||d.Subject.Contains('\r')||d.Subject.Contains('\n'))throw new SalesFault(400,"report_subject","Tiêu đề1–250ký tự, không xuống dòng");
        var allowed=new[]{"ten","ngay","so_du_an","so_cham","pham_vi"};foreach(System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(d.Subject+d.Intro+d.Outro,"\\{([^{}]+)\\}"))if(!allowed.Contains(match.Groups[1].Value))throw new SalesFault(400,"report_placeholder","Placeholder không được hỗ trợ");
        if(!await core.Companies.AnyAsync(c=>c.Id==d.CompanyId&&c.Active)||d.BusinessUnitId!=null&&!await core.BusinessUnits.AnyAsync(b=>b.Id==d.BusinessUnitId&&b.CompanyId==d.CompanyId&&b.Active))throw new SalesFault(400,"report_scope","Đơn vị không hợp lệ");
        foreach(var id in d.RecipientIds.Concat(d.CcIds).Distinct())await Recipient(id,d,a.CorrelationId);
        var members=d.TeamIds.Concat(d.Blocks.SelectMany(b=>b.Members??[])).Distinct().ToArray();
        foreach(var block in d.Blocks)if(string.IsNullOrWhiteSpace(block.Name)||block.Name.Length>150||block.Members==null||block.Members.Length>200)throw new SalesFault(400,"report_block","Khối cần tên và tối đa200UUID thành viên");
        if(d.Blocks.SelectMany(b=>b.Members).Distinct().Count()!=d.Blocks.Sum(b=>b.Members.Length))throw new SalesFault(400,"report_block_duplicate","Một người chỉ thuộc một khối trong cấu hình; không cộng trùng");
        foreach(var id in members)await Recipient(id,d,a.CorrelationId);
    }
}
