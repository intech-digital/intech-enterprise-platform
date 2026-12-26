using System.Security.Claims;
using Intech.BuildingBlocks;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Intech.Api.Procurement;

internal static class ProcurementSyntheticHost
{
    internal static bool IsSyntheticTarget(string? connectionString) => ProcurementSyntheticTarget.Matches(connectionString);

    internal static async Task<bool> HasUatSchema(IServiceProvider services, string? instance)
    {
        try
        {
            await using var scope = services.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<ProcurementDbContext>().Database;
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await database.OpenConnectionAsync(deadline.Token);
            if (!await ProcurementUatTarget.HasReceipt((NpgsqlConnection)database.GetDbConnection(), instance, deadline.Token))
                return false;
            var applied = await database.GetAppliedMigrationsAsync(deadline.Token);
            return applied.SequenceEqual(database.GetMigrations(), StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or OperationCanceledException)
        {
            return false;
        }
    }

    internal static void UseProcurementIsolation(this WebApplication app)
    {
        var shareInbox = app.Configuration.GetValue<bool>("Procurement:NotificationsEnabled");
        app.Use(async (http, next) =>
        {
            var path = http.Request.Path;
            if ((path.StartsWithSegments("/api/sales") || path.StartsWithSegments("/api/notifications") && !(shareInbox && OwnInbox(http)))
                && http.User.Identity?.IsAuthenticated == true
                && Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
                && await http.RequestServices.GetRequiredService<ProcurementAccess>().IsProcurementOnly(userId, http.RequestAborted))
            {
                await Results.Forbid().ExecuteAsync(http);
                return;
            }

            await next(http);
        });
    }

    private static bool OwnInbox(HttpContext http)
    {
        if (!http.Request.Path.StartsWithSegments("/api/notifications", out var suffix)) return false;
        var segments = (suffix.Value ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (HttpMethods.IsGet(http.Request.Method))
            return segments.Length == 0 || segments.Length == 1 && (segments[0] is "status" or "unread-count" or "preferences" || Guid.TryParse(segments[0], out _));
        return HttpMethods.IsPut(http.Request.Method) && segments is ["preferences"]
            || HttpMethods.IsPost(http.Request.Method) && (segments is ["read-all"] || segments is [var id, "read"] && Guid.TryParse(id, out _));
    }
}
