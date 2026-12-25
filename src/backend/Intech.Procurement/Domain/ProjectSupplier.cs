namespace Intech.Procurement.Domain;

public sealed class ProjectSupplier
{
    public Guid ProjectId { get; init; }
    public Guid SupplierId { get; init; }
}
