using System.Security.Claims;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

internal sealed class ProcurementApprovalAccess(ProcurementDbContext db, FoundationDbContext core, ProcurementAccess access)
{
    internal const string ProposalWorkflow = "proposal";
    internal const string SignatureResource = "procurement-signature";

    internal static IQueryable<StoredFile> SignatureFiles(FoundationDbContext core, Guid company, Guid? unit) =>
        core.Files.Where(asset => asset.State == "Ready" &&
            (asset.ResourceType == StoredFile.AccountSignatureResource
                || asset.ResourceType == SignatureResource && asset.CompanyId == company && asset.BusinessUnitId == unit));

    internal static readonly (string Label, ProcurementAction Action)[] ProposalSteps =
    [
        ("Kiểm soát viên", ProcurementAction.ProposalSignController),
        ("Chỉ huy trưởng", ProcurementAction.ProposalSignSiteLead),
        ("Giám đốc", ProcurementAction.ProposalSignDirector)
    ];

    // Precondition for a later command. The command must repeat this check inside its transaction
    // and commit the decision with the existing unique StepId and round concurrency token.
    public async Task<bool> CanDecideProposal(ClaimsPrincipal actor, Guid roundId, Guid revisionId, Guid stepId,
        bool approve, Guid? signatureId, CancellationToken ct)
    {
        var subject = ProcurementAccess.Subject(actor);
        if (!subject.HasValue || !await access.HasModule(actor, ct))
            return false;

        var allowed = new List<Guid[]>();
        foreach (var step in ProposalSteps)
            allowed.Add(await access.ProjectIds(actor, step.Action, ct));
        var candidateIds = allowed.SelectMany(ids => ids).Distinct().ToArray();
        var target = await (from round in db.Set<ApprovalRound>()
                            join revision in db.Set<ProposalRevision>() on round.ProposalRevisionId equals revision.Id
                            join proposal in db.Set<Proposal>() on revision.ProposalId equals proposal.Id
                            join project in db.Set<Project>() on proposal.ProjectId equals project.Id
                            where round.Id == roundId && revision.Id == revisionId && round.Workflow == ProposalWorkflow
                                && round.SubmittedAt != null && round.SubmittedBy != null && round.ClosedAt == null
                                && proposal.RevokedAt == null && proposal.ArchivedAt == null && candidateIds.Contains(project.Id)
                                && !db.Set<Proposal>().Any(row => row.ReplacesProposalId == proposal.Id)
                                && !db.Set<ProposalRevision>().Any(row => row.ProposalId == proposal.Id && row.Revision > revision.Revision)
                            select new { project.Id, project.CompanyId, project.BusinessUnitId, round.SubmittedBy })
            .SingleOrDefaultAsync(ct);
        if (target is null)
            return false;

        var current = await db.Set<ApprovalRound>().Where(round => round.ProposalRevisionId == revisionId
                && round.Workflow == ProposalWorkflow && !db.Set<ApprovalRound>().Any(next => next.PreviousRoundId == round.Id))
            .Select(round => round.Id).Take(2).ToArrayAsync(ct);
        if (current.Length != 1 || current[0] != roundId)
            return false;

        var steps = await (from step in db.Set<ApprovalStep>()
                           join decision in db.Set<ApprovalDecision>() on step.Id equals decision.StepId into decisions
                           from decision in decisions.DefaultIfEmpty()
                           where step.RoundId == roundId
                           orderby step.Position
                           select new { step.Id, step.Position, step.RoleSnapshot, step.AssigneeId,
                               DecisionActor = decision == null ? null : decision.ActorId,
                               Outcome = decision == null ? null : decision.Outcome }).ToArrayAsync(ct);
        if (steps.Length != ProposalSteps.Length
            || steps.Select(step => step.AssigneeId).Distinct().Count() != steps.Length
            || steps.Any(step => !step.AssigneeId.HasValue || step.AssigneeId.Value == Guid.Empty || step.AssigneeId == target.SubmittedBy))
            return false;

        var index = Array.FindIndex(steps, step => step.Outcome != "approved");
        if (index < 0 || steps[index].Id != stepId || steps[index].AssigneeId != subject
            || !allowed[index].Contains(target.Id))
            return false;

        for (var i = 0; i < steps.Length; i++)
        {
            var step = steps[i];
            if (step.Position != i || step.RoleSnapshot != ProposalSteps[i].Label
                || (i < index ? step.DecisionActor != step.AssigneeId : step.Outcome is not null))
                return false;
        }

        return !approve || (signatureId.HasValue && await SignatureFiles(core, target.CompanyId, target.BusinessUnitId)
            .AnyAsync(asset => asset.Id == signatureId && asset.OwnerId == subject, ct));
    }
}
