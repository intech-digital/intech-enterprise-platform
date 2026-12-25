namespace Intech.Procurement.Domain;

// Explicit synthetic provisioning for a pre-existing Core organization scope.
public sealed class ProjectCreationGrant
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public Guid CompanyId { get; init; }
    public Guid? BusinessUnitId { get; init; }
    public Guid GrantedBy { get; init; }
    public DateTimeOffset GrantedAt { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }
}
