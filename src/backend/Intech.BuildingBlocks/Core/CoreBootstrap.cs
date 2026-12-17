using Microsoft.EntityFrameworkCore;

namespace Intech.BuildingBlocks.Core;

public static class CoreBootstrap
{
    public static Guid CompanyId(string code) => code switch { "ISV" => Guid.Parse("10000000-0000-0000-0000-000000000001"), "INSTI" => Guid.Parse("10000000-0000-0000-0000-000000000002"), _ => throw new ArgumentException("Unknown legacy company code.", nameof(code)) };
    public static async Task CreateAsync(FoundationDbContext db, string username, string password, string environment)
    {
        if (environment is not ("Development" or "Test") || !Passwords.ValidNew(password) || !System.Text.RegularExpressions.Regex.IsMatch(username, "^[a-zA-Z0-9_.-]{3,80}$")) throw new InvalidOperationException("Invalid Local bootstrap.");
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7860201)");
        if (await db.Users.AnyAsync()) throw new InvalidOperationException("Bootstrap already completed.");
        var user = new CoreUser { Username = username, NormalizedUsername = username.ToUpperInvariant(), DisplayName = "Local Administrator", Role = "director" };
        db.Users.Add(user); db.Credentials.Add(new Credential { UserId = user.Id, Hash = Passwords.Hash(user, password) });
        db.Companies.AddRange(new Company { Id = CompanyId("ISV"), Code = "ISV", Name = "ISV" }, new Company { Id = CompanyId("INSTI"), Code = "INSTI", Name = "INSTI" });
        db.AuditEvents.Add(new AuditEvent { ActorId = user.Id, Action = "bootstrap", ResourceType = "user", ResourceId = user.Id, CorrelationId = Guid.NewGuid().ToString("N") });
        await db.SaveChangesAsync(); await tx.CommitAsync();
    }
}
