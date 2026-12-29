using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Notifications;
using Intech.Procurement.Persistence;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using System.Security.Cryptography;
using System.Text;

namespace Intech.DataMigration;

public static class DeploymentCli
{
    public static async Task<int> Run(string command)
    {
        var phase = "configuration";
        try
        {
            var environment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");
            if (command is not ("migrate" or "procurement-migrate" or "seed" or "status" or "access-export" or "storage-smoke" or "storage-fingerprint" or "key-proof-write" or "key-proof-read") || environment is not ("Staging" or "Production")) throw new ArgumentException();
            var config = new ConfigurationManager(); PackagingSafety.Load(config, environment); DeploymentSafety.Validate(config, environment);
            if (command == "procurement-migrate") return await MigrateProcurementUat(config, environment);
            var productionLoopback = DeploymentSafety.IsProductionLoopback(config, environment);
            if (command != "migrate" && !DeploymentSafety.IsSynthetic(config, environment) && !productionLoopback) throw new ArgumentException();
            if (command == "seed" && (!DeploymentSafety.IsSynthetic(config, environment) || config.GetValue<bool>("Procurement:IntegratedStaging"))) throw new ArgumentException();
            if (productionLoopback && new NpgsqlConnectionStringBuilder(config.GetConnectionString("Postgres")).Username != "intech_migration") throw new ArgumentException();
            phase = "database_connection";
            await using var connection = new NpgsqlConnection(config.GetConnectionString("Postgres")); await connection.OpenAsync();
            // A DBA must provision this receipt separately during Phase 10.2. Never adopt an arbitrary database.
            await using var receipt = new NpgsqlCommand("SELECT shobj_description(oid, 'pg_database') FROM pg_database WHERE datname = current_database()", connection);
            phase = "database_receipt";
            if (await receipt.ExecuteScalarAsync() as string != "intech-deployment:" + config["Deployment:Instance"]) throw new ArgumentException();
            if (command.StartsWith("key-proof-", StringComparison.Ordinal))
            {
                var provider = DataProtectionProvider.Create(new DirectoryInfo(config["DataProtection:Path"]!), b => { b.SetApplicationName("Intech.Core.v1"); DeploymentSafety.Protect(b, config); });
                var protector = provider.CreateProtector("Intech.Staging.BackupProof.v1");
                if (command == "key-proof-write")
                {
                    var value = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
                    Console.WriteLine(JsonSerializer.Serialize(new { status = "PASS", protectedProof = protector.Protect(value), sha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value))) }));
                }
                else
                {
                    var input = Console.ReadLine(); if (input is null || input.Length > 8192) throw new ArgumentException();
                    using var json = JsonDocument.Parse(input); var value = protector.Unprotect(json.RootElement.GetProperty("protectedProof").GetString()!);
                    if (Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value))) != json.RootElement.GetProperty("sha256").GetString()) throw new ArgumentException();
                    Console.WriteLine("{\"status\":\"PASS\",\"restoredKeyDecryptsOriginalProof\":true}");
                }
                return 0;
            }
            if (command == "access-export")
            {
                phase = "access_export";
                // The caller redirects this private document to a protected file; it holds usernames but no verifier.
                Console.WriteLine(JsonSerializer.Serialize(await LegacyAccessCli.ReadInventory(connection)));
                return 0;
            }
            await using var core = new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(connection).Options);
            await using var sales = new SalesDbContext(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(connection,n=>n.MigrationsHistoryTable("__SalesMigrationsHistory","sales")).Options);
            await using var notifications = new NotificationDbContext(new DbContextOptionsBuilder<NotificationDbContext>().UseNpgsql(connection,n=>n.MigrationsHistoryTable("__NotificationMigrationsHistory","notifications")).Options);
            if (command == "migrate")
            {
                phase = "core_migration";
                await core.Database.MigrateAsync();
                phase = "sales_migration";
                await sales.Database.MigrateAsync();
                phase = "notification_migration";
                await notifications.Database.MigrateAsync();
            }
            phase = "maintenance_operation";
            if (command == "seed")
            {
                var imported = await SalesImport.ImportStagingSynthetic(await File.ReadAllBytesAsync("/app/fixtures/sales.synthetic.json"), config);
                if (!imported.Valid) throw new ArgumentException();
                var accounts = JsonSerializer.Deserialize<DemoAccount[]>(await File.ReadAllBytesAsync("/run/secrets/seed.json"), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
                var users = await core.Users.ToArrayAsync();
                if (users.Length != 12 || accounts.Length != 12 || accounts.Select(a => a.Username).Distinct().Count() != 12 || users.Any(u => accounts.All(a => a.Username != u.Username))) throw new ArgumentException();
                await using var tx = await core.Database.BeginTransactionAsync(); await core.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(910102)");
                foreach (var account in accounts)
                {
                    if (!Passwords.ValidNew(account.Password)) throw new ArgumentException();
                    var user = users.Single(u => u.Username == account.Username);
                    if (await core.Credentials.AnyAsync(c => c.UserId == user.Id)) continue;
                    core.Credentials.Add(new Credential { UserId = user.Id, Hash = Passwords.Hash(user, account.Password) }); user.MustChangePassword = true;
                    // New synthetic admin persona only; reruns never change an existing credential or disabled account.
                    if (user.Username == "admin-demo" && !user.Active) { user.Active = true; core.Memberships.Add(new Membership { UserId = user.Id, CompanyId = CoreBootstrap.CompanyId("ISV") }); }
                }
                await core.SaveChangesAsync(); await tx.CommitAsync();
            }
            var storage = command.StartsWith("storage-", StringComparison.Ordinal) ? await DeploymentStorageProof.Run(config, command, productionLoopback) : null;
            Console.WriteLine(JsonSerializer.Serialize(new { status = "PASS", command, coreMigrations = (await core.Database.GetAppliedMigrationsAsync()).Count(), salesMigrations = (await sales.Database.GetAppliedMigrationsAsync()).Count(), notificationMigrations = (await notifications.Database.GetAppliedMigrationsAsync()).Count(), customers = await sales.Customers.CountAsync(), opportunities = await sales.Opportunities.CountAsync(), users = await core.Users.CountAsync(), storage })); return 0;
        }
        catch (Exception error)
        {
            var postgres = error as PostgresException ?? error.InnerException as PostgresException;
            Console.Error.WriteLine($"Deployment migration refused or failed; private details suppressed. Phase={phase} Type={error.GetType().Name}{(postgres is null ? "" : " SqlState=" + postgres.SqlState)}");
            return 2;
        }
    }

    private static async Task<int> MigrateProcurementUat(IConfiguration config, string environment)
    {
        if (!ProcurementUatTarget.Matches(config, environment, migration: true)) throw new ArgumentException();
        await using var connection = new NpgsqlConnection(config.GetConnectionString("Postgres"));
        await connection.OpenAsync();
        if (!await ProcurementUatTarget.HasReceipt(connection, config["Deployment:Instance"],
                integrated: config.GetValue<bool>("Procurement:IntegratedStaging"))) throw new ArgumentException();
        await using var core = new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(connection).Options);
        if (!(await core.Database.GetAppliedMigrationsAsync()).SequenceEqual(core.Database.GetMigrations(), StringComparer.Ordinal))
            throw new ArgumentException();
        var options = new DbContextOptionsBuilder<ProcurementDbContext>().UseNpgsql(connection,
            postgres => postgres.MigrationsHistoryTable(ProcurementDbContext.HistoryTable, ProcurementDbContext.Schema));
        await using var db = new ProcurementDbContext(options.Options);
        var known = db.Database.GetMigrations().ToHashSet(StringComparer.Ordinal);
        if ((await db.Database.GetAppliedMigrationsAsync()).Any(migration => !known.Contains(migration))) throw new ArgumentException();
        await db.Database.MigrateAsync();
        Console.WriteLine(JsonSerializer.Serialize(new { status = "PASS", procurementMigrations = (await db.Database.GetAppliedMigrationsAsync()).Count() }));
        return 0;
    }
}
