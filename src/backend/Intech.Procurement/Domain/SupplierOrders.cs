namespace Intech.Procurement.Domain;

/// <summary>
/// What purchasing records about one supplier's order inside a proposal. The order itself follows from the approved
/// comparison, so a row exists only once somebody has something to record.
/// </summary>
public sealed class SupplierOrder : IVersionedProcurementRecord
{
    public Guid Id { get; init; }
    public Guid ProposalId { get; init; }
    public Guid SupplierId { get; init; }
    /// <summary>Document kinds somebody ticked as needed or as not applicable. Other kinds follow the usual rule. Neither blocks another step.</summary>
    public string[] NeededKinds { get; set; } = [];
    public string[] SkippedKinds { get; set; } = [];
    public string? Note { get; set; }
    public long Version { get; set; }
}

public sealed class OrderDocument : IVersionedProcurementRecord
{
    public Guid Id { get; init; }
    public Guid OrderId { get; init; }
    public required string Kind { get; init; }
    public string? Number { get; set; }
    public DateOnly? IssuedOn { get; set; }
    public decimal? Amount { get; set; }
    public string? Note { get; set; }
    public Guid RecordedBy { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
    public Guid? RemovedBy { get; set; }
    public DateTimeOffset? RemovedAt { get; set; }
    public long Version { get; set; }
}

/// <summary>One delivery of a document to its receiving party. A returned document gets a new row when it is sent again.</summary>
public sealed class OrderHandover
{
    public Guid Id { get; init; }
    public Guid DocumentId { get; init; }
    public int Position { get; init; }
    public string? OrderCode { get; init; }
    public Guid SentBy { get; init; }
    public DateTimeOffset SentAt { get; init; }
    public string? Note { get; init; }
    /// <summary>Null while waiting, then "received" or "returned".</summary>
    public string? Outcome { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? Reason { get; set; }
}

/// <summary>A change that no other record keeps: what is needed, the order note and corrected paper details. Rows are only added.</summary>
public sealed class OrderEvent
{
    public Guid Id { get; init; }
    public Guid OrderId { get; init; }
    public required string Action { get; init; }
    public string? Kind { get; init; }
    public Guid? DocumentId { get; init; }
    public string? Detail { get; init; }
    public Guid ActorId { get; init; }
    public DateTimeOffset At { get; init; }
}

/// <param name="Usual">Shown in every checklist, the other kinds only when somebody needs them.</param>
/// <param name="AfterDelivery">Counts as missing only once goods have been delivered.</param>
public sealed record OrderDocumentKind(string Key, string Name, bool Records = false, bool Usual = false, bool AfterDelivery = false);

public static class OrderDocumentKinds
{
    public const string Quotation = "quotation";
    public const string Invoice = "invoice";
    public const string Contract = "contract";
    public const string FrameworkContract = "framework_contract";
    public const string DeliveryNote = "delivery_note";
    public const string Quality = "quality";

    /// <summary>Quality records go to the office administrator; every other paper goes to accounting.</summary>
    public static IReadOnlyList<OrderDocumentKind> All { get; } =
    [
        new(Contract, "Hợp đồng", Usual: true), new(FrameworkContract, "Hợp đồng nguyên tắc"), new("contract_appendix", "Phụ lục hợp đồng"),
        new(Quotation, "Báo giá có dấu", Usual: true), new(Invoice, "Hóa đơn GTGT", Usual: true, AfterDelivery: true),
        new(DeliveryNote, "Biên bản bàn giao", Usual: true, AfterDelivery: true),
        new("acceptance", "Biên bản nghiệm thu", AfterDelivery: true), new(Quality, "Hồ sơ chất lượng (CO, CQ)", Records: true, Usual: true, AfterDelivery: true),
        new("payment_slip", "Giấy nộp tiền"), new("fee_receipt", "Biên lai thu phí"), new("settlement", "Hồ sơ quyết toán"),
        new("other", "Hồ sơ khác")
    ];

    public static OrderDocumentKind? Find(string? key) => All.FirstOrDefault(row => row.Key == key);
}
