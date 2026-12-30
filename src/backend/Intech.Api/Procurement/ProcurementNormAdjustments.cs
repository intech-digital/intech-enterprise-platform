using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Procurement.ProcurementCommandContext;

namespace Intech.Api.Procurement;

internal static class ProcurementNormAdjustments
{
    private static readonly string[] Roles = ["Kiểm soát viên", "Trưởng phòng Dự án", "Giám đốc"];

    internal static void MapNormAdjustments(this RouteGroupBuilder group)
    {
        group.MapPost("/projects/{id:guid}/norms/supplements", (Guid id, SupplementInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "norm.supplement", id, input, c => c.ProjectPermission(id, ProcurementAction.NormWrite), async c =>
            {
                Require(input.Lines is { Length: > 0 and <= 500 } && input.Lines.All(row => row is not null)
                    && input.Lines.Select(row => row.MaterialId).Distinct().Count() == input.Lines.Length, "invalid_norm_supplement");
                Require(await c.Access.CanAssignSigner(input.PricerId, id, ProcurementAction.NormPrice, c.Ct), "ineligible_pricer", 409);
                await RequireRoles(c, id, input.Signers);
                var previous = await ProcurementNormCommands.Latest(c, id, input.PreviousRevisionId);
                Require((await RevisionStatus(c, previous.Id)).State == "approved", "norm_not_approved", 409);
                var revision = AddRevision(c, previous);
                var original = await c.Db.Set<NormLine>().Where(row => row.RevisionId == previous.Id).OrderBy(row => row.Position).ToArrayAsync(c.Ct);
                var catalog = await ProcurementNormCommands.Catalog(c, id, input.Lines!.Select(row => row.MaterialId).ToArray());
                await CopyGroups(c, previous.Id, revision.Id);
                for (var i = 0; i < original.Length; i++)
                    c.Db.Add(Copy(original[i], revision.Id, i));
                for (var i = 0; i < input.Lines!.Length; i++)
                {
                    var row = input.Lines[i];
                    var item = catalog[row.MaterialId];
                    c.Db.Add(new NormLine { Id = Guid.NewGuid(), RevisionId = revision.Id, MaterialId = row.MaterialId, Position = original.Length + i,
                        MaterialCode = item.Code, UnitSnapshot = item.UnitName, Quantity = Quantity(row.Quantity), PricingActorId = input.PricerId });
                }
                var round = ProcurementRounds.Start(c, ProcurementRounds.NormSupplement, revision.Id, input.Signers, [id], Roles);
                return new(round.Id, revision.Id, round.Version, "pending");
            }));

        group.MapPost("/projects/{id:guid}/norms/pricing", (Guid id, PricingInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "norm.price", id, input, c => c.ProjectPermission(id, ProcurementAction.NormPrice), async c =>
            {
                Require(input.Values is { Length: > 0 and <= 500 } && input.Values.All(row => row is not null)
                    && input.Values.Select(row => row.LineId).Distinct().Count() == input.Values.Length, "invalid_norm_prices");
                await RequireRoles(c, id, input.Signers);
                var previous = await ProcurementNormCommands.Latest(c, id, input.PreviousRevisionId);
                var state = await RevisionStatus(c, previous.Id);
                var source = previous;
                if (state.State == "rejected" && state.Round?.Workflow == ProcurementRounds.NormPricing && previous.PreviousRevisionId.HasValue)
                    source = await EffectiveForProposal(c, id) ?? throw new ProcurementCommandFault(409, "norm_not_approved");
                else Require(state.State == "approved", "norm_not_approved", 409);
                var lines = await c.Db.Set<NormLine>().Where(row => row.RevisionId == source.Id).OrderBy(row => row.Position).ToArrayAsync(c.Ct);
                var submittedLines = source.Id == previous.Id ? lines : await c.Db.Set<NormLine>().Where(row => row.RevisionId == previous.Id)
                    .OrderBy(row => row.Position).ToArrayAsync(c.Ct);
                var byId = submittedLines.ToDictionary(row => row.Id);
                var byPosition = lines.ToDictionary(row => row.Position);
                var prices = new Dictionary<int, decimal>();
                foreach (var entry in input.Values!)
                {
                    Require(byId.TryGetValue(entry.LineId, out var target) && byPosition.TryGetValue(target.Position, out var original)
                        && original.MaterialId == target.MaterialId && (original.PricingActorId == null || original.PricingActorId == c.UserId),
                        "norm_line_price_denied", 403);
                    prices.Add(target!.Position, Quantity(entry.UnitPrice));
                }
                var revision = AddRevision(c, previous);
                await CopyGroups(c, source.Id, revision.Id);
                for (var i = 0; i < lines.Length; i++)
                {
                    var row = lines[i];
                    var updated = prices.TryGetValue(row.Position, out var amount);
                    c.Db.Add(Copy(row, revision.Id, i, updated ? amount : null, updated ? c.UserId : null));
                }
                var round = ProcurementRounds.Start(c, ProcurementRounds.NormPricing, revision.Id, input.Signers, [id], Roles);
                return new(round.Id, revision.Id, round.Version, "pending");
            }));

        group.MapPost("/projects/{id:guid}/norms/pricing-first", (Guid id, PricingFirstInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "norm.price_first_draft", id, input, c => c.ProjectPermission(id, ProcurementAction.NormWrite), async c =>
            {
                var project = await c.Db.Set<Project>().SingleAsync(row => row.Id == id, c.Ct);
                Require(project.HasNorm == true, "norm_not_applicable", 409);
                Require(input.Lines is { Length: > 0 and <= 500 } && input.Lines.All(row => row is not null)
                    && input.Lines.Select(row => row.MaterialId).Distinct().Count() == input.Lines.Length, "invalid_norm_supplement");
                Require(await c.Access.CanAssignSigner(input.PricerId, id, ProcurementAction.NormPrice, c.Ct), "ineligible_pricer", 409);
                var previous = await c.Db.Set<NormRevision>().Where(row => row.ProjectId == id).OrderByDescending(row => row.Revision).FirstOrDefaultAsync(c.Ct);
                Require(previous?.Id == input.PreviousRevisionId, "norm_revision_not_current", 412);
                if (previous is not null)
                    Require((await RevisionStatus(c, previous.Id)).State == "approved", "norm_not_approved", 409);
                var revision = previous is null ? new NormRevision { Id = Guid.NewGuid(), ProjectId = id, Revision = 1, RecordedAt = c.Now, RecordedBy = c.UserId }
                    : AddRevision(c, previous);
                if (previous is null) c.Db.Add(revision);
                var original = previous is null ? [] : await c.Db.Set<NormLine>().Where(row => row.RevisionId == previous.Id).OrderBy(row => row.Position).ToArrayAsync(c.Ct);
                var catalog = await ProcurementNormCommands.Catalog(c, id, input.Lines!.Select(row => row.MaterialId).ToArray());
                if (previous is not null) await CopyGroups(c, previous.Id, revision.Id);
                for (var i = 0; i < original.Length; i++) c.Db.Add(Copy(original[i], revision.Id, i));
                for (var i = 0; i < input.Lines!.Length; i++)
                {
                    var row = input.Lines[i];
                    var item = catalog[row.MaterialId];
                    c.Db.Add(new NormLine { Id = Guid.NewGuid(), RevisionId = revision.Id, MaterialId = row.MaterialId, Position = original.Length + i,
                        MaterialCode = item.Code, UnitSnapshot = item.UnitName, Quantity = Quantity(row.Quantity), PricingActorId = input.PricerId });
                }
                c.Db.Add(new ApprovalRound { Id = Guid.NewGuid(), Workflow = ProcurementRounds.NormPricingFirst,
                    NormRevisionId = revision.Id, SubmittedBy = c.UserId });
                return new(revision.Id, previous?.Id, revision.Revision, "pricing");
            }));

        group.MapGet("/projects/{id:guid}/norms/pricing-first/lines", ReadPricingDraft);
        group.MapPost("/projects/{id:guid}/norms/pricing-first/submit", (Guid id, PricingInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "norm.price_first_submit", id, input, c => c.ProjectPermission(id, ProcurementAction.NormPrice), async c =>
            {
                var latest = await ProcurementNormCommands.Latest(c, id, input.PreviousRevisionId);
                var (lines, originalCount) = await PricingDraft(c.Db, latest, c.Ct);
                var added = lines.Skip(originalCount).ToArray();
                Require(added.Length > 0 && added.All(row => row.PricingActorId == c.UserId), "norm_line_price_denied", 403);
                Require(input.Values is { Length: > 0 and <= 500 } && input.Values.All(row => row is not null)
                    && input.Values.Select(row => row.LineId).Distinct().Count() == added.Length && input.Values.Length == added.Length
                    && input.Values.All(row => added.Any(line => line.Id == row.LineId)), "price_first_incomplete");
                Require(input.Signers is { Length: 1 or 2 }, "invalid_signers");
                await ProcurementRounds.RequireSigners(c, id, input.Signers,
                    Enumerable.Repeat(ProcurementAction.NormApprove, input.Signers!.Length).ToArray(), false);
                var prices = input.Values!.ToDictionary(row => row.LineId, row => Quantity(row.UnitPrice));
                var revision = AddRevision(c, latest);
                await CopyGroups(c, lines[0].RevisionId, revision.Id);
                for (var i = 0; i < lines.Length; i++)
                    c.Db.Add(Copy(lines[i], revision.Id, i, prices.GetValueOrDefault(lines[i].Id, -1m) is var price && price >= 0 ? price : null));
                var round = ProcurementRounds.Start(c, ProcurementRounds.NormPricingFirst, revision.Id, input.Signers!, [id]);
                return new(round.Id, revision.Id, round.Version, "pending");
            }));

        MapDecision(group, "supplements", ProcurementRounds.NormSupplement);
        MapDecision(group, "pricing", ProcurementRounds.NormPricing);
        MapDecision(group, "pricing-first", ProcurementRounds.NormPricingFirst);
    }

    private static async Task<IResult> ReadPricingDraft(Guid id, HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
    {
        if (!(await access.ProjectIds(http.User, ProcurementAction.NormPrice, ct)).Contains(id)) return Results.NotFound();
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var latest = await db.Set<NormRevision>().Where(row => row.ProjectId == id).OrderByDescending(row => row.Revision).FirstOrDefaultAsync(ct);
        if (latest is null) return Results.Ok(new { revisionId = (Guid?)null, lines = Array.Empty<object>() });
        try
        {
            var (lines, originalCount) = await PricingDraft(db, latest, ct);
            var added = lines.Skip(originalCount).ToArray();
            if (added.Length == 0 || added.Any(row => row.PricingActorId != actor))
                return Results.Ok(new { revisionId = (Guid?)null, lines = Array.Empty<object>() });
            return Results.Ok(new { revisionId = latest.Id, lines = added.Select(row => new { row.Id, row.MaterialCode, row.UnitSnapshot, row.Quantity }) });
        }
        catch (ProcurementCommandFault fault) when (fault.Code is "price_first_not_editable" or "price_first_draft_missing")
        {
            return Results.Ok(new { revisionId = (Guid?)null, lines = Array.Empty<object>() });
        }
        catch (ProcurementCommandFault fault)
        {
            return Results.Problem(statusCode: fault.Status, extensions: new Dictionary<string, object?> { ["code"] = fault.Code });
        }
    }

    private static async Task<(NormLine[] Lines, int OriginalCount)> PricingDraft(ProcurementDbContext db, NormRevision latest, CancellationToken ct)
    {
        var state = await RevisionStatus(db, latest.Id, ct);
        Require(state.Round?.Workflow == ProcurementRounds.NormPricingFirst && state.State is "pricing" or "rejected", "price_first_not_editable", 409);
        var draft = latest;
        if (state.State == "rejected")
        {
            var priorId = latest.PreviousRevisionId;
            while (priorId.HasValue)
            {
                draft = await db.Set<NormRevision>().SingleAsync(row => row.ProjectId == latest.ProjectId && row.Id == priorId, ct);
                if ((await RevisionStatus(db, draft.Id, ct)).State == "pricing") break;
                priorId = draft.PreviousRevisionId;
            }
            Require(priorId.HasValue, "price_first_draft_missing", 409);
        }
        var originalCount = await db.Set<NormLine>().CountAsync(row => row.RevisionId == draft.PreviousRevisionId, ct);
        var lines = await db.Set<NormLine>().Where(row => row.RevisionId == draft.Id).OrderBy(row => row.Position).ToArrayAsync(ct);
        return (lines, originalCount);
    }

    private static void MapDecision(RouteGroupBuilder group, string path, string workflow)
    {
        group.MapPost("/projects/{id:guid}/norms/" + path + "/{revisionId:guid}/rounds/{roundId:guid}/steps/{stepId:guid}/decision",
            (Guid id, Guid revisionId, Guid roundId, Guid stepId, DecisionInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, workflow + ".decide", roundId, new { id, revisionId, stepId, input }, c => c.ProjectPermission(id, ProcurementAction.NormApprove), async c =>
            {
                await ProcurementNormCommands.Latest(c, id, revisionId);
                var state = await ProcurementRounds.Current(c, revisionId, workflow);
                Require(state.State == "pending" && state.Round?.Id == roundId, "invalid_norm_round", 409);
                return await ProcurementRounds.Decide(c, state.Round!, stepId, input, id);
            }));
    }

    internal static Task<ApprovalSummary> RevisionStatus(ProcurementCommandContext c, Guid id) => RevisionStatus(c.Db, id, c.Ct);

    private static async Task<ApprovalSummary> RevisionStatus(ProcurementDbContext db, Guid id, CancellationToken ct)
    {
        foreach (var workflow in new[] { ProcurementRounds.Norm, ProcurementRounds.NormSupplement, ProcurementRounds.NormPricing, ProcurementRounds.NormPricingFirst })
        {
            var current = await ProcurementRounds.Current(db, id, workflow, ct);
            if (current.Round is not null)
                return workflow == ProcurementRounds.NormPricingFirst && current.Round.SubmittedAt is null ? current with { State = "pricing" } : current;
        }
        var verifiedLegacy = await (from revision in db.Set<NormRevision>()
                                    join link in db.Set<SourceLink>() on revision.ProjectId equals link.TargetId
                                    join source in db.Set<SourceRecord>() on link.SourceRecordId equals source.Id
                                    where revision.Id == id && revision.Revision == 1 && revision.RecordedBy == null
                                        && link.TargetKind == "projects" && source.SourceSystem == "legacy-procurement-json"
                                        && source.Disposition == "project_norm_snapshot"
                                    select revision.Id).AnyAsync(ct);
        return new(null, verifiedLegacy ? "approved" : "draft");
    }

    internal static async Task<NormRevision?> EffectiveForProposal(ProcurementCommandContext c, Guid projectId)
    {
        var revision = await c.Db.Set<NormRevision>().Where(row => row.ProjectId == projectId).OrderByDescending(row => row.Revision).FirstOrDefaultAsync(c.Ct);
        while (revision is not null)
        {
            var status = await RevisionStatus(c, revision.Id);
            if (status.State == "approved") return revision;
            // Whatever the later revision is waiting for, the last approved norm stays in force until a newer one is approved.
            if (!revision.PreviousRevisionId.HasValue) return null;
            var previousId = revision.PreviousRevisionId;
            revision = await c.Db.Set<NormRevision>().SingleOrDefaultAsync(row => row.Id == previousId && row.ProjectId == projectId, c.Ct);
        }
        return null;
    }

    private static NormRevision AddRevision(ProcurementCommandContext c, NormRevision previous)
    {
        var next = new NormRevision { Id = Guid.NewGuid(), ProjectId = previous.ProjectId, PreviousRevisionId = previous.Id,
            Revision = previous.Revision + 1, SourceNumber = previous.SourceNumber, RecordedBy = c.UserId, RecordedAt = c.Now };
        c.Db.Add(next);
        return next;
    }

    private static async Task CopyGroups(ProcurementCommandContext c, Guid from, Guid to)
    {
        foreach (var row in await c.Db.Set<NormGroup>().Where(row => row.RevisionId == from).ToArrayAsync(c.Ct))
            c.Db.Add(new NormGroup { RevisionId = to, GroupKey = row.GroupKey, ParentKey = row.ParentKey, Position = row.Position,
                Number = row.Number, Name = row.Name, Note = row.Note });
    }

    private static NormLine Copy(NormLine row, Guid revision, int position, decimal? price = null, Guid? pricer = null) => new()
    {
        Id = Guid.NewGuid(), RevisionId = revision, LineKey = row.LineKey, GroupKey = row.GroupKey, MaterialId = row.MaterialId, Position = position,
        MaterialCode = row.MaterialCode, Number = row.Number, DescriptionSnapshot = row.DescriptionSnapshot, Specification = row.Specification,
        Brand = row.Brand, Origin = row.Origin, Category = row.Category, UnitSnapshot = row.UnitSnapshot, ContractQuantity = row.ContractQuantity,
        ContractQuantityText = row.ContractQuantityText, Quantity = row.Quantity, QuantityText = row.QuantityText, Note = row.Note, SourceRow = row.SourceRow,
        ReferencePrice = price ?? row.ReferencePrice, AmountSnapshot = price.HasValue ? null : row.AmountSnapshot,
        PricingActorId = pricer ?? row.PricingActorId
    };

    private static Task RequireRoles(ProcurementCommandContext c, Guid project, Guid[] signers) =>
        ProcurementRounds.RequireSigners(c, project, signers, Roles.Select(_ => ProcurementAction.NormApprove).ToArray(), true);

    private sealed record SupplementInput(Guid PreviousRevisionId, Guid PricerId, Guid[] Signers, SupplementLine[] Lines);
    private sealed record PricingFirstInput(Guid? PreviousRevisionId, Guid PricerId, SupplementLine[] Lines);
    private sealed record SupplementLine(Guid MaterialId, decimal Quantity);
    private sealed record PricingInput(Guid PreviousRevisionId, Guid[] Signers, PriceLine[] Values);
    private sealed record PriceLine(Guid LineId, decimal UnitPrice);
}
