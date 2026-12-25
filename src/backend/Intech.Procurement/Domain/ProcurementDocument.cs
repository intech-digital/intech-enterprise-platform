namespace Intech.Procurement.Domain;

public sealed class ProcurementDocument : IVersionedProcurementRecord
{
    public Guid Id { get; init; }
    public Guid ProjectId { get; init; }
    public Guid TargetId { get; init; }
    public required string Kind { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public long Version { get; set; }
}
