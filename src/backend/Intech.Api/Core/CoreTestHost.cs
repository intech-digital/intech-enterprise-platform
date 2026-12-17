using System.Text.Json;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Core;

// Explicit Local test process setup; never an HTTP route or authentication bypass.
public static class CoreTestHost
{
    public static async Task Prepare(WebApplication app, string file)
    {
        if (app.Environment.EnvironmentName != "Test") throw new InvalidOperationException("Test host requires Test environment.");
        var b = new Npgsql.NpgsqlConnectionStringBuilder(app.Configuration.GetConnectionString("Postgres"));
        using var input = JsonDocument.Parse(await File.ReadAllTextAsync(file)); var data = input.RootElement;
        if (!LocalSafety.IsLoopback(b.Host) || !System.Text.RegularExpressions.Regex.IsMatch(b.Database ?? "", "^intech_test_[a-f0-9]{32}$") || data.GetProperty("database").GetString() != b.Database || !data.GetProperty("synthetic").GetBoolean()) throw new InvalidOperationException("Unverified test database.");
        using var scope = app.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<FoundationDbContext>();
        await db.Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<Intech.Notifications.NotificationDbContext>().Database.MigrateAsync();
        await CoreBootstrap.CreateAsync(db, data.GetProperty("username").GetString()!, data.GetProperty("password").GetString()!, "Test");
        var viewer = new CoreUser { Username = "fixture-viewer", NormalizedUsername = "FIXTURE-VIEWER", DisplayName = "Synthetic Viewer", Role = "viewer", MustChangePassword = false };
        db.Users.Add(viewer); db.Credentials.Add(new Credential { UserId = viewer.Id, Hash = Passwords.Hash(viewer, data.GetProperty("password").GetString()!) });
        db.Memberships.Add(new Membership { UserId = viewer.Id, CompanyId = Guid.Parse("10000000-0000-0000-0000-000000000001") }); await db.SaveChangesAsync();
    }
}
