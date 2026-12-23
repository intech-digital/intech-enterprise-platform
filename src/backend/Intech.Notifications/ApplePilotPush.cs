using Intech.BuildingBlocks.Core;
using Microsoft.EntityFrameworkCore;

namespace Intech.Notifications;

public sealed class ApplePilotPush(
    NotificationRuntime runtime, NotificationDbContext db, NotificationDevices devices,
    NotificationSecrets secrets, ApplePilotPushTransport transport, TimeProvider clock)
{
    private const string Requested = "apple_pilot_test_requested";
    private const string Resource = "push_device";

    internal static bool Allows(NotificationRuntime runtime, CoreUser account) =>
        runtime.ApplePilotUserId == account.Id && account.Active && !account.MustChangePassword
        && account.NormalizedUsername == "ADMIN" && account.Role == "director";

    public async Task<bool> Available(Guid user, CancellationToken ct)
    {
        if (runtime.ApplePilotUserId != user) return false;
        var account = await db.Set<CoreUser>().AsNoTracking().SingleOrDefaultAsync(u => u.Id == user, ct);
        return account is not null && Allows(runtime, account);
    }

    public async Task SendTest(Guid user, Guid session, string browser, Guid deviceId, CancellationToken ct)
    {
        NotificationRules.Demand(await Available(user, ct));
        var device = await CurrentDevice(deviceId, user, session, browser, ct);
        var subscription = secrets.Unprotect(device.ProtectedSubscription);
        ApplePilotPushTransport.ValidateEndpoint(subscription.Endpoint);

        var audit = new AuditEvent
        {
            ActorId = user, Action = Requested, ResourceType = Resource, ResourceId = device.Id, Outcome = "requested"
        };
        audit.CorrelationId = audit.Id.ToString("N");
        await Reserve(audit, ct);
        // Safari can suspend the requesting page while the user opens Notification Center.
        using var sendTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(22));
        var result = await transport.Send(subscription, audit.Id, sendTimeout.Token);
        db.Add(new AuditEvent
        {
            ActorId = user, Action = "apple_pilot_test_outcome", ResourceType = Resource,
            ResourceId = device.Id, Outcome = result.State, CorrelationId = audit.CorrelationId, At = clock.GetUtcNow()
        });
        // Record the bounded attempt even when its caller disconnects during delivery.
        using var auditTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await db.SaveChangesAsync(auditTimeout.Token);
        if (result.State == "Expired")
            throw new NotificationFault(409, "push_apple_expired", "Hãy gỡ thiết bị này rồi bật lại để nhận thông báo.");
        if (result.State == "Ambiguous")
            throw new NotificationFault(503, "push_apple_unknown", "Chưa xác nhận được kết quả gửi. Hãy kiểm tra Trung tâm thông báo trước khi thử lại.");
        NotificationRules.Demand(result.State == "Accepted", 503, "push_apple_rejected", "Apple chưa chấp nhận thông báo thử. Hãy thử lại sau.");
    }

    public async Task ConfirmTest(Guid user, Guid session, string browser, Guid testId, CancellationToken ct)
    {
        NotificationRules.Demand(await Available(user, ct));
        var since = clock.GetUtcNow().AddSeconds(-ApplePilotPushTransport.LifetimeSeconds);
        var deviceId = await db.Set<AuditEvent>().AsNoTracking()
            .Where(e => e.Id == testId && e.Action == Requested && e.ResourceType == Resource && e.ActorId == user && e.At >= since)
            .Select(e => e.ResourceId).SingleOrDefaultAsync(ct);
        NotificationRules.Demand(deviceId.HasValue, 404, "push_test_missing", "Không tìm thấy thông báo thử.");
        await CurrentDevice(deviceId!.Value, user, session, browser, ct);
    }

    private async Task<PushDevice> CurrentDevice(Guid id, Guid user, Guid session, string browser, CancellationToken ct)
    {
        var browserHash = NotificationRules.Hash(browser);
        var device = await db.Devices.AsNoTracking().SingleOrDefaultAsync(
            d => d.Id == id && d.UserId == user && d.SessionId == session && d.BrowserHash == browserHash, ct);
        if (device is null || !await devices.Active(device, ct))
            throw new NotificationFault(404, "push_test_device_missing", "Hãy bật nhận thông báo trên thiết bị này trước.");
        return device;
    }

    private async Task Reserve(AuditEvent audit, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(906002)", ct);
        audit.At = clock.GetUtcNow();
        var minuteAgo = audit.At.AddMinutes(-1);
        var dayAgo = audit.At.AddDays(-1);
        var recent = await db.Set<AuditEvent>().AsNoTracking()
            .Where(e => e.Action == Requested && e.ActorId == audit.ActorId && e.At >= dayAgo)
            .OrderByDescending(e => e.At).Select(e => e.At).Take(5).ToArrayAsync(ct);
        NotificationRules.Demand(recent.Length < 5 && recent.All(t => t <= minuteAgo), 429,
            "push_test_limit", "Vui lòng chờ ít nhất một phút giữa các lần gửi. Có thể gửi tối đa năm tin thử mỗi ngày.");
        db.Add(audit);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}
