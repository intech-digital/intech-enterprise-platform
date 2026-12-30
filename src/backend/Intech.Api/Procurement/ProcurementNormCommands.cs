using Intech.Procurement.Domain;
using Intech.BuildingBlocks;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Procurement.ProcurementCommandContext;

namespace Intech.Api.Procurement;

internal static class ProcurementNormCommands
{
    internal static void MapNormCommands(this RouteGroupBuilder group)
    {
        group.MapGet("/norm-register", NormRegister);
        group.MapPost("/projects/{id:guid}/norms", (Guid id, NormInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "norm.revise", id, input, c => c.ProjectPermission(id, ProcurementAction.NormWrite), c => Revise(c, id, input)));

        group.MapPost("/projects/{id:guid}/norms/{revisionId:guid}/submit", (Guid id, Guid revisionId, NormSubmitInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "norm.submit", revisionId, new { id, input }, c => c.ProjectPermission(id, ProcurementAction.NormWrite), async c =>
            {
                var revision = await Latest(c, id, revisionId);
                Require((await ProcurementNormAdjustments.RevisionStatus(c, revision.Id)).State == "draft", "norm_already_submitted", 409);
                Require(input.Signers is { Length: 1 or 2 }, "invalid_signers");
                await ProcurementRounds.RequireSigners(c, id, input.Signers,
                    Enumerable.Repeat(ProcurementAction.NormApprove, input.Signers!.Length).ToArray(), false);
                await ProcurementNormDrafts.RequireAdjustable(c, id, (await ProcurementNormStructure.Load(c.Db, revisionId, c.Ct)).Lines);
                var round = ProcurementRounds.Start(c, ProcurementRounds.Norm, revisionId, input.Signers, [id]);
                return new(round.Id, revisionId, 0, "pending");
            }));

        group.MapPost("/projects/{id:guid}/norms/{revisionId:guid}/rounds/{roundId:guid}/steps/{stepId:guid}/decision",
            (Guid id, Guid revisionId, Guid roundId, Guid stepId, DecisionInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "norm.decide", roundId, new { id, revisionId, stepId, input }, c => c.ProjectPermission(id, ProcurementAction.NormApprove), async c =>
            {
                await Latest(c, id, revisionId);
                var state = await ProcurementRounds.Current(c, revisionId, ProcurementRounds.Norm);
                Require(state.Round?.Id == roundId && state.State == "pending", "invalid_norm_round", 409);
                return await ProcurementRounds.Decide(c, state.Round!, stepId, input, id);
            }));

        group.MapGet("/projects/{id:guid}/norms", async (Guid id, int? offset, int? limit, HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct) =>
        {
            if (!(await access.ProjectIds(http.User, ProcurementAction.NormRead, ct)).Contains(id)) return Results.NotFound();
            var query = db.Set<NormRevision>().Where(row => row.ProjectId == id);
            var count = await query.CountAsync(ct);
            var items = await query.OrderByDescending(row => row.Revision).Skip(Math.Max(0, offset ?? 0)).Take(Math.Clamp(limit ?? 25, 1, 100))
                .Select(row => new { row.Id, row.Revision, row.PreviousRevisionId, row.SourceNumber, row.RecordedAt }).ToArrayAsync(ct);
            return Results.Ok(new { count, items });
        });
        group.MapGet("/projects/{id:guid}/norms/{revisionId:guid}", async (Guid id, Guid revisionId, HttpContext http, ProcurementAccess access,
            ProcurementDbContext db, FoundationDbContext core, CancellationToken ct) =>
        {
            if (!(await access.ProjectIds(http.User, ProcurementAction.NormRead, ct)).Contains(id)) return Results.NotFound();
            var stored = await db.Set<NormRevision>().SingleOrDefaultAsync(row => row.ProjectId == id && row.Id == revisionId, ct);
            if (stored is null) return Results.NotFound();
            var author = stored.RecordedBy is Guid recorder ? await core.Users.Where(row => row.Id == recorder).Select(row => row.DisplayName).SingleOrDefaultAsync(ct) : null;
            var approval = (await ProcurementOperationalReports.DashboardRounds(db, [revisionId], true, ct)).GetValueOrDefault(revisionId);
            var effective = (await ProcurementOperationalReports.EffectiveDashboardNorms(db, [id], ct)).Contains(revisionId);
            var latest = !await db.Set<NormRevision>().AnyAsync(row => row.ProjectId == id && row.Revision > stored.Revision, ct);
            var round = await db.Set<ApprovalRound>().Where(row => row.NormRevisionId == revisionId && row.Workflow == ProcurementRounds.Norm
                    && row.SubmittedAt != null && row.ClosedAt == null).Select(row => new { row.Id, row.Version, row.SubmittedBy }).FirstOrDefaultAsync(ct);
            var actor = ProcurementAccess.Subject(http.User);
            var withdraw = round is not null && latest && round.SubmittedBy == actor
                && (await access.ProjectIds(http.User, ProcurementAction.NormWrite, ct)).Contains(id)
                && !await (from step in db.Set<ApprovalStep>() join decision in db.Set<ApprovalDecision>() on step.Id equals decision.StepId
                           where step.RoundId == round.Id select step.Id).AnyAsync(ct)
                ? new { roundId = round.Id, expectedVersion = round.Version } : null;
            var revision = new { stored.Id, stored.Revision, stored.PreviousRevisionId, stored.SourceNumber, stored.RecordedAt, stored.ChangeReason, author,
                state = approval?.Status ?? (effective ? "approved" : "draft"), effective, latest, withdraw };
            var groups = await db.Set<NormGroup>().Where(row => row.RevisionId == revisionId).OrderBy(row => row.Position)
                .Select(row => new { Key = row.GroupKey, Parent = row.ParentKey, row.Number, row.Name, row.Note }).ToArrayAsync(ct);
            var prices = (await access.ProjectIds(http.User, ProcurementAction.PriceRead, ct)).Contains(id);
            var lines = await db.Set<NormLine>().Where(row => row.RevisionId == revisionId).OrderBy(row => row.Position)
                .Select(row => new { row.Id, row.LineKey, row.GroupKey, row.MaterialId, row.MaterialCode, row.Number, row.UnitSnapshot, row.Quantity,
                    DescriptionSnapshot = row.DescriptionSnapshot ?? db.Set<Material>().Where(item => item.Id == row.MaterialId).Select(item => item.Name).FirstOrDefault(),
                    row.Specification, row.Brand, row.Origin, row.Category, row.ContractQuantity, row.ContractQuantityText, row.QuantityText, row.Note,
                    LegacyCatalogCode = (from match in db.Set<LegacyNormCatalogMatch>()
                                         join catalog in db.Set<LegacyMaterialCatalogRow>()
                                             on new { match.SourceRevision, Ordinal = match.CatalogOrdinal } equals new { catalog.SourceRevision, catalog.Ordinal }
                                         where match.NormLineId == row.Id
                                         select catalog.Code).FirstOrDefault(),
                    ReferencePrice = prices ? row.ReferencePrice : null,
                    AmountSnapshot = prices ? row.AmountSnapshot : null }).ToArrayAsync(ct);
            var canReadSignatures = (await access.ProjectIds(http.User, ProcurementAction.SignatureRead, ct)).Contains(id);
            var signedRounds = canReadSignatures ? await db.Set<ApprovalRound>().Where(round => round.NormRevisionId == revisionId
                && db.Set<ApprovalStep>().Any(step => step.RoundId == round.Id && db.Set<ApprovalDecision>().Any(decision =>
                    decision.StepId == step.Id && decision.ActorId == step.AssigneeId && decision.Outcome == "approved"
                    && decision.SignatureAssetId != null)))
                .OrderByDescending(round => round.SubmittedAt).ThenBy(round => round.Id).Take(20).Select(round => round.Id).ToArrayAsync(ct) : [];
            var signers = signedRounds.Length == 0 ? [] : await (
                from step in db.Set<ApprovalStep>()
                join decision in db.Set<ApprovalDecision>() on step.Id equals decision.StepId
                where signedRounds.Contains(step.RoundId) && decision.ActorId == step.AssigneeId
                    && decision.Outcome == "approved" && decision.SignatureAssetId != null
                select new { step.AssigneeId, step.RoleSnapshot }).Distinct().ToArrayAsync(ct);
            var names = signers.Length == 0 ? new Dictionary<Guid, string>()
                : await ProcurementSigningTimeline.ReadNames(core, signers.Select(row => row.AssigneeId), ct);
            var signedBy = signers.Select(row => row.AssigneeId.HasValue ? names.GetValueOrDefault(row.AssigneeId.Value) ?? row.RoleSnapshot
                : row.RoleSnapshot).OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
            var history = await db.Set<ApprovalRound>().Where(row => row.NormRevisionId == revisionId && row.SubmittedAt != null)
                .OrderBy(row => row.SubmittedAt).Select(row => new { row.Id, row.SubmittedBy, row.SubmittedAt, row.ClosedAt, row.Workflow }).ToArrayAsync(ct);
            var historyIds = history.Select(row => row.Id).ToArray();
            var historySteps = await (from step in db.Set<ApprovalStep>()
                                      join decision in db.Set<ApprovalDecision>() on step.Id equals decision.StepId into decisions
                                      from decision in decisions.DefaultIfEmpty()
                                      where historyIds.Contains(step.RoundId)
                                      orderby step.Position
                                      select new { step.RoundId, step.Position, Role = step.RoleSnapshot, step.AssigneeId, Outcome = decision == null ? null : decision.Outcome,
                                          Reason = decision == null ? null : decision.Reason, At = decision == null ? (DateTimeOffset?)null : decision.RecordedAt }).ToArrayAsync(ct);
            var people = await ProcurementSigningTimeline.ReadNames(core, historySteps.Select(row => row.AssigneeId).Concat(history.Select(row => row.SubmittedBy)), ct);
            string? Person(Guid? person) => person is Guid key ? people.GetValueOrDefault(key) : null;
            var rounds = history.Select(row => new { row.Id, row.Workflow, row.SubmittedAt, row.ClosedAt, author = Person(row.SubmittedBy),
                steps = historySteps.Where(step => step.RoundId == row.Id).Select(step => new { step.Position, step.Role, name = Person(step.AssigneeId), step.Outcome, step.Reason, step.At }) });
            return Results.Ok(new { revision, groups, rounds, lines = lines.Select(row => new
            {
                row.Id, row.LineKey, row.GroupKey, row.MaterialId, row.MaterialCode, row.Number, row.DescriptionSnapshot, row.UnitSnapshot, row.Quantity,
                row.Specification, row.Brand, row.Origin, row.Category, row.ContractQuantity, row.ContractQuantityText, row.QuantityText, row.Note,
                row.LegacyCatalogCode, row.ReferencePrice,
                AmountSnapshot = NormAmount(row.AmountSnapshot, row.Quantity, row.ReferencePrice)
            }), signedRounds, signedBy });
        });
    }

    private static async Task<IResult> NormRegister(Guid? projectId, Guid? companyId, Guid? unitId, string? projectType, string? search,
        string? state, int? offset, HttpContext http, ProcurementAccess access, ProcurementDbContext db, FoundationDbContext core, CancellationToken ct)
    {
        if (search?.Length > 120 || projectType is not (null or "xay-lap" or "bao-tri" or "do-kiem" or "bao-hanh")
            || state is not (null or "pending" or "approved" or "draft" or "pricing" or "rejected" or "unresolved" or "closed")) return Results.BadRequest();
        var readable = await access.ProjectIds(http.User, ProcurementAction.NormRead, ct);
        if (projectId.HasValue && !readable.Contains(projectId.Value)) return Results.NotFound();
        var pricing = (await access.ProjectIds(http.User, ProcurementAction.PriceRead, ct)).ToHashSet();
        var query = from revision in db.Set<NormRevision>()
                    join project in db.Set<Project>() on revision.ProjectId equals project.Id
                    where readable.Contains(project.Id) && project.ArchivedAt == null
                        && (!projectId.HasValue || project.Id == projectId) && (!companyId.HasValue || project.CompanyId == companyId)
                        && (!unitId.HasValue || project.BusinessUnitId == unitId) && (projectType == null || project.ProjectType == projectType)
                        && (string.IsNullOrEmpty(search) || project.Name.Contains(search) || project.Code.Contains(search)
                            || revision.SourceNumber != null && revision.SourceNumber.Contains(search))
                    orderby revision.RecordedAt descending, revision.Id
                    select new { revision.Id, revision.ProjectId, revision.Revision, revision.RecordedAt, revision.RecordedBy,
                        revision.SourceNumber, project.Code, project.Name };
        var revisions = await query.Take(5001).ToArrayAsync(ct);
        if (revisions.Length > 5000) return Results.BadRequest(new { code = "report_period_or_scope_too_large" });
        var rounds = await ProcurementOperationalReports.DashboardRounds(db, revisions.Select(row => row.Id).ToArray(), true, ct);
        var effective = (await ProcurementOperationalReports.EffectiveDashboardNorms(db, revisions.Select(row => row.ProjectId).Distinct().ToArray(), ct)).ToHashSet();
        string Status(Guid id) => rounds.GetValueOrDefault(id)?.Status ?? (effective.Contains(id) ? "approved" : "draft");
        var filtered = revisions.Where(row => state == null || Status(row.Id) == state).ToArray();
        var page = filtered.Skip(Math.Max(0, offset ?? 0)).Take(25).ToArray();
        var ids = page.Select(row => row.Id).ToArray();
        var counts = await db.Set<NormLine>().Where(row => ids.Contains(row.RevisionId)).GroupBy(row => row.RevisionId)
            .Select(group => new { Id = group.Key, Count = group.Count() }).ToDictionaryAsync(row => row.Id, row => row.Count, ct);
        var pricedIds = page.Where(row => pricing.Contains(row.ProjectId)).Select(row => row.Id).ToArray();
        var values = await db.Set<NormLine>().Where(row => pricedIds.Contains(row.RevisionId))
            .Select(row => new { row.RevisionId, row.Quantity, row.ReferencePrice, row.AmountSnapshot }).ToArrayAsync(ct);
        var totals = values.GroupBy(row => row.RevisionId).ToDictionary(group => group.Key,
            group => NormTotal(group.Select(row => row.Quantity.HasValue && row.ReferencePrice.HasValue
                ? NormAmount(row.AmountSnapshot, row.Quantity, row.ReferencePrice) : null)));
        var people = page.Select(row => row.RecordedBy).OfType<Guid>().Distinct().ToArray();
        var names = await core.Users.Where(row => people.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.DisplayName, ct);
        return Results.Ok(new { count = filtered.Length, summary = revisions.GroupBy(row => Status(row.Id)).Select(group => new { state = group.Key, count = group.Count() }),
            items = page.Select(row =>
            {
                return new { row.Id, row.ProjectId, row.Code, row.Name, row.Revision, row.SourceNumber, row.RecordedAt,
                    author = row.RecordedBy.HasValue ? names.GetValueOrDefault(row.RecordedBy.Value) : null,
                    state = Status(row.Id), effective = effective.Contains(row.Id), lines = counts.GetValueOrDefault(row.Id),
                    amount = totals.GetValueOrDefault(row.Id) };
            }) });
    }

    // PostgreSQL multiplies the scale-16 operands at scale 32. Read the stored operands
    // first so Npgsql never has to materialize that intermediate value as a CLR decimal.
    private static decimal? NormAmount(decimal? snapshot, decimal? quantity, decimal? price)
    {
        try { return snapshot ?? quantity * price; }
        catch (OverflowException) { return null; }
    }

    private static decimal? NormTotal(IEnumerable<decimal?> amounts)
    {
        try
        {
            decimal total = 0;
            foreach (var amount in amounts)
            {
                if (!amount.HasValue) return null;
                total += amount.Value;
            }
            return total;
        }
        catch (OverflowException) { return null; }
    }

    internal static async Task<NormRevision> Latest(ProcurementCommandContext c, Guid project, Guid revisionId)
    {
        var revision = await c.Db.Set<NormRevision>().Where(row => row.ProjectId == project)
            .OrderByDescending(row => row.Revision).FirstOrDefaultAsync(c.Ct);
        if (revision?.Id != revisionId)
            throw new ProcurementCommandFault(409, "norm_revision_not_current");
        return revision;
    }

    internal static async Task<CommandOutcome> Revise(ProcurementCommandContext c, Guid id, NormInput input)
    {
        var latest = await c.Db.Set<NormRevision>().Where(row => row.ProjectId == id)
            .OrderByDescending(row => row.Revision).FirstOrDefaultAsync(c.Ct);
        Require(latest?.Id == input.PreviousRevisionId, "norm_revision_not_current", 412);
        if (latest is not null)
            Require((await ProcurementNormAdjustments.RevisionStatus(c, latest.Id)).State is not ("pending" or "pricing"), "norm_is_pending", 409);

        Require(input.Lines is { Length: > 0 and <= 1000 } && input.Lines.All(row => row is not null), "invalid_norm_lines");
        var ids = input.Lines!.Select(row => row.MaterialId).ToArray();
        var catalog = await Catalog(c, id, ids);
        if (input.Lines!.Any(row => row.ReferencePrice.HasValue))
            await c.ProjectPermission(id, ProcurementAction.NormPrice);

        var revision = new NormRevision { Id = Guid.NewGuid(), ProjectId = id, PreviousRevisionId = latest?.Id, Revision = (latest?.Revision ?? 0) + 1,
            SourceNumber = OptionalText(input.SourceNumber, 160), RecordedAt = c.Now, RecordedBy = c.UserId };
        c.Db.Add(revision);
        // This flat input has no groups. Lines that continue the previous revision keep their identity, group and document details.
        var previous = latest is null ? new([], []) : await ProcurementNormStructure.Load(c.Db, latest.Id, c.Ct);
        var known = previous.Lines.Where(row => row.MaterialId.HasValue).GroupBy(row => row.MaterialId!.Value)
            .ToDictionary(rows => rows.Key, rows => new Queue<ProcurementNormStructure.Line>(rows));
        var lines = input.Lines!.Select(row =>
        {
            var item = catalog[row.MaterialId];
            var line = known.TryGetValue(row.MaterialId, out var same) && same.TryDequeue(out var prior) ? prior
                : new(Guid.NewGuid(), null, row.MaterialId, item.Code, item.Unit, null);
            return line with { Code = item.Code, Unit = item.Unit, Quantity = Quantity(row.Quantity), QuantityText = null,
                Price = row.ReferencePrice.HasValue ? Amount(row.ReferencePrice.Value) : null, Pricer = row.ReferencePrice.HasValue ? c.UserId : null };
        }).ToArray();
        await ProcurementNormDrafts.WriteContent(c, revision, new(previous.Groups, lines));
        return new(revision.Id, latest?.Id, revision.Revision, "draft");
    }

    internal static async Task<Dictionary<Guid, CatalogItem>> Catalog(ProcurementCommandContext c, Guid projectId, Guid[] ids)
    {
        var rows = await (from link in c.Db.Set<ProjectMaterial>()
                          join material in c.Db.Set<Material>() on link.MaterialId equals material.Id
                          join unit in c.Db.Set<MaterialUnit>() on material.UnitId equals unit.Id
                          where link.ProjectId == projectId && ids.Contains(material.Id)
                          select new { material.Id, material.Code, material.Name, Unit = unit.Code, UnitName = unit.Name }).ToArrayAsync(c.Ct);
        Require(rows.Length == ids.Distinct().Count(), "material_outside_project");
        return rows.ToDictionary(row => row.Id, row => new CatalogItem(row.Code, row.Name, row.Unit, row.UnitName));
    }

    internal sealed record CatalogItem(string Code, string Name, string Unit, string UnitName);
    internal sealed record NormInput(Guid? PreviousRevisionId, string? SourceNumber, NormLineInput[] Lines);
    internal sealed record NormLineInput(Guid MaterialId, decimal Quantity, decimal? ReferencePrice);
    private sealed record NormSubmitInput(Guid[] Signers);
}
