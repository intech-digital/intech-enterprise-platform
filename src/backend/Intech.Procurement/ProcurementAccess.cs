using System.Security.Claims;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Procurement;

public sealed record ProjectActionScope(Guid ProjectId, ProcurementReach Reach);
public sealed record ScopedProcurementAction(Guid ProjectId, ProcurementAction Action, ProcurementReach Reach);
public sealed record ProjectCreationScope(Guid CompanyId, Guid? BusinessUnitId, string CompanyCode, string Company, string? Unit);

public sealed class ProcurementAccess(ProcurementDbContext db, FoundationDbContext core, TimeProvider clock)
{
    public const string RoleModule = "procurement";
    public const string RoleScope = "project";
    /// <summary>Scope of a role assignment that covers every active project of every active company.</summary>
    public static readonly Guid AllProjects = Guid.Empty;
    private static readonly HashSet<ProcurementAction> SigningActions = [ProcurementAction.CatalogApprove, ProcurementAction.NormApprove,
        ProcurementAction.ProposalSignController, ProcurementAction.ProposalSignSiteLead, ProcurementAction.ProposalSignDirector,
        ProcurementAction.EvaluationApprove, ProcurementAction.InspectionApprove, ProcurementAction.PaymentApprove];
    private static readonly IReadOnlyDictionary<string, ProcurementAction> ActionsByCode =
        ProcurementPermissions.Catalog.ToDictionary(row => row.Key, row => row.Action, StringComparer.Ordinal);
    public static Guid? Subject(ClaimsPrincipal principal) =>
        principal.Identity?.IsAuthenticated == true && principal.FindFirstValue("mustChange") != "true"
        && Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) && id != Guid.Empty
            ? id
            : null;

    public async Task<ProjectActionScope[]> Scope(ClaimsPrincipal principal, ProcurementAction action, CancellationToken ct)
    {
        var subject = Subject(principal);
        return subject.HasValue ? await ScopeForCurrentAccount(subject.Value, action, ct) : [];
    }

    public async Task<Guid[]> ProjectIds(ClaimsPrincipal principal, ProcurementAction action, CancellationToken ct) =>
        (await Scope(principal, action, ct)).Where(scope => scope.Reach == ProcurementReach.Project)
            .Select(scope => scope.ProjectId).Distinct().ToArray();

    public async Task<Guid[]> ProposalDraftProjects(ClaimsPrincipal principal, CancellationToken ct) =>
        (await Scope(principal, ProcurementAction.ProposalWrite, ct))
            .Where(scope => scope.Reach is ProcurementReach.Project or ProcurementReach.Owner)
            .Select(scope => scope.ProjectId).Distinct().ToArray();

    public async Task<bool> HasModule(ClaimsPrincipal principal, CancellationToken ct)
    {
        var id = Subject(principal);
        return id.HasValue && await HasModuleForAccount(id.Value, ct);
    }

    public async Task<bool> IsProcurementOnly(Guid userId, CancellationToken ct) =>
        await db.Set<ProcurementEnrollment>().AnyAsync(row => row.UserId == userId && row.ProcurementOnly, ct)
            && !await HasFullAuthority(userId, ct);

    public Task<ScopedProcurementAction[]> WorkspaceActions(Guid userId, CancellationToken ct) => CurrentActions(userId, null, ct);

    public async Task<bool> HasFullAuthority(Guid userId, CancellationToken ct) =>
        await Account(userId, ct) is { } user && CorePolicy.FullAuthority(user);

    public async Task<ProjectCreationScope[]> CreationScopes(Guid userId, CancellationToken ct)
    {
        if (await HasFullAuthority(userId, ct))
        {
            var activeCompanies = await core.Companies.Where(row => row.Active).Select(row => new { row.Id, row.Code, row.Name }).ToArrayAsync(ct);
            var activeUnits = (await core.BusinessUnits.Where(row => row.Active).Select(row => new { row.Id, row.CompanyId, row.Name })
                .ToArrayAsync(ct)).ToLookup(row => row.CompanyId);
            return activeCompanies.SelectMany(company => activeUnits[company.Id].Select(unit => new ProjectCreationScope(company.Id, unit.Id, company.Code, company.Name, unit.Name))
                    .Prepend(new(company.Id, null, company.Code, company.Name, null)))
                .OrderBy(row => row.Company).ThenBy(row => row.Unit).ThenBy(row => row.CompanyId).ThenBy(row => row.BusinessUnitId).ToArray();
        }
        var now = clock.GetUtcNow();
        var grants = await db.Set<ProjectCreationGrant>().Where(row => row.UserId == userId && row.RevokedAt == null && row.GrantedAt <= now)
            .Select(row => new { row.CompanyId, row.BusinessUnitId }).Distinct().ToArrayAsync(ct);
        if (grants.Length == 0) return [];

        var companyIds = grants.Select(row => row.CompanyId).Distinct().ToArray();
        var unitIds = grants.Select(row => row.BusinessUnitId).OfType<Guid>().Distinct().ToArray();
        var companies = await core.Companies.Where(row => row.Active && companyIds.Contains(row.Id))
            .Select(row => new { row.Id, row.Code, row.Name }).ToDictionaryAsync(row => row.Id, ct);
        var units = await core.BusinessUnits.Where(row => row.Active && unitIds.Contains(row.Id))
            .Select(row => new { row.Id, row.CompanyId, row.Name }).ToDictionaryAsync(row => row.Id, ct);
        var memberships = await core.Memberships.Where(row => row.UserId == userId && companyIds.Contains(row.CompanyId))
            .Select(row => new { row.CompanyId, row.BusinessUnitId }).ToArrayAsync(ct);

        return grants.Where(row => companies.ContainsKey(row.CompanyId)
                && (!row.BusinessUnitId.HasValue || units.GetValueOrDefault(row.BusinessUnitId.Value)?.CompanyId == row.CompanyId)
                && memberships.Any(member => member.CompanyId == row.CompanyId && (member.BusinessUnitId == null || member.BusinessUnitId == row.BusinessUnitId)))
            .Select(row => new ProjectCreationScope(row.CompanyId, row.BusinessUnitId, companies[row.CompanyId].Code,
                companies[row.CompanyId].Name, row.BusinessUnitId is Guid unit ? units[unit].Name : null))
            .OrderBy(row => row.Company).ThenBy(row => row.Unit).ThenBy(row => row.CompanyId).ThenBy(row => row.BusinessUnitId).ToArray();
    }

    // Receipts already identify projects created before creator visibility was available.
    // This lookup is for the project catalog only and leaves action scopes untouched.
    public async Task<Guid[]> CreatedProjectIds(Guid userId, CancellationToken ct, ProjectCreationScope[]? scopes = null)
    {
        scopes ??= await CreationScopes(userId, ct);
        if (scopes.Length == 0) return [];
        var eligible = scopes.Select(row => (row.CompanyId, row.BusinessUnitId)).ToHashSet();
        var created = await (from receipt in db.Set<CommandReceipt>()
                             join project in db.Set<Project>() on receipt.ResultId equals (Guid?)project.Id
                             where receipt.ActorId == userId && receipt.Action == ProjectCreationGrant.CreateAction
                                 && receipt.TargetId == project.CompanyId && project.ArchivedAt == null
                             select new { project.Id, project.CompanyId, project.BusinessUnitId }).ToArrayAsync(ct);
        return created.Where(row => eligible.Contains((row.CompanyId, row.BusinessUnitId))).Select(row => row.Id).Distinct().ToArray();
    }

    public async Task<Guid[]> NotificationRecipients(Guid proposalId, IReadOnlyCollection<Guid> candidates, CancellationToken ct)
    {
        var projectId = await db.Set<Proposal>().Where(row => row.Id == proposalId && row.RevokedAt == null && row.ArchivedAt == null)
            .Select(row => (Guid?)row.ProjectId).SingleOrDefaultAsync(ct);
        if (!projectId.HasValue)
            return [];

        var recipients = new List<Guid>();
        foreach (var candidate in candidates.Distinct())
        {
            var notice = await ScopeForCurrentAccount(candidate, ProcurementAction.NotificationRead, ct);
            if (!notice.Any(scope => scope.ProjectId == projectId && scope.Reach == ProcurementReach.Project))
                continue;

            var scopes = await ScopeForCurrentAccount(candidate, ProcurementAction.ProposalRead, ct);
            if (await Proposals(candidate, scopes).AnyAsync(row => row.Id == proposalId, ct))
                recipients.Add(candidate);
        }
        return recipients.ToArray();
    }

    /// <summary>
    /// People who were given every one of these rights in the project and can use them now. Accounts with full authority are left out:
    /// they may do everything, but the work is not theirs.
    /// </summary>
    public async Task<Guid[]> Holders(Guid projectId, ProcurementAction[] actions, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var first = actions[0];
        var direct = await db.Set<ProcurementProjectGrant>().Where(row => row.ProjectId == projectId && row.Action == first && row.GrantedAt <= now && row.RevokedAt == null)
            .Select(row => row.UserId).Distinct().ToArrayAsync(ct);
        var key = ProcurementPermissions.Catalog.Single(row => row.Action == first).Key;
        var byRole = await (from assignment in core.ScopedRoleAssignments
                            join role in core.ScopedRoles on assignment.RoleId equals role.Id
                            where assignment.GrantedAt <= now && role.Active && role.Module == RoleModule && role.ScopeKind == RoleScope
                                && (assignment.ScopeId == projectId || assignment.ScopeId == AllProjects) && role.Permissions.Contains(key)
                            select assignment.UserId).Distinct().ToArrayAsync(ct);
        List<Guid> result = [];
        foreach (var user in direct.Union(byRole).Order())
        {
            if (await HasFullAuthority(user, ct)) continue;
            var held = (await WorkspaceActions(user, ct)).Where(row => row.ProjectId == projectId && row.Reach == ProcurementReach.Project).Select(row => row.Action).ToHashSet();
            if (actions.All(held.Contains)) result.Add(user);
        }
        return [.. result];
    }

    public IQueryable<Proposal> Proposals(Guid userId, ProjectActionScope[] scopes)
    {
        var projectIds = scopes.Where(scope => scope.Reach == ProcurementReach.Project).Select(scope => scope.ProjectId).ToArray();
        var assignedIds = scopes.Where(scope => scope.Reach == ProcurementReach.Assigned).Select(scope => scope.ProjectId).ToArray();
        var ownedIds = scopes.Where(scope => scope.Reach == ProcurementReach.Owner).Select(scope => scope.ProjectId).ToArray();
        return db.Set<Proposal>().Where(row =>
            projectIds.Contains(row.ProjectId)
            || (assignedIds.Contains(row.ProjectId) && db.Set<ProposalBuyer>().Any(link => link.ProposalId == row.Id && link.BuyerId == userId))
            || (ownedIds.Contains(row.ProjectId) && db.Set<ProposalRevision>().Any(revision =>
                revision.ProposalId == row.Id && revision.Revision == 1 && revision.RecordedBy == userId)));
    }

    public async Task<bool> CanAssignSigner(Guid actorId, Guid projectId, ProcurementAction action, CancellationToken ct) =>
        (await ScopeForCurrentAccount(actorId, action, ct)).Any(scope => scope.ProjectId == projectId && scope.Reach == ProcurementReach.Project);

    public async Task<bool> CanAssignBuyer(Guid actorId, Guid projectId, CancellationToken ct) =>
        (await ScopeForCurrentAccount(actorId, ProcurementAction.EvaluationWrite, ct)).Any(scope =>
            scope.ProjectId == projectId && scope.Reach is ProcurementReach.Project or ProcurementReach.Assigned);

    /// <summary>
    /// The requester confirms their own delivery. People who administer the project may confirm for them,
    /// and an unknown requester leaves it to anyone holding the receipt right.
    /// </summary>
    public async Task<bool> CanConfirmReceipt(ClaimsPrincipal principal, Guid proposalId, CancellationToken ct)
    {
        if (Subject(principal) is not Guid actor) return false;
        async Task<bool> Holds(ProcurementAction action) =>
            await Proposals(actor, await ScopeForCurrentAccount(actor, action, ct)).AnyAsync(row => row.Id == proposalId, ct);
        var (known, requester) = await Requester(proposalId, ct);
        if (known && requester == actor) return await Holds(ProcurementAction.ProposalRead);
        return await Holds(ProcurementAction.ReceiptConfirm) && (!known || await Holds(ProcurementAction.ProjectAccessManage));
    }

    private async Task<(bool Known, Guid? User)> Requester(Guid proposalId, CancellationToken ct)
    {
        var imported = await (from attribution in db.Set<LegacyProposalAttribution>()
                              join revision in db.Set<ProposalRevision>() on attribution.ProposalRevisionId equals revision.Id
                              where revision.ProposalId == proposalId
                              orderby revision.Revision
                              select new { attribution.RequestedById }).FirstOrDefaultAsync(ct);
        var requester = imported is not null ? imported.RequestedById
            : await db.Set<ProposalRevision>().Where(row => row.ProposalId == proposalId && row.Revision == 1)
                .Select(row => row.RecordedBy).SingleOrDefaultAsync(ct);
        // A former employee cannot confirm any more, so their deliveries must not stay open.
        return requester is Guid id && await core.Users.AnyAsync(user => user.Id == id && user.Active, ct) ? (true, id) : (false, null);
    }

    private async Task<bool> HasModuleForAccount(Guid userId, CancellationToken ct)
    {
        var account = await Account(userId, ct);
        return account is not null && (CorePolicy.FullAuthority(account) || await HasEnrollment(userId, ct));
    }

    private Task<CoreUser?> Account(Guid userId, CancellationToken ct) => core.Users.AsNoTracking()
        .SingleOrDefaultAsync(user => user.Id == userId && user.Active && !user.MustChangePassword, ct);

    private Task<bool> HasEnrollment(Guid userId, CancellationToken ct) =>
        CurrentEnrollments(db, clock.GetUtcNow()).AnyAsync(row => row.UserId == userId, ct);

    public static IQueryable<ProcurementEnrollment> CurrentEnrollments(ProcurementDbContext db, DateTimeOffset now) =>
        db.Set<ProcurementEnrollment>().Where(row => row.GrantedAt <= now && row.RevokedAt == null);

    private async Task<ProjectActionScope[]> ScopeForCurrentAccount(Guid userId, ProcurementAction action, CancellationToken ct)
        => (await CurrentActions(userId, action, ct)).Select(grant => new ProjectActionScope(grant.ProjectId, grant.Reach)).Distinct().ToArray();

    private async Task<ScopedProcurementAction[]> CurrentActions(Guid userId, ProcurementAction? action, CancellationToken ct)
    {
        if (action.HasValue && !Enum.IsDefined(action.Value)) return [];
        var account = await Account(userId, ct);
        if (account is null) return [];
        if (CorePolicy.FullAuthority(account)) return await FullProjectActions(action, ct);
        return await GrantedActions(userId, action, ct);
    }

    /// <summary>Rights an account has been granted, for reconciliation. Never use this to authorize: it ignores whether the account may sign in.</summary>
    public Task<ScopedProcurementAction[]> ConfiguredActions(Guid userId, CancellationToken ct) => GrantedActions(userId, null, ct);

    private async Task<ScopedProcurementAction[]> GrantedActions(Guid userId, ProcurementAction? action, CancellationToken ct)
    {
        if (!await HasEnrollment(userId, ct)) return [];

        var now = clock.GetUtcNow();
        var grants = await (from grant in db.Set<ProcurementProjectGrant>()
                            join project in db.Set<Project>() on grant.ProjectId equals project.Id
                            where grant.UserId == userId && (!action.HasValue || grant.Action == action) && grant.GrantedAt <= now
                                && grant.RevokedAt == null && grant.CompanyId == project.CompanyId
                                && grant.BusinessUnitId == project.BusinessUnitId && project.ArchivedAt == null
                            select new { project.Id, project.CompanyId, project.BusinessUnitId, grant.Reach, grant.Action }).ToListAsync(ct);
        var assigned = await (from assignment in core.ScopedRoleAssignments
                              join role in core.ScopedRoles on assignment.RoleId equals role.Id
                              where assignment.UserId == userId && assignment.GrantedAt <= now && role.Active
                                  && role.Module == RoleModule && role.ScopeKind == RoleScope
                              select new { assignment.ScopeId, role.Permissions }).ToArrayAsync(ct);
        var everywhere = assigned.Where(row => row.ScopeId == AllProjects).SelectMany(row => row.Permissions).Distinct()
            .Where(ActionsByCode.ContainsKey).Select(permission => ActionsByCode[permission])
            .Where(right => !action.HasValue || action.Value == right).ToArray();
        var portfolio = everywhere.Length == 0 ? [] : await PortfolioActions(everywhere, ct);
        if (assigned.Length > 0)
        {
            var ids = assigned.Select(row => row.ScopeId).Distinct().ToArray();
            var projects = await db.Set<Project>().Where(row => ids.Contains(row.Id) && row.ArchivedAt == null)
                .Select(row => new { row.Id, row.CompanyId, row.BusinessUnitId }).ToDictionaryAsync(row => row.Id, ct);
            foreach (var assignment in assigned)
                if (projects.TryGetValue(assignment.ScopeId, out var project))
                    foreach (var permission in assignment.Permissions)
                        if (ActionsByCode.TryGetValue(permission, out var right) && (!action.HasValue || action.Value == right))
                            grants.Add(new { project.Id, project.CompanyId, project.BusinessUnitId, Reach = ProcurementReach.Project, Action = right });
        }
        if (grants.Count == 0)
            return portfolio;

        var memberships = await (from member in core.Memberships
                                 join company in core.Companies on member.CompanyId equals company.Id
                                 where member.UserId == userId && company.Active
                                 select new { member.CompanyId, member.BusinessUnitId }).ToListAsync(ct);
        var unitIds = grants.Where(row => row.BusinessUnitId.HasValue).Select(row => row.BusinessUnitId!.Value).Distinct().ToArray();
        var units = await core.BusinessUnits.Where(unit => unit.Active && unitIds.Contains(unit.Id))
            .Select(unit => new { unit.Id, unit.CompanyId }).ToDictionaryAsync(unit => unit.Id, unit => unit.CompanyId, ct);

        return grants.Where(grant => memberships.Any(member => member.CompanyId == grant.CompanyId
                    && (member.BusinessUnitId == null || member.BusinessUnitId == grant.BusinessUnitId))
                && (!grant.BusinessUnitId.HasValue
                    || (units.TryGetValue(grant.BusinessUnitId.Value, out var company) && company == grant.CompanyId)))
            .Where(grant => Enum.IsDefined(grant.Action)).Select(grant => new ScopedProcurementAction(grant.Id, grant.Action, EffectiveReach(grant.Action, grant.Reach)))
            .Concat(portfolio).Distinct().ToArray();
    }

    // Purchasing staff work on every record of a project granted to them. Signing keeps the granted reach.
    public static ProcurementReach EffectiveReach(ProcurementAction action, ProcurementReach reach) =>
        reach == ProcurementReach.Assigned && !SigningActions.Contains(action) ? ProcurementReach.Project : reach;

    private Task<ScopedProcurementAction[]> FullProjectActions(ProcurementAction? action, CancellationToken ct) =>
        PortfolioActions(action.HasValue ? [action.Value] : ProcurementPermissions.Catalog.Select(entry => entry.Action).ToArray(), ct);

    private async Task<ScopedProcurementAction[]> PortfolioActions(ProcurementAction[] actions, CancellationToken ct)
    {
        var companies = (await core.Companies.Where(row => row.Active).Select(row => row.Id).ToArrayAsync(ct)).ToHashSet();
        var units = await core.BusinessUnits.Where(row => row.Active).ToDictionaryAsync(row => row.Id, row => row.CompanyId, ct);
        var projects = await db.Set<Project>().Where(row => row.ArchivedAt == null)
            .Select(row => new { row.Id, row.CompanyId, row.BusinessUnitId }).ToArrayAsync(ct);
        return projects.Where(row => companies.Contains(row.CompanyId)
                && (row.BusinessUnitId is null || units.TryGetValue(row.BusinessUnitId.Value, out var company) && company == row.CompanyId))
            .SelectMany(row => actions.Select(right => new ScopedProcurementAction(row.Id, right, ProcurementReach.Project))).ToArray();
    }
}
