using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

/// <summary>Work-item structure of a norm, its purchasing usage and the comparison between revisions.</summary>
internal static class ProcurementNormStructure
{
    internal const int MaxLines = 3000;
    internal const int MaxGroups = 500;
    internal const int MaxDepth = 6;

    internal sealed record Group(Guid Key, Guid? Parent, string? Number, string Name, string? Note = null);

    internal sealed record Line(Guid Key, Guid? Group, Guid? MaterialId, string Code, string? Unit, decimal? Quantity)
    {
        public string? Number { get; init; }
        public string? Description { get; init; }
        public string? Specification { get; init; }
        public string? Brand { get; init; }
        public string? Origin { get; init; }
        public string? Category { get; init; }
        public decimal? ContractQuantity { get; init; }
        public string? ContractText { get; init; }
        public string? QuantityText { get; init; }
        public decimal? Price { get; init; }
        public Guid? Pricer { get; init; }
        public string? Note { get; init; }
        public int? SourceRow { get; init; }
    }

    internal sealed record Content(Group[] Groups, Line[] Lines);
    internal sealed record Change(Guid Key, string[] Kinds, Line? Before, Line? After);
    internal sealed record GroupChange(Guid Key, string Kind, string? Before, string? After);
    internal sealed record Comparison(Change[] Changes, GroupChange[] Groups, Dictionary<string, int> Summary);

    internal sealed record Commitment(Guid ProposalId, string? Number, string State, Guid LineId, Guid MaterialId, decimal Quantity,
        bool Ordered, bool Received, ProposalLineAllocation[] Allocations);

    internal sealed class Usage
    {
        public decimal Pending { get; set; }
        public decimal Approved { get; set; }
        public decimal Ordered { get; set; }
        public decimal Received { get; set; }
        public decimal Requested => Pending + Approved;

        internal void Add(Commitment row, decimal quantity)
        {
            if (row.State == "approved") Approved += quantity; else Pending += quantity;
            if (row.Ordered) Ordered += quantity;
            if (row.Received) Received += quantity;
        }
    }

    internal sealed record UsageSummary(Dictionary<Guid, Usage> Lines, Dictionary<Guid, Usage> Unallocated);

    internal static void MapNormStructure(this RouteGroupBuilder group)
    {
        group.MapGet("/projects/{id:guid}/norms/{revisionId:guid}/usage", ReadUsage);
        group.MapGet("/projects/{id:guid}/norms/compare", Compare);
        group.MapGet("/projects/{id:guid}/norm-lines", Options);
        group.MapGet("/projects/{id:guid}/norm-lines/{key:guid}/impact", Impact);
        group.MapGet("/projects/{id:guid}/norm-lines/{key:guid}/changes", Changes);
    }

    internal static async Task<Content> Load(ProcurementDbContext db, Guid revisionId, CancellationToken ct)
    {
        var groups = await db.Set<NormGroup>().Where(row => row.RevisionId == revisionId).OrderBy(row => row.Position)
            .Select(row => new Group(row.GroupKey, row.ParentKey, row.Number, row.Name, row.Note)).ToArrayAsync(ct);
        var lines = await db.Set<NormLine>().Where(row => row.RevisionId == revisionId).OrderBy(row => row.Position).ToArrayAsync(ct);
        return new(groups, lines.Select(ToLine).ToArray());
    }

    internal static Line ToLine(NormLine row) => new(row.LineKey, row.GroupKey, row.MaterialId, row.MaterialCode, row.UnitSnapshot, row.Quantity)
    {
        Number = row.Number, Description = row.DescriptionSnapshot, Specification = row.Specification, Brand = row.Brand, Origin = row.Origin,
        Category = row.Category, ContractQuantity = row.ContractQuantity, ContractText = row.ContractQuantityText, QuantityText = row.QuantityText,
        Price = row.ReferencePrice, Pricer = row.PricingActorId, Note = row.Note, SourceRow = row.SourceRow
    };

    /// <summary>Full path of every group, outermost first.</summary>
    internal static Dictionary<Guid, string> Paths(IEnumerable<Group> groups)
    {
        var byKey = groups.ToDictionary(row => row.Key);
        var paths = new Dictionary<Guid, string>();
        string Path(Group group) => paths.TryGetValue(group.Key, out var known) ? known
            : paths[group.Key] = (group.Parent is Guid parent ? Path(byKey[parent]) + " / " : "") + Label(group);
        foreach (var group in byKey.Values) Path(group);
        return paths;
    }

    internal static string Label(Group group) => string.IsNullOrWhiteSpace(group.Number) ? group.Name : $"{group.Number}. {group.Name}";

    /// <summary>Pending and approved proposal lines in the latest live revision of every proposal of the project.</summary>
    internal static async Task<Commitment[]> Commitments(ProcurementDbContext db, Guid projectId, CancellationToken ct)
    {
        var proposals = await ProcurementOperationalReports.VisibleProposals(db, db.Set<Proposal>().Where(row => row.RevokedAt == null),
            [projectId], projectId, null, null, null).ToArrayAsync(ct);
        var states = await ProcurementOperationalReports.States(db, proposals, ct);
        var live = proposals.Where(row => states[row.RevisionId].Status is "approved" or "pending").ToDictionary(row => row.RevisionId);
        var ids = live.Keys.ToArray();
        var lines = await (from line in db.Set<ProposalLine>()
                           join tracking in db.Set<PurchaseTracking>() on line.Id equals tracking.ProposalLineId into matches
                           from tracking in matches.DefaultIfEmpty()
                           where ids.Contains(line.RevisionId) && line.MaterialId != null && line.RequestedQuantity != null
                           orderby line.Position
                           select new { line.Id, line.RevisionId, MaterialId = line.MaterialId!.Value, Quantity = line.RequestedQuantity!.Value,
                               Ordered = tracking != null && (tracking.OrderedOn != null || tracking.DeliveredOn != null),
                               Received = tracking != null && tracking.DeliveredOn != null
                                   || db.Set<ReceiptLine>().Any(receipt => receipt.ProposalLineId == line.Id) }).ToArrayAsync(ct);
        var allocations = (await (from allocation in db.Set<ProposalLineAllocation>()
                                  join line in db.Set<ProposalLine>() on allocation.ProposalLineId equals line.Id
                                  where ids.Contains(line.RevisionId)
                                  select allocation).ToArrayAsync(ct)).ToLookup(row => row.ProposalLineId);
        return lines.Select(row => new Commitment(live[row.RevisionId].Id, live[row.RevisionId].Number, states[row.RevisionId].Status,
            row.Id, row.MaterialId, row.Quantity, row.Ordered || row.Received, row.Received, allocations[row.Id].ToArray())).ToArray();
    }

    /// <summary>
    /// Charges every commitment once. A proposal line without a stored allocation is charged to the norm line only when
    /// its material has a single line; otherwise it stays unallocated instead of being guessed.
    /// </summary>
    internal static UsageSummary Summarize(IEnumerable<Line> lines, IEnumerable<Commitment> commitments)
    {
        var byKey = new Dictionary<Guid, Usage>();
        var unallocated = new Dictionary<Guid, Usage>();
        foreach (var (row, key, quantity) in Charges(lines, commitments))
        {
            var (target, id) = key is Guid line ? (byKey, line) : (unallocated, row.MaterialId);
            if (!target.TryGetValue(id, out var usage)) target[id] = usage = new Usage();
            usage.Add(row, quantity);
        }
        return new(byKey, unallocated);
    }

    internal static IEnumerable<(Commitment Row, Guid? Key, decimal Quantity)> Charges(IEnumerable<Line> lines, IEnumerable<Commitment> commitments)
    {
        var byMaterial = lines.Where(row => row.MaterialId.HasValue).ToLookup(row => row.MaterialId!.Value, row => row.Key);
        foreach (var row in commitments)
        {
            foreach (var allocation in row.Allocations) yield return (row, allocation.LineKey, allocation.Quantity);
            if (row.Allocations.Length > 0) continue;
            var keys = byMaterial[row.MaterialId].Take(2).ToArray();
            yield return (row, keys.Length == 1 ? keys[0] : null, row.Quantity);
        }
    }

    internal static Comparison Diff(Content before, Content after)
    {
        var old = before.Lines.ToDictionary(row => row.Key);
        var next = after.Lines.ToDictionary(row => row.Key);
        var changes = new List<Change>();
        foreach (var row in after.Lines)
        {
            if (!old.TryGetValue(row.Key, out var prior)) { changes.Add(new(row.Key, ["added"], null, row)); continue; }
            var kinds = new List<string>();
            if (prior.MaterialId != row.MaterialId || !Same(prior.Code, row.Code)) kinds.Add("material");
            if (prior.Quantity != row.Quantity || !Same(prior.QuantityText, row.QuantityText)) kinds.Add("quantity");
            if (prior.ContractQuantity != row.ContractQuantity || !Same(prior.ContractText, row.ContractText)) kinds.Add("contract");
            if (prior.Price != row.Price) kinds.Add("price");
            if (prior.Group != row.Group) kinds.Add("group");
            if (!Same(prior.Description, row.Description) || !Same(prior.Specification, row.Specification) || !Same(prior.Brand, row.Brand)
                || !Same(prior.Origin, row.Origin) || !Same(prior.Category, row.Category) || !Same(prior.Unit, row.Unit) || !Same(prior.Note, row.Note))
                kinds.Add("detail");
            if (kinds.Count > 0) changes.Add(new(row.Key, kinds.ToArray(), prior, row));
        }
        changes.AddRange(before.Lines.Where(row => !next.ContainsKey(row.Key)).Select(row => new Change(row.Key, ["removed"], row, null)));

        var oldPaths = Paths(before.Groups);
        var newPaths = Paths(after.Groups);
        var groups = after.Groups.Where(row => !oldPaths.TryGetValue(row.Key, out var path) || path != newPaths[row.Key])
            .Select(row => new GroupChange(row.Key, oldPaths.ContainsKey(row.Key) ? "renamed" : "added", oldPaths.GetValueOrDefault(row.Key), newPaths[row.Key]))
            .Concat(before.Groups.Where(row => !newPaths.ContainsKey(row.Key)).Select(row => new GroupChange(row.Key, "removed", oldPaths[row.Key], null)))
            .ToArray();
        return new(changes.ToArray(), groups, changes.SelectMany(row => row.Kinds).GroupBy(kind => kind).ToDictionary(rows => rows.Key, rows => rows.Count()));
    }

    private static bool Same(string? left, string? right) => (left ?? "").Trim() == (right ?? "").Trim();

    internal static Content HidePrices(Content content) => content with { Lines = content.Lines.Select(row => row with { Price = null }).ToArray() };

    private static async Task<IResult> ReadUsage(Guid id, Guid revisionId, HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
    {
        if (!(await access.ProjectIds(http.User, ProcurementAction.NormRead, ct)).Contains(id)
            || !await db.Set<NormRevision>().AnyAsync(row => row.Id == revisionId && row.ProjectId == id, ct)) return Results.NotFound();
        if (!(await access.ProjectIds(http.User, ProcurementAction.ProposalRead, ct)).Contains(id)) return Results.Ok(new { visible = false });
        var lines = (await Load(db, revisionId, ct)).Lines;
        var usage = Summarize(lines, await Commitments(db, id, ct));
        return Results.Ok(new { visible = true, usage.Lines, usage.Unallocated });
    }

    private static async Task<IResult> Compare(Guid id, Guid from, Guid? to, HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
    {
        // Without a target revision the comparison is against the working draft, which only norm editors can read.
        var action = to.HasValue ? ProcurementAction.NormRead : ProcurementAction.NormWrite;
        if (!(await access.ProjectIds(http.User, action, ct)).Contains(id)) return Results.NotFound();
        var ids = to.HasValue ? new[] { from, to.Value } : [from];
        if (await db.Set<NormRevision>().CountAsync(row => row.ProjectId == id && ids.Contains(row.Id), ct) != ids.Distinct().Count()) return Results.NotFound();
        var before = await Load(db, from, ct);
        Content after;
        if (to.HasValue) after = await Load(db, to.Value, ct);
        else
        {
            var draft = await db.Set<NormDraft>().SingleOrDefaultAsync(row => row.ProjectId == id, ct);
            if (draft is null) return Results.NotFound();
            after = await ProcurementNormDrafts.ReadLinked(db, draft, ct);
        }
        if (!(await access.ProjectIds(http.User, ProcurementAction.PriceRead, ct)).Contains(id)) (before, after) = (HidePrices(before), HidePrices(after));
        var result = Diff(before, after);
        return Results.Ok(new { result.Changes, result.Groups, result.Summary, beforeGroups = Paths(before.Groups), afterGroups = Paths(after.Groups) });
    }

    /// <summary>Lines of the effective norm that a proposal can be charged to, with what is left of each limit.</summary>
    private static async Task<IResult> Options(Guid id, string? search, Guid? materialId, HttpContext http, ProcurementAccess access,
        ProcurementDbContext db, CancellationToken ct)
    {
        if (search?.Length > 120) return Results.BadRequest();
        if (!(await access.ProposalDraftProjects(http.User, ct)).Contains(id)
            && !(await access.ProjectIds(http.User, ProcurementAction.NormRead, ct)).Contains(id)) return Results.NotFound();
        var effective = await ProcurementOperationalReports.EffectiveDashboardNorms(db, [id], ct);
        if (effective.Length == 0) return Results.Ok(new { revisionId = (Guid?)null, count = 0, items = Array.Empty<object>() });
        var content = await Load(db, effective[0], ct);
        var usage = Summarize(content.Lines, await Commitments(db, id, ct));
        var paths = Paths(content.Groups);
        var names = await (from material in db.Set<Material>() join link in db.Set<ProjectMaterial>() on material.Id equals link.MaterialId
                           where link.ProjectId == id select new { material.Id, material.Name }).ToDictionaryAsync(row => row.Id, row => row.Name, ct);
        var term = search?.Trim();
        var rows = content.Lines.Where(row => row.MaterialId.HasValue && (!materialId.HasValue || row.MaterialId == materialId)
            && (string.IsNullOrEmpty(term) || new[] { row.Code, row.Description, row.Specification, row.Brand, row.Origin, names.GetValueOrDefault(row.MaterialId.Value),
                row.Group is Guid group ? paths[group] : null }.Any(text => text?.Contains(term, StringComparison.OrdinalIgnoreCase) == true))).ToArray();
        return Results.Ok(new { revisionId = effective[0], count = rows.Length, items = rows.Select(row =>
        {
            var used = usage.Lines.GetValueOrDefault(row.Key)?.Requested ?? 0;
            return new { row.Key, row.MaterialId, row.Code, name = row.Description ?? names.GetValueOrDefault(row.MaterialId!.Value), row.Specification, row.Brand,
                row.Origin, row.Unit, group = row.Group is Guid key ? paths[key] : null, row.Quantity, row.QuantityText, used,
                remaining = row.Quantity - used, unallocated = usage.Unallocated.GetValueOrDefault(row.MaterialId!.Value)?.Requested ?? 0 };
        }) });
    }

    private static async Task<IResult> Impact(Guid id, Guid key, HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
    {
        if (!(await access.ProjectIds(http.User, ProcurementAction.NormWrite, ct)).Contains(id)) return Results.NotFound();
        var effective = await ProcurementOperationalReports.EffectiveDashboardNorms(db, [id], ct);
        if (effective.Length == 0) return Results.Ok(new { approved = false, usage = new Usage(), items = Array.Empty<object>() });
        var lines = (await Load(db, effective[0], ct)).Lines;
        var line = lines.SingleOrDefault(row => row.Key == key);
        if (line is null) return Results.Ok(new { approved = false, usage = new Usage(), items = Array.Empty<object>() });
        // Unallocated history of the same material is listed as well, because it may belong to this line.
        var charges = Charges(lines, await Commitments(db, id, ct)).Where(row => row.Key == key || row.Key is null && row.Row.MaterialId == line.MaterialId).ToArray();
        var usage = new Usage();
        foreach (var charge in charges.Where(row => row.Key == key)) usage.Add(charge.Row, charge.Quantity);
        var readable = (await access.ProjectIds(http.User, ProcurementAction.ProposalRead, ct)).Contains(id);
        var proposals = charges.Select(row => row.Row.ProposalId).Distinct().ToArray();
        var paid = await (from request in db.Set<PaymentRequestLine>()
                          join evaluation in db.Set<EvaluationRevision>() on request.EvaluationRevisionId equals evaluation.Id
                          where proposals.Contains(evaluation.ProposalId)
                          select evaluation.ProposalId).Distinct().ToArrayAsync(ct);
        return Results.Ok(new { approved = true, usage, items = charges.Select(row => new
        {
            proposalId = readable ? row.Row.ProposalId : (Guid?)null, number = readable ? row.Row.Number : null, row.Row.State, row.Quantity,
            row.Row.Ordered, row.Row.Received, payment = paid.Contains(row.Row.ProposalId), allocated = row.Key.HasValue
        }) });
    }

    private static async Task<IResult> Changes(Guid id, Guid key, HttpContext http, ProcurementAccess access, ProcurementDbContext db,
        Intech.BuildingBlocks.FoundationDbContext core, CancellationToken ct)
    {
        if (!(await access.ProjectIds(http.User, ProcurementAction.NormRead, ct)).Contains(id)) return Results.NotFound();
        var rows = await db.Set<NormLineChange>().Where(row => row.ProjectId == id && (row.LineKey == key || row.SplitLineKey == key))
            .OrderByDescending(row => row.RecordedAt).Take(100).ToArrayAsync(ct);
        var people = rows.Select(row => row.RecordedBy).Distinct().ToArray();
        var names = await core.Users.Where(row => people.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.DisplayName, ct);
        return Results.Ok(rows.Select(row => new { row.Id, row.OldCode, row.NewCode, row.OldUnit, row.NewUnit, row.Reason, row.RecordedAt,
            split = row.SplitLineKey.HasValue, actor = names.GetValueOrDefault(row.RecordedBy) }));
    }
}
