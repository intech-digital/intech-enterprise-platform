using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Procurement.ProcurementCommandContext;

namespace Intech.Api.Procurement;

internal sealed record ApprovalSummary(ApprovalRound? Round, string State);
internal sealed record ProcurementStepState(int Position, Guid? AssigneeId, string? RoleSnapshot, string? Outcome, Guid? Actor);

internal static class ProcurementRounds
{
    public const string Norm = "norm";
    public const string NormSupplement = "norm.supplement";
    public const string NormPricing = "norm.price";
    public const string NormPricingFirst = "norm.price-first";
    public const string Evaluation = "evaluation";
    public const string Payment = "payment";
    public const string Catalog = "catalog";

    public static Task<ApprovalSummary> Current(ProcurementCommandContext context, Guid revisionId, string workflow) =>
        Current(context.Db, revisionId, workflow, context.Ct);

    internal static async Task<ApprovalSummary> Current(ProcurementDbContext db, Guid revisionId, string workflow, CancellationToken ct)
    {
        var rounds = await db.Set<ApprovalRound>().Where(row => row.Workflow == workflow
                && (row.NormRevisionId == revisionId || row.ProposalRevisionId == revisionId || row.EvaluationRevisionId == revisionId
                    || row.PaymentRequestRevisionId == revisionId || row.CodeRequestRevisionId == revisionId)
                && !db.Set<ApprovalRound>().Any(next => next.PreviousRoundId == row.Id && next.Workflow == workflow))
            .Take(2).ToArrayAsync(ct);
        Require(rounds.Length < 2, "ambiguous_approval_history", 409);
        if (rounds.Length == 0)
            return new(null, "draft");

        var round = rounds[0];
        var outcomes = await (from step in db.Set<ApprovalStep>()
                              join decision in db.Set<ApprovalDecision>() on step.Id equals decision.StepId into matches
                              from decision in matches.DefaultIfEmpty()
                              where step.RoundId == round.Id
                              orderby step.Position
                              select new ProcurementStepState(step.Position, step.AssigneeId, step.RoleSnapshot,
                                  decision == null ? null : decision.Outcome, decision == null ? null : decision.ActorId)).ToArrayAsync(ct);
        return new(round, State(round, outcomes, workflow));
    }

    internal static string State(ApprovalRound round, ProcurementStepState[] outcomes, string workflow)
    {
        var valid = round.SubmittedAt.HasValue && round.SubmittedBy.HasValue && outcomes.Length > 0
            && outcomes.Select((step, index) => step.Position == index && step.AssigneeId.HasValue
                && (step.Outcome is null || step.Actor == step.AssigneeId)).All(value => value);
        if (workflow == ProcurementApprovalAccess.ProposalWorkflow)
        {
            var roles = ProcurementApprovalAccess.ProposalSteps;
            valid = valid && outcomes.Length == roles.Length && outcomes.Select((step, index) => step.RoleSnapshot == roles[index].Label
                && step.AssigneeId != round.SubmittedBy).All(value => value)
                && outcomes.Select(step => step.AssigneeId).Distinct().Count() == roles.Length;
        }
        return !valid ? "unresolved" : outcomes.Any(step => step.Outcome == "rejected") ? "rejected" :
            outcomes.All(step => step.Outcome == "approved") ? "approved" :
            round.ClosedAt != null ? "closed" : "pending";
    }

    internal static async Task<CommandOutcome> Withdraw(ProcurementCommandContext c, Guid revisionId, string workflow, WithdrawInput input)
    {
        var current = await Current(c, revisionId, workflow);
        var round = current.Round;
        Require(round?.SubmittedBy == c.UserId, "approval_withdraw_denied", 403);
        Require(current.State == "pending" && round!.Id == input.RoundId
            && !await (from step in c.Db.Set<ApprovalStep>()
                       join decision in c.Db.Set<ApprovalDecision>() on step.Id equals decision.StepId
                       where step.RoundId == round.Id
                       select step.Id).AnyAsync(c.Ct), "approval_withdraw_requires_unprocessed_round", 409);
        var reason = Text(input.Reason, 1200);
        var version = c.Advance(round!, input.ExpectedVersion);
        round!.ClosedAt = c.Now;
        return new(round.Id, revisionId, version, "closed", reason);
    }

    public static async Task RequireSigners(ProcurementCommandContext c, Guid projectId, Guid[]? signers, ProcurementAction[] actions, bool separateSubmitter)
    {
        Require(signers is { Length: > 0 } && signers.Length == actions.Length && signers.All(x => x != Guid.Empty)
            && signers.Distinct().Count() == signers.Length && (!separateSubmitter || !signers.Contains(c.UserId)), "invalid_signers");
        for (var i = 0; i < actions.Length; i++)
            Require(await c.Access.CanAssignSigner(signers![i], projectId, actions[i], c.Ct), "ineligible_signer", 409);
    }

    public static ApprovalRound Start(ProcurementCommandContext c, string workflow, Guid revisionId,
        Guid[] signers, Guid[] projects, string[]? roles = null, Guid? previous = null, decimal? basis = null)
    {
        var round = new ApprovalRound
        {
            Id = Guid.NewGuid(), Workflow = workflow, SubmittedBy = c.UserId, SubmittedAt = c.Now,
            NormRevisionId = workflow is Norm or NormSupplement or NormPricing or NormPricingFirst ? revisionId : null,
            ProposalRevisionId = workflow == ProcurementApprovalAccess.ProposalWorkflow ? revisionId : null,
            EvaluationRevisionId = workflow == Evaluation ? revisionId : null,
            PaymentRequestRevisionId = workflow == Payment ? revisionId : null,
            CodeRequestRevisionId = workflow == Catalog ? revisionId : null,
            PreviousRoundId = previous, ApprovedBasisSnapshot = basis
        };
        c.Db.Add(round);
        for (var position = 0; position < signers.Length; position++)
        {
            var step = new ApprovalStep { Id = Guid.NewGuid(), RoundId = round.Id, Position = position,
                AssigneeId = signers[position], RoleSnapshot = roles?[position] };
            c.Db.Add(step);
            if (position == 0) Notice(c, round, projects, step, FirstNotice(workflow));
        }
        return round;
    }

    public static async Task VerifySignature(ProcurementCommandContext c, Guid projectId, Guid? assetId)
    {
        Require(assetId.HasValue && await c.Core.Files.AnyAsync(file => file.Id == assetId && file.OwnerId == c.UserId
            && file.State == "Ready" && (file.ResourceType == ProcurementApprovalAccess.SignatureResource
                || file.ResourceType == Intech.BuildingBlocks.Core.StoredFile.AccountSignatureResource), c.Ct), "signature_required", 403);
        var project = await c.Db.Set<Project>().SingleAsync(x => x.Id == projectId, c.Ct);
        Require(await ProcurementApprovalAccess.SignatureFiles(c.Core, project.CompanyId, project.BusinessUnitId)
            .AnyAsync(file => file.Id == assetId, c.Ct), "signature_scope_denied", 403);
        Require(!await c.Db.Set<ProcurementDocument>().AnyAsync(row => row.Id == assetId
            && (row.ProjectId != projectId || row.TargetId != c.UserId || row.ArchivedAt != null), c.Ct), "signature_scope_denied", 403);
    }

    public static async Task<CommandOutcome> Decide(ProcurementCommandContext c, ApprovalRound round, Guid stepId, DecisionInput input,
        Guid projectId, bool verifySignature = true, Guid[]? allProjects = null)
    {
        Version(round, input.ExpectedVersion);
        Require(round.ClosedAt is null && round.SubmittedAt != null, "round_closed", 409);
        var steps = await c.Db.Set<ApprovalStep>().Where(x => x.RoundId == round.Id).OrderBy(x => x.Position).ToArrayAsync(c.Ct);
        var decided = await (from step in c.Db.Set<ApprovalStep>()
                             join decision in c.Db.Set<ApprovalDecision>() on step.Id equals decision.StepId
                             where step.RoundId == round.Id
                             select decision).ToArrayAsync(c.Ct);
        var index = decided.Length;
        Require(index < steps.Length && steps[index].Id == stepId && steps[index].AssigneeId == c.UserId
            && steps.Take(index).All(step => decided.Any(decision => decision.StepId == step.Id && decision.Outcome == "approved"
                && decision.ActorId == step.AssigneeId)), "approval_step_denied", 403);
        var reason = input.Approve ? OptionalText(input.Reason, 1200) : Text(input.Reason, 1200);
        if (input.Approve && verifySignature)
            await VerifySignature(c, projectId, input.SignatureId);

        c.Db.Add(new ApprovalDecision
        {
            StepId = stepId, ActorId = c.UserId, Outcome = input.Approve ? "approved" : "rejected",
            SignatureAssetId = input.Approve ? input.SignatureId : null, Reason = reason, RecordedAt = c.Now
        });
        var version = c.Advance(round, input.ExpectedVersion);
        var state = !input.Approve ? "rejected" : index == steps.Length - 1 ? "approved" : "pending";
        var projects = allProjects ?? [projectId];
        if (state != "pending")
            round.ClosedAt = c.Now;
        else
            Notice(c, round, projects, steps[index + 1], "proc_approval_assigned");
        if (state != "pending")
            Notice(c, round, projects, null, state == "approved" ? "proc_approved" : "proc_rejected");
        return new(round.Id, stepId, version, state, reason);
    }

    private static void Notice(ProcurementCommandContext c, ApprovalRound round, Guid[] projects, ApprovalStep? step, string code)
    {
        var actor = step?.AssigneeId ?? (step is null ? round.SubmittedBy : null);
        if (!actor.HasValue) return;
        var action = round.Workflow switch
        {
            Evaluation => step is null ? ProcurementAction.EvaluationWrite : ProcurementAction.EvaluationApprove,
            Payment => step is null ? ProcurementAction.PaymentWrite : ProcurementAction.PaymentApprove,
            Catalog => step is null ? ProcurementAction.CatalogRequest : ProcurementAction.CatalogApprove,
            ProcurementApprovalAccess.ProposalWorkflow => step is null ? ProcurementAction.ProposalWrite : ProcurementApprovalAccess.ProposalSteps[step.Position].Action,
            _ => step is null ? ProcurementAction.NormWrite : ProcurementAction.NormApprove
        };
        c.Db.Add(new ProcurementNotice { Id = Guid.NewGuid(), RoundId = round.Id, RecipientId = actor.Value, StepId = step?.Id,
            ProjectIds = projects, RequiredAction = action, Code = code, RecordedAt = c.Now });
    }

    private static string FirstNotice(string workflow) => workflow switch
    {
        Evaluation => "proc_quotation_approval",
        Payment => "proc_payment_approval",
        Catalog => "proc_catalog_approval",
        ProcurementApprovalAccess.ProposalWorkflow => "proc_proposal_submitted",
        _ => "proc_norm_approval"
    };
}

internal sealed record DecisionInput(long ExpectedVersion, bool Approve, Guid? SignatureId, string? Reason);
internal sealed record WithdrawInput(Guid RevisionId, Guid RoundId, long ExpectedVersion, string Reason);
