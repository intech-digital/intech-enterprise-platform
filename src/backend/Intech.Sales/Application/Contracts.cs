using Intech.BuildingBlocks.Core;
using Intech.Sales.Domain;

namespace Intech.Sales.Application;

public sealed record SalesActor(CoreUser User, Membership[] Grants, string CorrelationId);
public sealed record CustomerInput(Guid CompanyId, Guid? BusinessUnitId, Guid? OwnerId, string Name, string TaxCode, string Phone, string Address, string Industry, string Region, string Source, string SourceDetail, string ContactName, string ContactPosition, string ContactPhone, string Email, string Note);
public sealed record OpportunityInput(Guid? CustomerId, Guid CompanyId, Guid? BusinessUnitId, Guid? OwnerId, string Name, decimal Value, DateOnly CloseDate, string Service, string Team, string Source, string SourceDetail, string ContactName, string ContactPosition, string ContactPhone, string ContactEmail, string Request, string Note, string NextAction, DateOnly? NextDate, string? Classification = null, Guid? DraftId = null);
public sealed record TransitionInput(string Stage, string Reason = "");
public sealed record EvaluationInput(string Decision, string Reason = "");
public sealed record SurveyInput(DateOnly Date, string DecisionMaker);
public sealed record QuoteInput(string Number, DateOnly? Date, decimal Amount, string ExternalLink, string Notes);
public sealed record CareInput(DateOnly Date, string Type, Guid ResponsibleId, string Content, string NextAction, DateOnly? NextDate, bool Completed);
public sealed record NegotiationInput(decimal PriceAsked, decimal PriceOffered, string PriceNote, string PaymentAsked, string PaymentOffered, string WarrantyAsked, string WarrantyOffered, string Other);
public sealed record ResultInput(string ContractNo, decimal ContractValue, DateOnly? WonDate, string LostReason, string LostTo, string CorrectionReason = "");
public sealed record ReassignInput(Guid OwnerId, string Reason);
public sealed record ArchiveInput(bool Archived, string Reason);
public sealed record TargetInput(Guid CompanyId, Guid? BusinessUnitId, Guid OwnerId, int Year, decimal[] Months);
public sealed record TargetYear(Guid OwnerId, int Year, decimal[] Months, long[] Versions);
public sealed record Page<T>(int PageNumber, int PageSize, int Total, IReadOnlyList<T> Items);
public sealed record CustomerRow(Guid Id, Guid CompanyId, Guid? BusinessUnitId, Guid? OwnerId, string Name, string TaxCode, string Industry, string Region, string Source, bool Archived, long Version)
{
    public CustomerRegisterSummary? Summary { get; init; }
}
public sealed record CustomerRegisterSummary(string Phone, string ContactName, string ContactPhone, string SourceDetail, int Open, decimal OpenValue, int Won, bool? Overdue);
public sealed record OpportunityRow(Guid Id, Guid? CustomerId, Guid CompanyId, Guid? BusinessUnitId, Guid? OwnerId, string Name, string Stage, decimal Value, DateOnly? CloseDate, string NextAction, DateOnly? NextDate, long Version, string? Classification = null, string? CustomerName = null, string? Team = null, string? Service = null, string? Source = null, string? SourceDetail = null, string? ContactName = null, string? ContactPosition = null, string? ContactPhone = null, string? ContactEmail = null, DateTimeOffset? UpdatedAt = null, decimal? ContractValue = null);
public sealed record OpportunityDetail(Opportunity Opportunity, Intake? Intake, IReadOnlyList<QuoteRound> Quotes, IReadOnlyList<CareActivity> Cares);
public interface ISalesService
{
    Task<Customer> CreateCustomer(CustomerInput input, SalesActor actor);
    Task<Opportunity> CreateOpportunity(OpportunityInput input, SalesActor actor);
    Task<Opportunity> Transition(Guid id, TransitionInput input, long version, SalesActor actor);
    Task<Customer> UpdateCustomer(Guid id, CustomerInput input, long version, SalesActor actor);
    Task<Opportunity> UpdateOpportunity(Guid id, OpportunityInput input, long version, SalesActor actor);
    Task<Opportunity> Evaluate(Guid id, EvaluationInput input, long version, SalesActor actor);
    Task<Opportunity> Survey(Guid id, SurveyInput input, long version, SalesActor actor);
    Task<Opportunity> Quote(Guid id, Guid? quoteId, QuoteInput? input, long version, SalesActor actor);
    Task<Opportunity> Care(Guid id, Guid? careId, CareInput input, long version, SalesActor actor);
    Task<Opportunity> Negotiate(Guid id, NegotiationInput input, long version, SalesActor actor);
    Task<Opportunity> Result(Guid id, ResultInput input, long version, SalesActor actor);
    Task<SalesRecord> Reassign(Guid id, bool customer, ReassignInput input, long version, SalesActor actor);
    Task<SalesRecord> Archive(Guid id, bool customer, ArchiveInput input, long version, SalesActor actor);
}
