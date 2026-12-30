using System.Text.Json;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using static Intech.DataMigration.ProcurementLegacyFormat;

namespace Intech.DataMigration;

public static class ProcurementLegacyImport
{
    private const string Dataset = "legacy-demo";
    private const string UatDataset = "legacy-procurement-uat";
    private const string UatNormRecoveryDataset = "legacy-procurement-uat-norm-recovery";
    private const string Source = "legacy-procurement-json";
    private static readonly string[] Companies = ["ISV", "INSTI", "LAB"];

    public sealed record Disposition(string Collection, string Reference, string Status, Guid? TargetId,
        string? MediaType, int? Bytes, string? FileSha256);
    public sealed record Result(string MappingVersion, string SourceSha256, bool Preview, bool Replay, Disposition[] Records);
    internal sealed record NormRepairResult(int AlreadyPresent, int RecoveredProjects, int RecoveredLines, int StillRequiresReview);

    public static Result PreviewUat(byte[] input)
    {
        var snapshot = Read(input);
        using var db = new ProcurementDbContext(new DbContextOptionsBuilder<ProcurementDbContext>().UseNpgsql().Options);
        var companies = LegacyCompanies(snapshot).Keys.ToDictionary(code => code, CompanyId, StringComparer.Ordinal);
        var result = new Projection(db, companies, legacyCompanies: true).Map(snapshot.Entries);
        return new(MappingVersion, snapshot.Sha256, true, false, snapshot.Entries.Select(row => result[row]).ToArray());
    }

    internal static async Task<Result> ApplyUat(byte[] input, string reviewedSha256, NpgsqlConnection connection,
        Guid instance, bool integrated, CancellationToken ct = default)
    {
        var snapshot = Read(input);
        if (snapshot.Entries.Any(row => row.Collection == "auth") || snapshot.Sha256 != reviewedSha256 ||
            !await ProcurementUatTarget.HasReceipt(connection, instance.ToString("N"), ct, integrated)) throw new InvalidDataException();
        var options = new DbContextOptionsBuilder<ProcurementDbContext>().UseNpgsql(connection,
            pg => pg.MigrationsHistoryTable(ProcurementDbContext.HistoryTable, ProcurementDbContext.Schema));
        await using var db = new ProcurementDbContext(options.Options);
        if (!(await db.Database.GetAppliedMigrationsAsync(ct)).SequenceEqual(db.Database.GetMigrations(), StringComparer.Ordinal))
            throw new InvalidDataException();
        await using var core = new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(connection).Options);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await core.Database.UseTransactionAsync(transaction.GetDbTransaction(), ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(904073)", ct);
        var previous = await db.Set<SourceRecord>().Where(row => row.SourceDataset == UatDataset && row.SourceSystem == Source).ToArrayAsync(ct);
        if (previous.Length != 0)
        {
            if (previous.Length != snapshot.Entries.Length || previous.Any(row => row.Generation != snapshot.Sha256))
                throw new MigrationFault("procurement_snapshot_conflict");
            var byReference = previous.ToDictionary(row => row.ExternalId, StringComparer.Ordinal);
            var ids = previous.Select(row => row.Id).ToArray();
            var links = (await db.Set<SourceLink>().Where(row => ids.Contains(row.SourceRecordId)).ToArrayAsync(ct))
                .ToDictionary(row => row.SourceRecordId);
            return new Result(MappingVersion, snapshot.Sha256, false, true, snapshot.Entries.Select(row =>
            {
                var source = byReference[Reference(row)];
                return Report(row, source.Disposition, links.GetValueOrDefault(source.Id)?.TargetId);
            }).ToArray());
        }
        if (await db.Set<SourceRecord>().AnyAsync(ct) || await db.Set<Project>().AnyAsync(ct) ||
            await db.Set<Supplier>().AnyAsync(ct) || await db.Set<Material>().AnyAsync(ct))
            throw new MigrationFault("procurement_target_not_empty");

        var companies = new Dictionary<string, Guid>(StringComparer.Ordinal);
        var existing = (await core.Companies.ToArrayAsync(ct)).ToDictionary(row => row.Code, StringComparer.OrdinalIgnoreCase);
        foreach (var (code, name) in LegacyCompanies(snapshot))
        {
            if (!existing.TryGetValue(code, out var company))
            {
                company = new Company { Id = CompanyId(code), Code = code, Name = name };
                core.Companies.Add(company);
            }
            else if (!company.Active || company.Code != code) throw new MigrationFault("procurement_company_mapping_conflict");
            companies.Add(code, company.Id);
        }
        var projected = new Projection(db, companies, legacyCompanies: true).Map(snapshot.Entries);
        foreach (var (entry, report) in projected)
        {
            var id = Id("uat-source", report.Reference);
            db.Add(new SourceRecord { Id = id, SourceSystem = Source, SourceDataset = UatDataset, Generation = snapshot.Sha256,
                Collection = report.Collection, ExternalId = report.Reference, SourceVersion = MappingVersion,
                Disposition = report.Status, ObservedAt = snapshot.ExportedAt });
            if (report.TargetId is Guid target) db.Add(new SourceLink { SourceRecordId = id, TargetId = target, TargetKind = entry.Collection });
        }
        await core.SaveChangesAsync(ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new Result(MappingVersion, snapshot.Sha256, false, false, snapshot.Entries.Select(row => projected[row]).ToArray());
    }

    internal static async Task<NormRepairResult> RecoverUatNorms(byte[] input, string reviewedSha256, NpgsqlConnection connection,
        Guid instance, CancellationToken ct = default)
    {
        var snapshot = Read(input);
        if (snapshot.Entries.Any(row => row.Collection == "auth") || snapshot.Sha256 != reviewedSha256 ||
            !await ProcurementUatTarget.HasReceipt(connection, instance.ToString("N"), ct, integrated: true))
            throw new InvalidDataException();
        var options = new DbContextOptionsBuilder<ProcurementDbContext>().UseNpgsql(connection,
            pg => pg.MigrationsHistoryTable(ProcurementDbContext.HistoryTable, ProcurementDbContext.Schema));
        await using var db = new ProcurementDbContext(options.Options);
        if (!(await db.Database.GetAppliedMigrationsAsync(ct)).SequenceEqual(db.Database.GetMigrations(), StringComparer.Ordinal))
            throw new InvalidDataException();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(904073)", ct);
        var sources = await db.Set<SourceRecord>().Where(row => row.SourceSystem == Source && row.SourceDataset == UatDataset).ToArrayAsync(ct);
        var incoming = snapshot.Entries.ToDictionary(Reference, StringComparer.Ordinal);
        if (sources.Length != incoming.Count || sources.Any(row => row.Generation != snapshot.Sha256 || !incoming.ContainsKey(row.ExternalId)))
            throw new MigrationFault("procurement_snapshot_conflict");
        var candidates = await (from source in db.Set<SourceRecord>()
                                join link in db.Set<SourceLink>() on source.Id equals link.SourceRecordId
                                join project in db.Set<Project>() on link.TargetId equals project.Id
                                where source.SourceSystem == Source && source.SourceDataset == UatDataset && source.Collection == "projects"
                                    && source.Disposition == "project_norm_requires_review" && link.TargetKind == "projects"
                                select new { Source = source, Project = project }).ToArrayAsync(ct);
        if (candidates.Length != sources.Count(source => source.Collection == "projects" && source.Disposition == "project_norm_requires_review"))
            throw new MigrationFault("procurement_norm_project_link_missing");

        var priorRepairs = await (from source in db.Set<SourceRecord>()
                                  join link in db.Set<SourceLink>() on source.Id equals link.SourceRecordId
                                  where source.SourceSystem == Source && source.SourceDataset == UatNormRecoveryDataset
                                  select new { source.ExternalId, source.Generation, link.TargetId, link.TargetKind })
            .ToDictionaryAsync(source => source.ExternalId, ct);
        var alreadyPresent = sources.Count(source => source.Collection == "projects" && source.Disposition is
            "project_norm_snapshot" or "project_norm_history_unresolved");

        var recovered = 0;
        var recoveredLines = 0;
        var stillRequiresReview = 0;
        foreach (var candidate in candidates)
        {
            var row = incoming[candidate.Source.ExternalId];
            var project = candidate.Project;
            if (priorRepairs.TryGetValue(candidate.Source.ExternalId, out var prior))
            {
                if (prior.Generation != snapshot.Sha256 || prior.TargetKind != "projects" || prior.TargetId != project.Id ||
                    !await db.Set<NormRevision>().AnyAsync(revision => revision.ProjectId == project.Id && revision.Id == Id("norm", row.Key), ct))
                    throw new MigrationFault("procurement_norm_repair_conflict");
                alreadyPresent++;
                continue;
            }
            if (project.ArchivedAt is not null || project.Id != Id("projects", row.Key) ||
                project.Code != Text(row.Body, "code", 120) ||
                await db.Set<NormRevision>().AnyAsync(revision => revision.ProjectId == project.Id, ct))
                throw new MigrationFault("procurement_norm_project_conflict");
            if (!TryReadNorm(row, out var lines))
            {
                stillRequiresReview++;
                continue;
            }

            WriteNorm(db, row, project, lines, _ => null);
            var repairId = Id("uat-norm-recovery", candidate.Source.ExternalId);
            db.Add(new SourceRecord { Id = repairId, SourceSystem = Source, SourceDataset = UatNormRecoveryDataset,
                Generation = snapshot.Sha256, Collection = "projects", ExternalId = candidate.Source.ExternalId,
                SourceVersion = MappingVersion, Disposition = NormDisposition(row, project), ObservedAt = snapshot.ExportedAt });
            db.Add(new SourceLink { SourceRecordId = repairId, TargetId = project.Id, TargetKind = "projects" });
            recovered++;
            recoveredLines += lines.Length;
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(alreadyPresent, recovered, recoveredLines, stillRequiresReview);
    }

    private static Guid CompanyId(string code) => code is "ISV" or "INSTI" ? CoreBootstrap.CompanyId(code) : Id("uat-company", code);

    private static Dictionary<string, string> LegacyCompanies(Snapshot snapshot)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal) { ["ISV"] = "ISV", ["INSTI"] = "INSTI" };
        var settings = snapshot.Entries.SingleOrDefault(row => row.Collection == "cfg" && row.Key == "org");
        if (settings is null || Field(settings.Body, "companies") is not { ValueKind: JsonValueKind.Object } companies) return result;
        foreach (var company in companies.EnumerateObject())
        {
            if (company.Name is "BGD" || company.Name.Length is 0 or > 32 || company.Name.Any(char.IsControl) ||
                Text(company.Value, "label", 160) is not { } label) continue;
            result[company.Name] = label;
        }
        return result;
    }

    public static Result Preview(byte[] input)
    {
        var snapshot = Read(input);
        using var db = new ProcurementDbContext(new DbContextOptionsBuilder<ProcurementDbContext>().UseNpgsql().Options);
        var previewCompanies = Companies.ToDictionary(code => code,
            code => code == "LAB" ? Id("organization-preview", code) : CoreBootstrap.CompanyId(code));
        var reconciled = new Projection(db, previewCompanies).Map(snapshot.Entries);
        return new(MappingVersion, snapshot.Sha256, true, false, snapshot.Entries.Select(row => reconciled[row]).ToArray());
    }

    public static async Task<Result> Apply(byte[] input, string reviewedSha256, string connectionString, CancellationToken ct = default,
        bool requireEmpty = false)
    {
        var snapshot = Read(input);
        if (!string.Equals(snapshot.Sha256, reviewedSha256, StringComparison.Ordinal) || !ProcurementSyntheticTarget.Matches(connectionString))
            throw new InvalidDataException();
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using (var proof = new NpgsqlCommand("""
            SELECT pg_catalog.shobj_description(oid, 'pg_database') FROM pg_catalog.pg_database
            WHERE datname = pg_catalog.current_database()
            """, connection))
        {
            var targetId = connection.Database["intech_proc_test_".Length..];
            if (await proof.ExecuteScalarAsync(ct) as string != ProcurementMigrationCli.CommentPrefix + targetId)
                throw new InvalidOperationException("procurement_target_rejected");
        }
        var options = new DbContextOptionsBuilder<ProcurementDbContext>().UseNpgsql(connection,
            npgsql => npgsql.MigrationsHistoryTable(ProcurementDbContext.HistoryTable, ProcurementDbContext.Schema));
        await using var db = new ProcurementDbContext(options.Options);
        await using var core = new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(connection).Options);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(904073)", ct);
        var existing = await db.Set<SourceRecord>().Where(row => row.SourceDataset == Dataset && row.SourceSystem == Source)
            .ToArrayAsync(ct);
        if (existing.Length > 0)
        {
            if (requireEmpty) throw new InvalidOperationException("procurement_restore_target_not_empty");
            if (existing.Length != snapshot.Entries.Count(row => row.Collection != "auth") || existing.Any(row => row.Generation != snapshot.Sha256))
                throw new InvalidOperationException("procurement_snapshot_conflict");
            var origins = existing.ToDictionary(row => row.ExternalId);
            var originIds = existing.Select(row => row.Id).ToArray();
            var links = (await db.Set<SourceLink>().Where(row => originIds.Contains(row.SourceRecordId)).ToArrayAsync(ct))
                .ToDictionary(link => link.SourceRecordId, link => link.TargetId);
            return new Result(MappingVersion, snapshot.Sha256, false, true, snapshot.Entries.Select(row =>
            {
                var origin = origins.GetValueOrDefault(Reference(row));
                return Report(row, origin?.Disposition ?? row.Status, origin != null && links.TryGetValue(origin.Id, out var id) ? id : null);
            }).ToArray());
        }
        if (await db.Set<Project>().AnyAsync(ct) || await db.Set<Supplier>().AnyAsync(ct) || await db.Set<Material>().AnyAsync(ct))
            throw new InvalidOperationException("procurement_target_not_empty");

        var allowed = await core.Companies.Where(row => Companies.Contains(row.Code) && row.Active)
            .ToDictionaryAsync(row => row.Code, row => row.Id, ct);
        var map = new Projection(db, allowed);
        var reconciled = map.Map(snapshot.Entries);
        foreach (var (entry, report) in reconciled.Where(pair => pair.Key.Collection != "auth"))
        {
            var id = Id("source", report.Reference);
            db.Add(new SourceRecord { Id = id, SourceSystem = Source, SourceDataset = Dataset, Generation = snapshot.Sha256,
                Collection = report.Collection, ExternalId = report.Reference, SourceVersion = MappingVersion, Disposition = report.Status, ObservedAt = snapshot.ExportedAt });
            if (report.TargetId is Guid target) db.Add(new SourceLink { SourceRecordId = id, TargetId = target, TargetKind = entry.Collection });
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new Result(MappingVersion, snapshot.Sha256, false, false, snapshot.Entries.Select(entry => reconciled[entry]).ToArray());
    }

    private static Guid Id(string type, string key) => SnapshotValidator.StableId(MappingVersion + "/" + type + "/" + key);
    private static Disposition Report(Entry row, string status, Guid? id = null) =>
        new(row.Collection, Reference(row), status, id, row.Attachment?.ContentType, row.Attachment?.Length, row.Attachment?.Sha256);

    private sealed record HistoricalNormLine(string Code, string? Description, string? Unit, decimal Quantity,
        decimal? Price, decimal? Amount);

    private static bool TryReadNorm(Entry source, out HistoricalNormLine[] lines)
    {
        lines = [];
        var items = Items(source.Body, "items");
        if (items.Length is 0 or > 2000) return false;
        var normalized = new List<HistoricalNormLine>(items.Length);
        foreach (var item in items)
        {
            var code = Text(item, "code", 160);
            var description = Text(item, "desc", 600);
            var unit = Text(item, "unit", 160);
            if (code is null && !IsBlank(Field(item, "code")) || unit is null && !IsBlank(Field(item, "unit")) ||
                description is null && !IsBlank(Field(item, "desc")) ||
                !TryNormAmount(item, "qty", out var quantity) || quantity is null ||
                !TryNormAmount(item, "price", out var price) || !TryNormAmount(item, "amount", out var amount))
                return false;
            normalized.Add(new(code ?? "", description, unit, quantity.Value, price, amount));
        }
        lines = normalized.ToArray();
        return true;
    }

    private static bool IsBlank(JsonElement field) => field.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ||
        field.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(field.GetString());

    private static bool TryNormAmount(JsonElement item, string key, out decimal? amount)
    {
        amount = null;
        var field = Field(item, key);
        if (field.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return true;
        if (field.ValueKind != JsonValueKind.Number || !field.TryGetDecimal(out var value) ||
            value is < 0 or > 9999999999999999m || decimal.Round(value, 16) != value ||
            !JsonElement.DeepEquals(field, JsonSerializer.SerializeToElement(value)))
            return false;
        amount = value;
        return true;
    }

    private static string NormDisposition(Entry source, Project project)
    {
        var sign = Field(source.Body, "dmSign");
        var approved = sign.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null || Text(sign, "status", 16) == "approved";
        return project.HasNorm != false && approved ? "project_norm_snapshot" : "project_norm_history_unresolved";
    }

    private static void WriteNorm(ProcurementDbContext db, Entry source, Project project, HistoricalNormLine[] lines,
        Func<HistoricalNormLine, Guid?> linkedMaterial)
    {
        var revision = new NormRevision { Id = Id("norm", source.Key), ProjectId = project.Id, Revision = 1,
            RecordedAt = Timestamp(source.Body, "importedAt") ?? Timestamp(source.Body, "createdAt") };
        db.Add(revision);
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];
            var lineId = Id("norm-line", source.Key + "/" + index);
            db.Add(new NormLine { Id = lineId, LineKey = lineId, RevisionId = revision.Id, Position = index + 1,
                MaterialId = linkedMaterial(line), MaterialCode = line.Code, DescriptionSnapshot = line.Description,
                UnitSnapshot = line.Unit, Quantity = line.Quantity, ReferencePrice = line.Price, AmountSnapshot = line.Amount });
        }
    }

    private sealed class Projection(ProcurementDbContext db, Dictionary<string, Guid> companies, bool legacyCompanies = false)
    {
        private readonly Dictionary<string, Project> projects = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Draft> proposals = new(StringComparer.Ordinal);
        private readonly Dictionary<string, MaterialUnit> units = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Material> materials = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<Supplier>> suppliers = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<(Guid ProjectId, Guid MaterialId), ProjectMaterial> locations = [];
        private readonly HashSet<(Guid ProjectId, Guid SupplierId)> supply = [];
        private readonly Dictionary<string, (Guid Revision, Guid Project)> evaluations = new(StringComparer.Ordinal);

        internal Dictionary<Entry, Disposition> Map(Entry[] entries)
        {
            var order = new[] { "projects", "suppliers", "proposals", "track", "evals", "stock", "ratings", "cfg" };
            var result = new Dictionary<Entry, Disposition>();
            foreach (var collection in order)
                foreach (var entry in entries.Where(row => row.Collection == collection)) result.Add(entry, Map(entry));
            foreach (var entry in entries.Where(row => !result.ContainsKey(row))) result.Add(entry, Report(entry, entry.Status));
            return result;
        }

        private Disposition Map(Entry source) => source.Collection switch
        {
            "projects" => ProjectRecord(source),
            "suppliers" => SupplierRecord(source),
            "proposals" => ProposalRecord(source),
            "track" => TrackingRecord(source),
            "evals" => EvaluationRecord(source),
            "stock" => StockPolicyRecord(source),
            "ratings" => RatingRecord(source),
            "cfg" when source.Key == "org" => LossReasonRecord(source),
            "cfg" when source.Key == "bonus" => BonusPolicyRecord(source),
            _ => Report(source, source.Status)
        };

        private Disposition ProjectRecord(Entry source)
        {
            var row = source.Body;
            var code = Text(row, "code", 120);
            var name = Text(row, "name", 400);
            var company = Text(row, "co", 20);
            if (code is null || name is null) return Report(source, "invalid_project");
            if (legacyCompanies)
            {
                if (company is null || !companies.ContainsKey(company))
                    company = companies.Keys.Where(candidate => candidate is not ("ISV" or "INSTI"))
                        .FirstOrDefault(candidate => code.StartsWith(candidate + ".", StringComparison.OrdinalIgnoreCase))
                        ?? (code.StartsWith("IST.", StringComparison.OrdinalIgnoreCase) ? "INSTI" :
                            code.StartsWith("ISV.", StringComparison.OrdinalIgnoreCase) ? "ISV" : null);
            }
            else
                company ??= code.StartsWith("IST.", StringComparison.OrdinalIgnoreCase) ? "INSTI" :
                    Companies.FirstOrDefault(candidate => code.StartsWith(candidate + ".", StringComparison.OrdinalIgnoreCase));
            if (company is null || !companies.TryGetValue(company, out var companyId))
                return Report(source, "organization_mapping_required");
            if (projects.Values.Any(item => item.CompanyId == companyId && item.Code.Equals(code, StringComparison.OrdinalIgnoreCase)))
                return Report(source, "duplicate_project_code");
            var type = Text(row, "ptype", 24);
            var project = new Project { Id = Id(source.Collection, source.Key), CompanyId = companyId, Code = code, Name = name,
                HasNorm = Boolean(row, "hasDM") ?? company != "INSTI",
                ProjectType = type is "xay-lap" or "bao-tri" or "do-kiem" or "bao-hanh" ? type : null,
                TaxCode = TaxCode(row, "mst"), Address = Text(row, "address", 400),
                ContractAfterVat = Number(row, "contractVat") is >= 0m and var amount ? amount : null };
            projects.Add(source.Key, project);
            db.Add(project);
            var items = Items(row, "items");
            if (items.Length == 0) return Report(source, "project_mapped", project.Id);
            if (!TryReadNorm(source, out var lines))
                return Report(source, "project_norm_requires_review", project.Id);
            WriteNorm(db, source, project, lines, line =>
            {
                // Legacy norms contain codes that are not registered in the material catalog.
                if (legacyCompanies || line.Code.Length == 0 || line.Unit is not { } unit) return null;
                var material = GetMaterial(line.Code, line.Description is { Length: <= 400 } ? line.Description : null, unit);
                LinkMaterial(project.Id, material);
                return material?.Id;
            });
            return Report(source, NormDisposition(source, project), project.Id);
        }

        private Material? GetMaterial(string code, string? description, string unitName)
        {
            if (!units.TryGetValue(unitName, out var unit))
            {
                var id = Id("unit", unitName.ToUpperInvariant());
                unit = new MaterialUnit { Id = id, Code = id.ToString("N")[..12], Name = unitName };
                units.Add(unitName, unit);
                db.Add(unit);
            }
            if (materials.TryGetValue(code, out var current))
                return current.UnitId == unit.Id ? current : null;
            var created = new Material { Id = Id("material", code.ToUpperInvariant()), Code = code, Name = description ?? code, UnitId = unit.Id };
            materials.Add(code, created);
            db.Add(created);
            return created;
        }

        private void LinkMaterial(Guid projectId, Material? material)
        {
            if (material is null || locations.ContainsKey((projectId, material.Id))) return;
            var location = new ProjectMaterial { ProjectId = projectId, MaterialId = material.Id };
            locations.Add((projectId, material.Id), location);
            db.Add(location);
        }

        private Disposition StockPolicyRecord(Entry source)
        {
            var projectKey = Text(source.Body, "pid", 400) ?? source.Key;
            if (!projects.TryGetValue(projectKey, out var project)) return Report(source, "unresolved_stock_project");
            var items = Field(source.Body, "items");
            if (items.ValueKind != JsonValueKind.Object) return Report(source, "invalid_stock_policy");
            var pending = new Dictionary<ProjectMaterial, (bool? Available, DateOnly? OrderBy)>();
            foreach (var entry in items.EnumerateObject())
            {
                if (!entry.Name.StartsWith("C:", StringComparison.Ordinal) || !materials.TryGetValue(entry.Name[2..], out var material) ||
                    !locations.TryGetValue((project.Id, material.Id), out var location) || pending.ContainsKey(location))
                    return Report(source, "unresolved_stock_material");
                var available = Boolean(entry.Value, "avail");
                var orderBy = Date(entry.Value, "orderBy");
                if (available is null && orderBy is null) return Report(source, "invalid_stock_policy");
                pending.Add(location, (available, orderBy));
            }
            foreach (var (location, value) in pending)
            {
                location.IsAvailableFromStock = value.Available;
                location.OrderBy = value.OrderBy;
            }
            return Report(source, "stock_policy_snapshot", project.Id);
        }

        private Disposition RatingRecord(Entry source)
        {
            var key = Text(source.Body, "evalKey", 400) ?? source.Key;
            if (!evaluations.TryGetValue(key, out var evaluation) || Text(source.Body, "pid", 400) is not { } pid ||
                !projects.TryGetValue(pid, out var project) || evaluation.Project != project.Id)
                return Report(source, "unresolved_rating_evaluation");
            if (Integer(source.Body, "quality") is not (>= 1 and <= 5) || Integer(source.Body, "schedule") is not (>= 1 and <= 5) ||
                db.Set<SupplierRating>().Local.Any(row => row.EvaluationRevisionId == evaluation.Revision))
                return Report(source, "invalid_supplier_rating");
            db.Add(new SupplierRating { EvaluationRevisionId = evaluation.Revision, Quality = Integer(source.Body, "quality")!.Value,
                Schedule = Integer(source.Body, "schedule")!.Value, RatedAt = Timestamp(source.Body, "at"), Note = Text(source.Body, "note", 1200) });
            return Report(source, "supplier_rating_snapshot", evaluation.Revision);
        }

        private Disposition BonusPolicyRecord(Entry source)
        {
            if (Number(source.Body, "rate") is not (>= 0 and <= 100000000) || projects.Count == 0)
                return Report(source, "invalid_bonus_policy");
            var rate = Number(source.Body, "rate")!.Value;
            foreach (var project in projects.Values)
                db.Add(new BusinessPolicy { Id = Id("bonus", project.Id.ToString("N")), ProjectId = project.Id, Key = "purchase.bonus", Revision = 1,
                    RecordedAt = Timestamp(source.Body, "updatedAt") ?? DateTimeOffset.UnixEpoch, Settings = JsonSerializer.Serialize(rate) });
            return Report(source, "bonus_policy_snapshot");
        }

        private Disposition LossReasonRecord(Entry source)
        {
            var reasons = Items(source.Body, "reasons");
            var ids = reasons.Select(row => Text(row, "id", 120)).ToArray();
            if (reasons.Length is 0 or > 100 || ids.Any(id => id == null) || ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
                return Report(source, "organization_reason_mapping_required");
            var policy = new BusinessPolicy { Id = Id("loss-reasons", source.Key), Key = "legacy.loss-reasons", Revision = 1,
                RecordedAt = Timestamp(source.Body, "updatedAt") ?? DateTimeOffset.UnixEpoch,
                Settings = JsonSerializer.Serialize(reasons.Where(row => Boolean(row, "loss") == true).Select(row => Text(row, "id", 120))) };
            db.Add(policy);
            return Report(source, "loss_reasons_snapshot_only", policy.Id);
        }

        private Disposition SupplierRecord(Entry source)
        {
            var row = source.Body;
            var name = Text(row, "name", 400);
            if (name is null) return Report(source, "invalid_supplier");
            var supplier = new Supplier { Id = Id(source.Collection, source.Key), Name = name, FullName = Text(row, "fullName", 400),
                TaxCode = TaxCode(row, "taxCode"), Address = Text(row, "address", 400) };
            db.Add(supplier);
            if (!suppliers.TryGetValue(name, out var matches)) suppliers.Add(name, matches = []);
            matches.Add(supplier);
            return Report(source, "supplier_basic_fields", supplier.Id);
        }

        private static string? TaxCode(JsonElement row, string property)
        {
            var code = Text(row, property, 14);
            if (code is null) return null;
            if (code.Length is 10 or 13 && code.All(char.IsAsciiDigit))
                return code.Length == 13 ? code.Insert(10, "-") : code;
            return code.Length == 14 && code[10] == '-' && code[..10].All(char.IsAsciiDigit) && code[11..].All(char.IsAsciiDigit)
                ? code : null;
        }

        private Disposition ProposalRecord(Entry source)
        {
            var row = source.Body;
            var pid = Text(row, "projectId", 400);
            if (pid is null || !projects.TryGetValue(pid, out var project)) return Report(source, "unresolved_project_reference");
            var items = Items(row, "items");
            var keys = items.Select(item => Integer(item, "idx")).ToArray();
            if (items.Length is 0 or > 500 || keys.Any(key => !key.HasValue || key < 0) || keys.Distinct().Count() != keys.Length ||
                items.Any(item => Text(item, "desc", 600) is null || Text(item, "unit", 160) is null || Number(item, "qty") is not > 0))
                return Report(source, "invalid_proposal_lines");
            var sign = Field(row, "sign");
            var revoked = Field(row, "revoked");
            var status = revoked.ValueKind == JsonValueKind.Object ? "revoked" : Text(sign, "status", 16);
            status = status switch { "pending" or "approved" or "rejected" or "revoked" => status,
                null when sign.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null => "approved", _ => "unresolved" };
            var proposal = new Proposal { Id = Id(source.Collection, source.Key), ProjectId = project.Id,
                BusinessNumber = Text(row, "number", 160) ?? Text(row, "code", 160) };
            var revision = new ProposalRevision { Id = Id("proposal-revision", source.Key), ProposalId = proposal.Id, Revision = 1,
                SourceNumber = Text(row, "number", 160), BusinessDate = Date(row, "date"), RecordedAt = Timestamp(row, "importedAt"),
                LegacyState = status, Urgent = Urgent(Text(row, "priority", 40)) };
            var draft = new Draft(proposal, revision, []);
            db.AddRange(proposal, revision);
            for (var i = 0; i < items.Length; i++)
            {
                var item = items[i];
                var idx = keys[i]!.Value;
                var code = Text(item, "code", 160);
                var unit = Text(item, "unit", 160)!;
                var description = Text(item, "desc", 600)!;
                var material = code is null ? null : GetMaterial(code, description, unit);
                LinkMaterial(project.Id, material);
                var line = new ProposalLine { Id = Id("proposal-line", source.Key + "/" + idx), RevisionId = revision.Id,
                    Position = i + 1, MaterialId = material?.Id, Description = description, UnitSnapshot = unit,
                    RequestedQuantity = Number(item, "qty"), NormQuantity = Number(item, "qtyDM") is > 0 and var norm ? norm : null,
                    PriorQuantity = Number(item, "qtyPrior"), RequiredOn = Date(item, "reqDate"), VarianceReason = Text(item, "reason", 200) };
                db.Add(line);
                draft.Lines.Add(idx, new LineReference(line, code, Text(item, "tt", 80)));
            }
            proposals.Add(source.Key, draft);
            HistoricRound(source, draft, sign);
            return Report(source, "proposal_read_only_history", proposal.Id);
        }

        private void HistoricRound(Entry source, Draft draft, JsonElement sign)
        {
            var history = Items(sign, "steps");
            if (history.Length == 0 || history.Length > 20) return;
            var round = new ApprovalRound { Id = Id("proposal-round", source.Key), ProposalRevisionId = draft.Revision.Id,
                Workflow = "legacy_proposal", SubmittedAt = Timestamp(sign, "submittedAt"),
                ClosedAt = draft.Revision.LegacyState is "approved" or "rejected" ? history.Select(row => Timestamp(row, "at")).Max() : null };
            db.Add(round);
            for (var index = 0; index < history.Length; index++)
            {
                var item = history[index];
                var step = new ApprovalStep { Id = Id("proposal-step", source.Key + "/" + index), RoundId = round.Id,
                    Position = index, RoleSnapshot = Text(item, "label", 120) };
                db.Add(step);
                var outcome = Text(item, "status", 16);
                if (outcome is "approved" or "rejected")
                {
                    var actor = Text(item, "key", 400);
                    db.Add(new ApprovalDecision { StepId = step.Id, Outcome = outcome, RecordedAt = Timestamp(item, "at"),
                        HistoricalActorReference = actor is null ? null : Id("legacy-staff", actor).ToString("N"), Reason = Text(item, "note", 1000) });
                }
            }
        }

        private Disposition TrackingRecord(Entry source)
        {
            var idx = source.Key.LastIndexOf('~');
            if (idx < 1 || !int.TryParse(source.Key.AsSpan(idx + 1), out var number) ||
                !proposals.TryGetValue(source.Key[..idx], out var draft) || !draft.Lines.TryGetValue(number, out var reference))
                return Report(source, "unresolved_tracking_line");
            var row = source.Body;
            var line = reference.Line;
            if (Boolean(row, "cancelled") == true)
            {
                db.Add(new PurchaseTracking { ProposalLineId = line.Id, LegacyCancelled = true });
                return Report(source, "cancelled_tracking_snapshot", line.Id);
            }
            db.Add(new PurchaseTracking { ProposalLineId = line.Id, RequestedOn = Date(row, "reqDate"),
                OrderedOn = Date(row, "poDate"), CommittedOn = Date(row, "commitDate"), PromisedOn = Date(row, "promise"),
                DeliveredOn = Date(row, "delivered"), QuoteStamped = Boolean(row, "quoteStamped"), InvoiceReceived = Boolean(row, "invoice"),
                HandedOverAt = Timestamp(row, "handoverAt") });
            var received = Field(row, "received");
            if (received.ValueKind != JsonValueKind.Object || Date(row, "delivered") is null)
                return Report(source, "tracking_snapshot", line.Id);
            var receipt = new Receipt { Id = Id("receipt", source.Key), ProposalRevisionId = draft.Revision.Id,
                ConfirmedAt = Timestamp(received, "at"), Note = Text(received, "note", 1200) };
            db.AddRange(receipt, new ReceiptLine { ReceiptId = receipt.Id, ProposalRevisionId = draft.Revision.Id, ProposalLineId = line.Id });
            return Report(source, "tracking_receipt_without_asset", line.Id);
        }

        private Disposition EvaluationRecord(Entry source)
        {
            var row = source.Body;
            var parent = Text(row, "proposalKey", 400);
            if (parent is null || !proposals.TryGetValue(parent, out var draft))
                return Report(source, "unresolved_quotation_proposal");
            if (Text(row, "projectId", 400) is { } projectKey &&
                (!projects.TryGetValue(projectKey, out var project) || project.Id != draft.Proposal.ProjectId))
                return Report(source, "quotation_project_conflict");
            var names = Items(row, "suppliers").Select(item => item.ValueKind == JsonValueKind.String ? item.GetString()?.Trim() : null).ToArray();
            var totals = Items(row, "totals");
            var chosen = Integer(row, "chosen");
            if (names.Length is 0 or > 25 || names.Any(name => name is null or { Length: 0 or > 400 }) ||
                names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length || totals.Length != names.Length ||
                chosen is null || chosen < -1 || chosen >= names.Length)
                return Report(source, "invalid_quote_suppliers");

            var entries = Items(row, "items");
            var mapped = new List<(LineReference Target, JsonElement Item)>();
            var fromWeb = Text(row, "source", 16) == "web";
            foreach (var item in entries)
            {
                var target = MatchQuoteLine(draft, item, fromWeb);
                if (target is null || mapped.Any(pair => pair.Target.Line.Id == target.Line.Id) ||
                    Items(item, "prices").Length != names.Length || Number(item, "qty") is not > 0)
                    return Report(source, "ambiguous_quotation_lines");
                mapped.Add((target, item));
            }
            if (mapped.Count == 0) return Report(source, "invalid_quotation_lines");
            var shipping = Items(row, "ship");
            var terms = Items(row, "terms");
            if (shipping.Length != 0 && shipping.Length != names.Length || terms.Length != 0 && terms.Length != names.Length ||
                shipping.Any(value => value.ValueKind != JsonValueKind.Null && Amount(value) is not >= 0))
                return Report(source, "quotation_financial_fields_require_review");
            var evaluation = new Evaluation { Id = Id(source.Collection, source.Key), ProposalId = draft.Proposal.Id,
                BusinessNumber = Text(row, "pdgCode", 160) };
            var revision = new EvaluationRevision { Id = Id("quote-revision", source.Key), EvaluationId = evaluation.Id, Revision = 1,
                ProposalId = draft.Proposal.Id, ProposalRevisionId = draft.Revision.Id, RecordedAt = Timestamp(row, "importedAt") };
            db.AddRange(evaluation, revision);
            evaluations.Add(source.Key, (revision.Id, draft.Proposal.ProjectId));
            for (var i = 0; i < names.Length; i++)
            {
                var name = names[i]!;
                var possible = suppliers.GetValueOrDefault(name);
                var total = totals[i];
                var quote = new SupplierQuote { Id = Id("supplier-quote", source.Key + "/" + i), EvaluationRevisionId = revision.Id,
                    ProposalRevisionId = draft.Revision.Id, SupplierId = possible?.Count == 1 ? possible[0].Id : null,
                    Position = i, Selected = chosen == i, Currency = "VND", SupplierSnapshot = name,
                    TermsSnapshot = terms.Length == 0 ? null : Text(terms[i], 1200),
                    Shipping = shipping.Length == 0 ? null : Amount(shipping[i]), ShippingTaxRate = Vat(row, "shipVat"),
                    Subtotal = Number(total, "sub"), Tax = Number(total, "vat"), Total = Number(total, "total") };
                db.Add(quote);
                if (quote.SupplierId is Guid supplier && supply.Add((draft.Proposal.ProjectId, supplier)))
                    db.Add(new ProjectSupplier { ProjectId = draft.Proposal.ProjectId, SupplierId = supplier });
                foreach (var (target, item) in mapped)
                    db.Add(new QuoteLine { QuoteId = quote.Id, ProposalRevisionId = draft.Revision.Id, ProposalLineId = target.Line.Id,
                        Quantity = Number(item, "qty"), UnitPrice = Amount(Items(item, "prices")[i]),
                        TaxRate = Vat(item, "vat"), QuantityChangeReason = Text(item, "qtyWhy", 1000) });
            }
            return Report(source, "quotation_snapshot_without_approval", evaluation.Id);
        }

        private static LineReference? MatchQuoteLine(Draft draft, JsonElement item, bool fromWeb)
        {
            var code = Text(item, "code", 160);
            var number = Text(item, "tt", 80);
            var unit = Text(item, "unit", 160);
            if (fromWeb && Integer(item, "idx") is int index)
            {
                if (!draft.Lines.TryGetValue(index, out var target) || target.Code != code ||
                    unit != target.Line.UnitSnapshot || number != (target.SourceNumber ??
                        ((long)index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture))) return null;
                if (code is null && Text(item, "desc", 600) != target.Line.Description) return null;
                return target;
            }
            if (code is null) return null;
            var candidates = draft.Lines.Values.Where(line => line.Code == code && (number is null || line.SourceNumber == number)
                && (unit is null || unit == line.Line.UnitSnapshot)).Take(2).ToArray();
            return candidates.Length == 1 ? candidates[0] : null;
        }

        private static decimal? Vat(JsonElement row, string field) =>
            Number(row, field) is >= 0 and <= 100 and var value && decimal.Round(value, 6) == value ? value : null;

        private static bool? Urgent(string? value) => value is null ? null :
            value.Contains("cao", StringComparison.OrdinalIgnoreCase) || value.Contains("khẩn", StringComparison.OrdinalIgnoreCase) ||
            value.Contains("gấp", StringComparison.OrdinalIgnoreCase);

        private sealed record Draft(Proposal Proposal, ProposalRevision Revision, Dictionary<int, LineReference> Lines);
        private sealed record LineReference(ProposalLine Line, string? Code, string? SourceNumber);
    }
}
