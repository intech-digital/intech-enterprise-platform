namespace Intech.BuildingBlocks.Core;

public abstract class Versioned
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public long Version { get; set; } = 1;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
public sealed class CoreUser : Versioned
{
    public string Username { get; set; } = "";
    public string NormalizedUsername { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Role { get; set; } = "viewer";
    public bool Active { get; set; } = true;
    public bool MustChangePassword { get; set; } = true;
    public long SessionVersion { get; set; } = 1;
    public int FailedAttempts { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    public string? LegacyKey { get; set; }
}
public sealed class Credential
{
    public Guid UserId { get; set; }
    public string Hash { get; set; } = "";
}
public sealed class CoreRole { public string Name { get; set; } = ""; }
public sealed class Company : Versioned
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Active { get; set; } = true;
}
public sealed class BusinessUnit : Versioned
{
    public Guid CompanyId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Line { get; set; } = "";
    public string Location { get; set; } = "";
    public bool Active { get; set; } = true;
}
public sealed class OrganizationEntry : Versioned
{
    public Guid CompanyId { get; init; }
    public required string Kind { get; init; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Active { get; set; } = true;
}
public sealed class EmployeeAffiliation
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid UserId { get; init; }
    public Guid CompanyId { get; init; }
    public Guid? DepartmentId { get; init; }
    public Guid? PositionId { get; init; }
    public string DepartmentKind { get; private init; } = "department";
    public string PositionKind { get; private init; } = "position";
}
public sealed class Membership
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid? BusinessUnitId { get; set; }
}
public sealed class CoreSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public bool Revoked { get; set; }
}
public sealed class AuditEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? ActorId { get; set; }
    public string Action { get; set; } = "";
    public string ResourceType { get; set; } = "";
    public Guid? ResourceId { get; set; }
    public Guid? CompanyId { get; set; }
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
    public string Outcome { get; set; } = "success";
    public string CorrelationId { get; set; } = "";
    public string Details { get; set; } = "{}";
}
