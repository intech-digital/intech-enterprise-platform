using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Application;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Intech.Sales.Automation;

public sealed record CustomBlockResult(string Name,Guid[] Members,int Open,decimal Pipeline,int Slow,decimal MonthActual,decimal MonthTarget,decimal YtdActual,decimal YtdTarget,decimal NearValue,string Risk,bool Total=false);
public sealed record ReportScope(Guid CompanyId,Guid? BusinessUnitId,Guid? OwnerId);
public sealed record StructuredReport(int SchemaVersion,string CalculationVersion,int Year,int Month,DateTimeOffset GeneratedAt,ReportScope Scope,string SourceWatermark,Dashboard Metrics,AlertFinding[] Alerts,CustomBlockResult[] Blocks,Dictionary<Guid,string> People,string[] ContentTypes);
public sealed record RenderedReport(string Subject,string Html);
public sealed class ReportEngine(SalesDbContext db,SalesService sales,SalesReports reports,AlertEngine alerts,TimeProvider clock)
{
    public const string Version="sales-report-v1";
    public async Task<StructuredReport> Generate(ReportDefinition definition,SalesActor recipient,int year,int month)
    {
        Guid? owner=recipient.User.Role=="sale"?recipient.User.Id:null;
        var data=await reports.Dashboard(recipient,year,month,definition.CompanyId,definition.BusinessUnitId,owner);
        var issues=(await alerts.Current(recipient,definition.CompanyId,definition.BusinessUnitId,owner)).Where(a=>definition.ContentTypes.Contains(a.Category)).ToArray();
        // Stable IDs and versions, including targets and customers, identify all source revisions used.
        var query=sales.Opportunities(recipient).AsNoTracking().Where(d=>d.CompanyId==definition.CompanyId);var customers=sales.Customers(recipient).AsNoTracking().Where(d=>d.CompanyId==definition.CompanyId);var targets=reports.Targets(recipient).Where(t=>t.CompanyId==definition.CompanyId&&t.Year==year);
        if(definition.BusinessUnitId!=null){query=query.Where(d=>d.BusinessUnitId==definition.BusinessUnitId);customers=customers.Where(d=>d.BusinessUnitId==definition.BusinessUnitId);targets=targets.Where(t=>t.BusinessUnitId==definition.BusinessUnitId);}
        if(owner!=null){query=query.Where(d=>d.OwnerId==owner);customers=customers.Where(d=>d.OwnerId==owner);targets=targets.Where(t=>t.OwnerId==owner);}
        var revisions=await query.OrderBy(d=>d.Id).Select(d=>d.Id+":"+d.Version).Take(5001).ToArrayAsync();var customerRevisions=await customers.OrderBy(d=>d.Id).Select(d=>d.Id+":"+d.Version).Take(5001).ToArrayAsync();var targetRevisions=await targets.OrderBy(d=>d.Id).Select(d=>d.Id+":"+d.Version).Take(5001).ToArrayAsync();
        if(revisions.Length>5000||customerRevisions.Length>5000||targetRevisions.Length>5000)throw new Intech.Sales.Domain.SalesFault(409,"report_batch_limit","Thu hẹp phạm vi báo cáo; không cắt dữ liệu âm thầm");
        var watermark=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|',revisions.Concat(customerRevisions).Concat(targetRevisions)))));
        var ids=data.Salespeople.Select(p=>p.OwnerId).Concat(issues.Select(a=>a.OwnerId)).Distinct().ToArray();var people=await db.Set<CoreUser>().Where(u=>ids.Contains(u.Id)).ToDictionaryAsync(u=>u.Id,u=>u.DisplayName);
        return new(1,Version,year,month,clock.GetUtcNow(),new(definition.CompanyId,definition.BusinessUnitId,owner),watermark,data,issues,Blocks(data.Salespeople,definition.Blocks),people,definition.ContentTypes);
    }
    public static CustomBlockResult[] Blocks(IReadOnlyList<OwnerResult> people,ReportBlock[] blocks)
    {
        static CustomBlockResult Sum(string name,OwnerResult[] rows,bool total=false){var yt=rows.Sum(p=>p.YtdTarget);var ya=rows.Sum(p=>p.YtdActual);var near=rows.Sum(p=>p.NearValue);return new(name,rows.Select(p=>p.OwnerId).ToArray(),rows.Sum(p=>p.Open),rows.Sum(p=>p.Pipeline),rows.Sum(p=>p.Slow),rows.Sum(p=>p.MonthActual),rows.Sum(p=>p.MonthTarget),ya,yt,near,yt==0?"":ya>=yt?"low":yt-ya>near?"high":"mid",total);}
        var used=new HashSet<Guid>();var result=new List<CustomBlockResult>();foreach(var block in blocks){var rows=people.Where(p=>block.Members.Contains(p.OwnerId)&&!used.Contains(p.OwnerId)).ToArray();foreach(var row in rows)used.Add(row.OwnerId);result.Add(Sum(block.Name,rows));}
        var rest=people.Where(p=>!used.Contains(p.OwnerId)&&(p.Open!=0||p.MonthTarget!=0||p.YtdTarget!=0||p.YtdActual!=0)).ToArray();if(rest.Length>0)result.Add(Sum("Chưa xếp khối",rest));result.Add(Sum("TỔNG CỘNG",people.Where(p=>used.Contains(p.OwnerId)||rest.Contains(p)).ToArray(),true));return result.ToArray();
    }
    public static RenderedReport Render(StructuredReport r,ReportDefinition d,string recipientName)
    {
        static string E(string? v)=>WebUtility.HtmlEncode(v??"");static string Money(decimal v)=>v.ToString("N2",CultureInfo.GetCultureInfo("vi-VN"))+" ₫";
        var vars=new Dictionary<string,string>{{"ten",recipientName},{"ngay",r.GeneratedAt.ToOffset(TimeSpan.FromHours(7)).ToString("dd/MM/yyyy",CultureInfo.InvariantCulture)},{"so_du_an",r.Alerts.Select(a=>a.OpportunityId).Distinct().Count().ToString(CultureInfo.InvariantCulture)},{"so_cham",r.Alerts.Where(a=>a.Category=="over").Select(a=>a.OpportunityId).Distinct().Count().ToString(CultureInfo.InvariantCulture)},{"pham_vi",r.Scope.OwnerId!=null?"của bạn":"phạm vi được cấp"}};
        string Fill(string text)=>System.Text.RegularExpressions.Regex.Replace(text,"\\{(\\w+)\\}",m=>vars.GetValueOrDefault(m.Groups[1].Value,m.Value));
        var html=new StringBuilder("<!doctype html><html lang=\"vi\"><meta charset=\"utf-8\"><body style=\"font:14px Arial,sans-serif;color:#1b2430\"><h1>INTECH · Báo cáo kinh doanh</h1>");html.Append("<p>Chào ").Append(E(recipientName)).Append("</p><p>").Append(E(Fill(d.Intro)).Replace("\n","<br>",StringComparison.Ordinal)).Append("</p><p>Giá trị cơ hội trúng chưa phải tiền đã thu hoặc doanh thu kế toán.</p>");
        void Table(string title,string[] headers,IEnumerable<string[]> rows){html.Append("<h2>").Append(E(title)).Append("</h2><table cellpadding=\"7\" style=\"border-collapse:collapse;width:100%\"><thead><tr>");foreach(var h in headers)html.Append("<th style=\"text-align:left;border-bottom:1px solid #e3e7ed\">").Append(E(h)).Append("</th>");html.Append("</tr></thead><tbody>");foreach(var row in rows){html.Append("<tr>");foreach(var cell in row)html.Append("<td style=\"border-bottom:1px solid #e3e7ed\">").Append(E(cell)).Append("</td>");html.Append("</tr>");}html.Append("</tbody></table>");}
        if(r.ContentTypes.Contains("sales")||r.ContentTypes.Contains("team"))Table("Kết quả và chỉ tiêu tháng / lũy kế",["Nhân viên","Đang theo / chậm","Tháng: đạt / chỉ tiêu","Lũy kế: đạt / chỉ tiêu","Nguy cơ"],r.Metrics.Salespeople.Where(p=>d.ShowTeam&&(d.TeamIds.Length==0||d.TeamIds.Contains(p.OwnerId))||p.OwnerId==r.Scope.OwnerId).Select(p=>new[]{r.People.GetValueOrDefault(p.OwnerId,"Nhân viên"),$"{p.Open} / {p.Slow}",Money(p.MonthActual)+" / "+Money(p.MonthTarget),Money(p.YtdActual)+" / "+Money(p.YtdTarget),p.Risk=="high"?"Cao":p.Risk=="mid"?"Cần theo dõi":p.Risk=="low"?"Đã đạt":"Chưa có chỉ tiêu"}));
        if(r.ContentTypes.Contains("blocks"))Table("Khối kinh doanh",["Khối","Đang theo","Chậm","Tháng đạt / chỉ tiêu","Lũy kế đạt / chỉ tiêu"],r.Blocks.Select(b=>new[]{b.Name,b.Open.ToString(CultureInfo.InvariantCulture),b.Slow.ToString(CultureInfo.InvariantCulture),Money(b.MonthActual)+" / "+Money(b.MonthTarget),Money(b.YtdActual)+" / "+Money(b.YtdTarget)}));
        if(r.ContentTypes.Contains("company"))Table("Công ty",["Công ty UUID","Đang theo","Tháng đạt / chỉ tiêu"],r.Metrics.Blocks.Select(b=>new[]{b.CompanyId.ToString(),b.Open.ToString(CultureInfo.InvariantCulture),Money(b.MonthActual)+" / "+Money(b.MonthTarget)}));
        if(r.ContentTypes.Contains("bu"))Table("Đơn vị kinh doanh",["Đơn vị UUID","Số cơ hội","Giá trị trúng"],r.Metrics.BusinessUnits.Select(b=>new[]{b.Key,b.Count.ToString(CultureInfo.InvariantCulture),Money(b.Value)}));
        foreach(var type in new[]{"service","source"})if(r.ContentTypes.Contains(type))Table(type=="service"?"Dịch vụ":"Nguồn khách",["Nhóm","Đang theo","Trúng / mất","Giá trị trúng"],(type=="service"?r.Metrics.ServiceStats:r.Metrics.SourceStats).Select(b=>new[]{b.Key,b.Open.ToString(CultureInfo.InvariantCulture),$"{b.Won} / {b.Lost}",Money(b.WonValue)}));
        Table("Cơ hội cần xử lý",["Dự án","Nhóm vấn đề","Cần làm"],r.Alerts.Select(a=>new[]{a.Name,a.Category=="over"?"Chậm / quá hạn":a.Category=="due"?"Sắp đến hạn":a.Category=="stale"?"Đứng bước lâu":"Thiếu kế hoạch / đánh giá",a.Action}));
        html.Append("<p>").Append(E(Fill(d.Outro)).Replace("\n","<br>",StringComparison.Ordinal)).Append("</p></body></html>");return new(Fill(d.Subject),html.ToString());
    }
}
