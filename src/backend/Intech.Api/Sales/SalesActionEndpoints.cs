using Intech.Sales.Application;
using Intech.Sales.Automation;
using Intech.Sales.Domain;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Sales;

public sealed record OutstandingRow(Guid Id,string Name,string Stage,Guid? OwnerId,string NextAction,DateOnly? NextDate,DateOnly? CloseDate,bool OverdueFollowup,bool OverdueClose,bool Inactive,bool Stale,bool DueSoon,bool MissingPlan,bool NotEvaluated);
public static class SalesActionEndpoints
{
    public static void MapSalesActions(this WebApplication app)
    {
        app.MapGet("/api/sales/actions",async(AlertEngine alerts,SalesService sales,HttpContext c,int page=1,int size=20,string kind="all",Guid? companyId=null,Guid? businessUnitId=null,Guid? ownerId=null)=>{
            SalesService.Bounds(page,size);if(kind is not("all" or "over" or "due" or "stale" or "none"))throw new SalesFault(400,"invalid_alert_kind","Nhóm cảnh báo không hợp lệ");var actor=await SalesEndpoints.Actor(c);var findings=await alerts.Current(actor,companyId,businessUnitId,ownerId);if(kind!="all")findings=findings.Where(f=>f.Category==kind).ToArray();var ids=findings.Select(f=>f.OpportunityId).Distinct().ToArray();var rows=await sales.Opportunities(actor).AsNoTracking().Where(d=>ids.Contains(d.Id)).OrderBy(d=>d.NextDate).ThenBy(d=>d.Id).Skip((page-1)*size).Take(size).ToArrayAsync();
            return Results.Ok(new Page<OutstandingRow>(page,size,ids.Length,rows.Select(d=>{var codes=findings.Where(f=>f.OpportunityId==d.Id).Select(f=>f.Code).ToHashSet();return new OutstandingRow(d.Id,d.Name,d.Stage,d.OwnerId,d.NextAction,d.NextDate,d.CloseDate,codes.Contains("overdue_followup"),codes.Contains("overdue_close"),codes.Contains("inactive"),codes.Contains("stale"),codes.Contains("due"),codes.Contains("missing_plan")||codes.Contains("unassigned"),codes.Contains("not_evaluated"));}).ToArray()));
        }).RequireAuthorization().WithTags("Sales outstanding actions");
    }
}
