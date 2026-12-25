using Intech.Notifications;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Procurement;

public sealed class ProcurementNotificationSource(ProcurementDbContext db, ProcurementAccess access, TimeProvider clock) : IProcurementNotificationSource
{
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
            list.Add(new(row.Id, 1, new("procurement", "approval", row.RoundId, policy.CompanyId, primary.BusinessUnitId, row.RecipientId),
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

    private Task<ProcurementNotice?> Get(NotificationEvent item, CancellationToken ct) =>
        db.Set<ProcurementNotice>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == item.SourceId && row.RoundId == item.ResourceId
            && row.RecipientId == item.OwnerId && row.Code == item.Code, ct);

    private static bool Allowed(ProcurementNotice row, ILookup<ProcurementAction, Guid> scope) =>
        row.ProjectIds.Length > 0 && row.ProjectIds.All(project => scope[ProcurementAction.NotificationRead].Contains(project)
            && scope[row.RequiredAction].Contains(project));
}
