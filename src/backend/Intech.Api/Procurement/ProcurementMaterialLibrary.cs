using System.Globalization;
using System.Text;
using System.Text.Json;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Procurement.ProcurementNormDrafts;
using static Intech.Api.Procurement.ProcurementNormStructure;

namespace Intech.Api.Procurement;

/// <summary>Company-wide material codes. A code found here may be used in a norm at once; it joins the catalog of the project when the norm is saved.</summary>
internal sealed class ProcurementMaterialLibrary
{
    private const int CodeLimit = 160;

    internal sealed record Item(string Code, string Name, string? Unit, string? Specification = null, string? Brand = null, string? Origin = null);
    internal sealed record Match(Item Item, string Unit, MaterialUnit? Known);
    private sealed record Entry(Guid? Id, Item Item, string Code, string Name, string Text);
    private sealed record Snapshot(long Revision, int Count, Entry[] Entries);

    private volatile Snapshot? snapshot;

    internal static void Map(RouteGroupBuilder group) => group.MapGet("/projects/{id:guid}/material-options", Search);

    private static async Task<IResult> Search(Guid id, string? search, int? offset, int? limit, HttpContext http, ProcurementAccess access,
        ProcurementMaterialLibrary library, ProcurementDbContext db, CancellationToken ct)
    {
        if (search?.Length > 200) return Results.BadRequest();
        if (!(await access.ProjectIds(http.User, ProcurementAction.NormWrite, ct)).Contains(id)) return Results.NotFound();
        var own = await Own(db, id, ct);
        var taken = own.Select(row => Key(row.Item)).ToHashSet();
        var codes = own.Select(row => row.Code).ToHashSet();
        var shared = (await library.Load(db, ct)).Concat(await Company(db, id, null, ct)).Where(row =>
            row.Item.Unit is null ? !codes.Contains(row.Code) : taken.Add(Key(row.Item)));
        var (rows, approximate) = Rank(own.Concat(shared), search);
        return Results.Ok(new { count = rows.Length, approximate, items = rows.Skip(Math.Max(0, offset ?? 0)).Take(Math.Clamp(limit ?? 25, 1, 100))
            .Select(row => new { row.Id, row.Item.Code, row.Item.Name, row.Item.Unit, row.Item.Specification, row.Item.Brand, row.Item.Origin }) });
    }

    /// <summary>Every word must occur, in any order and without regard to accents. When nothing has them all, the closest entries are offered.</summary>
    private static (Entry[] Rows, bool Approximate) Rank(IEnumerable<Entry> source, string? search)
    {
        var phrase = string.Join(' ', Fold(search).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var entries = source.ToArray();
        if (phrase.Length == 0) return (entries.OrderBy(row => row.Id is null).ThenBy(row => row.Code, StringComparer.Ordinal).ToArray(), false);
        var words = phrase.Split(' ');
        var found = entries.Where(row => words.All(word => row.Text.Contains(word, StringComparison.Ordinal))).Select(row => (Row: row, Score: Score(row))).ToArray();
        var approximate = false;
        if (found.Length == 0)
        {
            var parts = Parts(phrase).Distinct().ToArray();
            var total = parts.Sum(part => part.Length);
            if (parts.Length > 1)
            {
                approximate = true;
                found = entries.Select(row => (Row: row, Same: Parts(row.Text).Distinct().Intersect(parts).ToArray()))
                    .Where(row => row.Same.Length * 2 >= parts.Length).Select(row => (row.Row, total - row.Same.Sum(part => part.Length))).ToArray();
            }
        }
        return (found.OrderBy(row => row.Score).ThenBy(row => row.Row.Id is null).ThenBy(row => row.Row.Name.Length)
            .ThenBy(row => row.Row.Code, StringComparer.Ordinal).Select(row => row.Row).Take(approximate ? 50 : int.MaxValue).ToArray(), approximate);

        int Score(Entry row)
        {
            var code = Fold(row.Item.Code);
            if (code == phrase) return 0;
            if (code.StartsWith(phrase, StringComparison.Ordinal)) return 1;
            if (row.Name.StartsWith(phrase, StringComparison.Ordinal)) return 2;
            if (row.Name.Contains(phrase, StringComparison.Ordinal) || code.Contains(phrase, StringComparison.Ordinal)) return 3;
            var parts = Parts(row.Text);
            return words.All(word => parts.Any(part => part.StartsWith(word, StringComparison.Ordinal))) ? 4 : 5;
        }
    }

    private static string[] Parts(string text)
    {
        var separated = new StringBuilder(text.Length);
        foreach (var letter in text) separated.Append(char.IsLetterOrDigit(letter) ? letter : ' ');
        return separated.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    internal static string Fold(string? text)
    {
        var plain = new StringBuilder();
        foreach (var letter in (text ?? "").Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(letter) != UnicodeCategory.NonSpacingMark)
                plain.Append(letter is 'đ' or 'Đ' ? 'd' : char.ToLowerInvariant(letter));
        return plain.ToString();
    }

    private static (string, string) Key(Item item) => (item.Code.ToUpperInvariant(), UnitKey(item.Unit));

    private static Entry ToEntry(Guid? id, Item item, string? more = null) => new(id, item, item.Code.ToUpperInvariant(), Fold(item.Name),
        Fold(string.Join(' ', item.Code, item.Name, item.Specification, item.Brand, item.Origin, more)));

    // The imported library only changes with a new import, so its search text is prepared once.
    private async Task<Entry[]> Load(ProcurementDbContext db, CancellationToken ct)
    {
        var rows = db.Set<LegacyMaterialCatalogRow>();
        var revision = await rows.MaxAsync(row => (long?)row.SourceRevision, ct);
        if (revision is null) return [];
        var count = await rows.CountAsync(row => row.SourceRevision == revision, ct);
        if (snapshot is { } current && current.Revision == revision && current.Count == count) return current.Entries;
        var entries = (await rows.AsNoTracking().Where(row => row.SourceRevision == revision && row.Code.Length <= CodeLimit).OrderBy(row => row.Ordinal).ToArrayAsync(ct))
            .Select(ToItem).DistinctBy(Key).Select(item => ToEntry(null, item)).ToArray();
        snapshot = new(revision.Value, count, entries);
        return entries;
    }

    private static Item ToItem(LegacyMaterialCatalogRow row)
    {
        using var source = JsonDocument.Parse(row.SourceRow);
        var cells = source.RootElement;
        string? Cell(int index) => cells.ValueKind == JsonValueKind.Array && cells.GetArrayLength() == 8 ? Clean(cells[index].ToString()) : null;
        return new(row.Code.Trim(), Clean(row.Name) ?? row.Code.Trim(), Clean(row.Unit) is { Length: <= 80 } unit ? unit : null, Cell(3), Cell(4), Cell(5));
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static async Task<Entry[]> Own(ProcurementDbContext db, Guid id, CancellationToken ct)
    {
        var materials = await (from link in db.Set<ProjectMaterial>()
                               join material in db.Set<Material>() on link.MaterialId equals material.Id
                               join unit in db.Set<MaterialUnit>() on material.UnitId equals unit.Id
                               where link.ProjectId == id
                               select new { material.Id, material.Code, material.Name, Unit = unit.Name }).ToArrayAsync(ct);
        var aliases = (await (from link in db.Set<ProjectMaterial>() join alias in db.Set<MaterialAlias>() on link.MaterialId equals alias.MaterialId
                              where link.ProjectId == id select new { alias.MaterialId, alias.Code }).ToArrayAsync(ct)).ToLookup(row => row.MaterialId, row => row.Code);
        // The catalog has no columns for specification, brand and origin, so those are looked up on the norm lines of the project.
        var details = (await (from line in db.Set<NormLine>() join norm in db.Set<NormRevision>() on line.RevisionId equals norm.Id
                              where norm.ProjectId == id && line.MaterialId != null && (line.Specification != null || line.Brand != null || line.Origin != null)
                              select new { line.MaterialId, line.Specification, line.Brand, line.Origin }).Distinct().ToArrayAsync(ct)).ToLookup(row => row.MaterialId!.Value);
        return materials.Select(row => ToEntry(row.Id, new(row.Code, row.Name, row.Unit), string.Join(' ', aliases[row.Id].Concat(details[row.Id]
            .SelectMany(item => new[] { item.Specification, item.Brand, item.Origin }).OfType<string>())))).ToArray();
    }

    // Codes approved for another project of the same company are company codes as well.
    private static async Task<Entry[]> Company(ProcurementDbContext db, Guid id, string[]? codes, CancellationToken ct) =>
        (await (from link in db.Set<ProjectMaterial>()
                join project in db.Set<Project>() on link.ProjectId equals project.Id
                join material in db.Set<Material>() on link.MaterialId equals material.Id
                join unit in db.Set<MaterialUnit>() on material.UnitId equals unit.Id
                where link.ProjectId != id && project.ArchivedAt == null && project.CompanyId == db.Set<Project>().Where(row => row.Id == id).Select(row => row.CompanyId).First()
                    && (codes == null || codes.Contains(material.Code.ToUpper()))
                orderby material.Code, material.Id
                select new { material.Code, material.Name, Unit = unit.Name }).ToArrayAsync(ct))
            .Select(row => new Item(row.Code, row.Name, row.Unit)).DistinctBy(Key).Select(item => ToEntry(null, item)).ToArray();

    /// <summary>Finds library entries for lines without a catalog link. Lines whose code is known under other units only are listed with those units.</summary>
    internal static async Task<(Dictionary<Guid, Match> Found, Dictionary<Guid, string> Units)> Find(ProcurementDbContext db, Guid id, IEnumerable<Line> lines, CancellationToken ct)
    {
        var open = lines.Where(row => row.MaterialId is null && row.Code.Length > 0).ToArray();
        var found = new Dictionary<Guid, Match>();
        var others = new Dictionary<Guid, string>();
        if (open.Length == 0) return (found, others);
        var codes = open.Select(row => row.Code.ToUpperInvariant()).Distinct().ToArray();
        var rows = db.Set<LegacyMaterialCatalogRow>();
        var items = (await rows.AsNoTracking().Where(row => row.SourceRevision == rows.Max(item => item.SourceRevision) && codes.Contains(row.NormalizedCode)).OrderBy(row => row.Ordinal).ToArrayAsync(ct))
            .Select(ToItem).Concat((await Company(db, id, codes, ct)).Select(row => row.Item)).ToLookup(row => row.Code.ToUpperInvariant());
        if (items.Count == 0) return (found, others);
        var units = await db.Set<MaterialUnit>().OrderBy(row => row.Code).ToArrayAsync(ct);
        var waiting = await Waiting(db, id, ct);
        string[]? spelled = null;
        foreach (var row in open)
        {
            var same = items[row.Code.ToUpperInvariant()].ToArray();
            if (same.Length == 0) continue;
            var named = same.Where(item => item.Unit is not null).DistinctBy(item => UnitKey(item.Unit)).ToArray();
            var item = row.Unit is null ? named.Length == 1 ? named[0] : null : named.FirstOrDefault(entry => SameUnit(entry.Unit, row.Unit)) ?? same.FirstOrDefault(entry => entry.Unit is null);
            if (item is null)
            {
                if (row.Unit is not null) others[row.Key] = string.Join(", ", named.Select(entry => entry.Unit));
                continue;
            }
            var unit = item.Unit ?? row.Unit!;
            var known = units.FirstOrDefault(entry => entry.Code == unit) ?? units.FirstOrDefault(entry => SameUnit(entry.Name, unit) || SameUnit(entry.Code, unit));
            if (known is null && item.Unit is null)
            {
                // The entry states no unit. The unit of the line is accepted when the library uses it elsewhere.
                spelled ??= await rows.Where(entry => entry.Unit != null).Select(entry => entry.Unit!).Distinct().ToArrayAsync(ct);
                if (!spelled.Any(entry => SameUnit(entry, unit))) continue;
            }
            // A request that is already being decided stays with its approver.
            if (known is not null && waiting.Contains((row.Code.ToUpperInvariant(), known.Id))) continue;
            found[row.Key] = new(item, unit, known);
        }
        return (found, others);
    }

    /// <summary>Puts the library codes used by these lines into the catalog of the project and links the lines. The caller stores the result.</summary>
    internal static async Task<Line[]> Adopt(ProcurementCommandContext c, Guid id, Line[] lines)
    {
        var (found, _) = await Find(c.Db, id, lines, c.Ct);
        if (found.Count == 0) return lines;
        var units = new Dictionary<string, MaterialUnit>();
        var materials = new Dictionary<(string, Guid), Material>();
        return lines.Select(row =>
        {
            if (!found.TryGetValue(row.Key, out var match)) return row;
            var unit = match.Known;
            if (unit is null && !units.TryGetValue(UnitKey(match.Unit), out unit))
            {
                unit = new MaterialUnit { Id = Guid.NewGuid(), Code = match.Unit, Name = match.Unit };
                units.Add(UnitKey(match.Unit), unit);
                c.Db.Add(unit);
            }
            var key = (match.Item.Code.ToUpperInvariant(), unit.Id);
            if (!materials.TryGetValue(key, out var material))
            {
                material = new Material { Id = Guid.NewGuid(), Code = match.Item.Code, UnitId = unit.Id,
                    Name = match.Item.Name.Length > 400 ? match.Item.Name[..399] + "…" : match.Item.Name };
                materials.Add(key, material);
                c.Db.Add(material);
                c.Db.Add(new ProjectMaterial { ProjectId = id, MaterialId = material.Id });
            }
            return row with { MaterialId = material.Id, Code = material.Code, Unit = row.Unit ?? unit.Name, Description = row.Description ?? match.Item.Name };
        }).ToArray();
    }
}
