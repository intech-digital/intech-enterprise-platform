namespace Intech.Procurement.Domain;

public sealed class TrackingEvent
{
    public Guid Id { get; init; }
    public Guid ProposalLineId { get; init; }
    public long Version { get; init; }
    public required string Action { get; init; }
    public Guid ActorId { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
    public DateOnly? RequestedOn { get; init; }
    public DateOnly? OrderedOn { get; init; }
    public DateOnly? CommittedOn { get; init; }
    public DateOnly? PromisedOn { get; init; }
    public DateOnly? DeliveredOn { get; init; }
    public DateTimeOffset? HandedOverAt { get; init; }
}
