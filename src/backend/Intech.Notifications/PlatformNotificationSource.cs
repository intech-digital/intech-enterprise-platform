namespace Intech.Notifications;

public interface IProcurementNotificationSource
{
    Task<IssueOccurrence[]> Scan(NotificationPolicy policy, CancellationToken ct);
    Task<Guid[]> AuthorizedSourceIds(Guid user, CancellationToken ct);
    Task<Guid[]> Recipients(NotificationEvent item, CancellationToken ct);
    Task<bool> IsActive(NotificationEvent item, Guid user, CancellationToken ct);
    Task<string> Link(NotificationEvent item, Guid user, CancellationToken ct);
    Task<bool> IsProcurementOnly(Guid user, CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, string>> Subjects(Guid[] sources, CancellationToken ct);
}

public sealed class PlatformNotificationSource(INotificationSource sales, IProcurementNotificationSource? procurement) : INotificationSource
{
    public Task DemandManagement(Guid actor, Guid company, Guid? unit, CancellationToken ct = default) =>
        sales.DemandManagement(actor, company, unit, ct);

    public async Task<IssueOccurrence[]> Scan(NotificationPolicy policy, CancellationToken ct = default)
    {
        var business = policy.Categories.Any(category => category != "procurement") ? await sales.Scan(policy, ct) : [];
        if (procurement is null || !policy.Categories.Contains("procurement")) return business;
        return [.. business, .. await procurement.Scan(policy, ct)];
    }

    public async Task<Guid[]> AuthorizedResources(Guid user, CancellationToken ct = default) =>
        procurement is not null && await procurement.IsProcurementOnly(user, ct) ? [] : await sales.AuthorizedResources(user, ct);
    public Task<Guid[]> AuthorizedProcurementSourceIds(Guid user, CancellationToken ct = default) =>
        procurement?.AuthorizedSourceIds(user, ct) ?? Task.FromResult(Array.Empty<Guid>());

    public Task<IReadOnlyDictionary<Guid, string>> Subjects(Guid[] sources, CancellationToken ct = default) =>
        procurement?.Subjects(sources, ct) ?? Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());

    public Task<bool> CanAccess(Guid user, BusinessResource resource, CancellationToken ct = default) =>
        resource.Module == "sales" ? sales.CanAccess(user, resource, ct) : Task.FromResult(false);

    public Task<bool> IsActive(NotificationEvent item, Guid user, CancellationToken ct = default) =>
        item.SourceModule == "procurement" ? procurement?.IsActive(item, user, ct) ?? Task.FromResult(false) : sales.IsActive(item, user, ct);

    public Task<Guid[]> Recipients(NotificationEvent item, NotificationPolicy policy, CancellationToken ct = default) =>
        item.SourceModule == "procurement" ? procurement?.Recipients(item, ct) ?? Task.FromResult(Array.Empty<Guid>()) : sales.Recipients(item, policy, ct);

    public Task<string> ResourceLink(NotificationEvent item, Guid user, CancellationToken ct = default) =>
        item.SourceModule == "procurement" ? procurement?.Link(item, user, ct) ?? Task.FromResult("/procurement") : sales.ResourceLink(item, user, ct);
}
