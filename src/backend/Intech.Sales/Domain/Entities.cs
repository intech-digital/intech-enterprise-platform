using Intech.BuildingBlocks.Core;

namespace Intech.Sales.Domain;

public abstract class SalesRecord : Versioned
{
    public Guid CompanyId { get; set; }
    public Guid? BusinessUnitId { get; set; }
    public Guid ScopeKey { get; set; }
    public Guid? OwnerId { get; set; }
    public bool Archived { get; set; }
    public string? LegacyId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Guid? CreatedBy { get; set; }
    public Guid? UpdatedBy { get; set; }
}
public sealed class Customer : SalesRecord
{
    public string Name { get; set; } = "";
    public string NormalizedName { get; set; } = "";
    public string TaxCode { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Address { get; set; } = "";
    public string Industry { get; set; } = "";
    public string Region { get; set; } = "";
    public string Source { get; set; } = "";
    public string SourceDetail { get; set; } = "";
    public string Website { get; set; } = "";
    public string ContactName { get; set; } = "";
    public string ContactPosition { get; set; } = "";
    public string ContactPhone { get; set; } = "";
    public string Email { get; set; } = "";
    public string Note { get; set; } = "";
}
public sealed class Opportunity : SalesRecord
{
    public string? Classification { get; set; }
    public DateTimeOffset? LastActivityAt { get; set; }
    public Guid? CustomerId { get; set; }
    public string Name { get; set; } = "";
    public string Stage { get; set; } = "moi";
    public DateOnly? StageDate { get; set; }
    public decimal Value { get; set; }
    public DateOnly? CloseDate { get; set; }
    public string Service { get; set; } = "";
    public string Team { get; set; } = "";
    public string Source { get; set; } = "";
    public string SourceDetail { get; set; } = "";
    public string ContactName { get; set; } = "";
    public string ContactPosition { get; set; } = "";
    public string ContactPhone { get; set; } = "";
    public string ContactEmail { get; set; } = "";
    public string Request { get; set; } = "";
    public string Note { get; set; } = "";
    public string CrmId { get; set; } = "";
    public string NextAction { get; set; } = "";
    public DateOnly? NextDate { get; set; }
    public DateOnly? ReceivedDate { get; set; }
    public Guid? ReceivedBy { get; set; }
    public string Evaluation { get; set; } = "";
    public string EvaluationReason { get; set; } = "";
    public DateOnly? EvaluatedDate { get; set; }
    public Guid? EvaluatedBy { get; set; }
    public DateOnly? SurveyDate { get; set; }
    public string DecisionMaker { get; set; } = "";
    public string QuoteNo { get; set; } = "";
    public DateOnly? QuoteDate { get; set; }
    public decimal QuoteValue { get; set; }
    public decimal PriceAsked { get; set; }
    public decimal PriceOffered { get; set; }
    public string PriceNote { get; set; } = "";
    public string PaymentAsked { get; set; } = "";
    public string PaymentOffered { get; set; } = "";
    public string WarrantyAsked { get; set; } = "";
    public string WarrantyOffered { get; set; } = "";
    public string NegotiationOther { get; set; } = "";
    public string ContractNo { get; set; } = "";
    public decimal ContractValue { get; set; }
    public DateOnly? WonDate { get; set; }
    public string LostReason { get; set; } = "";
    public string LostTo { get; set; } = "";
}
public sealed class Intake
{
    public Guid OpportunityId { get; set; }
    public string CustomerName { get; set; } = "";
    public string ContactName { get; set; } = "";
    public string ContactPosition { get; set; } = "";
    public string ContactPhone { get; set; } = "";
    public string ContactEmail { get; set; } = "";
    public string Source { get; set; } = "";
    public string Service { get; set; } = "";
    public decimal Value { get; set; }
    public string Request { get; set; } = "";
    public string Note { get; set; } = "";
}
public sealed class QuoteRound
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OpportunityId { get; set; }
    public int Ordinal { get; set; }
    public string Number { get; set; } = "";
    public DateOnly? Date { get; set; }
    public decimal Amount { get; set; }
    public string Notes { get; set; } = "";
    public string ExternalLink { get; set; } = "";
    public bool Deleted { get; set; }
}
public sealed class CareActivity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OpportunityId { get; set; }
    public int Ordinal { get; set; }
    public DateOnly Date { get; set; }
    public string Type { get; set; } = "";
    public Guid ResponsibleId { get; set; }
    public string Content { get; set; } = "";
    public string NextAction { get; set; } = "";
    public DateOnly? NextDate { get; set; }
    public bool Completed { get; set; }
}
public sealed class SalesHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? CustomerId { get; set; }
    public Guid? OpportunityId { get; set; }
    public Guid? ActorId { get; set; }
    public string ActorLabel { get; set; } = ""; // historical label, never an authorization key
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
    public DateOnly BusinessDate { get; set; }
    public string Action { get; set; } = "";
    public string Text { get; set; } = "";
    public string PreviousStage { get; set; } = "";
    public string NewStage { get; set; } = "";
    public string? LegacyId { get; set; }
}
public sealed class SalesTarget : Versioned
{
    public Guid CompanyId { get; set; }
    public Guid? BusinessUnitId { get; set; }
    public Guid OwnerId { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public decimal Amount { get; set; }
}
public sealed class QuoteFile
{
    public Guid FileId { get; set; }
    public Guid QuoteId { get; set; }
    public Guid OpportunityId { get; set; }
}
public sealed class ImportRun
{
    public string Source { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
}
