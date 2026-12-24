using Intech.BuildingBlocks.Core;

namespace Intech.Sales.Domain;

public enum SalesFormKind { Customer, Quote, Care }

public sealed class SalesFormDraft : Versioned
{
    public Guid UserId { get; set; }
    public SalesFormKind Kind { get; set; }
    public Guid? OpportunityId { get; set; }
    public Guid? CompanyId { get; set; }
    public Guid? BusinessUnitId { get; set; }
    public string Payload { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? PromotedId { get; set; }
}
