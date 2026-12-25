namespace Intech.Procurement.Domain;

public sealed class ProcurementNotice
{
    public Guid Id { get; init; }
    public Guid RoundId { get; init; }
    public Guid RecipientId { get; init; }
    public Guid[] ProjectIds { get; init; } = [];
    public ProcurementAction RequiredAction { get; init; }
    public required string Code { get; init; }
    public Guid? StepId { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
}
