namespace Intech.Procurement.Domain;

/// <summary>A message for one person about an approval round, or about papers of a supplier order. Exactly one of the two is set.</summary>
public sealed class ProcurementNotice
{
    public Guid Id { get; init; }
    public Guid? RoundId { get; init; }
    /// <summary>The first order of the papers. Several orders of one project share a message.</summary>
    public Guid? OrderId { get; init; }
    public Guid[] DocumentIds { get; init; } = [];
    public Guid RecipientId { get; init; }
    public Guid[] ProjectIds { get; init; } = [];
    public ProcurementAction RequiredAction { get; init; }
    public required string Code { get; init; }
    public Guid? StepId { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
}
