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
