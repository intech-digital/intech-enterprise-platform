using System.Security.Claims;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

internal sealed class ProcurementResources(ProcurementDbContext db, ProcurementAccess access)
{
    public Task<bool> HasPaymentReadScope(ClaimsPrincipal actor, Guid revisionId, CancellationToken ct) =>
        HasAllPaymentLineScopes(actor, revisionId, ProcurementAction.PaymentRead, ct);

    public async Task<bool> HasPaymentPostingScope(ClaimsPrincipal actor, Guid requestRevisionId, CancellationToken ct)
    {
        if (!await HasAllPaymentLineScopes(actor, requestRevisionId, ProcurementAction.PaymentPost, ct))
            return false;

        // P04 adds the payment workflow state and transaction checks before any posting.
        return await db.Set<PaymentRequestRevision>().AnyAsync(revision => revision.Id == requestRevisionId
                && !db.Set<PaymentRequestRevision>().Any(newer => newer.RequestId == revision.RequestId && newer.Revision > revision.Revision)
                && !db.Set<PaymentPosting>().Any(posting => posting.RequestId == revision.RequestId), ct)
            && !await PaymentLineProposals(requestRevisionId).AnyAsync(proposal => proposal.RevokedAt != null, ct);
    }

    private async Task<bool> HasAllPaymentLineScopes(ClaimsPrincipal actor, Guid revisionId, ProcurementAction action, CancellationToken ct)
    {
        var projects = await access.ProjectIds(actor, action, ct);
        if (projects.Length == 0)
            return false;

        var scopes = await PaymentLineProposals(revisionId).Select(proposal => proposal.ProjectId).Distinct().ToArrayAsync(ct);
        return scopes.Length > 0 && scopes.All(projects.Contains);
    }

    private IQueryable<Proposal> PaymentLineProposals(Guid revisionId) =>
        from line in db.Set<PaymentRequestLine>()
        join evaluation in db.Set<EvaluationRevision>() on line.EvaluationRevisionId equals evaluation.Id
        join proposal in db.Set<Proposal>() on evaluation.ProposalId equals proposal.Id
        where line.RevisionId == revisionId
        select proposal;
}
