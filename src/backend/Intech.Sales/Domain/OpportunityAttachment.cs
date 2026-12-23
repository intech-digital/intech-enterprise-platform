namespace Intech.Sales.Domain;

public sealed class OpportunityAttachment
{
    public Guid FileId { get; set; }
    public Guid? DraftId { get; set; }
    public Guid? OpportunityId { get; set; }
    public string Stage { get; set; } = "moi";
}
