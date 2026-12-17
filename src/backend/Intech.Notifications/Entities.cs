using Intech.BuildingBlocks.Core;

namespace Intech.Notifications;

public sealed class NotificationPolicy:Versioned
{
    public Guid CompanyId { get; set; }
    public Guid? BusinessUnitId { get; set; }
    public Guid CreatorId { get; set; }
    public bool Enabled { get; set; }
    public int ScanSeconds { get; set; }=60;
    public string[] Categories { get; set; }=["over"];
    public string[] Roles { get; set; }=["sale","manager","director"];
    public bool PushEnabled { get; set; }
    public DateTimeOffset? InitializedAt { get; set; }
    public DateTimeOffset? NextScanAt { get; set; }
}
public sealed class IssueCursor
{
    public Guid PolicyId { get; set; }
    public Guid IssueId { get; set; }
    public int Episode { get; set; }
}
public sealed class NotificationEvent:Versioned
{
    public Guid PolicyId { get; set; }
    public Guid SourceId { get; set; }
    public int Occurrence { get; set; }
    public string SourceModule { get; set; }="sales";
    public string ResourceKind { get; set; }="opportunity";
    public Guid ResourceId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid? BusinessUnitId { get; set; }
    public Guid OwnerId { get; set; }
    public string Category { get; set; }="";
    public string Code { get; set; }="";
    public DateTimeOffset CreatedAt { get; set; }
    public bool AllowPush { get; set; }
    public string State { get; set; }="Pending";
    public Guid? LeaseToken { get; set; }
    public DateTimeOffset? LeaseUntil { get; set; }
    public int Attempts { get; set; }
    public string? ErrorCode { get; set; }
    public BusinessResource Resource()=>new(SourceModule,ResourceKind,ResourceId,CompanyId,BusinessUnitId,OwnerId);
}
public sealed class NotificationInbox:Versioned
{
    public Guid EventId { get; set; }
    public Guid UserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}
public sealed class NotificationPreference:Versioned
{
    public Guid UserId { get; set; }
    public bool InboxEnabled { get; set; }=true;
    public bool PushEnabled { get; set; }
    public string[] Categories { get; set; }=["over","due","stale"];
}
public sealed class PushDevice:Versioned
{
    public Guid UserId { get; set; }
    public Guid SessionId { get; set; }
    public long SessionVersion { get; set; }
    public string EndpointHash { get; set; }="";
    public string BrowserHash { get; set; }="";
    public string ProtectedSubscription { get; set; }="";
    public string Name { get; set; }="";
    public bool PushEnabled { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevocationReason { get; set; }
}
public sealed class PushDelivery:Versioned
{
    public Guid InboxId { get; set; }
    public Guid DeviceId { get; set; }
    public string State { get; set; }="Pending";
    public Guid? LeaseToken { get; set; }
    public DateTimeOffset? LeaseUntil { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public int AttemptCount { get; set; }
    public string? ErrorCode { get; set; }
    public DateTimeOffset? AcceptedAt { get; set; }
}
public sealed class PushAttempt
{
    public Guid Id { get; set; }=Guid.NewGuid();
    public Guid DeliveryId { get; set; }
    public int Number { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public string State { get; set; }="Processing";
    public string? ErrorCode { get; set; }
    public string CorrelationId { get; set; }="";
}
