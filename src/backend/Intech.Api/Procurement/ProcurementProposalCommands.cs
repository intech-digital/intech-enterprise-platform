using System.Globalization;
using System.Text.RegularExpressions;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Procurement.ProcurementCommandContext;

namespace Intech.Api.Procurement;

internal static partial class ProcurementProposalCommands
{
    private const string Workflow = ProcurementApprovalAccess.ProposalWorkflow;
    internal const string AssignAction = "proposal.assign";

    internal static void MapProposalCommands(this RouteGroupBuilder group)
    {
        group.MapPost("/projects/{projectId:guid}/proposals", (Guid projectId, DraftInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "proposal.create", projectId, input, async c =>
                Require((await c.Access.ProposalDraftProjects(c.Actor, c.Ct)).Contains(projectId), "resource_not_found", 404),
                c => CreateDraft(c, projectId, input)));

        group.MapPut("/proposals/{id:guid}/draft", (Guid id, UpdateDraftInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "proposal.revise", id, input, c => c.ProposalPermission(id, ProcurementAction.ProposalWrite), async c =>
            {
                var proposal = await c.ProposalPermission(id, ProcurementAction.ProposalWrite);
                Active(proposal);
                var prior = await Latest(c, id, input.RevisionId);
                Require(!await c.Db.Set<Proposal>().AnyAsync(row => row.ReplacesProposalId == id, c.Ct), "proposal_superseded", 409);
                var state = await ProcurementRounds.Current(c, prior.Id, Workflow);
                Require(state.State is "draft" or "rejected" or "closed", "proposal_cannot_be_revised", 409);
                var version = c.Advance(proposal, input.ExpectedVersion);
                if (input.Draft?.OrderNumber is { } number) proposal.OrderNumber = ProcurementSupplierOrders.OrderNumber(number);
                var revision = await WriteRevision(c, proposal, prior, input.Draft!, requireContact: true);
                return new(id, revision.Id, version, "draft");
            }));

        group.MapPost("/proposals/{id:guid}/submit", (Guid id, SubmitInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "proposal.submit", id, input, c => c.ProposalPermission(id, ProcurementAction.ProposalWrite),
                c => Submit(c, id, input)));
        group.MapPost("/proposals/{id:guid}/withdraw", (Guid id, WithdrawInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "proposal.withdraw", id, input, c => c.ProposalPermission(id, ProcurementAction.ProposalWrite), async c =>
            {
                Active(await c.ProposalPermission(id, ProcurementAction.ProposalWrite));
                await Latest(c, id, input.RevisionId);
                Require(!await c.Db.Set<Proposal>().AnyAsync(row => row.ReplacesProposalId == id, c.Ct), "proposal_superseded", 409);
                return await ProcurementRounds.Withdraw(c, input.RevisionId, Workflow, input);
            }));

        group.MapPost("/proposals/{id:guid}/rounds/{roundId:guid}/steps/{stepId:guid}/decision",
            (Guid id, Guid roundId, Guid stepId, ProposalDecisionInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "proposal.decide", roundId, new { id, stepId, input }, async c =>
            {
                var ids = await c.Access.ProjectIds(c.Actor, ProcurementAction.ProposalSignController, c.Ct);
                var siteLead = await c.Access.ProjectIds(c.Actor, ProcurementAction.ProposalSignSiteLead, c.Ct);
                var director = await c.Access.ProjectIds(c.Actor, ProcurementAction.ProposalSignDirector, c.Ct);
                var scope = ids.Concat(siteLead).Concat(director).Distinct().ToArray();
                Require(await (from round in c.Db.Set<ApprovalRound>()
                               join step in c.Db.Set<ApprovalStep>() on round.Id equals step.RoundId
                               join revision in c.Db.Set<ProposalRevision>() on round.ProposalRevisionId equals revision.Id
                               join proposal in c.Db.Set<Proposal>() on revision.ProposalId equals proposal.Id
                               where proposal.Id == id && round.Id == roundId && step.Id == stepId && step.AssigneeId == c.UserId
                                   && revision.Id == input.RevisionId && scope.Contains(proposal.ProjectId)
                                   && (step.Position == 0 && ids.Contains(proposal.ProjectId)
                                       || step.Position == 1 && siteLead.Contains(proposal.ProjectId)
                                       || step.Position == 2 && director.Contains(proposal.ProjectId))
                               select step.Id).AnyAsync(c.Ct), "approval_step_denied", 403);
            }, async c =>
            {
                await Latest(c, id, input.RevisionId);
                var decision = input.Decision ?? throw new ProcurementCommandFault(400, "decision_required");
                Require(await new ProcurementApprovalAccess(c.Db, c.Core, c.Access).CanDecideProposal(
                    c.Actor, roundId, input.RevisionId, stepId, decision.Approve, decision.SignatureId, c.Ct), "approval_step_denied", 403);
                var round = await c.Db.Set<ApprovalRound>().SingleAsync(x => x.Id == roundId, c.Ct);
                return await ProcurementRounds.Decide(c, round, stepId, decision, Guid.Empty, verifySignature: false);
            }));

        // Purchasing often learns the number after approval, so it can change without a new proposal revision.
        group.MapPut("/proposals/{id:guid}/order-number", (Guid id, OrderNumberInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "proposal.order_number", id, input, c => c.ProposalPermission(id, ProcurementAction.TrackingWrite, allowLegacy: true), async c =>
            {
                var proposal = await c.ProposalPermission(id, ProcurementAction.TrackingWrite, allowLegacy: true);
                Active(proposal);
                var version = c.Advance(proposal, input.ExpectedVersion);
                proposal.OrderNumber = ProcurementSupplierOrders.OrderNumber(input.OrderNumber);
                return new(id, Version: version);
            }));

        group.MapPut("/proposals/{id:guid}/buyers", (Guid id, BuyersInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, AssignAction, id, input, c => c.ProposalPermission(id, ProcurementAction.ProposalAssign), async c =>
            {
                var proposal = await c.ProposalPermission(id, ProcurementAction.ProposalAssign);
                Active(proposal);
                var revision = await Latest(c, id, input.RevisionId);
                Require((await ProcurementRounds.Current(c, revision.Id, Workflow)).State == "approved", "proposal_not_approved", 409);
                Require(input.Buyers is { Length: <= 25 } && input.Buyers.Distinct().Count() == input.Buyers.Length, "invalid_buyers");
                foreach (var buyer in input.Buyers!)
                    Require(await c.Access.CanAssignBuyer(buyer, proposal.ProjectId, c.Ct), "ineligible_buyer", 409);
                var version = c.Advance(proposal, input.ExpectedVersion);
                await c.Db.Set<ProposalBuyer>().Where(row => row.ProposalId == id).ExecuteDeleteAsync(c.Ct);
                for (var i = 0; i < input.Buyers!.Length; i++)
                    c.Db.Add(new ProposalBuyer { ProposalId = id, BuyerId = input.Buyers[i], Position = i });
                return new(id, Version: version);
            }));

        group.MapPost("/proposals/{id:guid}/revoke", (Guid id, LifecycleInput input, HttpContext http, ProcurementCommands commands) =>
            ChangeLifecycle(id, input, "revoke", http, commands));
        group.MapPost("/proposals/{id:guid}/restore", (Guid id, LifecycleInput input, HttpContext http, ProcurementCommands commands) =>
            ChangeLifecycle(id, input, "restore", http, commands));
        group.MapPost("/proposals/{id:guid}/archive", (Guid id, LifecycleInput input, HttpContext http, ProcurementCommands commands) =>
            ChangeLifecycle(id, input, "archive", http, commands));
    }

    private static Task<IResult> ChangeLifecycle(Guid id, LifecycleInput input, string action, HttpContext http, ProcurementCommands commands) =>
        commands.Run(http, $"proposal.{action}", id, input, c => c.ProposalPermission(id, ProcurementAction.ProposalArchive), async c =>
        {
            var proposal = await c.ProposalPermission(id, ProcurementAction.ProposalArchive);
            Require(proposal.ArchivedAt is null, "proposal_archived", 409);
            var revision = await Latest(c, id, input.RevisionId);
            var status = await ProcurementRounds.Current(c, revision.Id, Workflow);
            var state = status.State;
            var reason = OptionalText(input.Reason, 1200);
            if (action == "archive")
            {
                var descendants = await c.Db.Set<Proposal>().AnyAsync(row => row.ReplacesProposalId == id, c.Ct);
                var evaluation = await c.Db.Set<Evaluation>().AnyAsync(row => row.ProposalId == id, c.Ct);
                var execution = await (from line in c.Db.Set<ProposalLine>()
                    join rev in c.Db.Set<ProposalRevision>() on line.RevisionId equals rev.Id
                    where rev.ProposalId == id && (c.Db.Set<PurchaseTracking>().Any(row => row.ProposalLineId == line.Id)
                        || c.Db.Set<ReceiptLine>().Any(row => row.ProposalLineId == line.Id))
                    select line.Id).AnyAsync(c.Ct);
                Require(input.Confirm && !descendants && !evaluation && !execution, "proposal_archive_requires_review", 409);
                proposal.ArchivedAt = c.Now;
                state = "archived";
            }
            else if (action == "revoke")
            {
                Active(proposal);
                proposal.RevokedAt = c.Now;
                state = "revoked";
            }
            else
            {
                Require(proposal.RevokedAt != null && input.Confirm, "proposal_cannot_be_restored", 409);
                proposal.RevokedAt = null;
            }
            return new(id, revision.Id, c.Advance(proposal, input.ExpectedVersion), state, reason);
        });

    private static async Task<CommandOutcome> Submit(ProcurementCommandContext c, Guid id, SubmitInput input)
    {
        var proposal = await c.ProposalPermission(id, ProcurementAction.ProposalWrite);
        Active(proposal);
        var latest = await Latest(c, id, input.RevisionId);
        Require((await ProcurementRounds.Current(c, latest.Id, Workflow)).State is "draft" or "closed", "proposal_not_draft", 409);
        var roles = ProcurementApprovalAccess.ProposalSteps;
        var signers = input.Signers ?? [];
        Require(!signers.Contains(c.UserId), "proposal_self_sign");
        await ProcurementRounds.RequireSigners(c, proposal.ProjectId, signers, roles.Select(step => step.Action).ToArray(), true);
        await ProcurementRounds.VerifySignature(c, proposal.ProjectId, input.SignatureId);
        var items = await c.Db.Set<ProposalLine>().Where(row => row.RevisionId == latest.Id).OrderBy(row => row.Position).ToArrayAsync(c.Ct);
        Require(items.Length > 0 && items.All(row => row.MaterialId.HasValue && row.RequestedQuantity.HasValue), "invalid_proposal_lines");
        var itemIds = items.Select(row => row.Id).ToArray();
        var allocated = (await c.Db.Set<ProposalLineAllocation>().Where(row => itemIds.Contains(row.ProposalLineId)).ToArrayAsync(c.Ct)).ToLookup(row => row.ProposalLineId);
        var rows = items.Select(row => new DraftLineInput(row.MaterialId!.Value, row.RequestedQuantity!.Value, row.RequiredOn, row.VarianceReason,
            allocated[row.Id].Select(item => new AllocationInput(item.LineKey, item.Quantity)).ToArray())).ToArray();
        Require(!await c.Db.Set<Proposal>().AnyAsync(row => row.ReplacesProposalId == id, c.Ct), "proposal_superseded", 409);
        var norm = await NormUsage(c, proposal, rows, input.ConfirmOverNorm);
        var contact = RequireDeliveryContact(latest.EngineerName, latest.EngineerPhone, latest.DeliveryAddress);
        var catalog = await ProcurementNormCommands.Catalog(c, proposal.ProjectId, rows.Select(row => row.MaterialId).ToArray());
        var revision = new ProposalRevision
        {
            Id = Guid.NewGuid(), ProposalId = id, Revision = latest.Revision + 1, Note = latest.Note,
            EngineerName = contact.Name, EngineerPhone = contact.Phone, DeliveryAddress = contact.Address,
            BusinessDate = latest.BusinessDate, RecordedBy = c.UserId, RecordedAt = c.Now, SourceNumber = latest.SourceNumber, Urgent = latest.Urgent
        };
        if (proposal.BusinessNumber is null)
            await AssignBusinessNumber(c, proposal);
        c.Db.Add(revision);
        AddLines(c, revision.Id, rows, catalog, norm, norm?.Select(row => row.Allocations).ToArray());
        var round = ProcurementRounds.Start(c, Workflow, revision.Id, signers, [proposal.ProjectId], roles.Select(step => step.Label).ToArray());
        round.SubmitterSignatureAssetId = input.SignatureId;
        return new(round.Id, revision.Id, c.Advance(proposal, input.ExpectedVersion), "pending");
    }

    private static async Task AssignBusinessNumber(ProcurementCommandContext c, Proposal proposal)
    {
        var proposals = await c.Db.Set<Proposal>().Where(row => row.ProjectId == proposal.ProjectId
            && row.BusinessNumber != null).OrderBy(row => row.BusinessNumber).ThenBy(row => row.Id).ToArrayAsync(c.Ct);
        var slots = new List<(Proposal Proposal, bool Own, int Number)>();
        var canReplaceOther = (await c.Access.ProjectIds(c.Actor, ProcurementAction.ProposalWrite, c.Ct)).Contains(proposal.ProjectId);
        var max = 0;
        foreach (var candidate in proposals)
        {
            var match = NumberPattern().Match(candidate.BusinessNumber!);
            if (!match.Success || !int.TryParse(match.Value, CultureInfo.InvariantCulture, out var number))
                continue;
            max = Math.Max(max, number);
            if (candidate.RevokedAt != null || candidate.ArchivedAt != null || proposals.Any(row => row.ReplacesProposalId == candidate.Id))
                continue;
            var revision = await c.Db.Set<ProposalRevision>().Where(row => row.ProposalId == candidate.Id)
                .OrderByDescending(row => row.Revision).Select(row => (Guid?)row.Id).FirstOrDefaultAsync(c.Ct);
            if (revision.HasValue && (await ProcurementRounds.Current(c, revision.Value, Workflow)).State == "rejected")
            {
                var own = await c.Db.Set<ProposalRevision>().AnyAsync(row => row.ProposalId == candidate.Id
                    && row.Revision == 1 && row.RecordedBy == c.UserId, c.Ct);
                if (own || canReplaceOther) slots.Add((candidate, own, number));
            }
        }
        var slot = slots.OrderByDescending(row => row.Own).ThenBy(row => row.Number).Select(row => row.Proposal).FirstOrDefault();
        if (slot is not null)
        {
            proposal.BusinessNumber = slot.BusinessNumber;
            proposal.ReplacesProposalId = slot.Id;
        }
        else
        {
            Require(max < int.MaxValue, "proposal_number_capacity", 409);
            proposal.BusinessNumber = "ĐX-" + (max + 1).ToString("D3", CultureInfo.InvariantCulture);
        }
    }

    internal static async Task<ProposalRevision> Latest(ProcurementCommandContext c, Guid id, Guid expectedRevisionId)
    {
        var revision = await c.Db.Set<ProposalRevision>().Where(row => row.ProposalId == id)
            .OrderByDescending(row => row.Revision).FirstOrDefaultAsync(c.Ct);
        if (revision?.Id != expectedRevisionId)
            throw new ProcurementCommandFault(412, "proposal_revision_not_current");
        return revision;
    }

    internal static void Active(Proposal proposal) =>
        Require(proposal.RevokedAt is null && proposal.ArchivedAt is null, "proposal_inactive", 409);

    internal static async Task<CommandOutcome> CreateDraft(ProcurementCommandContext c, Guid projectId, DraftInput input,
        string? sourceNumber = null, bool requireContact = true)
    {
        var proposal = new Proposal { Id = Guid.NewGuid(), ProjectId = projectId, OrderNumber = ProcurementSupplierOrders.OrderNumber(input.OrderNumber) };
        c.AuditCompany ??= await c.Db.Set<Project>().Where(row => row.Id == projectId).Select(row => (Guid?)row.CompanyId).SingleAsync(c.Ct);
        c.Db.Add(proposal);
        var revision = await WriteRevision(c, proposal, null, input, sourceNumber, requireContact);
        return new(proposal.Id, revision.Id, 0, "draft");
    }

    private static async Task<ProposalRevision> WriteRevision(ProcurementCommandContext c, Proposal proposal, ProposalRevision? previous, DraftInput input,
        string? sourceNumber = null, bool requireContact = true)
    {
        Require(input is not null && input.Lines is { Length: <= 500 } && input.Lines.All(row => row is not null), "invalid_proposal_lines");
        var contact = requireContact
            ? RequireDeliveryContact(input!.EngineerName, input.EngineerPhone, input.DeliveryAddress)
            : (Name: OptionalText(input!.EngineerName, 160), Phone: OptionalPhone(input.EngineerPhone), Address: OptionalText(input.DeliveryAddress, 400));
        var catalog = await ProcurementNormCommands.Catalog(c, proposal.ProjectId, input!.Lines.Select(row => row.MaterialId).ToArray());
        var revision = new ProposalRevision
        {
            Id = Guid.NewGuid(), ProposalId = proposal.Id, Revision = (previous?.Revision ?? 0) + 1,
            BusinessDate = input.BusinessDate ?? previous?.BusinessDate ?? c.BusinessDate, Note = OptionalText(input.Note, 1200),
            EngineerName = contact.Name, EngineerPhone = contact.Phone, DeliveryAddress = contact.Address,
            RecordedBy = c.UserId, RecordedAt = c.Now, SourceNumber = previous?.SourceNumber ?? sourceNumber, Urgent = input.Urgent ?? previous?.Urgent
        };
        c.Db.Add(revision);
        AddLines(c, revision.Id, input.Lines, catalog, null, await DraftAllocations(c, proposal.ProjectId, input.Lines));
        return revision;
    }

    internal static (string Name, string Phone, string Address) RequireDeliveryContact(string? name, string? phone, string? address)
    {
        Require(!string.IsNullOrWhiteSpace(name) && name.Trim().Length <= 160, "proposal_engineer_name_required");
        var normalizedPhone = OptionalPhone(phone);
        Require(normalizedPhone is not null, "proposal_engineer_phone_invalid");
        Require(!string.IsNullOrWhiteSpace(address) && address.Trim().Length <= 400, "proposal_delivery_address_required");
        return (name!.Trim(), normalizedPhone!, address!.Trim());
    }

    private static string? OptionalPhone(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.Length > 40 || !PhonePattern().IsMatch(trimmed)) return null;
        var digits = trimmed.Count(char.IsAsciiDigit);
        return digits is >= 8 and <= 15 ? trimmed : null;
    }

    private static void AddLines(ProcurementCommandContext c, Guid revisionId, DraftLineInput[] rows,
        Dictionary<Guid, ProcurementNormCommands.CatalogItem> catalog, NormShare[]? norm, Allocation[][]? allocations)
    {
        for (var i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            var material = catalog[row.MaterialId];
            var values = norm?[i];
            var lineId = Guid.NewGuid();
            c.Db.Add(new ProposalLine
            {
                Id = lineId, RevisionId = revisionId, Position = i, MaterialId = row.MaterialId, Description = material.Name,
                UnitSnapshot = material.UnitName, RequestedQuantity = Quantity(row.Quantity), RequiredOn = row.RequiredOn,
                NormQuantity = values?.Planned, PriorQuantity = values?.Prior, VarianceReason = OptionalText(row.VarianceReason, 1200)
            });
            foreach (var share in allocations?[i] ?? [])
                c.Db.Add(new ProposalLineAllocation { Id = Guid.NewGuid(), ProposalLineId = lineId, NormLineId = share.Line.Id, LineKey = share.Line.LineKey,
                    Quantity = share.Quantity, NormQuantity = norm is null ? null : share.Line.Quantity, PriorQuantity = share.Prior });
        }
    }

    private static async Task<Allocation[][]?> DraftAllocations(ProcurementCommandContext c, Guid projectId, DraftLineInput[] rows)
    {
        if (rows.All(row => row.Allocations is not { Length: > 0 })) return null;
        var norm = await ProcurementNormAdjustments.EffectiveForProposal(c, projectId);
        Require(norm is not null, "norm_not_approved", 409);
        var lines = await c.Db.Set<NormLine>().Where(row => row.RevisionId == norm!.Id).ToDictionaryAsync(row => row.LineKey, c.Ct);
        return rows.Select(row => ReadAllocations(row, lines)).ToArray();
    }

    // One proposal line may cover several norm lines, but only of the same material with matching characteristics.
    private static Allocation[] ReadAllocations(DraftLineInput row, Dictionary<Guid, NormLine> lines)
    {
        if (row.Allocations is not { Length: > 0 } shares) return [];
        Require(shares.All(share => share is not null) && shares.Select(share => share.LineKey).Distinct().Count() == shares.Length, "invalid_norm_allocation");
        Require(shares.All(share => lines.TryGetValue(share.LineKey, out var line) && line.MaterialId == row.MaterialId), "norm_allocation_stale", 409);
        Require(shares.Sum(share => Quantity(share.Quantity)) == row.Quantity, "norm_allocation_total");
        foreach (var text in new Func<NormLine, string?>[] { line => line.Specification, line => line.Brand, line => line.Origin })
            Require(shares.Select(share => ProcurementNormDrafts.TextKey(text(lines[share.LineKey]))).Where(value => value.Length > 0).Distinct().Count() < 2,
                "norm_allocation_mixed", 409);
        return shares.Select(share => new Allocation(lines[share.LineKey], share.Quantity, null)).ToArray();
    }

    private static async Task<NormShare[]?> NormUsage(
        ProcurementCommandContext c, Proposal proposal, DraftLineInput[] lines, bool confirm)
    {
        var db = c.Db;
        var project = await db.Set<Project>().SingleAsync(row => row.Id == proposal.ProjectId, c.Ct);
        Require(project.HasNorm.HasValue, "project_norm_policy_unresolved", 409);
        if (project.HasNorm == false) return null;
        var approvedNorm = await ProcurementNormAdjustments.EffectiveForProposal(c, project.Id);
        Require(approvedNorm is not null, "norm_not_approved", 409);
        Require(!await db.Set<NormLine>().AnyAsync(row => row.RevisionId == approvedNorm!.Id && row.MaterialId == null, c.Ct),
            "norm_material_mapping_required", 409);
        var normLines = await db.Set<NormLine>().Where(row => row.RevisionId == approvedNorm!.Id && row.MaterialId != null)
            .OrderBy(row => row.Position).ToArrayAsync(c.Ct);
        var budgets = normLines.GroupBy(row => row.MaterialId!.Value).ToDictionary(group => group.Key, group => group.Sum(row => row.Quantity ?? 0));
        var byMaterial = normLines.ToLookup(row => row.MaterialId!.Value);
        var byKey = normLines.ToDictionary(row => row.LineKey);
        var latest = await (from item in db.Set<Proposal>()
                            join rev in db.Set<ProposalRevision>() on item.Id equals rev.ProposalId
                            join line in db.Set<ProposalLine>() on rev.Id equals line.RevisionId
                            where item.ProjectId == project.Id && item.Id != proposal.Id && item.RevokedAt == null && item.ArchivedAt == null
                                && line.MaterialId != null && line.RequestedQuantity != null
                                && !db.Set<Proposal>().Any(newer => newer.ReplacesProposalId == item.Id)
                                && !db.Set<ProposalRevision>().Any(newer => newer.ProposalId == item.Id && newer.Revision > rev.Revision)
                            orderby rev.BusinessDate, item.BusinessNumber, item.Id, line.Position
                            select new { rev.Id, LineId = line.Id, rev.LegacyState, MaterialId = line.MaterialId!.Value, Qty = line.RequestedQuantity!.Value,
                                line.PriorQuantity, line.NormQuantity }).ToArrayAsync(c.Ct);
        var states = new Dictionary<Guid, string>();
        foreach (var revision in latest.Select(row => new { row.Id, row.LegacyState }).Distinct())
            states[revision.Id] = revision.LegacyState ?? (await ProcurementRounds.Current(c, revision.Id, Workflow)).State;
        var committed = new Dictionary<Guid, decimal>();
        var pending = new Dictionary<Guid, decimal>();
        foreach (var line in latest)
        {
            if (states[line.Id] == "approved")
                committed[line.MaterialId] = Math.Max(committed.GetValueOrDefault(line.MaterialId), line.PriorQuantity ?? 0) + line.Qty;
            else if (states[line.Id] == "pending" && line.NormQuantity.GetValueOrDefault() > 0)
                pending[line.MaterialId] = pending.GetValueOrDefault(line.MaterialId) + line.Qty;
        }

        var liveLines = latest.Where(row => states[row.Id] is "approved" or "pending").Select(row => row.LineId).ToArray();
        var charged = await db.Set<ProposalLineAllocation>().Where(row => liveLines.Contains(row.ProposalLineId))
            .GroupBy(row => row.LineKey).ToDictionaryAsync(group => group.Key, group => group.Sum(row => row.Quantity), c.Ct);

        var result = new NormShare[lines.Length];
        var current = new Dictionary<Guid, decimal>();
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var planned = budgets.GetValueOrDefault(line.MaterialId);
            var inProposal = current.GetValueOrDefault(line.MaterialId);
            var prior = committed.GetValueOrDefault(line.MaterialId) + pending.GetValueOrDefault(line.MaterialId) + inProposal;
            if (planned == 0 || line.Quantity > planned - prior + 0.000000001m)
            {
                Require(!string.IsNullOrWhiteSpace(line.VarianceReason), "proposal_variance_reason_required");
                Require(planned == 0 || confirm, "confirm_over_norm");
            }
            var shares = ReadAllocations(line, byKey);
            var options = byMaterial[line.MaterialId].Take(2).ToArray();
            if (options.Length == 1) shares = [new(options[0], line.Quantity, prior)];
            else if (options.Length > 1)
            {
                // Several norm lines share this material, so the requester has to say which ones are being bought for.
                Require(shares.Length > 0, "norm_allocation_required", 409);
                for (var share = 0; share < shares.Length; share++)
                {
                    var (item, quantity, _) = shares[share];
                    var used = charged.GetValueOrDefault(item.LineKey);
                    if (item.Quantity is not > 0 || quantity > item.Quantity - used + 0.000000001m)
                    {
                        Require(!string.IsNullOrWhiteSpace(line.VarianceReason), "proposal_variance_reason_required");
                        Require(item.Quantity is not > 0 || confirm, "confirm_over_norm");
                    }
                    shares[share] = new(item, quantity, used);
                    charged[item.LineKey] = used + quantity;
                }
            }
            result[i] = new(planned, prior, shares);
            current[line.MaterialId] = inProposal + line.Quantity;
        }
        return result;
    }

    [GeneratedRegex("[0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();

    [GeneratedRegex(@"^\+?[0-9\s\-\.\(\)]+$", RegexOptions.CultureInvariant)]
    private static partial Regex PhonePattern();

    internal sealed record DraftInput(DateOnly? BusinessDate, string? Note, DraftLineInput[] Lines, bool? Urgent = null,
        string? EngineerName = null, string? EngineerPhone = null, string? DeliveryAddress = null, string? OrderNumber = null);
    internal sealed record DraftLineInput(Guid MaterialId, decimal Quantity, DateOnly? RequiredOn, string? VarianceReason, AllocationInput[]? Allocations = null);
    internal sealed record AllocationInput(Guid LineKey, decimal Quantity);
    private sealed record Allocation(NormLine Line, decimal Quantity, decimal? Prior);
    private sealed record NormShare(decimal Planned, decimal Prior, Allocation[] Allocations);
    private sealed record UpdateDraftInput(Guid RevisionId, long ExpectedVersion, DraftInput Draft);
    private sealed record SubmitInput(Guid RevisionId, long ExpectedVersion, Guid[] Signers, Guid SignatureId, bool ConfirmOverNorm);
    private sealed record ProposalDecisionInput(Guid RevisionId, DecisionInput Decision);
    private sealed record OrderNumberInput(long ExpectedVersion, string? OrderNumber);
    private sealed record BuyersInput(Guid RevisionId, long ExpectedVersion, Guid[] Buyers);
    private sealed record LifecycleInput(Guid RevisionId, long ExpectedVersion, bool Confirm, string? Reason);
}
