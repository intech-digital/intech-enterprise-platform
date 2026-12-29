using System.Data;
using System.Text.Json;
using System.Text.Json.Serialization;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Procurement;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Intech.DataMigration;

public static class LegacyAccessCli
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    /// <summary>--legacy-access --root DIR --erp FILE --output FILE [--procurement SNAPSHOT] [--sales SNAPSHOT]</summary>
    internal static async Task<int> Run(string[] args, TextWriter output)
    {
        try
        {
            if (args.Length % 2 == 0) throw new MigrationFault("access_arguments_invalid");
            var options = args.Skip(1).Chunk(2).ToDictionary(row => row[0], row => row[1], StringComparer.Ordinal);
            if (options.Keys.Except(["--root", "--erp", "--output", "--procurement", "--sales"]).Any() ||
                !options.ContainsKey("--procurement") && !options.ContainsKey("--sales")) throw new MigrationFault("access_arguments_invalid");
            var vault = new ProtectedWorkspace(options["--root"]);
            var target = Private(vault, options["--output"]);
            if (File.Exists(target)) throw new MigrationFault("output_exists");
            var inventory = JsonSerializer.Deserialize<AccessInventory>(await File.ReadAllBytesAsync(Private(vault, options["--erp"])))
                ?? throw new MigrationFault("access_inventory_invalid");

            byte[]? procurement = null;
            if (options.TryGetValue("--procurement", out var purchase))
            {
                ProcurementSourceSnapshot.Reconcile(vault, purchase);
                procurement = vault.Read(purchase, "procurement-capture.protected");
            }
            JsonElement? staff = null;
            DateTimeOffset? salesAt = null;
            if (options.TryGetValue("--sales", out var sales))
            {
                var manifest = vault.ReadJson<SourceSnapshot>(sales, "manifest.protected");
                SourceDiscovery.Verify(vault, manifest);
                using var document = JsonDocument.Parse(vault.ReadJson<Dictionary<string, string>>(sales, "docs.protected")["cfg/staff"]);
                staff = document.RootElement.Clone();
                salesAt = manifest.EndedAt;
            }

            var report = LegacyAccessPlan.Compare(procurement, staff, salesAt, inventory, DateTimeOffset.UtcNow);
            await using (var file = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await JsonSerializer.SerializeAsync(file, report, Json);
            // The console gets counts only. Names and per-account findings stay in the private report.
            await output.WriteLineAsync(JsonSerializer.Serialize(new { report.Status, report.DryRun, report.Summary, erpOnly = report.ErpOnly.Length }));
            return 0;
        }
        catch (MigrationFault fault) { await output.WriteLineAsync(fault.Code); }
        catch { await output.WriteLineAsync("legacy_access_plan_rejected"); }
        return 1;
    }

    private static string Private(ProtectedWorkspace vault, string path)
    {
        var full = Path.GetFullPath(path);
        return string.Equals(Path.GetDirectoryName(full), vault.Root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)
            ? full : throw new MigrationFault("access_file_outside_private_root");
    }

    /// <summary>Reads configured rights in one read-only transaction.</summary>
    public static async Task<AccessInventory> ReadInventory(NpgsqlConnection connection, CancellationToken ct = default)
    {
        await using var core = new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(connection)
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking).Options);
        await using var procurement = new ProcurementDbContext(new DbContextOptionsBuilder<ProcurementDbContext>().UseNpgsql(connection,
            postgres => postgres.MigrationsHistoryTable(ProcurementDbContext.HistoryTable, ProcurementDbContext.Schema))
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking).Options);
        await using var transaction = await core.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await core.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", ct);
        await procurement.Database.UseTransactionAsync(transaction.GetDbTransaction(), ct);

        var now = DateTimeOffset.UtcNow;
        var companies = await core.Companies.Where(row => row.Active).ToDictionaryAsync(row => row.Id, row => row.Code, ct);
        var units = await core.BusinessUnits.Where(row => row.Active).ToDictionaryAsync(row => row.Id, ct);
        string? Scope(Guid company, Guid? unit) => !companies.TryGetValue(company, out var code) ? null
            : unit is not Guid id ? code : units.TryGetValue(id, out var row) ? $"{row.Code}|{row.Line}|{row.Location}" : null;

        var aliases = (await core.LegacyLogins.Select(row => new { row.UserId, row.Source, row.NormalizedUsername }).ToArrayAsync(ct)).ToLookup(row => row.UserId);
        var access = await core.SalesAccess.ToDictionaryAsync(row => row.UserId, ct);
        var salesScopes = (await core.SalesScopes.ToArrayAsync(ct)).ToLookup(row => row.UserId, row => Scope(row.CompanyId, row.BusinessUnitId));
        var memberships = (await core.Memberships.ToArrayAsync(ct)).ToLookup(row => row.UserId, row => Scope(row.CompanyId, row.BusinessUnitId));
        var assignments = (await (from assignment in core.ScopedRoleAssignments
                                  join role in core.ScopedRoles on assignment.RoleId equals role.Id
                                  where assignment.GrantedAt <= now && role.Active && role.Module == ProcurementAccess.RoleModule && role.ScopeKind == ProcurementAccess.RoleScope
                                  select new { assignment.UserId, assignment.ScopeId, role.Permissions }).ToArrayAsync(ct)).ToLookup(row => row.UserId);

        var enrolled = await ProcurementAccess.CurrentEnrollments(procurement, now).ToDictionaryAsync(row => row.UserId, row => row.ProcurementOnly, ct);
        var projects = (await procurement.Set<Project>().Where(row => row.ArchivedAt == null).Select(row => new { row.Id, row.CompanyId, row.BusinessUnitId }).ToArrayAsync(ct))
            .Where(row => companies.ContainsKey(row.CompanyId)).ToDictionary(row => row.Id);
        var references = (await (from link in procurement.Set<SourceLink>()
                                 join source in procurement.Set<SourceRecord>() on link.SourceRecordId equals source.Id
                                 where source.Collection == "projects" select new { link.TargetId, source.ExternalId }).ToArrayAsync(ct))
            .Where(row => projects.ContainsKey(row.TargetId)).GroupBy(row => row.TargetId).ToDictionary(row => row.Key, row => row.Select(item => item.ExternalId).Distinct().ToArray());
        var rights = new ProcurementAccess(procurement, core, TimeProvider.System);
        var keys = ProcurementPermissions.Catalog.ToDictionary(row => row.Action, row => row.Key);

        AccessInventory.SalesRights? Sales(CoreUser user)
        {
            if (user.Role == "director") return new("director", true, []);
            if (access.TryGetValue(user.Id, out var row))
                return !row.Enabled ? null : new(row.Role, row.Role == "admin", row.Role == "admin" ? [] : Known(salesScopes[user.Id]));
            var inherited = Known(memberships[user.Id]);
            return enrolled.GetValueOrDefault(user.Id) || inherited.Length == 0 ? null : new(user.Role, false, inherited);
        }
        async Task<AccessInventory.ProcurementRights?> Purchase(CoreUser user)
        {
            if (!enrolled.ContainsKey(user.Id)) return null;
            var own = (await rights.ConfiguredActions(user.Id, ct)).Where(row => row.Reach != ProcurementReach.Owner);
            return new(assignments[user.Id].Where(row => row.ScopeId == ProcurementAccess.AllProjects).SelectMany(row => row.Permissions).Distinct().Order(StringComparer.Ordinal).ToArray(),
                own.GroupBy(row => row.ProjectId).ToDictionary(row => row.Key, row => row.Select(item => keys[item.Action]).Distinct().Order(StringComparer.Ordinal).ToArray()));
        }

        var accounts = new List<AccessInventory.ErpAccount>();
        foreach (var user in await core.Users.OrderBy(row => row.Username).ToArrayAsync(ct))
            accounts.Add(new(user.Id, user.Username, user.LegacyKey, user.Active, user.Role == "director",
                aliases[user.Id].Select(row => new AccessInventory.ErpAlias(row.Source, row.NormalizedUsername)).ToArray(), Sales(user), await Purchase(user)));
        return new(now, accounts.ToArray(),
            projects.Values.Select(row => new AccessInventory.ErpProject(row.Id, companies[row.CompanyId],
                references.TryGetValue(row.Id, out var source) && source.Length == 1 ? source[0] : null)).ToArray());
    }

    private static string[] Known(IEnumerable<string?> scopes) => scopes.OfType<string>().Distinct().Order(StringComparer.Ordinal).ToArray();
}
