using Intech.BuildingBlocks.Core;

namespace Intech.Sales.Domain;

public sealed class OpportunityDraft : Versioned
{
    public Guid UserId { get; set; }
    public Guid? CompanyId { get; set; }
    public Guid? BusinessUnitId { get; set; }
    public string Payload { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? PromotedOpportunityId { get; set; }
    public bool Discarded { get; set; }
}
