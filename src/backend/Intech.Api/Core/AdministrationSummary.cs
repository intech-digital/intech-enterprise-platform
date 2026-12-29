using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Core.CoreAdminEndpoints;
using static Intech.Api.Core.CoreAuthEndpoints;

namespace Intech.Api.Core;

/// <summary>Counts for the administration dashboard that no other endpoint exposes. Every number is read from PostgreSQL.</summary>
internal static class AdministrationSummary
{
    internal static void MapAdministrationSummary(this RouteGroupBuilder core) =>
        core.MapGet("/administration/summary", async (FoundationDbContext db, HttpContext http, TimeProvider clock, CancellationToken ct) =>
        {
            var actor = await Current(db, http);
            var now = clock.GetUtcNow();
            var day = now.AddDays(-1);
            var companies = actor.Role == "director" ? null
                : (await Grants(db, actor.Id)).Where(row => row.BusinessUnitId == null).Select(row => row.CompanyId).ToArray();
            var events = await AuditSearch.Visible(db, actor);
            var files = db.Files.Where(row => companies == null || row.CompanyId != null && companies.Contains(row.CompanyId.Value));
            var online = db.Sessions.Where(row => !row.Revoked && row.ExpiresAt > now);
            return Results.Ok(new
            {
                LoginsDenied = await events.CountAsync(row => row.At >= day && row.Action == "login" && row.Outcome == "denied", ct),
                PermissionDenied = await events.CountAsync(row => row.At >= day && row.Action == "permission_denied", ct),
                ActiveSessions = companies == null ? await online.CountAsync(ct) : (int?)null,
                Companies = await db.Companies.CountAsync(row => row.Active && (companies == null || companies.Contains(row.Id)), ct),
                Units = await db.BusinessUnits.CountAsync(row => row.Active && (companies == null || companies.Contains(row.CompanyId)), ct),
                Files = (await files.GroupBy(row => row.State).Select(group => new { State = group.Key, Count = group.Count(), Bytes = group.Sum(row => row.Bytes) })
                    .ToArrayAsync(ct)).OrderBy(row => row.State)
            });
        }).RequireAuthorization("Admin");
}
