namespace Intech.Procurement.Domain;

public sealed class SourceRecord
{
    public Guid Id { get; init; }
    public required string SourceSystem { get; init; }
    public required string SourceDataset { get; init; }
    public required string Generation { get; init; }
    public required string Collection { get; init; }
    public required string ExternalId { get; init; }
    public required string SourceVersion { get; init; }
    public required string Disposition { get; init; }
    public DateTimeOffset ObservedAt { get; init; }
}

public sealed class SourceLink
{
    public Guid SourceRecordId { get; init; }
    public required string TargetKind { get; init; }
    public Guid TargetId { get; init; }
}

public sealed class CommandReceipt
{
    public Guid ActorId { get; init; }
    public required string Action { get; init; }
    public Guid TargetId { get; init; }
    public Guid IntentId { get; init; }
    public required string Fingerprint { get; init; }
    public Guid? ResultId { get; init; }
    public Guid? RelatedId { get; init; }
    public long? ResultVersion { get; init; }
    public string? ResultState { get; init; }
    public string? Reason { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
}
