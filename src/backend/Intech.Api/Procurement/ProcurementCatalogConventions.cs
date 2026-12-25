using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Procurement.ProcurementCommandContext;

namespace Intech.Api.Procurement;

internal static partial class ProcurementCatalogConventions
{
    private const string PolicyKey = "catalog.code-conventions";

    internal static void MapCatalogConventions(this RouteGroupBuilder group)
    {
        group.MapGet("/projects/{id:guid}/archive-dependencies", async (Guid id, HttpContext http, ProcurementAccess access,
            ProcurementDbContext db, CancellationToken ct) =>
        {
            if (!(await access.ProjectIds(http.User, ProcurementAction.ProjectConfigure, ct)).Contains(id)) return Results.NotFound();
            await using var snapshot = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
            return Results.Ok(await Dependencies(db, id, ct));
        });
        group.MapPut("/projects/{id:guid}/archive", (Guid id, ProjectArchive input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "project.archive", id, input, c => c.ProjectPermission(id, ProcurementAction.ProjectConfigure), async c =>
            {
                var project = await c.Db.Set<Project>().SingleAsync(row => row.Id == id, c.Ct);
                Version(project, input.ExpectedVersion);
                Require(input.Confirm && (await Dependencies(c.Db, id, c.Ct)).Values.All(count => count == 0), "project_has_dependencies", 409);
                var version = c.Advance(project, input.ExpectedVersion);
                project.ArchivedAt = c.Now;
                return new(id, Version: version, State: "archived");
            }));

        group.MapGet("/projects/{id:guid}/configuration/code-conventions", async (Guid id, HttpContext http,
            ProcurementAccess access, ProcurementDbContext db, CancellationToken ct) =>
        {
            if (!(await access.ProjectIds(http.User, ProcurementAction.CatalogRead, ct)).Contains(id)
                && !(await access.ProjectIds(http.User, ProcurementAction.CatalogRequest, ct)).Contains(id)
                && !(await access.ProjectIds(http.User, ProcurementAction.BusinessConfigWrite, ct)).Contains(id)) return Results.NotFound();
            var version = await Current(db, id, ct);
            return version is null ? Results.NotFound() : Results.Ok(new { version.Revision, settings = Deserialize(version) });
        });
        group.MapPost("/projects/{id:guid}/configuration/code-conventions", (Guid id, PolicyInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "catalog.conventions", id, input, c => c.ProjectPermission(id, ProcurementAction.BusinessConfigWrite), async c =>
            {
                var policy = ValidatePolicy(input.Settings);
                var prior = await Current(c.Db, id, c.Ct);
                var version = prior?.Revision ?? 0;
                Require(version == input.ExpectedRevision, "stale_version", 412);
                var record = new BusinessPolicy { Id = Guid.NewGuid(), ProjectId = id, Key = PolicyKey, Revision = version + 1,
                    Settings = JsonSerializer.Serialize(policy), RecordedAt = c.Now };
                c.Db.Add(record);
                return new(record.Id, Version: record.Revision);
            }));
        group.MapGet("/projects/{id:guid}/configuration/code-conventions/history", async (Guid id, HttpContext http,
            ProcurementAccess access, ProcurementDbContext db, CancellationToken ct) =>
        {
            if (!(await access.ProjectIds(http.User, ProcurementAction.BusinessConfigWrite, ct)).Contains(id)) return Results.NotFound();
            return Results.Ok(await db.Set<BusinessPolicy>().Where(row => row.ProjectId == id && row.Key == PolicyKey)
                .OrderByDescending(row => row.Revision).Take(100).Select(row => new { row.Revision, row.RecordedAt }).ToArrayAsync(ct));
        });
        group.MapPost("/projects/{id:guid}/configuration/code-conventions/restore", (Guid id, RestoreInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "catalog.conventions_restore", id, input, c => c.ProjectPermission(id, ProcurementAction.BusinessConfigWrite), async c =>
            {
                var current = await Current(c.Db, id, c.Ct);
                Require(current is not null && current.Revision == input.ExpectedRevision, "stale_version", 412);
                Require(input.Confirm && input.Revision > 0 && input.Revision < current!.Revision, "invalid_catalog_restore");
                var source = await c.Db.Set<BusinessPolicy>().SingleOrDefaultAsync(row => row.ProjectId == id && row.Key == PolicyKey
                    && row.Revision == input.Revision, c.Ct) ?? throw new ProcurementCommandFault(404, "resource_not_found");
                var restored = new BusinessPolicy { Id = Guid.NewGuid(), ProjectId = id, Key = PolicyKey, Revision = current!.Revision + 1,
                    Settings = JsonSerializer.Serialize(ValidatePolicy(Deserialize(source))), RecordedAt = c.Now };
                c.Db.Add(restored);
                return new(restored.Id, Version: restored.Revision);
            }));
        group.MapPost("/projects/{id:guid}/code-requests/preview", async (Guid id, PreviewInput input, HttpContext http,
            ProcurementAccess access, ProcurementDbContext db, CancellationToken ct) =>
        {
            if (!(await access.ProjectIds(http.User, ProcurementAction.CatalogRequest, ct)).Contains(id)) return Results.NotFound();
            if (input.Lines is not { Length: > 0 and <= 50 } || input.Lines.Any(row => row is null)) return Results.BadRequest();
            var version = await Current(db, id, ct);
            if (version is null || version.Revision != input.PolicyRevision) return Results.StatusCode(412);
            return Results.Ok(await Resolve(db, id, Deserialize(version), input.Lines, ct));
        });
        group.MapPost("/projects/{id:guid}/code-requests/batch", (Guid id, BatchInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "catalog.request_batch", id, input, c => c.ProjectPermission(id, ProcurementAction.CatalogRequest), c =>
                Create(c, id, input.PolicyRevision, input.Lines, input.Signers)));
    }

    private static async Task<Dictionary<string, int>> Dependencies(ProcurementDbContext db, Guid id, CancellationToken ct) => new()
    {
        ["norms"] = await db.Set<NormRevision>().CountAsync(row => row.ProjectId == id, ct),
        ["proposals"] = await db.Set<Proposal>().CountAsync(row => row.ProjectId == id, ct),
        ["moves"] = await db.Set<StockMovement>().CountAsync(row => row.ProjectId == id, ct),
        ["warehouses"] = await db.Set<Warehouse>().CountAsync(row => row.ProjectId == id, ct),
        ["materials"] = await db.Set<ProjectMaterial>().CountAsync(row => row.ProjectId == id, ct),
        ["suppliers"] = await db.Set<ProjectSupplier>().CountAsync(row => row.ProjectId == id, ct),
        ["requests"] = await db.Set<CodeRequestRevision>().CountAsync(row => row.ProjectId == id, ct),
        ["inspections"] = await db.Set<Inspection>().CountAsync(row => row.ProjectId == id, ct),
        ["stocktakes"] = await db.Set<Stocktake>().CountAsync(row => row.ProjectId == id, ct),
        ["documents"] = await db.Set<ProcurementDocument>().CountAsync(row => row.ProjectId == id, ct),
        ["policies"] = await db.Set<BusinessPolicy>().CountAsync(row => row.ProjectId == id, ct)
    };

    private sealed record ProjectArchive(long ExpectedVersion, bool Confirm);

    internal static async Task<CommandOutcome> Create(ProcurementCommandContext c, Guid id, int policyRevision, CodeParts[] lines, Guid[] signers)
    {
        Require(lines is { Length: > 0 and <= 500 } && lines.All(row => row is not null), "invalid_code_batch");
        Require(signers is { Length: 1 or 2 }, "invalid_signers");
        await ProcurementRounds.RequireSigners(c, id, signers,
            Enumerable.Repeat(ProcurementAction.CatalogApprove, signers.Length).ToArray(), false);
        var version = await Current(c.Db, id, c.Ct);
        Require(version is not null && version.Revision == policyRevision, "catalog_policy_changed", 412);
        var candidates = await Resolve(c.Db, id, Deserialize(version!), lines!, c.Ct);
        Require(candidates.All(row => row.Error is null), "invalid_code_batch");
        var anchor = Guid.NewGuid();
        for (var i = 0; i < candidates.Length; i++)
        {
            var row = candidates[i];
            // The batch uses a single approval round, anchored to its first immutable revision.
            c.Db.Add(new CodeRequestRevision { Id = i == 0 ? anchor : Guid.NewGuid(), BatchAnchorRevisionId = i == 0 ? null : anchor,
                RequestId = Guid.NewGuid(), ProjectId = id, Revision = 1, UnitId = row.UnitId, ProposedCode = row.Code!, Description = row.Name!,
                RecordedBy = c.UserId, RecordedAt = c.Now });
        }
        var round = ProcurementRounds.Start(c, ProcurementRounds.Catalog, anchor, signers, [id]);
        return new(round.Id, anchor, round.Version, "pending");
    }

    internal static Task<BusinessPolicy?> Current(ProcurementDbContext db, Guid project, CancellationToken ct) =>
        db.Set<BusinessPolicy>().Where(row => row.ProjectId == project && row.Key == PolicyKey)
            .OrderByDescending(row => row.Revision).FirstOrDefaultAsync(ct);

    internal static PolicyData Deserialize(BusinessPolicy policy) => JsonSerializer.Deserialize<PolicyData>(policy.Settings)!
        ?? throw new ProcurementCommandFault(409, "catalog_policy_invalid");

    private static PolicyData ValidatePolicy(PolicyData data)
    {
        Require(data is not null && data.Pairs is { Length: > 0 and <= 1000 } && data.Pairs.All(row => row is not null)
            && data.Brands is { Length: <= 500 } && data.Origins is { Length: > 0 and <= 500 }, "invalid_catalog_policy");
        var pairs = data!.Pairs.Select(pair => new CodePair(Segment(pair.Category), Segment(pair.Type))).ToArray();
        var brands = data.Brands.Select(Segment).ToArray();
        var origins = data.Origins.Select(Segment).ToArray();
        Require(pairs.Distinct().Count() == pairs.Length && brands.Distinct().Count() == brands.Length
            && origins.Distinct().Count() == origins.Length, "duplicate_policy_value");
        return new PolicyData(pairs, brands, origins);
    }

    private static string Segment(string? value)
    {
        var segment = Text(value, 32).ToUpperInvariant();
        Require(AllowedSegment().IsMatch(segment), "invalid_code_segment");
        return segment;
    }

    internal static async Task<CodeCandidate[]> Resolve(ProcurementDbContext db, Guid id, PolicyData policy, CodeParts[] lines, CancellationToken ct)
    {
        var units = await db.Set<MaterialUnit>().Select(row => new { row.Id, row.Code, row.Name }).ToArrayAsync(ct);
        var existing = await (from link in db.Set<ProjectMaterial>() join material in db.Set<Material>() on link.MaterialId equals material.Id
                              where link.ProjectId == id select material.Code).ToArrayAsync(ct);
        var aliases = await (from link in db.Set<ProjectMaterial>() join alias in db.Set<MaterialAlias>() on link.MaterialId equals alias.MaterialId
                             where link.ProjectId == id select alias.Code).ToArrayAsync(ct);
        var pending = await (from request in db.Set<CodeRequestRevision>()
                             join approval in db.Set<ApprovalRound>() on request.BatchAnchorRevisionId ?? request.Id equals approval.CodeRequestRevisionId
                             where request.ProjectId == id && approval.Workflow == ProcurementRounds.Catalog && approval.ClosedAt == null
                             select request.ProposedCode).ToArrayAsync(ct);
        var reserved = existing.Concat(aliases).Concat(pending).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var structures = reserved.Select(StructuralKey).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = new List<CodeCandidate>();
        foreach (var raw in lines)
        {
            var p = (raw.Category ?? "").Trim().ToUpperInvariant();
            var q = (raw.Type ?? "").Trim().ToUpperInvariant();
            var r = NormalizeSpec(raw.Specification ?? "");
            var s = (raw.Brand ?? "").Trim().ToUpperInvariant();
            var t = (raw.Origin ?? "").Trim().ToUpperInvariant();
            var name = (raw.Name ?? "").Trim();
            var unit = (raw.Unit ?? "").Trim();
            var code = string.Join('_', new[] { p, q, r, s, t }.Where(value => value.Length > 0));
            var matching = units.Where(item => item.Code.Equals(unit, StringComparison.OrdinalIgnoreCase) || item.Name.Equals(unit, StringComparison.OrdinalIgnoreCase)).ToArray();
            var key = StructuralKey(code);
            var error = !policy.Pairs.Contains(new CodePair(p, q)) || r.Length == 0 || !AllowedSpec().IsMatch(r)
                || s.Length > 0 && !policy.Brands.Contains(s) || !policy.Origins.Contains(t) || name.Length is 0 or > 400 || code.Length > 160
                ? "invalid_code_parts" : matching.Length != 1 ? "unit_mismatch" : reserved.Contains(code) || key is not null && structures.Contains(key)
                ? "duplicate_material_structure" : null;
            if (error is null)
            {
                reserved.Add(code);
                if (key is not null) structures.Add(key);
            }
            result.Add(new CodeCandidate(code, name, matching.Length == 1 ? matching[0].Id : null, error));
        }
        return result.ToArray();
    }

    private static string? StructuralKey(string code)
    {
        var pieces = code.Split('_');
        return pieces.Length is 4 or 5 ? string.Join('|', pieces[0].ToUpperInvariant(), pieces[1].ToUpperInvariant(),
            new string(NormalizeSpec(pieces[2]).Where(char.IsAsciiLetterOrDigit).ToArray()).ToUpperInvariant(),
            pieces.Length == 5 ? pieces[3].ToUpperInvariant() : "") : null;
    }

    private static string NormalizeSpec(string raw)
    {
        if (raw.Length > 160) return "";
        var text = Diameter().Replace(raw, "D").Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
        text = new string(text.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).ToUpperInvariant();
        text = Dimension().Replace(text, "x");
        text = Fraction().Replace(text, "c");
        return Separators().Replace(text, "-").Trim('-');
    }

    internal sealed record PolicyData(CodePair[] Pairs, string[] Brands, string[] Origins);
    internal sealed record CodePair(string Category, string Type);
    internal sealed record CodeParts(string? Category, string? Type, string? Specification, string? Brand, string? Origin, string? Unit, string? Name);
    internal sealed record CodeCandidate(string? Code, string? Name, Guid? UnitId, string? Error);
    private sealed record PolicyInput(int ExpectedRevision, PolicyData Settings);
    private sealed record RestoreInput(int ExpectedRevision, int Revision, bool Confirm);
    private sealed record BatchInput(int PolicyRevision, CodeParts[] Lines, Guid[] Signers);
    private sealed record PreviewInput(int PolicyRevision, CodeParts[] Lines);

    [GeneratedRegex(@"^[A-Z0-9.-]+$", RegexOptions.CultureInvariant)] private static partial Regex AllowedSegment();
    [GeneratedRegex(@"^[A-Za-z0-9\-x()/+#.]+$", RegexOptions.CultureInvariant)] private static partial Regex AllowedSpec();
    [GeneratedRegex(@"[ØøΦφ∅]\s*|\bphi\s*(?=\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Diameter();
    [GeneratedRegex(@"(?<=\d)\s*[X×*]\s*(?=\d)", RegexOptions.CultureInvariant)] private static partial Regex Dimension();
    [GeneratedRegex(@"(?<=\d)\s*[.,C]\s*(?=\d)", RegexOptions.CultureInvariant)] private static partial Regex Fraction();
    [GeneratedRegex(@"[\s_-]+", RegexOptions.CultureInvariant)] private static partial Regex Separators();
}
