namespace Intech.Procurement.Domain;

public sealed class NormRevision
{
    public Guid Id { get; init; }
    public Guid ProjectId { get; init; }
    public Guid? PreviousRevisionId { get; init; }
    public int Revision { get; init; }
    public string? SourceNumber { get; init; }
    public Guid? RecordedBy { get; init; }
    public DateTimeOffset? RecordedAt { get; init; }
}

public sealed class NormLine
{
    public Guid Id { get; init; }
    public Guid RevisionId { get; init; }
    public Guid? MaterialId { get; init; }
    public int Position { get; init; }
    public required string MaterialCode { get; init; }
    public string? DescriptionSnapshot { get; init; }
    public string? UnitSnapshot { get; init; }
    public decimal? Quantity { get; init; }
    public decimal? ReferencePrice { get; init; }
    public decimal? AmountSnapshot { get; init; }
    public Guid? PricingActorId { get; init; }
}

public sealed class Proposal : IVersionedProcurementRecord
{
    public Guid Id { get; init; }
    public Guid ProjectId { get; init; }
    public string? BusinessNumber { get; set; }
    public Guid? ReplacesProposalId { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public long Version { get; set; }
}

public sealed class ProposalBuyer
{
    public Guid ProposalId { get; init; }
    public Guid BuyerId { get; init; }
    public int Position { get; init; }
}

public sealed class ProposalRevision
{
    public Guid Id { get; init; }
    public Guid ProposalId { get; init; }
    public int Revision { get; init; }
    public string? SourceNumber { get; init; }
    public string? Note { get; init; }
    public string? EngineerName { get; init; }
    public string? EngineerPhone { get; init; }
    public string? DeliveryAddress { get; init; }
    public bool? Urgent { get; init; }
    public string? LegacyState { get; init; }
    public Guid? RecordedBy { get; init; }
    public DateOnly? BusinessDate { get; init; }
    public DateTimeOffset? RecordedAt { get; init; }
}

public sealed class ProposalLine
{
    public Guid Id { get; init; }
    public Guid RevisionId { get; init; }
    public Guid? MaterialId { get; init; }
    public int Position { get; init; }
    public required string Description { get; init; }
    public string? UnitSnapshot { get; init; }
    public decimal? RequestedQuantity { get; init; }
    public decimal? NormQuantity { get; init; }
    public decimal? PriorQuantity { get; init; }
    public DateOnly? RequiredOn { get; init; }
    public string? VarianceReason { get; init; }
}

public sealed class Evaluation : IVersionedProcurementRecord
{
    public Guid Id { get; init; }
    public Guid ProposalId { get; init; }
    public string? BusinessNumber { get; init; }
    public long Version { get; set; }
}

public sealed class EvaluationRevision
{
    public Guid Id { get; init; }
    public Guid EvaluationId { get; init; }
    public Guid ProposalId { get; init; }
    public Guid ProposalRevisionId { get; init; }
    public int Revision { get; init; }
    public string? Title { get; init; }
    public string? Note { get; init; }
    public Guid? RecordedBy { get; init; }
    public DateTimeOffset? RecordedAt { get; init; }
}

public sealed class SupplierQuote
{
    public Guid Id { get; init; }
    public Guid EvaluationRevisionId { get; init; }
    public Guid ProposalRevisionId { get; init; }
    public Guid? SupplierId { get; init; }
    public int Position { get; init; }
    public bool Selected { get; init; }
    public required string SupplierSnapshot { get; init; }
    public string? TermsSnapshot { get; init; }
    public string? Currency { get; init; }
    public decimal? Shipping { get; init; }
    public decimal? ShippingTaxRate { get; init; }
    public decimal? Subtotal { get; init; }
    public decimal? Tax { get; init; }
    public decimal? Total { get; init; }
}

public sealed class QuoteLine
{
    public Guid QuoteId { get; init; }
    public Guid ProposalRevisionId { get; init; }
    public Guid ProposalLineId { get; init; }
    public decimal? Quantity { get; init; }
    public decimal? UnitPrice { get; init; }
    public decimal? TaxRate { get; init; }
    public string? QuantityChangeReason { get; init; }
    public string? Note { get; init; }
}

public sealed class CodeRequestRevision
{
    public Guid Id { get; init; }
    public Guid? ProjectId { get; init; }
    public Guid? BatchAnchorRevisionId { get; init; }
    public Guid RequestId { get; init; }
    public int Revision { get; init; }
    public Guid? MaterialId { get; init; }
    public Guid? UnitId { get; init; }
    public required string ProposedCode { get; init; }
    public required string Description { get; init; }
    public Guid? RecordedBy { get; init; }
    public DateTimeOffset? RecordedAt { get; init; }
}
