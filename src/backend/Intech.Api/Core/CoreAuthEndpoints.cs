using System.Security.Claims;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Procurement;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Core;

public sealed record LoginRequest(string Username, string Password);
public sealed record PasswordRequest(string OldPassword, string Password);

public static class CoreAuthEndpoints
{
    private static readonly CoreUser Dummy = new();
    private static readonly string DummyHash = Passwords.Hash(Dummy, Guid.NewGuid().ToString("N"));
    public static void MapCoreAuth(this WebApplication app, bool enforceProcurementIsolation, bool procurementEnabled)
    {
        var retainImportedPasswords = ProcurementUatTarget.Matches(app.Configuration, app.Environment.EnvironmentName) &&
            app.Configuration.GetValue<bool>("Procurement:IntegratedStaging");
        var auth = app.MapGroup("/api/auth");
        auth.MapGet("/csrf", (HttpContext ctx, IAntiforgery antiforgery) => Results.Ok(new { token = antiforgery.GetAndStoreTokens(ctx).RequestToken })).AllowAnonymous();
        auth.MapPost("/login", async (LoginRequest request, FoundationDbContext db, ProcurementDbContext procurement, HttpContext ctx) => {
            if (request.Username is null || request.Password is null || request.Username.Length > 80 || request.Password.Length > 512) return Results.Problem(statusCode: 400, title: "Thông tin đăng nhập không hợp lệ");
            var normalized = request.Username.Trim().ToUpperInvariant();
            await using var transaction = await db.Database.BeginTransactionAsync();
            // Serialize account attempts across instances without logging username or credentials.
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({normalized}, 7860202))");
            var user = await db.Users.SingleOrDefaultAsync(u => u.NormalizedUsername == normalized);
            var credential = user is null ? null : await db.Credentials.SingleOrDefaultAsync(c => c.UserId == user.Id);
            var valid = Passwords.Verify(user ?? Dummy, request.Password, credential?.Hash ?? DummyHash, out var rehash);
            var hasScope = user is not null && (user.Role == "director" || (await CoreAdminEndpoints.Grants(db, user.Id)).Length > 0);
            if (user is null || !user.Active || !hasScope || credential is null || user.LockedUntil > DateTimeOffset.UtcNow || !valid)
            {
                if (user is not null) { user.FailedAttempts++; if (user.FailedAttempts >= 5) user.LockedUntil = DateTimeOffset.UtcNow.AddMinutes(5); }
                Audit(db, ctx, "login", "user", null, "denied"); await db.SaveChangesAsync(); await transaction.CommitAsync();
                return Results.Problem(statusCode: 401, title: "Không thể đăng nhập bằng thông tin này");
            }
            user.FailedAttempts = 0; user.LockedUntil = null;
            if (rehash)
            {
                credential.Hash = Passwords.Hash(user, request.Password);
                if (!Passwords.ValidNew(request.Password) &&
                    !await CanRetainImportedPassword(retainImportedPasswords, user, procurement, ctx.RequestAborted))
                    user.MustChangePassword = true;
            }
            var session = new CoreSession { UserId = user.Id, ExpiresAt = DateTimeOffset.UtcNow.AddHours(8) };
            db.Sessions.Add(session); Audit(db, ctx, "login", "user", user.Id, actor: user.Id); await db.SaveChangesAsync(); await transaction.CommitAsync();
            var claims = new[] { new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim(ClaimTypes.Role, user.Role), new Claim("sid", session.Id.ToString()), new Claim("ver", user.SessionVersion.ToString()), new Claim("mustChange", user.MustChangePassword ? "true" : "false") };
            await ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)), new AuthenticationProperties { ExpiresUtc = session.ExpiresAt, IsPersistent = false });
            return Results.Ok(UserView(user));
        }).AllowAnonymous().RequireRateLimiting("login");
        auth.MapGet("/me", async (FoundationDbContext db, ProcurementAccess procurement, HttpContext ctx, CancellationToken ct) => {
            var u = await Current(db, ctx); var grants = await db.Memberships.Where(m => m.UserId == u.Id).ToArrayAsync();
            var ready = u.Active && !u.MustChangePassword;
            var moduleAccess = new
            {
                Sales = ready && (!enforceProcurementIsolation || !await procurement.IsProcurementOnly(u.Id, ct)),
                Procurement = ready && procurementEnabled && await procurement.HasModule(ctx.User, ct)
            };
            return Results.Ok(new { user = UserView(u), memberships = grants.Select(m => new { m.CompanyId, m.BusinessUnitId }), moduleAccess });
        }).RequireAuthorization();
        auth.MapPost("/logout", async (FoundationDbContext db, Intech.Notifications.NotificationDevices devices, HttpContext ctx) => {
            var sid = Guid.Parse(ctx.User.FindFirstValue("sid")!); var s = await db.Sessions.SingleAsync(s => s.Id == sid);
            s.Revoked = true; Audit(db, ctx, "logout", "session", sid); await db.SaveChangesAsync(); await devices.RevokeSession(s.UserId,sid,ctx.RequestAborted); await ctx.SignOutAsync(); return Results.NoContent();
        }).RequireAuthorization();
        auth.MapPost("/password", async (PasswordRequest request, FoundationDbContext db, HttpContext ctx) => {
            var user = await Current(db, ctx); var credential = await db.Credentials.SingleAsync(c => c.UserId == user.Id);
            if (!Passwords.ValidNew(request.Password) || !Passwords.Verify(user, request.OldPassword, credential.Hash, out _)) return Results.Problem(statusCode: 400, title: "Mật khẩu hiện tại sai hoặc mật khẩu mới chưa đủ 12–128 ký tự");
            if (user.MustChangePassword && string.Equals(request.Password, request.OldPassword, StringComparison.Ordinal))
                return Results.Problem(statusCode: 400, title: "Mật khẩu mới phải khác mật khẩu tạm");
            credential.Hash = Passwords.Hash(user, request.Password); user.MustChangePassword = false; user.SessionVersion++;
            Audit(db, ctx, "password_changed", "user", user.Id); await db.SaveChangesAsync(); await ctx.SignOutAsync(); return Results.NoContent();
        }).RequireAuthorization().RequireRateLimiting("login");
    }
    internal static Task<bool> CanRetainImportedPassword(bool enabled, CoreUser user, ProcurementDbContext procurement, CancellationToken ct) =>
        enabled && user is { Active: true, Role: "viewer", LegacyKey.Length: > 0 }
            ? procurement.Set<ProcurementEnrollment>().AnyAsync(row => row.UserId == user.Id && row.ProcurementOnly &&
                row.GrantedBy == ProcurementEnrollment.LegacyImportIssuer && row.RevokedAt == null, ct)
            : Task.FromResult(false);

    public static object UserView(CoreUser u) => new { u.Id, u.Username, u.DisplayName, u.Role, u.Active, u.MustChangePassword, u.Version, u.UpdatedAt };
    public static Task<CoreUser> Current(FoundationDbContext db, HttpContext ctx) => db.Users.SingleAsync(u => u.Id == Guid.Parse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier)!));
    public static void Audit(FoundationDbContext db, HttpContext ctx, string action, string resource, Guid? id, string outcome = "success", Guid? company = null, Guid? actor = null) =>
        db.AuditEvents.Add(new AuditEvent { ActorId = actor ?? (Guid.TryParse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier), out var uid) ? uid : null), Action = action, ResourceType = resource, ResourceId = id, CompanyId = company, Outcome = outcome, CorrelationId = ctx.TraceIdentifier,
            Details = System.Text.Json.JsonSerializer.Serialize(new { changedFields = action switch { "user_updated" => new[] { "profile", "role", "active", "memberships", "sessionVersion" }, "password_reset" => new[] { "credential", "mustChangePassword", "sessionVersion", "failedAttempts", "lockedUntil" }, "password_changed" => new[] { "credential", "mustChangePassword", "sessionVersion" }, "company_updated" => new[] { "code", "name", "active" }, "unit_updated" => new[] { "code", "name", "line", "location", "active" }, _ => Array.Empty<string>() } }) });
    public static async Task RecordDenial(HttpContext ctx)
    {
        if (ctx.User.Identity?.IsAuthenticated != true) return;
        try { using var scope = ctx.RequestServices.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<FoundationDbContext>(); Audit(db, ctx, "permission_denied", "core_operation", null, "denied"); await db.SaveChangesAsync(); }
        catch { /* Never replace the original denial or expose a provider failure. */ }
    }
}
