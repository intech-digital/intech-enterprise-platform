using System.Security.Claims;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Procurement;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Intech.Sales.Application;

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
            var direct = await db.Users.Where(u => u.NormalizedUsername == normalized).Select(u => (Guid?)u.Id).SingleOrDefaultAsync();
            var aliases = await db.LegacyLogins.AsNoTracking().Where(row => row.NormalizedUsername == normalized)
                .Select(row => row.UserId).Distinct().Take(2).ToArrayAsync();
            var id = direct ?? (aliases.Length == 1 ? (Guid?)aliases[0] : null);
            // Canonical names and aliases share the same attempt counter and transaction lock.
            if (id.HasValue)
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({id.Value.ToString("N")}, 7860202))");
            var user = id.HasValue ? await db.Users.SingleOrDefaultAsync(u => u.Id == id
                && (u.NormalizedUsername == normalized || db.LegacyLogins.Any(a => a.UserId == u.Id && a.NormalizedUsername == normalized))) : null;
            var credential = user is null ? null : await db.Credentials.SingleOrDefaultAsync(c => c.UserId == user.Id);
            var valid = Passwords.Verify(user ?? Dummy, request.Password, credential?.Hash ?? DummyHash, out var rehash);
            var migratedSignIn = false;
            if (!valid && user is { Active: true, MustChangePassword: false }
                && !(user.LockedUntil > DateTimeOffset.UtcNow) && aliases.Length == 1 && aliases[0] == user.Id)
                valid = migratedSignIn = await VerifyLegacy(db, user, normalized, request.Password, ctx.RequestAborted);
            var hasScope = user is not null && (user.Role == "director" || (await CoreAdminEndpoints.Grants(db, user.Id)).Length > 0
                || await SalesIdentity.HasExplicitScope(db, user.Id, ctx.RequestAborted));
            if (user is null || !user.Active || !hasScope || credential is null && !migratedSignIn || user.LockedUntil > DateTimeOffset.UtcNow || !valid)
            {
                if (user is { Active: true } && !(user.LockedUntil > DateTimeOffset.UtcNow))
                {
                    user.FailedAttempts = Math.Min(user.FailedAttempts + 1, 5);
                    if (user.FailedAttempts >= 5) user.LockedUntil = DateTimeOffset.UtcNow.AddMinutes(5);
                }
                Audit(db, ctx, "login", "user", null, "denied"); await db.SaveChangesAsync(); await transaction.CommitAsync();
                return Results.Problem(statusCode: 401, title: "Không thể đăng nhập bằng thông tin này");
            }
            user.FailedAttempts = 0; user.LockedUntil = null;
            if (credential is null)
            {
                db.Credentials.Add(new Credential { UserId = user.Id, Hash = Passwords.Hash(user, request.Password) });
                user.MustChangePassword = true;
                await RetireLegacyVerifiers(db, user.Id, ctx.RequestAborted);
            }
            else if (rehash)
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
        auth.MapGet("/me", async (FoundationDbContext db, ProcurementAccess procurement, IEnumerable<ErpModule> modules, IAuthorizationService authorization,
            HttpContext ctx, CancellationToken ct) => {
            var u = await Current(db, ctx); var grants = await db.Memberships.Where(m => m.UserId == u.Id).ToArrayAsync();
            var ready = u.Active && !u.MustChangePassword;
            var sales = await SalesIdentity.Resolve(db, u, ctx.TraceIdentifier,
                !enforceProcurementIsolation || !await procurement.IsProcurementOnly(u.Id, ct), ct);
            var applications = new List<ErpApplication>();
            var moduleAccess = modules.ToDictionary(module => module.Application.Code, _ => false);
            if (ready)
            {
                var context = new ModuleSession(ctx, u, sales);
                foreach (var module in modules.Where(module => module.Enabled(procurementEnabled)))
                {
                    if (!CorePolicy.FullAuthority(u) && !await module.CanEnter(context, ct)) continue;
                    moduleAccess[module.Application.Code] = true;
                    applications.Add(module.Application);
                }
            }
            var coreAdministration = ready && (await authorization.AuthorizeAsync(ctx.User, "Admin")).Succeeded;
            var projectAdministration = moduleAccess.GetValueOrDefault("procurement")
                && (await procurement.ProjectIds(ctx.User, ProcurementAction.ProjectAccessManage, ct)).Length != 0;
            if (coreAdministration || projectAdministration) applications.Add(ErpModules.Administration);
            var profile = ready ? await db.EmployeeProfiles.Where(row => row.UserId == u.Id)
                .Select(row => new { row.EmployeeCode, row.Email, row.Phone, row.Position }).SingleOrDefaultAsync(ct) : null;
            return Results.Ok(new { user = UserView(u), profile, memberships = grants.Select(m => new { m.CompanyId, m.BusinessUnitId }), moduleAccess, applications,
                administration = new { users = coreAdministration, organizations = coreAdministration, roles = coreAdministration,
                    modules = coreAdministration, security = coreAdministration, audit = coreAdministration, backups = ready && CorePolicy.FullAuthority(u), procurementProjects = projectAdministration },
                salesRole = sales?.User.Role, salesMemberships = sales?.Grants.Select(m => new { m.CompanyId, m.BusinessUnitId }) });
        }).RequireAuthorization();
        auth.MapPost("/logout", async (FoundationDbContext db, Intech.Notifications.NotificationDevices devices, HttpContext ctx) => {
            var sid = Guid.Parse(ctx.User.FindFirstValue("sid")!); var s = await db.Sessions.SingleAsync(s => s.Id == sid);
            s.Revoked = true; Audit(db, ctx, "logout", "session", sid); await db.SaveChangesAsync(); await devices.RevokeSession(s.UserId,sid,ctx.RequestAborted); await ctx.SignOutAsync(); return Results.NoContent();
        }).RequireAuthorization();
        auth.MapPost("/password", async (PasswordRequest request, FoundationDbContext db, HttpContext ctx) => {
            var user = await Current(db, ctx); var credential = await db.Credentials.SingleAsync(c => c.UserId == user.Id);
            if (!Passwords.ValidNew(request.Password) || !(Passwords.Verify(user, request.OldPassword, credential.Hash, out _)
                || !user.MustChangePassword && await VerifyLegacy(db, user, null, request.OldPassword, ctx.RequestAborted)))
                return Results.Problem(statusCode: 400, title: "Mật khẩu hiện tại sai hoặc mật khẩu mới chưa đủ 12–128 ký tự");
            if (user.MustChangePassword && string.Equals(request.Password, request.OldPassword, StringComparison.Ordinal))
                return Results.Problem(statusCode: 400, title: "Mật khẩu mới phải khác mật khẩu tạm");
            credential.Hash = Passwords.Hash(user, request.Password); user.MustChangePassword = false; user.SessionVersion++;
            await RetireLegacyVerifiers(db, user.Id, ctx.RequestAborted);
            Audit(db, ctx, "password_changed", "user", user.Id); await db.SaveChangesAsync(); await ctx.SignOutAsync(); return Results.NoContent();
        }).RequireAuthorization().RequireRateLimiting("login");
    }
    private static async Task<bool> VerifyLegacy(FoundationDbContext db, CoreUser user, string? normalized, string password,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        if (!await SalesIdentity.HasExplicitScope(db, user.Id, ct)) return false;
        var verifiers = await db.LegacyLogins.Where(row => row.UserId == user.Id && row.Verifier != null && row.ExpiresAt > now
            && (normalized == null || row.NormalizedUsername == normalized) && row.Source == "sales")
            .OrderBy(row => row.NormalizedUsername).Select(row => row.Verifier!).Take(2).ToArrayAsync(ct);
        return verifiers.Length == 1 && Passwords.Verify(user, password, verifiers[0], out _);
    }

    internal static async Task RetireLegacyVerifiers(FoundationDbContext db, Guid userId, CancellationToken ct)
    {
        var aliases = await db.LegacyLogins.Where(row => row.UserId == userId && row.Verifier != null).ToArrayAsync(ct);
        foreach (var alias in aliases)
        {
            alias.Verifier = null;
            alias.ExpiresAt = null;
        }
    }
    internal static Task<bool> CanRetainImportedPassword(bool enabled, CoreUser user, ProcurementDbContext procurement, CancellationToken ct) =>
        enabled && user is { Active: true, Role: "viewer", LegacyKey.Length: > 0 }
            ? procurement.Set<ProcurementEnrollment>().AnyAsync(row => row.UserId == user.Id && row.ProcurementOnly &&
                row.GrantedBy == ProcurementEnrollment.LegacyImportIssuer && row.RevokedAt == null, ct)
            : Task.FromResult(false);

    public static object UserView(CoreUser u) => new { u.Id, u.Username, u.DisplayName, u.Role, u.Active, u.MustChangePassword, u.Version, u.UpdatedAt };
    public static Task<CoreUser> Current(FoundationDbContext db, HttpContext ctx) => db.Users.SingleAsync(u => u.Id == Guid.Parse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier)!));
    public static void Audit(FoundationDbContext db, HttpContext ctx, string action, string resource, Guid? id, string outcome = "success", Guid? company = null, Guid? actor = null, object? details = null) =>
        db.AuditEvents.Add(new AuditEvent { ActorId = actor ?? (Guid.TryParse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier), out var uid) ? uid : null), Action = action, ResourceType = resource, ResourceId = id, CompanyId = company, Outcome = outcome, CorrelationId = ctx.TraceIdentifier,
            Details = System.Text.Json.JsonSerializer.Serialize(details ?? new { changedFields = action switch { "user_updated" => new[] { "profile", "role", "active", "memberships", "sessionVersion" }, "password_reset" => new[] { "credential", "mustChangePassword", "sessionVersion", "failedAttempts", "lockedUntil" }, "password_changed" => new[] { "credential", "mustChangePassword", "sessionVersion" }, "company_updated" => new[] { "code", "name", "active" }, "unit_updated" => new[] { "code", "name", "line", "location", "active" }, _ => Array.Empty<string>() } }) });
    public static async Task RecordDenial(HttpContext ctx)
    {
        if (ctx.User.Identity?.IsAuthenticated != true) return;
        try { using var scope = ctx.RequestServices.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<FoundationDbContext>(); Audit(db, ctx, "permission_denied", "core_operation", null, "denied"); await db.SaveChangesAsync(); }
        catch { /* Never replace the original denial or expose a provider failure. */ }
    }
}
