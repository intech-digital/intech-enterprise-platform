namespace Intech.Procurement.Domain;

public sealed class Stocktake : IVersionedProcurementRecord
{
    public Guid ProjectId { get; init; }
    public long Version { get; set; }
    public string State { get; set; } = "draft";
    public Guid? SubmittedBy { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public Guid? SignatureAssetId { get; set; }
    public string? ReviewNote { get; set; }
}

public sealed class StocktakeLine
{
    public Guid ProjectId { get; init; }
    public Guid MaterialId { get; init; }
    public decimal Balance { get; set; }
    public decimal Physical { get; set; }
    public required string Condition { get; set; }
    public required string Treatment { get; set; }
    public string? Note { get; set; }
    public Guid RecordedBy { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}
