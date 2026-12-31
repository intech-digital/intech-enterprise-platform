using Intech.BuildingBlocks.Core;

namespace Intech.Notifications;

public sealed class NotificationFault(int status,string code,string message):Exception(message)
{
    public int Status { get; }=status;
    public string Code { get; }=code;
}
public sealed record BusinessResource(string Module,string Kind,Guid Id,Guid CompanyId,Guid? BusinessUnitId,Guid OwnerId);
public sealed record IssueOccurrence(Guid IssueId,int Episode,BusinessResource Resource,string Category,string Code,bool Active);
public sealed record NotificationAudience(CoreUser User,Membership[] Grants);
// A source adapter owns business authorization/detection. Notifications never write Sales records.
public interface INotificationSource
{
    Task DemandManagement(Guid actor,Guid company,Guid? unit,CancellationToken ct=default);
    Task<IssueOccurrence[]> Scan(NotificationPolicy policy,CancellationToken ct=default);
    Task<Guid[]> AuthorizedResources(Guid user,CancellationToken ct=default);
    Task<bool> CanAccess(Guid user,BusinessResource resource,CancellationToken ct=default);
    Task<bool> IsActive(NotificationEvent item,Guid user,CancellationToken ct=default);
    Task<Guid[]> Recipients(NotificationEvent item,NotificationPolicy policy,CancellationToken ct=default);
    Task<Guid[]> AuthorizedProcurementSourceIds(Guid user, CancellationToken ct = default) => Task.FromResult(Array.Empty<Guid>());
    /// <summary>A short line that tells messages with the same title apart, by source id. Only for sources the reader is authorized for.</summary>
    Task<IReadOnlyDictionary<Guid, string>> Subjects(Guid[] sources, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());
    Task<string> ResourceLink(NotificationEvent item, Guid user, CancellationToken ct = default) =>
        Task.FromResult("/sales/opportunities/" + item.ResourceId);
}
public sealed record PolicyInput(Guid CompanyId,Guid? BusinessUnitId,bool Enabled,int ScanSeconds,string[] Categories,string[] Roles,bool PushEnabled);
public sealed record PreferenceInput(bool InboxEnabled,bool PushEnabled,string[] Categories);
public sealed record SubscriptionInput(string Endpoint,string P256dh,string Auth,string Name,bool PushEnabled);
public sealed record InboxRow(Guid Id,string Category,string Code,DateTimeOffset CreatedAt,DateTimeOffset? ReadAt,long Version,string? Subject=null);
public sealed record NotificationPage<T>(int Page,int Size,int Total,T[] Items);
public sealed record InboxFilter(string? Category=null,bool? Read=null,DateOnly? From=null,DateOnly? To=null);
public sealed record SubscriptionSecret(string Endpoint,string P256dh,string Auth);
public sealed record PushEnvelope(Guid DeliveryId,Guid InboxId,SubscriptionSecret Subscription);
public sealed record PushOutcome(string State,string? Code=null,TimeSpan? RetryAfter=null);
public interface INotificationPushTransport
{
    string Mode { get; }
    Task<PushOutcome> Send(PushEnvelope envelope,CancellationToken ct);
}
