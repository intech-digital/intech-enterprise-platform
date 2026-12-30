using System.Text.Json;
using System.Text.RegularExpressions;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Procurement.ProcurementCommandContext;
using static Intech.Api.Procurement.ProcurementNormStructure;
using Group = Intech.Api.Procurement.ProcurementNormStructure.Group;

namespace Intech.Api.Procurement;

/// <summary>Editable working copy of a norm: grouping, ordering, controlled code replacement and submission.</summary>
internal static partial class ProcurementNormDrafts
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal sealed record Issue(Guid? Key, int? Row, string Code, string Severity, string? Value = null);

    internal static void MapNormDrafts(this RouteGroupBuilder group)
    {
        group.MapGet("/projects/{id:guid}/norm-draft", ReadDraft);
        group.MapPost("/projects/{id:guid}/norm-draft", (Guid id, OpenInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "norm.draft_open", id, input, c => c.ProjectPermission(id, ProcurementAction.NormWrite), async c =>
            {
                Require(!await c.Db.Set<NormDraft>().AnyAsync(row => row.ProjectId == id, c.Ct), "norm_draft_exists", 409);
                var draft = await Open(c, id);
                return new(draft.Id, draft.BaseRevisionId, 0, "draft");
            }));
        group.MapPut("/projects/{id:guid}/norm-draft", (Guid id, SaveInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "norm.draft_save", id, input, c => c.ProjectPermission(id, ProcurementAction.NormWrite), async c =>
            {
                var draft = await Current(c, id);
                Version(draft, input.ExpectedVersion);
                var content = await Normalize(c, id, draft, input);
                // Creating codes stores records on the way, so the version moves once, with the content.
                var version = c.Advance(draft, input.ExpectedVersion);
                Write(c, draft, content);
                draft.SourceNumber = OptionalText(input.SourceNumber, 160);
                draft.ChangeReason = OptionalText(input.ChangeReason, 1200);
                return new(draft.Id, draft.BaseRevisionId, version, "draft");
            }));
        group.MapPost("/projects/{id:guid}/norm-draft/discard", (Guid id, VersionInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "norm.draft_discard", id, input, c => c.ProjectPermission(id, ProcurementAction.NormWrite), async c =>
            {
                var draft = await Current(c, id);
                Version(draft, input.ExpectedVersion);
                c.Db.Remove(draft);
                return new(draft.Id, draft.BaseRevisionId, draft.Version, "discarded");
            }));
        group.MapPost("/projects/{id:guid}/norm-draft/rebase", (Guid id, VersionInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "norm.draft_rebase", id, input, c => c.ProjectPermission(id, ProcurementAction.NormWrite), async c =>
            {
                var draft = await Current(c, id);
                Version(draft, input.ExpectedVersion);
                var latest = await LatestRevision(c.Db, id, c.Ct);
                Require(latest is not null && latest.Id != draft.BaseRevisionId, "norm_draft_current", 409);
                var before = draft.BaseRevisionId is Guid prior ? await Source(c, await c.Db.Set<NormRevision>().SingleAsync(row => row.Id == prior, c.Ct)) : new([], []);
                var content = Merge(before, await Source(c, latest!), Read(draft));
                c.Db.Remove(draft);
                await c.Db.SaveChangesAsync(c.Ct);
                var next = new NormDraft { Id = Guid.NewGuid(), ProjectId = id, BaseRevisionId = latest!.Id, SourceNumber = draft.SourceNumber,
                    ChangeReason = draft.ChangeReason, Content = JsonSerializer.Serialize(content, Json), UpdatedBy = c.UserId, UpdatedAt = c.Now };
                c.Db.Add(next);
                return new(next.Id, latest.Id, 0, "draft");
            }));
        group.MapPost("/projects/{id:guid}/norm-draft/lines/{key:guid}/replace", (Guid id, Guid key, ReplaceInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "norm.line_replace", key, new { id, input }, c => c.ProjectPermission(id, ProcurementAction.NormWrite), c => Replace(c, id, key, input)));
        group.MapPost("/projects/{id:guid}/norm-draft/codes", (Guid id, CreateCodesInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "norm.create_codes", id, input, c => c.ProjectPermission(id, ProcurementAction.NormWrite), c => CreateCodes(c, id, input)));
        group.MapPost("/projects/{id:guid}/norm-draft/submit", (Guid id, SubmitInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "norm.draft_submit", id, input, c => c.ProjectPermission(id, ProcurementAction.NormWrite), c => Submit(c, id, input)));
        group.MapPost("/projects/{id:guid}/norms/{revisionId:guid}/withdraw", (Guid id, Guid revisionId, WithdrawInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "norm.withdraw", revisionId, new { id, input }, c => c.ProjectPermission(id, ProcurementAction.NormWrite), async c =>
            {
                Require(input.RevisionId == revisionId, "norm_revision_not_current", 409);
                await ProcurementNormCommands.Latest(c, id, revisionId);
                return await ProcurementRounds.Withdraw(c, revisionId, ProcurementRounds.Norm, input);
            }));
    }

    internal static Content Read(NormDraft draft) => JsonSerializer.Deserialize<Content>(draft.Content, Json)!;

    /// <summary>The draft with lines linked to codes that were approved after it was saved. The links are stored by the next save or by submission.</summary>
    internal static async Task<Content> ReadLinked(ProcurementDbContext db, NormDraft draft, CancellationToken ct)
    {
        var content = Read(draft);
        return content with { Lines = (await Link(db, draft.ProjectId, content.Lines, ct)).Lines };
    }

    internal static void Write(ProcurementCommandContext c, NormDraft draft, Content content)
    {
        draft.Content = JsonSerializer.Serialize(content, Json);
        draft.UpdatedBy = c.UserId;
        draft.UpdatedAt = c.Now;
    }

    internal static async Task<NormDraft> Current(ProcurementCommandContext c, Guid projectId) =>
        await c.Db.Set<NormDraft>().SingleOrDefaultAsync(row => row.ProjectId == projectId, c.Ct)
            ?? throw new ProcurementCommandFault(404, "norm_draft_missing");

    private static Task<NormRevision?> LatestRevision(ProcurementDbContext db, Guid projectId, CancellationToken ct) =>
        db.Set<NormRevision>().Where(row => row.ProjectId == projectId).OrderByDescending(row => row.Revision).FirstOrDefaultAsync(ct);

    internal static async Task<NormDraft> Open(ProcurementCommandContext c, Guid projectId)
    {
        var latest = await LatestRevision(c.Db, projectId, c.Ct);
        if (latest is not null) RequireEditable(await ProcurementNormAdjustments.RevisionStatus(c, latest.Id));
        var content = latest is null ? new Content([], []) : await Source(c, latest);
        var draft = new NormDraft { Id = Guid.NewGuid(), ProjectId = projectId, BaseRevisionId = latest?.Id, SourceNumber = latest?.SourceNumber,
            Content = JsonSerializer.Serialize(content, Json), UpdatedBy = c.UserId, UpdatedAt = c.Now };
        c.Db.Add(draft);
        return draft;
    }

    // A norm that waits for approval may be corrected: its signers keep the submitted content until the correction is submitted.
    // Price and supplement requests are decided first, because they change the same revision.
    private static void RequireEditable(ApprovalSummary status) =>
        Require(status.State != "pricing" && (status.State != "pending" || status.Round?.Workflow == ProcurementRounds.Norm), "norm_is_pending", 409);

    // A returned or withdrawn norm is corrected from its own content. A returned price or supplement request is not:
    // it never took effect, so editing continues from the approved revision before it.
    private static async Task<Content> Source(ProcurementCommandContext c, NormRevision latest)
    {
        var status = await ProcurementNormAdjustments.RevisionStatus(c, latest.Id);
        if (status.State != "approved" && status.Round?.Workflow is not (null or ProcurementRounds.Norm))
        {
            var effective = await ProcurementNormAdjustments.EffectiveForProposal(c, latest.ProjectId);
            return effective is null ? new([], []) : await Load(c.Db, effective.Id, c.Ct);
        }
        return await Load(c.Db, latest.Id, c.Ct);
    }

    // Takes changes that were approved meanwhile, unless the draft changed the same line itself.
    internal static Content Merge(Content before, Content latest, Content draft)
    {
        var old = before.Lines.ToDictionary(row => row.Key);
        var next = latest.Lines.ToDictionary(row => row.Key);
        var kept = draft.Lines.ToDictionary(row => row.Key);
        var groups = draft.Groups.Concat(latest.Groups.Where(row => before.Groups.All(item => item.Key != row.Key)
            && draft.Groups.All(item => item.Key != row.Key))).ToArray();
        var known = groups.Select(row => row.Key).ToHashSet();
        var lines = draft.Lines.Where(row => !(old.TryGetValue(row.Key, out var prior) && !next.ContainsKey(row.Key) && prior == row)).Select(row =>
        {
            if (!old.TryGetValue(row.Key, out var prior) || !next.TryGetValue(row.Key, out var current)) return row;
            if (prior == row) return current;
            return prior.Price == row.Price && prior.MaterialId == row.MaterialId ? row with { Price = current.Price, Pricer = current.Pricer } : row;
        }).Concat(latest.Lines.Where(row => !old.ContainsKey(row.Key) && !kept.ContainsKey(row.Key)))
            .Select(row => row.Group is Guid key && !known.Contains(key) ? row with { Group = null } : row).ToArray();
        return new(groups.Select(row => row.Parent is Guid parent && !known.Contains(parent) ? row with { Parent = null } : row).ToArray(), lines);
    }

    private static async Task<IResult> ReadDraft(Guid id, HttpContext http, ProcurementAccess access, ProcurementDbContext db,
        Intech.BuildingBlocks.FoundationDbContext core, CancellationToken ct)
    {
        if (!(await access.ProjectIds(http.User, ProcurementAction.NormWrite, ct)).Contains(id)) return Results.NotFound();
        var draft = await db.Set<NormDraft>().SingleOrDefaultAsync(row => row.ProjectId == id, ct);
        if (draft is null) return Results.Ok(new { draft = (object?)null });
        var stored = Read(draft);
        var content = await ReadLinked(db, draft, ct);
        var linked = stored.Lines.Zip(content.Lines).Count(pair => pair.First.MaterialId != pair.Second.MaterialId);
        var (issues, library) = await Check(db, id, content, ct);
        var prices = (await access.ProjectIds(http.User, ProcurementAction.PriceRead, ct)).Contains(id);
        var pricing = prices && (await access.ProjectIds(http.User, ProcurementAction.NormPrice, ct)).Contains(id);
        if (!prices) content = HidePrices(content);
        var latest = await LatestRevision(db, id, ct);
        var effective = await ProcurementOperationalReports.EffectiveDashboardNorms(db, [id], ct);
        var rows = effective.Length == 0 ? [] : (await Load(db, effective[0], ct)).Lines;
        var used = Summarize(rows, await Commitments(db, id, ct)).Lines.Keys.ToArray();
        var round = latest is null ? null : (await ProcurementRounds.Current(db, latest.Id, ProcurementRounds.Norm, ct)).Round;
        var signers = round is null ? [] : await db.Set<ApprovalStep>().Where(row => row.RoundId == round.Id).OrderBy(row => row.Position).Select(row => row.AssigneeId).ToArrayAsync(ct);
        var pending = round is { ClosedAt: null, SubmittedAt: not null } ? latest!.Revision : (int?)null;
        var editor = await core.Users.Where(row => row.Id == draft.UpdatedBy).Select(row => row.DisplayName).SingleOrDefaultAsync(ct);
        return Results.Ok(new { draft = new { draft.Id, draft.Version, draft.BaseRevisionId, draft.SourceNumber, draft.ChangeReason, draft.UpdatedAt, editor,
            outdated = latest?.Id != draft.BaseRevisionId, effectiveRevisionId = effective.Length == 0 ? (Guid?)null : effective[0],
            canPrice = pricing, showPrice = prices, linked, library, used, pending, signers, content.Groups, content.Lines, issues } });
    }

    private static async Task<Content> Normalize(ProcurementCommandContext c, Guid id, NormDraft draft, SaveInput input)
    {
        Require(input.Groups is { Length: <= MaxGroups } && input.Lines is { Length: <= MaxLines }
            && input.Groups.All(row => row is not null && row.Key != Guid.Empty) && input.Lines.All(row => row is not null && row.Key != Guid.Empty)
            && input.Groups.Select(row => row.Key).Distinct().Count() == input.Groups.Length
            && input.Lines.Select(row => row.Key).Distinct().Count() == input.Lines.Length, "invalid_norm_lines");
        var parents = input.Groups!.ToDictionary(row => row.Key, row => row.Parent);
        foreach (var row in input.Groups!)
        {
            var depth = 1;
            for (var parent = row.Parent; parent is Guid key; parent = parents[key])
                Require(parents.ContainsKey(key) && ++depth <= MaxDepth, "invalid_norm_groups");
        }
        var groups = input.Groups!.Select(row => new Group(row.Key, row.Parent, OptionalText(row.Number, 40), Text(row.Name, 400), OptionalText(row.Note, 1200))).ToArray();

        var stored = Read(draft).Lines.ToDictionary(row => row.Key);
        var effective = await ProcurementNormAdjustments.EffectiveForProposal(c, id);
        var approved = effective is null ? [] : (await Load(c.Db, effective.Id, c.Ct)).Lines.ToDictionary(row => row.Key);
        var used = Summarize(approved.Values, await Commitments(c.Db, id, c.Ct)).Lines;
        var catalog = await ProcurementNormCommands.Catalog(c, id, input.Lines!.Select(row => row.MaterialId).OfType<Guid>().ToArray());
        var canPrice = (await c.Access.ProjectIds(c.Actor, ProcurementAction.NormPrice, c.Ct)).Contains(id)
            && (await c.Access.ProjectIds(c.Actor, ProcurementAction.PriceRead, c.Ct)).Contains(id);
        var lines = input.Lines!.Select(row =>
        {
            Require(row.Group is null || parents.ContainsKey(row.Group.Value), "invalid_norm_groups");
            var prior = stored.GetValueOrDefault(row.Key) ?? approved.GetValueOrDefault(row.Key);
            var changed = prior?.MaterialId is not null && prior.MaterialId != row.MaterialId;
            // Once material has been proposed for a line, its code can only change through the controlled replacement, which keeps those documents.
            Require(!used.ContainsKey(row.Key) || !approved.TryGetValue(row.Key, out var charged) || charged.MaterialId == row.MaterialId, "norm_replace_required", 409);
            var item = row.MaterialId is Guid material ? catalog[material] : null;
            var price = canPrice ? Keep(row.Price, prior?.Price) : changed ? null : prior?.Price;
            Require(Valid(row.Quantity) && Valid(row.ContractQuantity), "invalid_quantity");
            Require(Valid(price), "invalid_amount");
            return new Line(row.Key, row.Group, row.MaterialId, item?.Code ?? (row.Code ?? "").Trim(), Unit(row.Unit, item), Keep(row.Quantity, prior?.Quantity))
            {
                Number = OptionalText(row.Number, 40), Description = OptionalText(row.Description, 2000), Specification = OptionalText(row.Specification, 400),
                Brand = OptionalText(row.Brand, 160), Origin = OptionalText(row.Origin, 160), Category = OptionalText(row.Category, 160),
                ContractQuantity = Keep(row.ContractQuantity, prior?.ContractQuantity), ContractText = OptionalText(row.ContractText, 160), QuantityText = OptionalText(row.QuantityText, 160),
                Price = price, Pricer = price is null ? null : price == prior?.Price ? prior?.Pricer : c.UserId,
                Note = OptionalText(row.Note, 1200), SourceRow = prior?.SourceRow
            };
        }).ToArray();
        Require(lines.All(row => row.Code.Length <= 160), "invalid_text");
        lines = await Attach(c, id, lines);
        if (input.NewCodes is { Length: > 0 }) (lines, _) = await Create(c, id, lines, input.NewCodes);
        RecordChanges(c, id, stored.Values, approved, lines);
        return new(groups, lines);
    }

    // A code may be cleared in one save and linked again in a later one, so the approved line is the origin when the stored one has no link.
    private static void RecordChanges(ProcurementCommandContext c, Guid id, IEnumerable<Line> stored, Dictionary<Guid, Line> approved, Line[] lines)
    {
        var before = stored.ToDictionary(row => row.Key);
        foreach (var line in lines)
        {
            var prior = before.GetValueOrDefault(line.Key);
            if (prior?.MaterialId is null) prior = approved.GetValueOrDefault(line.Key);
            if (prior?.MaterialId is not null && line.MaterialId is Guid material && material != prior.MaterialId)
                Record(c, id, prior, material, line.Code, line.Unit, null, null);
        }
    }

    // A browser holds numbers as doubles. Stored digits beyond that precision survive when the value was not edited.
    private static decimal? Keep(decimal? value, decimal? prior) => value.HasValue && prior.HasValue && (double)value == (double)prior ? prior : value;

    private static bool Valid(decimal? value) => value is null || value is >= 0 and <= 99999999999999999999m && value == decimal.Round(value.Value, 16);

    // Keeps the wording of the source document when it names the catalog unit, otherwise the catalog unit wins.
    private static string? Unit(string? text, ProcurementNormCommands.CatalogItem? item)
    {
        var unit = OptionalText(text, 160);
        return item is null || unit is not null && (SameUnit(unit, item.Unit) || SameUnit(unit, item.UnitName)) ? unit : item.UnitName;
    }

    internal static string UnitKey(string? unit) => Spaces().Replace(unit ?? "", "").Normalize().Replace("²", "2").Replace("³", "3").ToUpperInvariant();
    internal static bool SameUnit(string? left, string? right) => UnitKey(left) == UnitKey(right);

    private static void Record(ProcurementCommandContext c, Guid project, Line prior, Guid material, string code, string? unit, string? reason, Guid? split) =>
        c.Db.Add(new NormLineChange { Id = Guid.NewGuid(), ProjectId = project, LineKey = prior.Key, SplitLineKey = split, OldMaterialId = prior.MaterialId,
            NewMaterialId = material, OldCode = prior.Code, NewCode = code, OldUnit = prior.Unit, NewUnit = unit, Reason = reason,
            RecordedBy = c.UserId, RecordedAt = c.Now });

    private static async Task<CommandOutcome> Replace(ProcurementCommandContext c, Guid id, Guid key, ReplaceInput input)
    {
        var draft = await Current(c, id);
        var version = c.Advance(draft, input.ExpectedVersion);
        var content = await ReadLinked(c.Db, draft, c.Ct);
        var index = Array.FindIndex(content.Lines, row => row.Key == key);
        Require(index >= 0, "resource_not_found", 404);
        var line = content.Lines[index];
        var reason = Text(input.Reason, 1200);
        var (target, item) = await Target(c, id, input);
        Require(line.MaterialId != target, "norm_replace_same_material");
        var next = line with { MaterialId = target, Code = item.Code, Unit = Unit(line.Unit, item), Price = null, Pricer = null,
            Description = input.KeepText ? line.Description : item.Name, Specification = input.KeepText ? line.Specification : null,
            Brand = input.KeepText ? line.Brand : null, Origin = input.KeepText ? line.Origin : null };

        var effective = await ProcurementNormAdjustments.EffectiveForProposal(c, id);
        var approved = effective is null ? [] : (await Load(c.Db, effective.Id, c.Ct)).Lines;
        var used = approved.Any(row => row.Key == key && row.MaterialId == line.MaterialId)
            ? Summarize(approved, await Commitments(c.Db, id, c.Ct)).Lines.GetValueOrDefault(key)?.Requested ?? 0 : 0;
        if (used == 0)
        {
            Record(c, id, line, target, item.Code, item.Unit, reason, null);
            content.Lines[index] = next;
            Write(c, draft, content);
            return new(key, draft.Id, version, "replaced", reason);
        }
        // Purchased quantity stays on the old code so issued documents keep their norm line. Only the rest moves to the new code.
        Require(input.Split, "norm_replace_requires_split", 409);
        Require(line.Quantity > used, "norm_replace_nothing_left", 409);
        var split = next with { Key = Guid.NewGuid(), Quantity = line.Quantity - used, QuantityText = null, ContractQuantity = null, ContractText = null, SourceRow = null };
        Record(c, id, line, target, item.Code, item.Unit, reason, split.Key);
        content.Lines[index] = line with { Quantity = used, QuantityText = null };
        Write(c, draft, content with { Lines = [.. content.Lines[..(index + 1)], split, .. content.Lines[(index + 1)..]] });
        return new(split.Key, draft.Id, version, "split", reason);
    }

    // The new code comes from the catalog of the project, or by code and unit from the company library.
    private static async Task<(Guid, ProcurementNormCommands.CatalogItem)> Target(ProcurementCommandContext c, Guid id, ReplaceInput input)
    {
        if (input.MaterialId is Guid known) return (known, (await ProcurementNormCommands.Catalog(c, id, [known]))[known]);
        var line = (await Attach(c, id, [new(Guid.NewGuid(), null, null, Text(input.Code, 160), Text(input.Unit, 160), null)]))[0];
        Require(line.MaterialId.HasValue, "material_outside_project");
        var added = c.Db.Set<Material>().Local.SingleOrDefault(row => row.Id == line.MaterialId);
        if (added is null) return (line.MaterialId!.Value, (await ProcurementNormCommands.Catalog(c, id, [line.MaterialId.Value]))[line.MaterialId.Value]);
        var unit = c.Db.Set<MaterialUnit>().Local.SingleOrDefault(row => row.Id == added.UnitId) ?? await c.Db.Set<MaterialUnit>().SingleAsync(row => row.Id == added.UnitId, c.Ct);
        return (added.Id, new(added.Code, added.Name, unit.Code, unit.Name));
    }

    /// <summary>Links lines to the catalog of the project and takes codes that only the company library has into that catalog.</summary>
    internal static async Task<Line[]> Attach(ProcurementCommandContext c, Guid id, Line[] lines) =>
        await ProcurementMaterialLibrary.Adopt(c, id, (await Link(c.Db, id, lines, c.Ct)).Lines);

    private static async Task<CommandOutcome> CreateCodes(ProcurementCommandContext c, Guid id, CreateCodesInput input)
    {
        var draft = await Current(c, id);
        Version(draft, input.ExpectedVersion);
        var content = Read(draft);
        var (lines, created) = await Create(c, id, await Attach(c, id, content.Lines), input.Keys);
        Require(created > 0, "norm_no_codes_to_create", 409);
        var effective = await ProcurementNormAdjustments.EffectiveForProposal(c, id);
        RecordChanges(c, id, content.Lines, effective is null ? [] : (await Load(c.Db, effective.Id, c.Ct)).Lines.ToDictionary(row => row.Key), lines);
        var version = c.Advance(draft, input.ExpectedVersion);
        Write(c, draft, content with { Lines = lines });
        return new(draft.Id, draft.BaseRevisionId, version, "created");
    }

    /// <summary>
    /// Adds one material for every code and unit that the chosen lines use and the catalog does not have, and links all lines with that code and unit.
    /// Whoever writes the norm decides on new codes, so no approval is needed. A unit that is not known yet is added with the code.
    /// </summary>
    private static async Task<(Line[] Lines, int Created)> Create(ProcurementCommandContext c, Guid id, Line[] lines, Guid[]? keys)
    {
        // Codes taken from the library a moment ago must be visible to the lookup below.
        await c.Db.SaveChangesAsync(c.Ct);
        var (linked, problems) = await Link(c.Db, id, lines, c.Ct);
        var chosen = keys?.ToHashSet();
        var units = await c.Db.Set<MaterialUnit>().OrderBy(row => row.Code).ToListAsync(c.Ct);
        var added = new Dictionary<(string, string), (Material Material, MaterialUnit Unit)>();
        foreach (var line in linked.Where(row => row.MaterialId is null && row.Unit is not null && problems.TryGetValue(row.Key, out var problem)
            && problem.Code != "ambiguous_material" && (chosen is null || chosen.Contains(row.Key))))
        {
            var key = (line.Code.ToUpperInvariant(), UnitKey(line.Unit));
            if (added.ContainsKey(key)) continue;
            var unit = FindUnit([.. units], line.Unit) ?? units.FirstOrDefault(row => SameUnit(row.Code, line.Unit) || SameUnit(row.Name, line.Unit));
            if (unit is null)
            {
                Require(line.Unit!.Length <= 80, "invalid_unit");
                unit = new MaterialUnit { Id = Guid.NewGuid(), Code = line.Unit, Name = line.Unit };
                units.Add(unit);
                c.Db.Add(unit);
            }
            var name = Spaces().Replace(line.Description ?? line.Code, " ").Trim();
            var material = new Material { Id = Guid.NewGuid(), Code = line.Code, UnitId = unit.Id, Name = name.Length > 400 ? name[..399] + "…" : name };
            c.Db.Add(material);
            c.Db.Add(new ProjectMaterial { ProjectId = id, MaterialId = material.Id });
            added.Add(key, (material, unit));
        }
        return (linked.Select(row => row.MaterialId is null && row.Unit is not null && added.TryGetValue((row.Code.ToUpperInvariant(), UnitKey(row.Unit)), out var item)
            ? row with { MaterialId = item.Material.Id, Code = item.Material.Code } : row).ToArray(), added.Count);
    }

    private static MaterialUnit? FindUnit(MaterialUnit[] units, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var exact = units.Where(row => row.Code == text).ToArray();
        if (exact.Length == 1) return exact[0];
        var same = units.Where(row => SameUnit(row.Code, text) || SameUnit(row.Name, text)).ToArray();
        return same.Length == 1 ? same[0] : null;
    }

    /// <summary>Links lines to catalog materials by code or alias and unit. Lines that do not match exactly one material stay unlinked.</summary>
    internal static async Task<(Line[] Lines, Dictionary<Guid, (string Code, string Units)> Problems)> Link(ProcurementDbContext db, Guid id, Line[] lines, CancellationToken ct)
    {
        var materials = await (from link in db.Set<ProjectMaterial>()
                               join material in db.Set<Material>() on link.MaterialId equals material.Id
                               join unit in db.Set<MaterialUnit>() on material.UnitId equals unit.Id
                               where link.ProjectId == id
                               select new { material.Id, material.Code, Unit = unit.Code, UnitName = unit.Name }).ToArrayAsync(ct);
        var byId = materials.ToDictionary(row => row.Id);
        var byCode = materials.ToLookup(row => row.Code, StringComparer.OrdinalIgnoreCase);
        var aliases = (await (from link in db.Set<ProjectMaterial>() join alias in db.Set<MaterialAlias>() on link.MaterialId equals alias.MaterialId
                              where link.ProjectId == id select new { alias.Code, alias.MaterialId }).ToArrayAsync(ct))
            .ToLookup(row => row.Code, row => row.MaterialId, StringComparer.OrdinalIgnoreCase);
        var problems = new Dictionary<Guid, (string, string)>();
        return (lines.Select(row =>
        {
            if (row.MaterialId.HasValue || row.Code.Length == 0) return row;
            var candidates = byCode[row.Code].ToArray();
            if (candidates.Length == 0) candidates = aliases[row.Code].Select(key => byId[key]).ToArray();
            if (row.Unit is null && candidates.Length == 1) return row with { MaterialId = candidates[0].Id, Code = candidates[0].Code, Unit = candidates[0].UnitName };
            var matching = candidates.Where(item => SameUnit(item.Unit, row.Unit) || SameUnit(item.UnitName, row.Unit)).ToArray();
            if (matching.Length == 1) return row with { MaterialId = matching[0].Id, Code = matching[0].Code };
            problems[row.Key] = (candidates.Length == 0 ? "unknown_material" : matching.Length == 0 ? "unit_mismatch" : "ambiguous_material",
                string.Join(", ", candidates.Select(item => item.UnitName).Distinct()));
            return row;
        }).ToArray(), problems);
    }

    /// <summary>Errors stop submission. Warnings only point out data that needs a look.</summary>
    internal static async Task<Issue[]> Issues(ProcurementDbContext db, Guid id, Content content, CancellationToken ct) => (await Check(db, id, content, ct)).Issues;

    /// <summary>Codes that wait for approval in this project.</summary>
    internal static async Task<HashSet<(string, Guid?)>> Waiting(ProcurementDbContext db, Guid id, CancellationToken ct) => (await db.Set<CodeRequestRevision>().Where(row => row.ProjectId == id && db.Set<ApprovalRound>().Any(round =>
                round.CodeRequestRevisionId == (row.BatchAnchorRevisionId ?? row.Id) && round.Workflow == ProcurementRounds.Catalog && round.ClosedAt == null))
            .Select(row => new { row.ProposedCode, row.UnitId }).ToArrayAsync(ct)).Select(row => (row.ProposedCode.ToUpperInvariant(), row.UnitId)).ToHashSet();

    /// <summary>The issues, and the lines whose code is taken from the company library by the next save.</summary>
    internal static async Task<(Issue[] Issues, Guid[] Library)> Check(ProcurementDbContext db, Guid id, Content content, CancellationToken ct)
    {
        var (lines, problems) = await Link(db, id, content.Lines, ct);
        var (library, otherUnits) = await ProcurementMaterialLibrary.Find(db, id, lines, ct);
        var units = await db.Set<MaterialUnit>().ToArrayAsync(ct);
        var waiting = await Waiting(db, id, ct);
        var issues = new List<Issue>();
        void Add(Line row, string code, string severity, string? value = null) => issues.Add(new(row.Key, row.SourceRow, code, severity, value));
        for (var i = 0; i < lines.Length; i++)
        {
            var row = content.Lines[i];
            if (row.Code.Length == 0) Add(row, "missing_code", "error");
            else if (library.ContainsKey(row.Key)) { }
            else if (lines[i].Unit is null) Add(row, "missing_unit", "error");
            else if (problems.TryGetValue(row.Key, out var problem))
            {
                var unit = FindUnit(units, row.Unit);
                if (unit is not null && problem.Code != "ambiguous_material" && waiting.Contains((row.Code.ToUpperInvariant(), unit.Id))) Add(row, "code_pending", "error", row.Unit);
                else if (problem.Code != "unknown_material") Add(row, problem.Code, "error", problem.Units);
                else if (otherUnits.TryGetValue(row.Key, out var known)) Add(row, "library_unit_mismatch", "error", known);
                else Add(row, unit is null ? "unknown_unit" : problem.Code, "error", row.Unit);
            }
            if (row.Quantity is null) Add(row, row.QuantityText is null ? "missing_quantity" : "text_quantity", "warning", row.QuantityText);
            if (row.ContractText is not null) Add(row, row.ContractQuantity is null ? "text_contract_quantity" : "contract_quantity_with_unit", "warning", row.ContractText);
        }
        foreach (var rows in content.Lines.Where(row => row.Code.Length > 0).GroupBy(row => row.Code, StringComparer.OrdinalIgnoreCase).Where(rows => rows.Skip(1).Any()))
        {
            Conflict("code_unit_conflict", row => UnitKey(row.Unit));
            Conflict("code_specification_conflict", row => TextKey(row.Specification));
            Conflict("code_name_conflict", row => TextKey(row.Description));
            void Conflict(string code, Func<Line, string> value)
            {
                if (rows.Select(value).Where(text => text.Length > 0).Distinct().Skip(1).Any())
                    foreach (var row in rows) Add(row, code, "warning", row.Code);
            }
        }
        return (issues.ToArray(), [.. library.Keys]);
    }

    internal static string TextKey(string? text) => Spaces().Replace(text ?? "", "").Normalize().ToUpperInvariant();

    private static async Task<CommandOutcome> Submit(ProcurementCommandContext c, Guid id, SubmitInput input)
    {
        var draft = await Current(c, id);
        Version(draft, input.ExpectedVersion);
        var latest = await LatestRevision(c.Db, id, c.Ct);
        var status = latest is null ? null : await ProcurementNormAdjustments.RevisionStatus(c, latest.Id);
        if (status is not null) RequireEditable(status);
        Require(latest?.Id == draft.BaseRevisionId, "norm_draft_outdated", 409);
        var content = Read(draft);
        var effective = await ProcurementNormAdjustments.EffectiveForProposal(c, id);
        var attached = await Attach(c, id, content.Lines);
        RecordChanges(c, id, content.Lines, effective is null ? [] : (await Load(c.Db, effective.Id, c.Ct)).Lines.ToDictionary(row => row.Key), attached);
        content = content with { Lines = attached };
        // The checks below read the catalog, so codes taken from the library are stored first.
        await c.Db.SaveChangesAsync(c.Ct);
        Require(content.Lines.Length > 0, "invalid_norm_lines");
        Require((await Issues(c.Db, id, content, c.Ct)).All(row => row.Severity != "error"), "norm_draft_has_errors", 409);
        await RequireAdjustable(c, id, content.Lines);
        Require(effective is null || draft.ChangeReason is not null, "norm_change_reason_required");
        Require(input.Signers is { Length: 1 or 2 }, "invalid_signers");
        await ProcurementRounds.RequireSigners(c, id, input.Signers,
            Enumerable.Repeat(ProcurementAction.NormApprove, input.Signers!.Length).ToArray(), false);

        var revision = new NormRevision { Id = Guid.NewGuid(), ProjectId = id, PreviousRevisionId = latest?.Id, Revision = (latest?.Revision ?? 0) + 1,
            SourceNumber = draft.SourceNumber, ChangeReason = draft.ChangeReason, RecordedAt = c.Now, RecordedBy = c.UserId };
        c.Db.Add(revision);
        await WriteContent(c, revision, content);
        c.Db.Remove(draft);
        // The corrected version replaces the one that was waiting, and every signer decides on the new content.
        if (status is { State: "pending", Round: { } waiting })
        {
            c.Advance(waiting, waiting.Version);
            waiting.ClosedAt = c.Now;
        }
        var round = ProcurementRounds.Start(c, ProcurementRounds.Norm, revision.Id, input.Signers, [id]);
        return new(round.Id, revision.Id, 0, "pending", draft.ChangeReason);
    }

    internal static async Task WriteContent(ProcurementCommandContext c, NormRevision revision, Content content)
    {
        var amounts = await c.Db.Set<NormLine>().Where(row => row.RevisionId == revision.PreviousRevisionId && row.AmountSnapshot != null)
            .ToDictionaryAsync(row => row.LineKey, c.Ct);
        for (var i = 0; i < content.Groups.Length; i++)
        {
            var row = content.Groups[i];
            c.Db.Add(new NormGroup { RevisionId = revision.Id, GroupKey = row.Key, ParentKey = row.Parent, Position = i, Number = row.Number, Name = row.Name, Note = row.Note });
        }
        for (var i = 0; i < content.Lines.Length; i++)
        {
            var row = content.Lines[i];
            var amount = amounts.TryGetValue(row.Key, out var prior) && prior.Quantity == row.Quantity && prior.ReferencePrice == row.Price ? prior.AmountSnapshot : null;
            c.Db.Add(new NormLine { Id = Guid.NewGuid(), RevisionId = revision.Id, LineKey = row.Key, GroupKey = row.Group, Position = i, MaterialId = row.MaterialId,
                MaterialCode = row.Code, Number = row.Number, DescriptionSnapshot = row.Description, Specification = row.Specification, Brand = row.Brand,
                Origin = row.Origin, Category = row.Category, UnitSnapshot = row.Unit, ContractQuantity = row.ContractQuantity, ContractQuantityText = row.ContractText,
                Quantity = row.Quantity, QuantityText = row.QuantityText, ReferencePrice = row.Price, AmountSnapshot = amount, PricingActorId = row.Pricer,
                Note = row.Note, SourceRow = row.SourceRow });
        }
    }

    /// <summary>A new revision may not remove or recode a norm line that live proposals are charged to.</summary>
    internal static async Task RequireAdjustable(ProcurementCommandContext c, Guid id, IReadOnlyCollection<Line> next)
    {
        var effective = await ProcurementNormAdjustments.EffectiveForProposal(c, id);
        if (effective is null) return;
        var lines = (await Load(c.Db, effective.Id, c.Ct)).Lines;
        var usage = Summarize(lines, await Commitments(c.Db, id, c.Ct));
        var byKey = next.ToDictionary(row => row.Key);
        Require(lines.Where(row => usage.Lines.ContainsKey(row.Key)).All(row => byKey.TryGetValue(row.Key, out var kept) && kept.MaterialId == row.MaterialId),
            "norm_line_in_use", 409);
        var materials = next.Select(row => row.MaterialId).ToHashSet();
        Require(lines.Where(row => row.MaterialId is Guid material && usage.Unallocated.ContainsKey(material)).All(row => materials.Contains(row.MaterialId)),
            "norm_line_in_use", 409);
    }

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)] private static partial Regex Spaces();

    private sealed record OpenInput;
    private sealed record VersionInput(long ExpectedVersion);
    private sealed record SaveInput(long ExpectedVersion, string? SourceNumber, string? ChangeReason, Group[] Groups, Line[] Lines, Guid[]? NewCodes = null);
    private sealed record ReplaceInput(long ExpectedVersion, Guid? MaterialId, string Reason, bool Split = false, bool KeepText = false, string? Code = null, string? Unit = null);
    private sealed record CreateCodesInput(long ExpectedVersion, Guid[]? Keys = null);
    private sealed record SubmitInput(long ExpectedVersion, Guid[] Signers);
}
