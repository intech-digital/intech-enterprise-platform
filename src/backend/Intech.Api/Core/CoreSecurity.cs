using System.Security.Claims;
using System.Threading.RateLimiting;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Core;

public static class CoreSecurity
{
    public static void AddCoreSecurity(this WebApplicationBuilder builder)
    {
        builder.Services.AddScoped<CoreCookieEvents>();
        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
        {
            o.Cookie.Name = "intech.core"; o.Cookie.HttpOnly = true; o.Cookie.SameSite = SameSiteMode.Strict;
            o.Cookie.SecurePolicy = CookieSecurity(builder.Environment.EnvironmentName);
            o.ExpireTimeSpan = TimeSpan.FromHours(8); o.SlidingExpiration = false; o.EventsType = typeof(CoreCookieEvents);
        });
        builder.Services.AddAuthorization(o => o.AddPolicy("Admin", p => p.RequireRole("director", "admin")));
        builder.Services.AddAntiforgery(o => { o.HeaderName = "X-CSRF-TOKEN"; o.Cookie.Name = "intech.csrf"; o.Cookie.HttpOnly = true; o.Cookie.SameSite = SameSiteMode.Strict; o.Cookie.SecurePolicy = CookieSecurity(builder.Environment.EnvironmentName); });
        builder.Services.AddRateLimiter(o => {
            o.RejectionStatusCode = 429;
            o.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "local-test",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });
    }
    public static CookieSecurePolicy CookieSecurity(string environment) => environment is "Development" or "Test" or "Demo" or "Packaging" ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    public static void UseCoreSecurity(this WebApplication app)
    {
        app.UseAuthentication(); app.UseRateLimiter();
        app.Use(async (context, next) => {
            if (context.Request.Path.StartsWithSegments("/api") && !HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
            {
                try { await context.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(context); }
                catch (AntiforgeryValidationException) { await Results.Problem(statusCode: 400, title: "Mã bảo vệ yêu cầu không hợp lệ", extensions: new Dictionary<string, object?> { ["code"] = "csrf_invalid" }).ExecuteAsync(context); return; }
            }
            if (context.User.Identity?.IsAuthenticated == true && context.User.FindFirstValue("mustChange") == "true" && (context.Request.Path.StartsWithSegments("/api/core") || context.Request.Path.StartsWithSegments("/api/sales") || context.Request.Path.StartsWithSegments("/api/notifications") || context.Request.Path.StartsWithSegments("/api/procurement")))
            { await Results.Problem(statusCode: 403, title: "Cần đổi mật khẩu trước", extensions: new Dictionary<string, object?> { ["code"] = "password_change_required" }).ExecuteAsync(context); await CoreAuthEndpoints.RecordDenial(context); return; }
            await next(context);
            if (context.Response.StatusCode == 403) await CoreAuthEndpoints.RecordDenial(context);
        });
        app.UseAuthorization();
    }
}

public sealed class CoreCookieEvents(FoundationDbContext db) : CookieAuthenticationEvents
{
    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var principal = context.Principal;
        if (!Guid.TryParse(principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var uid)
            || !Guid.TryParse(principal.FindFirstValue("sid"), out var sid)) { context.RejectPrincipal(); return; }
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == uid);
        var session = await db.Sessions.AsNoTracking().SingleOrDefaultAsync(s => s.Id == sid && s.UserId == uid);
        if (user is null || !user.Active || user.SessionVersion.ToString() != principal.FindFirstValue("ver") || session is null || session.Revoked || session.ExpiresAt <= DateTimeOffset.UtcNow)
        { context.RejectPrincipal(); await context.HttpContext.SignOutAsync(); return; }
        if (user.Role != "director" && (await CoreAdminEndpoints.Grants(db, user.Id)).Length == 0
            && !await Intech.Sales.Application.SalesIdentity.HasExplicitScope(db, user.Id, context.HttpContext.RequestAborted))
        { context.RejectPrincipal(); await context.HttpContext.SignOutAsync(); return; }
        // Claims always reflect authoritative user state, never company/display-name labels.
        context.ReplacePrincipal(new ClaimsPrincipal(new ClaimsIdentity(new[] {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim(ClaimTypes.Role, user.Role),
            new Claim("sid", sid.ToString()), new Claim("ver", user.SessionVersion.ToString()), new Claim("mustChange", user.MustChangePassword ? "true" : "false")
        }, CookieAuthenticationDefaults.AuthenticationScheme)));
    }
    public override Task RedirectToLogin(RedirectContext<CookieAuthenticationOptions> context) { context.Response.StatusCode = 401; return Task.CompletedTask; }
    public override Task RedirectToAccessDenied(RedirectContext<CookieAuthenticationOptions> context) { context.Response.StatusCode = 403; return Task.CompletedTask; }
}
