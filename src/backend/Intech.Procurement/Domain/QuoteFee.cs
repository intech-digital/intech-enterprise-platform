namespace Intech.Procurement.Domain;

public sealed class QuoteFee
{
    public Guid Id { get; init; }
    public Guid QuoteId { get; init; }
    public int Position { get; init; }
    public int? SourceRow { get; init; }
    public required string Description { get; init; }
    public string? Unit { get; init; }
    public decimal Quantity { get; init; }
    public decimal? UnitPrice { get; init; }
    public decimal TaxRate { get; init; }
}
