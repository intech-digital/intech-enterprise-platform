namespace Intech.Procurement.Domain;

public sealed class NormRevision
{
    public Guid Id { get; init; }
    public Guid ProjectId { get; init; }
    public Guid? PreviousRevisionId { get; init; }
    public int Revision { get; init; }
    public string? SourceNumber { get; init; }
    public string? ChangeReason { get; init; }
    public Guid? RecordedBy { get; init; }
    public DateTimeOffset? RecordedAt { get; init; }
}

public sealed class NormLine
{
    public Guid Id { get; init; }
    /// <summary>Identity of the line across revisions. It is independent of the material code.</summary>
    public Guid LineKey { get; init; } = Guid.NewGuid();
    public Guid? GroupKey { get; init; }
    public Guid RevisionId { get; init; }
    public Guid? MaterialId { get; init; }
    public int Position { get; init; }
    public required string MaterialCode { get; init; }
    public string? Number { get; init; }
    public string? DescriptionSnapshot { get; init; }
    public string? Specification { get; init; }
    public string? Brand { get; init; }
    public string? Origin { get; init; }
    public string? Category { get; init; }
    public string? UnitSnapshot { get; init; }
    public decimal? ContractQuantity { get; init; }
    /// <summary>Original contract quantity text when it is not a plain number, such as "Lot".</summary>
    public string? ContractQuantityText { get; init; }
    /// <summary>Approved shop-drawing quantity (BVTC). Null means no limit was stated, which differs from zero.</summary>
    public decimal? Quantity { get; init; }
    public string? QuantityText { get; init; }
    public string? Note { get; init; }
    public int? SourceRow { get; init; }
    public decimal? ReferencePrice { get; init; }
    public decimal? AmountSnapshot { get; init; }
    public Guid? PricingActorId { get; init; }
}

public sealed class Proposal : IVersionedProcurementRecord
{
    public Guid Id { get; init; }
    public Guid ProjectId { get; init; }
    public string? BusinessNumber { get; set; }
    /// <summary>Order number typed by purchasing ("Số lệnh"); the first part of every supplier order code.</summary>
    public string? OrderNumber { get; set; }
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
