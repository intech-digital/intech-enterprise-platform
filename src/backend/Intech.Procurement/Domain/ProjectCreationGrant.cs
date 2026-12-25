namespace Intech.Procurement.Domain;

// Explicit synthetic provisioning for a pre-existing Core organization scope.
public sealed class ProjectCreationGrant
{
    public const string CreateAction = "project.create";

    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public Guid CompanyId { get; init; }
    public Guid? BusinessUnitId { get; init; }
    public Guid GrantedBy { get; init; }
    public DateTimeOffset GrantedAt { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string[]? InitialProjectActions { get; set; }

    public ProcurementProjectGrant[] InitializeProjectAccess(Project project, DateTimeOffset now)
    {
        if (RevokedAt is not null || GrantedAt > now || project.CompanyId != CompanyId || project.BusinessUnitId != BusinessUnitId)
            throw new InvalidOperationException("Invalid project creation scope");

        var actions = InitialProjectActions;
        if (actions is not { Length: > 0 }) return [];
        return ProcurementPermissions.Catalog.Where(permission => actions.Contains(permission.Key, StringComparer.Ordinal))
            .Select(permission => new ProcurementProjectGrant
            {
                Id = Guid.NewGuid(), UserId = UserId, ProjectId = project.Id, CompanyId = CompanyId, BusinessUnitId = BusinessUnitId,
                Action = permission.Action, Reach = ProcurementReach.Project, GrantedBy = GrantedBy, GrantedAt = now,
            }).ToArray();
    }
}
