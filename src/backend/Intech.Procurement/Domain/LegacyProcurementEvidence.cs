namespace Intech.Procurement.Domain;

public sealed class LegacyProposalAttribution
{
    public Guid ProposalRevisionId { get; init; }
    public Guid? RequestedById { get; init; }
    public string? RequestedByName { get; init; }
    public Guid? CreatedById { get; init; }
    public string SourceRevision { get; init; } = "";
}

public sealed class LegacyEvaluationEvidence
{
    public Guid EvaluationRevisionId { get; init; }
    public string State { get; init; } = "";
    public Guid? SubmittedById { get; init; }
    public string? SubmittedByName { get; init; }
    public DateTimeOffset? SubmittedAt { get; init; }
    public DateTimeOffset? ApprovedAt { get; init; }
    public string Steps { get; init; } = "[]";
    public Guid? SelectedQuoteId { get; init; }
    public decimal? DocumentedTotal { get; init; }
    public decimal? DocumentedPaid { get; init; }
    public int? LedgerEntryCount { get; init; }
    public DateOnly? DueOn { get; init; }
    public string SourceRevision { get; init; } = "";
}

public sealed class LegacyMaterialCatalogRow
{
    public long SourceRevision { get; init; }
    public int Ordinal { get; init; }
    public required string Code { get; init; }
    public required string NormalizedCode { get; init; }
    public string? Name { get; init; }
    public string? Unit { get; init; }
    public required string SourceRow { get; init; }
}

public sealed class LegacyNormCatalogMatch
{
    public Guid NormLineId { get; init; }
    public long SourceRevision { get; init; }
    public int CatalogOrdinal { get; init; }
}

public sealed class LegacyPaymentEvidence
{
    public Guid Id { get; init; }
    public required string BusinessNumber { get; init; }
    public required string Supplier { get; init; }
    public required string Kind { get; init; }
    public required string Reference { get; init; }
    public required string SourceDetails { get; init; }
    public required Guid[] ProjectIds { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateOnly? RequestedOn { get; init; }
    public decimal Amount { get; init; }
    public bool Recorded { get; init; }
    public long SourceRevision { get; init; }
}
