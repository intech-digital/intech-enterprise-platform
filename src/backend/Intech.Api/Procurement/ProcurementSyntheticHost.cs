using System.Reflection;
using System.Security.Claims;
using Intech.BuildingBlocks;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace Intech.Api.Procurement;

internal static class ProcurementSyntheticHost
{
    internal static bool IsSyntheticTarget(string? connectionString) => ProcurementSyntheticTarget.Matches(connectionString);

    internal static async Task VerifyUatSchema(string? connectionString, string? instance, bool integrated)
    {
        try
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(deadline.Token);
            if (!await ProcurementUatTarget.HasReceipt(connection, instance, deadline.Token, integrated))
                throw new InvalidOperationException("Procurement UAT receipt mismatch.");
            var expected = typeof(ProcurementDbContext).Assembly.GetTypes()
                .Where(type => type.GetCustomAttribute<DbContextAttribute>()?.ContextType == typeof(ProcurementDbContext))
                .Select(type => type.GetCustomAttribute<MigrationAttribute>()?.Id).OfType<string>()
                .Order(StringComparer.Ordinal).ToArray();
            if (expected.Length == 0) throw new InvalidOperationException("Procurement UAT compiled migration history is empty.");

            const string history = $"SELECT \"MigrationId\" FROM {ProcurementDbContext.Schema}.\"{ProcurementDbContext.HistoryTable}\"";
            await using var command = new NpgsqlCommand(history, connection) { CommandTimeout = 5 };
            await using var reader = await command.ExecuteReaderAsync(deadline.Token);
            var applied = new List<string>(expected.Length);
            while (await reader.ReadAsync(deadline.Token))
            {
                if (applied.Count == expected.Length) throw new InvalidOperationException("Procurement UAT contains unexpected migrations.");
                applied.Add(reader.GetString(0));
            }
            if (!applied.Order(StringComparer.Ordinal).SequenceEqual(expected, StringComparer.Ordinal))
                throw new InvalidOperationException("Procurement UAT migration history mismatch.");
        }
        catch (PostgresException error)
        {
            throw new InvalidOperationException("Procurement UAT PostgreSQL refused startup (" + error.SqlState + ").");
        }
        catch (OperationCanceledException) { throw new InvalidOperationException("Procurement UAT database startup check timed out."); }
        catch (NpgsqlException error) when (error.InnerException is System.Security.Authentication.AuthenticationException)
        { throw new InvalidOperationException("Procurement UAT database TLS was refused."); }
        catch (NpgsqlException) { throw new InvalidOperationException("Procurement UAT database connection could not be established."); }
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
