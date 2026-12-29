using System.Text.Json;
using System.Text.Json.Nodes;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Core.CoreAdminEndpoints;
using static Intech.Api.Core.CoreAuthEndpoints;

namespace Intech.Api.Core;

/// <summary>Read-only audit search. Visibility follows the same scope rule as the original audit list.</summary>
internal static class AuditSearch
{
    internal sealed record Filter(string? Q, string? Module, string? Outcome, Guid? ActorId, Guid? UserId,
        DateTimeOffset? From, DateTimeOffset? To, int Page = 1, int Size = 25);

    private const int MaxPage = 10_000;
    private const string Hidden = "[đã ẩn]";
    private static readonly string[] Sensitive = ["password", "secret", "token", "hash", "cookie", "connection", "verifier"];
    private static readonly string[] AccountResources = ["user", "session", "scoped_role"];
    private static readonly string[] OrganizationResources = ["company", "unit"];
    private static readonly string[] FileResources = ["file", "setting"];
    private static readonly string[] SalesResources = ["care_summary", "opportunity_draft", "sales-quote", "report_configuration", "report_run"];

    internal static void MapAuditSearch(this RouteGroupBuilder core) =>
        core.MapGet("/audit/search", Search).RequireAuthorization("Admin");

    private static async Task<IResult> Search([AsParameters] Filter filter, [FromQuery(Name = "action")] string[]? actions,
        FoundationDbContext db, HttpContext http, CancellationToken ct)
    {
        if (filter.Page is < 1 or > MaxPage || filter.Size is < 1 or > 100 || filter.Q?.Length > 120 || actions?.Length > 50
            || filter.Outcome is not (null or "" or "success" or "denied" or "failed")
            || filter.From > filter.To) throw new CoreFault(400, "Bộ lọc nhật ký không hợp lệ");
        var actor = await Current(db, http);
        var events = await Visible(db, actor);
        events = InModule(events, filter.Module);
        if (!string.IsNullOrEmpty(filter.Outcome)) events = events.Where(row => row.Outcome == filter.Outcome);
        if (actions is { Length: > 0 }) events = events.Where(row => actions.Contains(row.Action));
        if (filter.ActorId is Guid by) events = events.Where(row => row.ActorId == by);
        if (filter.UserId is Guid about) events = events.Where(row => row.ActorId == about || row.ResourceType == "user" && row.ResourceId == about);
        if (filter.From is DateTimeOffset from) { var start = from.ToUniversalTime(); events = events.Where(row => row.At >= start); }
        if (filter.To is DateTimeOffset to) { var end = to.ToUniversalTime(); events = events.Where(row => row.At < end); }
        if (!string.IsNullOrWhiteSpace(filter.Q))
        {
            var text = filter.Q.Trim();
            var id = Guid.TryParse(text, out var parsed) ? parsed : (Guid?)null;
            var pattern = $"%{text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            var people = db.Users.Where(user => EF.Functions.ILike(user.DisplayName, pattern) || EF.Functions.ILike(user.Username, pattern)).Select(user => user.Id);
            events = events.Where(row => row.CorrelationId == text || EF.Functions.ILike(row.Action, pattern)
                || id != null && (row.ResourceId == id || row.ActorId == id)
                || row.ActorId != null && people.Contains(row.ActorId.Value)
                || row.ResourceType == "user" && row.ResourceId != null && people.Contains(row.ResourceId.Value));
        }
        var total = await events.CountAsync(ct);
        var rows = await events.OrderByDescending(row => row.At).ThenByDescending(row => row.Id)
            .Skip((filter.Page - 1) * filter.Size).Take(filter.Size).AsNoTracking().ToArrayAsync(ct);
        var names = await Names(db, rows, ct);
        return Results.Ok(new
        {
            Total = total, filter.Page, filter.Size,
            Items = rows.Select(row => new
            {
                row.Id, row.At, row.Action, row.Outcome, row.ResourceType, row.ResourceId, row.CorrelationId, Module = ModuleOf(row),
                Actor = row.ActorId is Guid actorId ? new { Id = actorId, Name = names.GetValueOrDefault(actorId) } : null,
                Target = row.ResourceId is Guid target ? names.GetValueOrDefault(target) : null,
                Company = row.CompanyId is Guid company ? names.GetValueOrDefault(company) : null,
                Details = Redact(row.Details)
            })
        });
    }

    internal static async Task<IQueryable<AuditEvent>> Visible(FoundationDbContext db, CoreUser actor)
    {
        if (actor.Role == "director") return db.AuditEvents;
        var companies = (await Grants(db, actor.Id)).Where(row => row.BusinessUnitId == null).Select(row => row.CompanyId).ToArray();
        return db.AuditEvents.Where(row => row.CompanyId != null && companies.Contains(row.CompanyId.Value));
    }

    private static IQueryable<AuditEvent> InModule(IQueryable<AuditEvent> events, string? module) => module switch
    {
        null or "" => events,
        "accounts" => events.Where(row => AccountResources.Contains(row.ResourceType)),
        "organization" => events.Where(row => OrganizationResources.Contains(row.ResourceType) || row.ResourceType.StartsWith("organization")),
        "procurement" => events.Where(row => row.ResourceType.StartsWith("procurement")),
        "sales" => events.Where(row => SalesResources.Contains(row.ResourceType) || row.ResourceType.StartsWith("sales_")),
        "files" => events.Where(row => FileResources.Contains(row.ResourceType)),
        "backup" => events.Where(row => row.ResourceType == "backup"),
        "notifications" => events.Where(row => row.ResourceType.StartsWith("notification")),
        "system" => events.Where(row => !AccountResources.Contains(row.ResourceType) && !OrganizationResources.Contains(row.ResourceType)
            && !FileResources.Contains(row.ResourceType) && !SalesResources.Contains(row.ResourceType) && row.ResourceType != "backup"
            && !row.ResourceType.StartsWith("organization") && !row.ResourceType.StartsWith("procurement")
            && !row.ResourceType.StartsWith("sales_") && !row.ResourceType.StartsWith("notification")),
        _ => throw new CoreFault(400, "Phân hệ nhật ký không hợp lệ")
    };

    internal static string ModuleOf(AuditEvent row) => row.ResourceType switch
    {
        var type when AccountResources.Contains(type) => "accounts",
        var type when OrganizationResources.Contains(type) || type.StartsWith("organization", StringComparison.Ordinal) => "organization",
        var type when type.StartsWith("procurement", StringComparison.Ordinal) => "procurement",
        var type when SalesResources.Contains(type) || type.StartsWith("sales_", StringComparison.Ordinal) => "sales",
        var type when FileResources.Contains(type) => "files",
        var type when type.StartsWith("notification", StringComparison.Ordinal) => "notifications",
        "backup" => "backup",
        _ => "system"
    };

    private static async Task<Dictionary<Guid, string>> Names(FoundationDbContext db, AuditEvent[] rows, CancellationToken ct)
    {
        var ids = rows.SelectMany(row => new[] { row.ActorId, row.ResourceId, row.CompanyId }).OfType<Guid>().Distinct().ToArray();
        var users = await db.Users.Where(row => ids.Contains(row.Id)).Select(row => new { row.Id, Name = row.DisplayName }).ToArrayAsync(ct);
        var companies = await db.Companies.Where(row => ids.Contains(row.Id)).Select(row => new { row.Id, row.Name }).ToArrayAsync(ct);
        var units = await db.BusinessUnits.Where(row => ids.Contains(row.Id)).Select(row => new { row.Id, row.Name }).ToArrayAsync(ct);
        var roles = await db.ScopedRoles.Where(row => ids.Contains(row.Id)).Select(row => new { row.Id, row.Name }).ToArrayAsync(ct);
        return users.Concat(companies).Concat(units).Concat(roles).DistinctBy(row => row.Id).ToDictionary(row => row.Id, row => row.Name);
    }

    // Writers already avoid secrets; this keeps a future mistake from reaching the browser.
    internal static JsonNode? Redact(string details)
    {
        try
        {
            var node = JsonNode.Parse(details);
            Mask(node);
            return node;
        }
        catch (JsonException) { return null; }
    }

    private static void Mask(JsonNode? node)
    {
        if (node is JsonArray list) { foreach (var item in list) Mask(item); return; }
        if (node is not JsonObject map) return;
        foreach (var (key, value) in map.ToArray())
            if (value is JsonValue && value.GetValueKind() == JsonValueKind.String && Sensitive.Any(word => key.Contains(word, StringComparison.OrdinalIgnoreCase)))
                map[key] = Hidden;
            else Mask(value);
    }
}
