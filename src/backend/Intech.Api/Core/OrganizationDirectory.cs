using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Core.CoreAdminEndpoints;
using static Intech.Api.Core.CoreAuthEndpoints;

namespace Intech.Api.Core;

internal static class OrganizationDirectory
{
    internal sealed record EntryInput(Guid CompanyId, string Code, string Name, bool Active);
    internal sealed record AffiliationInput(Guid CompanyId, Guid? DepartmentId, Guid? PositionId);

    internal static void MapOrganizationDirectory(this RouteGroupBuilder core)
    {
        var directory = core.MapGroup("/organization-directory").RequireAuthorization("Admin");
        directory.MapGet("/{kind}", List);
        directory.MapPost("/{kind}", (string kind, EntryInput input, HttpContext http, FoundationDbContext db, CancellationToken ct) =>
            Save(kind, null, input, http, db, ct));
        directory.MapPut("/{kind}/{id:guid}", (string kind, Guid id, EntryInput input, HttpContext http, FoundationDbContext db, CancellationToken ct) =>
            Save(kind, id, input, http, db, ct));
        var affiliations = core.MapGroup("/users/{id:guid}/affiliations").RequireAuthorization("Admin");
        affiliations.MapGet("", ReadAffiliations);
        affiliations.MapPost("", AddAffiliation);
        affiliations.MapDelete("/{entryId:guid}", RemoveAffiliation);
    }

    private static async Task<IResult> List(string kind, FoundationDbContext db, HttpContext http, CancellationToken ct)
    {
        ValidateKind(kind);
        var actor = await Current(db, http);
        var companies = (await Grants(db, actor.Id)).Where(row => row.BusinessUnitId is null).Select(row => row.CompanyId).ToArray();
        return Results.Ok(await db.OrganizationEntries.AsNoTracking().Where(row => row.Kind == kind &&
            (actor.Role == "director" || companies.Contains(row.CompanyId))).OrderBy(row => row.Name).ThenBy(row => row.Id).ToArrayAsync(ct));
    }

    private static async Task<IResult> Save(string kind, Guid? id, EntryInput input, HttpContext http,
        FoundationDbContext db, CancellationToken ct)
    {
        ValidateKind(kind);
        var actor = await Current(db, http);
        Demand(CorePolicy.InScope(actor, await Grants(db, actor.Id), input.CompanyId, null));
        ValidateCompany(new CompanyInput(input.Code, input.Name, input.Active));
        if (!await db.Companies.AnyAsync(row => row.Id == input.CompanyId && row.Active, ct))
            throw new CoreFault(400, "Công ty phải đang hoạt động");
        var entry = id is null ? new OrganizationEntry { CompanyId = input.CompanyId, Kind = kind }
            : await db.OrganizationEntries.SingleOrDefaultAsync(row => row.Id == id && row.Kind == kind && row.CompanyId == input.CompanyId, ct)
                ?? throw new CoreFault(404, "Không tìm thấy mục tổ chức");
        var before = id is null ? null : new { entry.Code, entry.Name, entry.Active };
        if (id is null) db.OrganizationEntries.Add(entry);
        else Match(http, entry.Version);
        entry.Code = input.Code.Trim().ToUpperInvariant();
        entry.Name = input.Name.Trim();
        entry.Active = input.Active;
        Record(db, http, id is null ? "organization.entry_created" : "organization.entry_updated", kind, entry.Id,
            entry.CompanyId, new { Before = before, After = new { entry.Code, entry.Name, entry.Active } });
        await db.SaveChangesAsync(ct);
        return Results.Ok(entry);
    }

    private static async Task<IResult> ReadAffiliations(Guid id, FoundationDbContext db, HttpContext http, CancellationToken ct)
    {
        var (actor, target, grants) = await Account(db, http, id, ct);
        var companies = grants.Where(row => row.BusinessUnitId is null).Select(row => row.CompanyId).ToArray();
        var rows = await db.EmployeeAffiliations.Where(row => row.UserId == id && (actor.Role == "director" || companies.Contains(row.CompanyId)))
            .OrderBy(row => row.Id).Select(row => new { row.Id, row.CompanyId, row.DepartmentId, row.PositionId }).ToArrayAsync(ct);
        return Results.Ok(new { target.Version, CanEdit = CorePolicy.CanManage(actor, target), Items = rows });
    }

    private static async Task<IResult> AddAffiliation(Guid id, AffiliationInput input, FoundationDbContext db, HttpContext http, CancellationToken ct)
    {
        var (actor, target, grants) = await Account(db, http, id, ct);
        Demand(CorePolicy.CanManage(actor, target) && CorePolicy.InScope(actor, grants, input.CompanyId, null));
        Match(http, target.Version);
        if (input.DepartmentId is null && input.PositionId is null || !await db.Companies.AnyAsync(row => row.Id == input.CompanyId && row.Active, ct)
            || !await IsActiveEntry(db, input.DepartmentId, input.CompanyId, "department", ct)
            || !await IsActiveEntry(db, input.PositionId, input.CompanyId, "position", ct))
            throw new CoreFault(400, "Phòng ban hoặc chức vụ phải đang hoạt động và thuộc công ty đã chọn");
        var entry = new EmployeeAffiliation { UserId = id, CompanyId = input.CompanyId, DepartmentId = input.DepartmentId, PositionId = input.PositionId };
        db.EmployeeAffiliations.Add(entry);
        db.Entry(target).Property(row => row.UpdatedAt).IsModified = true;
        Record(db, http, "organization.affiliation_added", "user", id, entry.CompanyId, new { After = input });
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> RemoveAffiliation(Guid id, Guid entryId, FoundationDbContext db, HttpContext http, CancellationToken ct)
    {
        var (actor, target, grants) = await Account(db, http, id, ct);
        Demand(CorePolicy.CanManage(actor, target));
        var entry = await db.EmployeeAffiliations.SingleOrDefaultAsync(row => row.Id == entryId && row.UserId == id, ct)
            ?? throw new CoreFault(404, "Không tìm thấy quan hệ tổ chức");
        Demand(CorePolicy.InScope(actor, grants, entry.CompanyId, null));
        Match(http, target.Version);
        db.EmployeeAffiliations.Remove(entry);
        db.Entry(target).Property(row => row.UpdatedAt).IsModified = true;
        Record(db, http, "organization.affiliation_removed", "user", id, entry.CompanyId,
            new { Before = new { entry.DepartmentId, entry.PositionId } });
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<(CoreUser Actor, CoreUser Target, Membership[] Grants)> Account(FoundationDbContext db, HttpContext http,
        Guid id, CancellationToken ct)
    {
        var actor = await Current(db, http);
        var target = await DirectoryAccount(db, id);
        var grants = await Grants(db, actor.Id);
        Demand(VisibleUser(actor, target, grants, await db.Memberships.Where(row => row.UserId == id).ToArrayAsync(ct)));
        return (actor, target, grants);
    }

    private static Task<bool> IsActiveEntry(FoundationDbContext db, Guid? id, Guid company, string kind, CancellationToken ct) =>
        id is null ? Task.FromResult(true) : db.OrganizationEntries.AnyAsync(row => row.Id == id && row.CompanyId == company && row.Kind == kind && row.Active, ct);

    private static void ValidateKind(string kind)
    {
        if (kind is not ("department" or "position")) throw new CoreFault(404, "Không tìm thấy danh mục tổ chức");
    }

    private static void Record(FoundationDbContext db, HttpContext http, string action, string resource, Guid id, Guid company, object details)
    {
        Audit(db, http, action, resource, id, company: company, details: details);
    }
}
