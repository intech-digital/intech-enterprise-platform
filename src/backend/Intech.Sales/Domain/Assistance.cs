namespace Intech.Sales.Domain;

public sealed class CareSummary
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid? BusinessUnitId { get; set; }
    public string Text { get; set; } = "";
    public DateTimeOffset ConsentedAt { get; set; }
}
public sealed class AssistantUsage
{
    public Guid UserId { get; set; }
    public DateOnly Date { get; set; }
    public int Calls { get; set; }
}
