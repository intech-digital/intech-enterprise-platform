namespace Intech.Procurement.Domain;

public sealed class ProcurementEnrollment : IVersionedProcurementRecord
{
    // Stable issuer of the reviewed Legacy identity import, shared by the importer and Staging login.
    public static readonly Guid LegacyImportIssuer = new("ae459353-5129-51d9-8a36-d599db238eab");

    public Guid UserId { get; init; }
    public bool ProcurementOnly { get; init; }
    public Guid GrantedBy { get; init; }
    public DateTimeOffset GrantedAt { get; init; }
    public Guid? RevokedBy { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public long Version { get; set; }

    public void Revoke(Guid actor, DateTimeOffset at)
    {
        if (actor == Guid.Empty || actor == UserId || at < GrantedAt)
            throw new InvalidOperationException("Invalid procurement revocation");
        if (RevokedAt.HasValue)
            return;
        RevokedBy = actor;
        RevokedAt = at;
    }
}

public sealed class ProcurementProjectGrant : IVersionedProcurementRecord
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public Guid ProjectId { get; init; }
    public Guid CompanyId { get; init; }
    public Guid? BusinessUnitId { get; init; }
    public ProcurementAction Action { get; init; }
    public ProcurementReach Reach { get; init; }
    public Guid GrantedBy { get; init; }
    public DateTimeOffset GrantedAt { get; init; }
    public Guid? RevokedBy { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public long Version { get; set; }

    public void Revoke(Guid actor, DateTimeOffset at)
    {
        if (actor == Guid.Empty || actor == UserId || at < GrantedAt)
            throw new InvalidOperationException("Invalid procurement revocation");
        if (RevokedAt.HasValue)
            return;
        RevokedBy = actor;
        RevokedAt = at;
    }
}

public enum LegacyIdentityStatus
{
    Unresolved,
    Verified,
    Conflict,
    HistoricalOnly
}

public sealed class LegacyIdentityLink : IVersionedProcurementRecord
{
    public Guid Id { get; init; }
    public Guid SourceRecordId { get; init; }
    public required string SourceSystem { get; init; }
    public required string SourceSubject { get; init; }
    public Guid? ErpUserId { get; init; }
    public string? VerifiedEmployeeIdentifier { get; init; }
    public string? HistoricalActorReference { get; init; }
    public LegacyIdentityStatus Status { get; init; }
    public string? ResolutionReference { get; init; }
    public Guid? ReviewedBy { get; init; }
    public DateTimeOffset? ReviewedAt { get; init; }
    public long Version { get; set; }
}
