using System.Text.Json;
using System.Text.RegularExpressions;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Intech.DataMigration;

public sealed record DemoAccount(string Username, string Password, string ChangedPassword);
public sealed record ProcurementDemoAccount(string Username, string Password);
public sealed record DemoManifest(bool Synthetic, string Database, string ConnectionString, string FixturePath, DemoAccount[] Accounts,
    ProcurementDemoAccount[]? ProcurementAccounts = null);
public static class DemoSetup
{
    public static async Task Prepare(string path, bool includeProcurement = false)
    {
        var manifest = JsonSerializer.Deserialize<DemoManifest>(await File.ReadAllBytesAsync(Path.GetFullPath(path)), new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? throw new InvalidOperationException();
        var target = new NpgsqlConnectionStringBuilder(manifest.ConnectionString);
        if (!manifest.Synthetic || target.Database != manifest.Database || !LocalSafety.IsLoopback(target.Host) || !Regex.IsMatch(manifest.Database, "^intech_(demo|test)_[a-f0-9]{32}$") || manifest.Accounts.Length != 12 || manifest.Accounts.Select(a => a.Username).Distinct().Count() != 12) throw new InvalidOperationException();
        var demo = manifest.Database.StartsWith("intech_demo_", StringComparison.Ordinal);
        if (includeProcurement && (!demo || !await ProcurementSyntheticTarget.HasDemoReceipt(manifest.ConnectionString)))
            throw new InvalidOperationException("Unverified local Demo target.");
        var report = demo ? await SalesImport.ImportDemo(await File.ReadAllBytesAsync(manifest.FixturePath), manifest.ConnectionString, manifest.Database) : await SalesImport.Import(await File.ReadAllBytesAsync(manifest.FixturePath), manifest.ConnectionString);
        if (!report.Valid) throw new InvalidOperationException();
        await using(var notificationDb=new Intech.Notifications.NotificationDbContext(new DbContextOptionsBuilder<Intech.Notifications.NotificationDbContext>().UseNpgsql(manifest.ConnectionString,n=>n.MigrationsHistoryTable("__NotificationMigrationsHistory","notifications")).Options))await notificationDb.Database.MigrateAsync();
        await using var db = new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(manifest.ConnectionString).Options);
        await using var transaction = await db.Database.BeginTransactionAsync(); await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(904041)");
        var accountNames = manifest.Accounts.Select(account => account.Username).ToArray();
        var users = await db.Users.Where(user => accountNames.Contains(user.Username)).ToArrayAsync();
        if (users.Length != 12 || !demo && await db.Users.CountAsync() != 12) throw new InvalidOperationException();
        foreach (var account in manifest.Accounts)
        {
            if (!Passwords.ValidNew(account.Password) || !Passwords.ValidNew(account.ChangedPassword)) throw new InvalidOperationException();
            var user = users.Single(u => u.Username == account.Username);
            if (!await db.Credentials.AnyAsync(c => c.UserId == user.Id)) { db.Credentials.Add(new Credential { UserId = user.Id, Hash = Passwords.Hash(user, account.Password) }); user.MustChangePassword = true; }
            // Explicit Demo-only persona: BGD admin receives ISV scope for UI testing. Never changes Local/Core policy.
            if (user.LegacyKey == "admin-demo" && !user.Active) { user.Active = true; db.Memberships.Add(new Membership { UserId = user.Id, CompanyId = CoreBootstrap.CompanyId("ISV") }); }
        }
        await db.SaveChangesAsync(); await transaction.CommitAsync();
        if (includeProcurement) await ProcurementDemoSetup.Prepare(manifest);
        Console.WriteLine("PASS: owned synthetic Demo prepared; 24 customers, 45 opportunities, 12 accounts; existing passwords preserved.");
    }
}
