using Intech.Notifications;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Procurement;

public sealed class ProcurementNotificationSource(ProcurementDbContext db, ProcurementAccess access, TimeProvider clock) : IProcurementNotificationSource
{
    public const string OrderPapers = "proc_order_papers";
    public const string OrderReturned = "proc_order_returned";

    public Task<bool> IsProcurementOnly(Guid user, CancellationToken ct) => access.IsProcurementOnly(user, ct);

    public async Task<IssueOccurrence[]> Scan(NotificationPolicy policy, CancellationToken ct)
    {
        var projects = await db.Set<Project>().Where(row => row.CompanyId == policy.CompanyId
                && (!policy.BusinessUnitId.HasValue || row.BusinessUnitId == policy.BusinessUnitId))
            .Select(row => new { row.Id, row.BusinessUnitId }).ToDictionaryAsync(row => row.Id, ct);
        var ids = projects.Keys.ToArray();
        var since = clock.GetUtcNow().AddDays(-90);
        var rows = await db.Set<ProcurementNotice>().Where(row => row.RecordedAt >= since && row.ProjectIds.Any(id => ids.Contains(id)))
            .OrderBy(row => row.RecordedAt).ThenBy(row => row.Id).Take(10001).ToArrayAsync(ct);
        NotificationRules.Demand(rows.Length <= 10000, 409, "procurement_notice_scope_limit", "Thu hẹp phạm vi chính sách thông báo mua hàng");
        var list = new List<IssueOccurrence>();
        foreach (var row in rows)
        {
            if (row.ProjectIds.Length == 0 || !row.ProjectIds.All(projects.ContainsKey)) continue;
            var primary = projects[row.ProjectIds[0]];
            if (row.ProjectIds.Any(id => projects[id].BusinessUnitId != primary.BusinessUnitId)) continue;
            list.Add(new(row.Id, 1, new("procurement", row.OrderId.HasValue ? "order" : "approval", (row.RoundId ?? row.OrderId)!.Value, policy.CompanyId, primary.BusinessUnitId, row.RecipientId),
                "procurement", row.Code, true));
        }
        return list.ToArray();
    }

    public async Task<Guid[]> AuthorizedSourceIds(Guid user, CancellationToken ct)
    {
        var scope = (await access.WorkspaceActions(user, ct)).Where(row => row.Reach == ProcurementReach.Project)
            .ToLookup(row => row.Action, row => row.ProjectId);
        if (!scope[ProcurementAction.NotificationRead].Any()) return [];
        var rows = await db.Set<ProcurementNotice>().Where(row => row.RecipientId == user).ToArrayAsync(ct);
        return rows.Where(row => Allowed(row, scope)).Select(row => row.Id).ToArray();
    }

    public async Task<Guid[]> Recipients(NotificationEvent item, CancellationToken ct)
    {
        var row = await Get(item, ct);
        if (row is null) return [];
        var scope = (await access.WorkspaceActions(row.RecipientId, ct)).Where(grant => grant.Reach == ProcurementReach.Project)
            .ToLookup(grant => grant.Action, grant => grant.ProjectId);
        return Allowed(row, scope) ? [row.RecipientId] : [];
    }

    public async Task<bool> IsActive(NotificationEvent item, Guid user, CancellationToken ct)
    {
        var row = await Get(item, ct);
        if (row?.OrderId is not null)
        {
            // Still open while one of the papers waits for this party, or while the sender has not sent a returned one again.
            var outcome = row.Code == OrderReturned ? "returned" : null;
            return row.RecipientId == user && await (from document in db.Set<OrderDocument>()
                                                     where row.DocumentIds.Contains(document.Id) && document.RemovedAt == null
                                                     select db.Set<OrderHandover>().Where(step => step.DocumentId == document.Id).OrderByDescending(step => step.Position)
                                                         .Select(step => new { step.Outcome }).First()).AnyAsync(last => last.Outcome == outcome, ct);
        }
        return row?.RecipientId == user && row.StepId.HasValue
            && await db.Set<ApprovalRound>().AnyAsync(round => round.Id == row.RoundId && round.ClosedAt == null
                && !db.Set<ApprovalRound>().Any(next => next.PreviousRoundId == round.Id), ct)
            && !await db.Set<ApprovalDecision>().AnyAsync(decision => decision.StepId == row.StepId, ct);
    }

    public async Task<string> Link(NotificationEvent item, Guid user, CancellationToken ct)
    {
        var row = await Get(item, ct);
        if (row?.RecipientId != user || row.ProjectIds.Length == 0) return "/procurement";
        var project = row.ProjectIds[0];
        if (row.OrderId.HasValue)
        {
            var orders = await Orders(row.DocumentIds).Select(order => new { order.ProposalId, order.SupplierId }).Distinct().Take(2).ToArrayAsync(ct);
            var list = $"/procurement/documents?project={project}&documentsTab=orders";
            return orders.Length == 1 ? $"{list}&order={orders[0].ProposalId}:{orders[0].SupplierId}" : list + "&show=" + (row.Code == OrderReturned ? "returned" : "mine");
        }
        if (row.StepId.HasValue) return $"/procurement/approvals?project={project}&round={row.RoundId}";
        var round = await db.Set<ApprovalRound>().AsNoTracking().SingleAsync(record => record.Id == row.RoundId, ct);
        if (round.ProposalRevisionId is Guid revision)
        {
            var proposal = await db.Set<ProposalRevision>().Where(record => record.Id == revision)
                .Select(record => record.ProposalId).SingleAsync(ct);
            return $"/procurement/proposals/{proposal}?project={project}&revision={revision}";
        }
        if (round.EvaluationRevisionId is Guid evaluation)
        {
            var proposal = await db.Set<EvaluationRevision>().Where(record => record.Id == evaluation)
                .Select(record => record.ProposalId).SingleAsync(ct);
            return $"/procurement/proposals/{proposal}?project={project}&tab=quote";
        }
        if (round.PaymentRequestRevisionId is Guid payment) return $"/procurement/payments?project={project}&request={payment}";
        return $"/procurement/projects?project={project}&tab={(round.NormRevisionId.HasValue ? "norm" : "catalog")}";
    }

    /// <summary>Which order the papers belong to, so that messages with the same title can be told apart. The supplier is left out: not every reader may see it.</summary>
    public async Task<IReadOnlyDictionary<Guid, string>> Subjects(Guid[] sources, CancellationToken ct)
    {
        var rows = await db.Set<ProcurementNotice>().Where(row => sources.Contains(row.Id) && row.OrderId != null).Select(row => new { row.Id, row.DocumentIds }).ToArrayAsync(ct);
        var result = new Dictionary<Guid, string>();
        foreach (var row in rows)
        {
            var orders = await (from order in Orders(row.DocumentIds)
                                join proposal in db.Set<Proposal>() on order.ProposalId equals proposal.Id
                                join project in db.Set<Project>() on proposal.ProjectId equals project.Id
                                select new { order.Id, Number = proposal.OrderNumber ?? proposal.BusinessNumber, Project = project.Name }).Distinct().ToArrayAsync(ct);
            if (orders.Length > 0)
                result[row.Id] = string.Join(" · ", new[] { $"{row.DocumentIds.Length} chứng từ", orders.Length == 1 ? orders[0].Number : $"{orders.Length} đơn hàng", orders[0].Project }
                    .Where(text => !string.IsNullOrEmpty(text)));
        }
        return result;
    }

    private IQueryable<SupplierOrder> Orders(Guid[] documents) => db.Set<SupplierOrder>()
        .Where(order => db.Set<OrderDocument>().Any(document => documents.Contains(document.Id) && document.OrderId == order.Id));

    private Task<ProcurementNotice?> Get(NotificationEvent item, CancellationToken ct) =>
        db.Set<ProcurementNotice>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == item.SourceId && (row.RoundId ?? row.OrderId) == item.ResourceId
            && row.RecipientId == item.OwnerId && row.Code == item.Code, ct);

    private static bool Allowed(ProcurementNotice row, ILookup<ProcurementAction, Guid> scope) =>
        row.ProjectIds.Length > 0 && row.ProjectIds.All(project => scope[ProcurementAction.NotificationRead].Contains(project)
            && scope[row.RequiredAction].Contains(project));
}
