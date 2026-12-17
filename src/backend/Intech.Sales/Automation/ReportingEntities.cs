using Intech.BuildingBlocks.Core;

namespace Intech.Sales.Automation;

public sealed class ReportConfiguration : Versioned
{
    public Guid CompanyId { get; set; }
    public Guid? BusinessUnitId { get; set; }
    public Guid CreatorId { get; set; }
    public string Name { get; set; }="";
    public string Definition { get; set; }="{}";
    public bool Enabled { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ActivatedAt { get; set; }
}
public sealed record ReportBlock(string Name,Guid[] Members);
public sealed record ReportDefinition(string Name,Guid CompanyId,Guid? BusinessUnitId,bool Enabled,int[] Hours,int[] Days,string TimeZone,string[] ContentTypes,string[] RecipientRoles,Guid[] RecipientIds,Guid[] CcIds,string Subject,string Intro,string Outro,bool ShowTeam,Guid[] TeamIds,ReportBlock[] Blocks);
public sealed class ReportRun : Versioned
{
    public Guid ConfigurationId { get; set; }
    public long ConfigurationVersion { get; set; }
    public string Definition { get; set; }="{}";
    public string Slot { get; set; }="";
    public string Kind { get; set; }="scheduled";
    public string State { get; set; }="Pending";
    public Guid RequestedBy { get; set; }
    public Guid? LeaseToken { get; set; }
    public DateTimeOffset? LeaseUntil { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? ErrorCode { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}
public sealed class ReportSnapshot
{
    public Guid Id { get; set; }=Guid.NewGuid();
    public Guid RunId { get; set; }
    public Guid RecipientId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid? BusinessUnitId { get; set; }
    public string Data { get; set; }="{}";
    public DateTimeOffset GeneratedAt { get; set; }
    public string CalculationVersion { get; set; }="";
    public string AuthorizationStamp { get; set; }="";
}
public sealed class ReportDelivery : Versioned
{
    public Guid RunId { get; set; }
    public Guid SnapshotId { get; set; }
    public Guid RecipientId { get; set; }
    public string Channel { get; set; }="email";
    public bool Copy { get; set; }
    public string State { get; set; }="Pending";
    public string Subject { get; set; }="";
    public string Html { get; set; }="";
    public Guid? LeaseToken { get; set; }
    public DateTimeOffset? LeaseUntil { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public int AttemptCount { get; set; }
    public string? ErrorCode { get; set; }
    public DateTimeOffset? AcceptedAt { get; set; }
    public Guid CompanyId { get; set; }
    public Guid? BusinessUnitId { get; set; }
}
public sealed class DeliveryAttempt
{
    public Guid Id { get; set; }=Guid.NewGuid();
    public Guid DeliveryId { get; set; }
    public int Number { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public string Outcome { get; set; }="Processing";
    public string? ErrorCode { get; set; }
    public string CorrelationId { get; set; }="";
}
public sealed record ManualRunInput(Guid RequestId);
public sealed record ReportPreviewInput(Guid RecipientId,int Year,int Month);
