using Intech.BuildingBlocks;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

internal static class ProcurementWorkspace
{
    private static readonly Dictionary<ProcurementAction, string> Keys = ProcurementPermissions.Catalog.ToDictionary(row => row.Action, row => row.Key);

    internal static void MapWorkspace(this RouteGroupBuilder group)
    {
        group.MapGet("/workspace", Read);
        group.MapGet("/projects/{id:guid}/participants", Participants);
        group.MapGet("/projects/{id:guid}/my-evidence", MyEvidence);
        group.MapGet("/projects/{id:guid}/material-units", Units);
    }

    private static async Task<IResult> Read(HttpContext http, ProcurementAccess access, ProcurementDbContext db, FoundationDbContext core,
        TimeProvider time, CancellationToken ct)
    {
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var grants = (await access.WorkspaceActions(actor, ct)).Where(row => Keys.ContainsKey(row.Action)).ToLookup(row => row.ProjectId);
        var ids = grants.Select(group => group.Key).ToArray();
        var projects = await db.Set<Project>().Where(row => ids.Contains(row.Id)).OrderBy(row => row.Code).ThenBy(row => row.Id)
            .Select(row => new { row.Id, row.Code, row.Name, row.CompanyId, row.BusinessUnitId, row.ProjectType }).ToArrayAsync(ct);
        var now = time.GetUtcNow();
        var creation = await db.Set<ProjectCreationGrant>().Where(row => row.UserId == actor && row.RevokedAt == null && row.GrantedAt <= now)
            .Select(row => new { row.CompanyId, row.BusinessUnitId }).ToArrayAsync(ct);
        var companyIds = projects.Select(row => row.CompanyId).Concat(creation.Select(row => row.CompanyId)).Distinct().ToArray();
        var unitIds = projects.Select(row => row.BusinessUnitId).Concat(creation.Select(row => row.BusinessUnitId)).OfType<Guid>().Distinct().ToArray();
        var companies = await core.Companies.Where(row => row.Active && companyIds.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.Name, ct);
        var units = await core.BusinessUnits.Where(row => row.Active && unitIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => new { row.CompanyId, row.Name }, ct);
        var memberships = await core.Memberships.Where(row => row.UserId == actor && companyIds.Contains(row.CompanyId))
            .Select(row => new { row.CompanyId, row.BusinessUnitId }).ToArrayAsync(ct);
        var createScopes = creation.Where(row => companies.ContainsKey(row.CompanyId)
                && (!row.BusinessUnitId.HasValue || units.GetValueOrDefault(row.BusinessUnitId.Value)?.CompanyId == row.CompanyId)
                && memberships.Any(member => member.CompanyId == row.CompanyId && (member.BusinessUnitId == null || member.BusinessUnitId == row.BusinessUnitId)))
            .Select(row => new { row.CompanyId, row.BusinessUnitId, Company = companies[row.CompanyId], Unit = row.BusinessUnitId is Guid unit ? units[unit].Name : null });
        return Results.Ok(new { ProcurementOnly = await access.IsProcurementOnly(actor, ct), Creation = createScopes,
            NotificationsEnabled = http.RequestServices.GetRequiredService<IConfiguration>().GetValue<bool>("Procurement:NotificationsEnabled"),
            Projects = projects.Select(row => new { row.Id, row.Code, row.Name, row.CompanyId, row.BusinessUnitId, row.ProjectType,
                Company = companies.GetValueOrDefault(row.CompanyId), Unit = row.BusinessUnitId is Guid unit ? units.GetValueOrDefault(unit)?.Name : null,
                Grants = grants[row.Id].Select(grant => new { Key = Keys[grant.Action], Reach = grant.Reach.ToString() }).OrderBy(grant => grant.Key) }) });
    }

    private static async Task<IResult> Participants(Guid id, string kind, Guid? proposalId, HttpContext http, ProcurementAccess access, ProcurementDbContext db,
        FoundationDbContext core, TimeProvider time, CancellationToken ct)
    {
        var (gate, action) = kind switch
        {
            "controller" => (ProcurementAction.ProposalWrite, ProcurementAction.ProposalSignController),
            "site-lead" => (ProcurementAction.ProposalWrite, ProcurementAction.ProposalSignSiteLead),
            "director" => (ProcurementAction.ProposalWrite, ProcurementAction.ProposalSignDirector),
            "norm" => (ProcurementAction.NormWrite, ProcurementAction.NormApprove),
            "norm-price" => (ProcurementAction.NormPrice, ProcurementAction.NormApprove),
            "pricer" => (ProcurementAction.NormWrite, ProcurementAction.NormPrice),
            "catalog" => (ProcurementAction.CatalogRequest, ProcurementAction.CatalogApprove),
            "quotation" => (ProcurementAction.EvaluationWrite, ProcurementAction.EvaluationApprove),
            "payment" => (ProcurementAction.PaymentWrite, ProcurementAction.PaymentApprove),
            "buyer" => (ProcurementAction.ProposalAssign, ProcurementAction.EvaluationWrite),
            _ => ((ProcurementAction)(-1), (ProcurementAction)(-1))
        };
        var scopes = await access.Scope(http.User, gate, ct);
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        if (!scopes.Any(row => row.ProjectId == id && row.Reach == ProcurementReach.Project)
            && (!proposalId.HasValue || !await access.Proposals(actor, scopes).AnyAsync(row => row.Id == proposalId && row.ProjectId == id, ct)))
            return Results.NotFound();
        var project = await db.Set<Project>().Where(row => row.Id == id).SingleAsync(ct);
        var now = time.GetUtcNow();
        var candidates = await (from grant in db.Set<ProcurementProjectGrant>()
                                join enrollment in db.Set<ProcurementEnrollment>() on grant.UserId equals enrollment.UserId
                                where grant.ProjectId == id && grant.CompanyId == project.CompanyId && grant.BusinessUnitId == project.BusinessUnitId
                                    && grant.Action == action && grant.RevokedAt == null && grant.GrantedAt <= now
                                    && enrollment.RevokedAt == null && enrollment.GrantedAt <= now
                                    && (grant.Reach == ProcurementReach.Project || kind == "buyer" && grant.Reach == ProcurementReach.Assigned)
                                select grant.UserId).Distinct().ToArrayAsync(ct);
        var people = await core.Users.Where(user => candidates.Contains(user.Id) && user.Active && !user.MustChangePassword
                && core.Memberships.Any(member => member.UserId == user.Id && member.CompanyId == project.CompanyId
                    && (member.BusinessUnitId == null || member.BusinessUnitId == project.BusinessUnitId)))
            .OrderBy(user => user.DisplayName).ThenBy(user => user.Id).Take(200).Select(user => new { user.Id, user.DisplayName }).ToArrayAsync(ct);
        return Results.Ok(people);
    }

    private static async Task<IResult> MyEvidence(Guid id, string kind, Guid? targetId, HttpContext http, ProcurementAccess access, ProcurementDbContext db,
        FoundationDbContext core, CancellationToken ct)
    {
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var grants = (await access.WorkspaceActions(actor, ct)).Where(row => row.ProjectId == id).Select(row => row.Action).ToHashSet();
        var type = kind switch
        {
            "signature" when grants.Overlaps([ProcurementAction.ProposalWrite, ProcurementAction.ProposalSignController,
                ProcurementAction.ProposalSignSiteLead, ProcurementAction.ProposalSignDirector, ProcurementAction.NormApprove,
                ProcurementAction.CatalogApprove, ProcurementAction.EvaluationApprove, ProcurementAction.PaymentApprove]) => ProcurementApprovalAccess.SignatureResource,
            "receipt" when grants.Contains(ProcurementAction.ReceiptConfirm) && grants.Contains(ProcurementAction.AttachmentWrite) => "procurement-receipt",
            "inspection" when grants.Contains(ProcurementAction.InspectionWrite) && grants.Contains(ProcurementAction.AttachmentWrite) => "procurement-inspection",
            _ => null
        };
        if (type is null) return Results.NotFound();
        var project = await db.Set<Project>().SingleAsync(row => row.Id == id, ct);
        var files = await core.Files.Where(row => row.OwnerId == actor && row.CompanyId == project.CompanyId
                && row.BusinessUnitId == project.BusinessUnitId && row.ResourceType == type && row.State == "Ready")
            .OrderByDescending(row => row.UpdatedAt).ThenBy(row => row.Id).Take(150).Select(row => new { row.Id, row.Name }).ToArrayAsync(ct);
        var ids = files.Select(row => row.Id).ToArray();
        var blocked = await db.Set<ProcurementDocument>().Where(row => ids.Contains(row.Id) &&
                (row.ProjectId != id || row.ArchivedAt != null || targetId.HasValue && row.TargetId != targetId))
            .Select(row => row.Id).ToArrayAsync(ct);
        return Results.Ok(files.Where(row => !blocked.Contains(row.Id)).Take(100));
    }

    private static async Task<IResult> Units(Guid id, HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
    {
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        if (!(await access.WorkspaceActions(actor, ct)).Any(row => row.ProjectId == id
            && row.Action is ProcurementAction.CatalogRead or ProcurementAction.CatalogRequest or ProcurementAction.CatalogMaintain)) return Results.NotFound();
        return Results.Ok(await db.Set<MaterialUnit>().OrderBy(row => row.Code).ThenBy(row => row.Id).Take(500)
            .Select(row => new { row.Id, row.Code, row.Name }).ToArrayAsync(ct));
    }
}
