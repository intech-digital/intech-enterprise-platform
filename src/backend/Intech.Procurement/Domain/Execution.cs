namespace Intech.Procurement.Domain;

public sealed class ApprovalRound : IVersionedProcurementRecord
{
    public Guid Id { get; init; }
    public Guid? NormRevisionId { get; init; }
    public Guid? ProposalRevisionId { get; init; }
    public Guid? EvaluationRevisionId { get; init; }
    public Guid? CodeRequestRevisionId { get; init; }
    public Guid? PaymentRequestRevisionId { get; init; }
    public Guid? PreviousRoundId { get; init; }
    public DateTimeOffset? ClosedAt { get; set; }
    public required string Workflow { get; init; }
    public Guid? SubmittedBy { get; init; }
    public DateTimeOffset? SubmittedAt { get; init; }
    public Guid? SubmitterSignatureAssetId { get; set; }
    public decimal? ApprovedBasisSnapshot { get; init; }
    public long Version { get; set; }
}

public sealed class ApprovalStep
{
    public Guid Id { get; init; }
    public Guid RoundId { get; init; }
    public int Position { get; init; }
    public Guid? AssigneeId { get; init; }
    public string? RoleSnapshot { get; init; }
}

public sealed class ApprovalDecision
{
    public Guid StepId { get; init; }
    public Guid? ActorId { get; init; }
    public string? HistoricalActorReference { get; init; }
    public Guid? SignatureAssetId { get; init; }
    public string? SignatureSourceReference { get; init; }
    public required string Outcome { get; init; }
    public string? Reason { get; init; }
    public DateTimeOffset? RecordedAt { get; init; }
}

public sealed class PurchaseTracking : IVersionedProcurementRecord
{
    public Guid ProposalLineId { get; init; }
    public bool LegacyCancelled { get; init; }
    public DateOnly? RequestedOn { get; set; }
    public DateOnly? OrderedOn { get; set; }
    public DateOnly? CommittedOn { get; set; }
    public bool? QuoteStamped { get; set; }
    public bool? InvoiceReceived { get; set; }
    public DateOnly? PromisedOn { get; set; }
    public DateOnly? DeliveredOn { get; set; }
    public DateTimeOffset? HandedOverAt { get; set; }
    public long Version { get; set; }
}

public sealed class Receipt
{
    public Guid Id { get; init; }
    public Guid ProposalRevisionId { get; init; }
    public Guid? ConfirmedBy { get; init; }
    public DateTimeOffset? ConfirmedAt { get; init; }
    public string? Note { get; init; }
}

public sealed class ReceiptLine
{
    public Guid ReceiptId { get; init; }
    public Guid ProposalRevisionId { get; init; }
    public Guid ProposalLineId { get; init; }
    /// <summary>Received quantity. Null on earlier receipts, which always covered the whole line.</summary>
    public decimal? Quantity { get; init; }
    /// <summary>True on the receipt that finishes the line.</summary>
    public bool Completes { get; init; } = true;
}

public sealed class ReceiptEvidence
{
    public Guid ReceiptId { get; init; }
    public Guid AssetId { get; init; }
}

public sealed class StockMovement
{
    public Guid Id { get; init; }
    public Guid ProjectId { get; init; }
    public Guid? WarehouseId { get; init; }
    public Guid? MaterialId { get; init; }
    public Guid? ReceiptId { get; init; }
    public Guid? ReversesMovementId { get; init; }
    public required string Kind { get; init; }
    public required string UnitSnapshot { get; init; }
    public decimal Quantity { get; init; }
    public decimal? StocktakeQuantity { get; init; }
    public DateOnly? BusinessDate { get; init; }
    public Guid? RecordedBy { get; init; }
    public DateTimeOffset? RecordedAt { get; init; }
}

public sealed class SupplierRating
{
    public Guid EvaluationRevisionId { get; init; }
    public Guid? RatedBy { get; init; }
    public DateTimeOffset? RatedAt { get; init; }
    public int Quality { get; init; }
    public int Schedule { get; init; }
    public string? Note { get; init; }
}

public sealed class PaymentRequest : IVersionedProcurementRecord
{
    public Guid Id { get; init; }
    public string? BusinessNumber { get; init; }
    public long Version { get; set; }
}

public sealed class PaymentRequestRevision
{
    public Guid Id { get; init; }
    public Guid RequestId { get; init; }
    public int Revision { get; init; }
    public Guid? SupplierId { get; init; }
    public required string SupplierSnapshot { get; init; }
    public required string Kind { get; init; }
    public string? SupplierFullName { get; init; }
    public string? SupplierTaxCode { get; init; }
    public string? SupplierAddress { get; init; }
    public string? SupplierBankAccount { get; init; }
    public string? SupplierBank { get; init; }
    public string? Currency { get; init; }
    public string? Note { get; init; }
    public DateOnly? RequestedOn { get; init; }
    public Guid? RecordedBy { get; init; }
    public DateTimeOffset? RecordedAt { get; init; }
}

public sealed class PaymentRequestLine
{
    public Guid Id { get; init; }
    public Guid RevisionId { get; init; }
    public Guid EvaluationRevisionId { get; init; }
    public decimal? TotalSnapshot { get; init; }
    public decimal? OutstandingSnapshot { get; init; }
    public decimal Amount { get; init; }
}

public sealed class PaymentPosting
{
    public Guid Id { get; init; }
    public Guid RequestId { get; init; }
    public Guid RequestRevisionId { get; init; }
    public Guid RecordedBy { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
}

public sealed class PaymentEntry
{
    public Guid Id { get; init; }
    public Guid EvaluationRevisionId { get; init; }
    public Guid? PostingId { get; init; }
    public Guid? RequestRevisionId { get; init; }
    public Guid? RequestLineId { get; init; }
    public Guid? ReversesEntryId { get; init; }
    public string? Kind { get; init; }
    public string? Currency { get; init; }
    public decimal Amount { get; init; }
    public DateOnly? PaidOn { get; init; }
    public Guid? RecordedBy { get; init; }
    public DateTimeOffset? RecordedAt { get; init; }
}

public sealed class PaymentSchedule : IVersionedProcurementRecord
{
    public Guid EvaluationId { get; init; }
    public DateOnly? DueOn { get; set; }
    public long Version { get; set; }
}
