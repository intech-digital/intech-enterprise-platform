namespace Intech.Procurement.Domain;

/// <summary>A work item or material group of one immutable norm revision. GroupKey stays the same across revisions.</summary>
public sealed class NormGroup
{
    public Guid RevisionId { get; init; }
    public Guid GroupKey { get; init; }
    public Guid? ParentKey { get; init; }
    public int Position { get; init; }
    public string? Number { get; init; }
    public required string Name { get; init; }
    public string? Note { get; init; }
}

/// <summary>The single editable working copy of a project's norm. Submitting it writes an immutable NormRevision.</summary>
public sealed class NormDraft : IVersionedProcurementRecord
{
    public Guid Id { get; init; }
    public Guid ProjectId { get; init; }
    public Guid? BaseRevisionId { get; init; }
    public string? SourceNumber { get; set; }
    public string? ChangeReason { get; set; }
    public required string Content { get; set; }
    public Guid UpdatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long Version { get; set; }
}

/// <summary>Append-only record of a material code replacement on a norm line.</summary>
public sealed class NormLineChange
{
    public Guid Id { get; init; }
    public Guid ProjectId { get; init; }
    public Guid LineKey { get; init; }
    public Guid? SplitLineKey { get; init; }
    public Guid? OldMaterialId { get; init; }
    public Guid? NewMaterialId { get; init; }
    public required string OldCode { get; init; }
    public required string NewCode { get; init; }
    public string? OldUnit { get; init; }
    public string? NewUnit { get; init; }
    public string? Reason { get; init; }
    public Guid RecordedBy { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
}

/// <summary>How much of a proposal line is charged to one norm line.</summary>
public sealed class ProposalLineAllocation
{
    public Guid Id { get; init; }
    public Guid ProposalLineId { get; init; }
    public Guid NormLineId { get; init; }
    public Guid LineKey { get; init; }
    public decimal Quantity { get; init; }
    public decimal? NormQuantity { get; init; }
    public decimal? PriorQuantity { get; init; }
}
