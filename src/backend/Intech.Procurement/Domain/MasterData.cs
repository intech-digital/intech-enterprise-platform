namespace Intech.Procurement.Domain;

public interface IVersionedProcurementRecord
{
    long Version { get; set; }
}

public sealed class Project : IVersionedProcurementRecord
{
    public Guid Id { get; init; }
    public Guid CompanyId { get; init; }
    public Guid? BusinessUnitId { get; init; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    /// <summary>Short name used in supplier order codes.</summary>
    public string? ShortName { get; set; }
    public bool? HasNorm { get; set; }
    public string? ProjectType { get; set; }
    public string? TaxCode { get; set; }
    public string? Address { get; set; }
    public decimal? ContractAfterVat { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public long Version { get; set; }
}

public sealed class Supplier : IVersionedProcurementRecord
{
    public Guid Id { get; init; }
    public required string Name { get; set; }
    public string? FullName { get; set; }
    public string? TaxCode { get; set; }
    public string? Address { get; set; }
    public string? BankAccount { get; set; }
    public string? Bank { get; set; }
    public long Version { get; set; }
}

public sealed class SupplierAlias
{
    public Guid SupplierId { get; init; }
    public required string Name { get; init; }
}

public sealed class MaterialUnit
{
    public Guid Id { get; init; }
    public required string Code { get; init; }
    public required string Name { get; init; }
}

public sealed class Material : IVersionedProcurementRecord
{
    public Guid Id { get; init; }
    public Guid? UnitId { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public long Version { get; set; }
}

public sealed class MaterialAlias
{
    public Guid MaterialId { get; init; }
    public required string Code { get; init; }
}

public sealed class Warehouse
{
    public Guid Id { get; init; }
    public Guid ProjectId { get; init; }
    public required string Code { get; init; }
    public required string Name { get; init; }
}

public sealed class BusinessPolicy
{
    public Guid Id { get; init; }
    public Guid? ProjectId { get; init; }
    public required string Key { get; init; }
    public int Revision { get; init; }
    public required string Settings { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
}
