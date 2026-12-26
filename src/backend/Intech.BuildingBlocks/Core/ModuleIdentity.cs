namespace Intech.BuildingBlocks.Core;

public sealed class SalesModuleAccess
{
    public Guid UserId { get; init; }
    public string Role { get; set; } = "viewer";
    public bool Enabled { get; set; }
}

public sealed class SalesModuleScope
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid UserId { get; init; }
    public Guid CompanyId { get; init; }
    public Guid? BusinessUnitId { get; init; }
}

public sealed class LegacyLogin
{
    public required string NormalizedUsername { get; init; }
    public Guid UserId { get; init; }
    public required string Source { get; init; }
    public string? Verifier { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
}

public sealed class EmployeeProfile
{
    public Guid UserId { get; init; }
    public string? EmployeeCode { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Position { get; set; }
}
