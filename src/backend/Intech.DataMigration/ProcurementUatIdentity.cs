using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using static Intech.DataMigration.ProcurementLegacyFormat;

namespace Intech.DataMigration;

internal static class ProcurementUatIdentity
{
    internal sealed record Package(string SourceSha256, ProcurementSourceSnapshot.ProtectedIdentity Identity, byte[] Snapshot);
    internal sealed record Result(int Source, int Staged, int WithProjectAccess, int NotActivated, int ProjectGrants, bool Replay);
    private const string Source = "legacy-procurement-json";
    private const string Dataset = "legacy-procurement-uat";
    private static readonly Guid Operator = ProcurementEnrollment.LegacyImportIssuer;

    internal static async Task<Result> Apply(Package package, NpgsqlConnection connection, string instance, bool integrated, CancellationToken ct = default)
    {
        var snapshot = Read(package.Snapshot);
        if (snapshot.Sha256 != package.SourceSha256 || snapshot.Sha256 != package.Identity.SourceSha256 ||
            !await ProcurementUatTarget.HasReceipt(connection, instance, ct, integrated)) throw new InvalidDataException();

        var organization = snapshot.Entries.SingleOrDefault(row => row is { Collection: "cfg", Key: "org" });
        var overrides = snapshot.Entries.SingleOrDefault(row => row is { Collection: "cfg", Key: "perms" });
        var staffDocument = snapshot.Entries.Single(row => row is { Collection: "cfg", Key: "staff" });
        var staff = Items(staffDocument.Body, "members");
        if (staff.Length is < 1 or > 1000) throw new InvalidDataException();
        var verifiers = package.Identity.Verifiers.ToDictionary(item => item.StaffKey, StringComparer.Ordinal);

        var options = new DbContextOptionsBuilder<ProcurementDbContext>().UseNpgsql(connection,
            postgres => postgres.MigrationsHistoryTable(ProcurementDbContext.HistoryTable, ProcurementDbContext.Schema));
        await using var db = new ProcurementDbContext(options.Options);
        await using var core = new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(connection).Options);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await core.Database.UseTransactionAsync(transaction.GetDbTransaction(), ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(904073)", ct);
        var sources = await db.Set<SourceRecord>().Where(row => row.SourceSystem == Source && row.SourceDataset == Dataset &&
            row.Generation == package.SourceSha256 && row.Collection == "projects").ToArrayAsync(ct);
        var sourceIds = sources.Select(row => row.Id).ToArray();
        var links = (await db.Set<SourceLink>().Where(row => sourceIds.Contains(row.SourceRecordId)).ToArrayAsync(ct))
            .ToDictionary(row => row.SourceRecordId);
        var projects = await db.Set<Project>().Where(row => row.ArchivedAt == null).ToDictionaryAsync(row => row.Id, ct);
        var companies = await core.Companies.Where(row => row.Active).ToDictionaryAsync(row => row.Id, row => row.Code, ct);
        var sourceByReference = sources.ToDictionary(row => row.ExternalId, StringComparer.Ordinal);
        var linked = snapshot.Entries.Where(row => row.Collection == "projects").Select(row =>
        {
            var source = sourceByReference.GetValueOrDefault(Reference(row));
            return (row.Key, Project: source is null || !links.TryGetValue(source.Id, out var link) ? null : projects.GetValueOrDefault(link.TargetId));
        }).Where(row => row.Project is not null && companies.ContainsKey(row.Project.CompanyId))
            .Select(row => (row.Key, Project: row.Project!, Company: companies[row.Project!.CompanyId])).ToArray();
        if (linked.Length == 0 || sources.Length != snapshot.Entries.Count(row => row.Collection == "projects")) throw new InvalidDataException();

        var users = await core.Users.ToArrayAsync(ct);
        var candidates = staff.Select(member =>
        {
            var key = Text(member, "key", 400) ?? throw new InvalidDataException();
            var username = Text(member, "username", 80) ?? throw new InvalidDataException();
            var name = Text(member, "name", 120) ?? throw new InvalidDataException();
            var access = linked.Where(project => CanSee(member, project.Key, project.Company, organization?.Body ?? default, overrides?.Body ?? default)).ToArray();
            var hash = verifiers.GetValueOrDefault(key);
            if (hash is not null && (hash.Username != username || !IsCompatibleHash(hash.Hash))) throw new InvalidDataException();
            var active = hash is not null && access.Length != 0 && Boolean(member, "disabled") != true && Boolean(member, "active") != false;
            return (Key: key, Username: username, Name: name, Access: access, Hash: hash, Active: active,
                Id: SnapshotValidator.StableId("procurement-uat/staff/" + key));
        }).ToArray();
        if (candidates.Select(row => row.Username.ToUpperInvariant()).Distinct(StringComparer.Ordinal).Count() != staff.Length ||
            candidates.Select(row => row.Key).Distinct(StringComparer.Ordinal).Count() != staff.Length ||
            verifiers.Keys.Except(candidates.Select(row => row.Key), StringComparer.Ordinal).Any()) throw new InvalidDataException();
        var byId = candidates.ToDictionary(row => row.Id);
        var usernames = candidates.Select(row => row.Username.ToUpperInvariant()).ToHashSet(StringComparer.Ordinal);
        var legacyKeys = candidates.Select(row => row.Key).ToHashSet(StringComparer.Ordinal);
        var overlaps = users.Where(row => byId.ContainsKey(row.Id) || usernames.Contains(row.NormalizedUsername) ||
            row.LegacyKey is not null && legacyKeys.Contains(row.LegacyKey)).ToArray();
        if (!integrated && users.Length != overlaps.Length) throw new MigrationFault("procurement_uat_identity_target_conflict");
        var replay = overlaps.Length != 0;
        if (replay)
        {
            if (overlaps.Length != candidates.Length || overlaps.Any(row => !byId.TryGetValue(row.Id, out var candidate) ||
                candidate.Key != row.LegacyKey || candidate.Username != row.Username || row.Role != "viewer"))
                throw new MigrationFault("procurement_uat_identity_target_conflict");
        }
        else
        {
            foreach (var row in candidates)
            {
                core.Users.Add(new CoreUser { Id = row.Id, LegacyKey = row.Key, Username = row.Username, NormalizedUsername = row.Username.ToUpperInvariant(),
                    DisplayName = row.Name, Role = "viewer", Active = row.Active,
                    MustChangePassword = row.Hash is null || !integrated && row.Hash.MustChangePassword });
                if (row.Hash is not null) core.Credentials.Add(new Credential { UserId = row.Id, Hash = row.Hash.Hash });
                if (!row.Active) continue;
                core.Memberships.AddRange(row.Access.Select(project => project.Project.CompanyId).Distinct()
                    .Select(company => new Membership { UserId = row.Id, CompanyId = company }));
                db.Add(new ProcurementEnrollment { UserId = row.Id, ProcurementOnly = true, GrantedBy = Operator, GrantedAt = snapshot.ExportedAt });
                foreach (var (_, project, _) in row.Access)
                foreach (var action in new[] { ProcurementAction.ProjectRead, ProcurementAction.ProposalRead, ProcurementAction.NormRead, ProcurementAction.CatalogRead })
                    db.Add(new ProcurementProjectGrant { Id = SnapshotValidator.StableId($"procurement-uat/grant/{row.Id:N}/{project.Id:N}/{action}"),
                        UserId = row.Id, ProjectId = project.Id, CompanyId = project.CompanyId, BusinessUnitId = project.BusinessUnitId,
                        Action = action, Reach = ProcurementReach.Project, GrantedBy = Operator, GrantedAt = snapshot.ExportedAt });
            }
            await core.SaveChangesAsync(ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        return new Result(staff.Length, candidates.Length, candidates.Count(row => row.Active), candidates.Count(row => !row.Active),
            candidates.Where(row => row.Active).Sum(row => row.Access.Length * 4), replay);
    }

    private static bool CanSee(System.Text.Json.JsonElement member, string project, string company,
        System.Text.Json.JsonElement organization, System.Text.Json.JsonElement overrides)
    {
        if (Items(member, "projects").Any(item => Text(item, 400) == project)) return true;
        var companies = Items(member, "cos").Select(item => Text(item, 32)).OfType<string>().ToArray();
        if (companies.Length == 0 && Text(member, "co", 32) is { } primary) companies = [primary];
        if (companies.Contains("BGD", StringComparer.Ordinal) || Boolean(member, "owner") == true) return true;
        if (companies.Length != 0 && !companies.Contains(company, StringComparer.Ordinal)) return false;
        var role = Text(member, "role", 64) ?? "";
        if (role == "director") return true;
        if (role == "tech") role = "build";
        if (role == "viewer") role = "supervisor";
        var inherited = Text(Field(Field(organization, "roles"), role), "base", 64);
        var policy = Boolean(Field(Field(overrides, "roles"), role), "viewAll");
        if (policy.HasValue) return policy.Value;
        if (inherited is not null && inherited != role)
            return Boolean(Field(Field(overrides, "roles"), inherited), "viewAll") ?? inherited is "admin" or "buyerLead";
        return role is "admin" or "buyerLead";
    }

    private static bool IsCompatibleHash(string hash)
    {
        Span<byte> data = stackalloc byte[61];
        try { return Convert.TryFromBase64String(hash, data, out var length) && length == data.Length && data[0] == 1; }
        finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(data); }
    }
}
