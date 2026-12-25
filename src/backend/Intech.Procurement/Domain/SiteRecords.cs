namespace Intech.Procurement.Domain;

public sealed class ProjectMaterial : IVersionedProcurementRecord
{
    public Guid ProjectId { get; init; }
    public Guid MaterialId { get; init; }
    public bool? IsAvailableFromStock { get; set; }
    public decimal? LowStockThreshold { get; set; }
    public DateOnly? OrderBy { get; set; }
    public long Version { get; set; }
}

public sealed class Inspection
{
    public Guid Id { get; init; }
    public Guid ProjectId { get; init; }
    public Guid? ProposalLineId { get; init; }
    public Guid? RecordedBy { get; init; }
    public DateTimeOffset? RecordedAt { get; init; }
    public required string Finding { get; init; }
}

public sealed class InspectionEvidence
{
    public Guid InspectionId { get; init; }
    public Guid AssetId { get; init; }
}
