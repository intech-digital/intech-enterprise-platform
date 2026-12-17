using Intech.BuildingBlocks.Core;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Intech.Sales.Application;

public sealed record AssistantMessage(string Role, string Content);
public sealed record AssistantInput(AssistantMessage[] Messages, bool Consent);
public sealed record SummaryInput(Guid CompanyId, Guid? BusinessUnitId, string Text, bool Consent);
public static class SalesAssistantLimits { public const int Daily = 150; public const int Messages = 40; public const int MessageChars = 30000; }
public interface ISalesAssistantProvider
{
    bool Available { get; }
    Task<string> Reply(AssistantMessage[] messages, CancellationToken ct);
}
public sealed class DisabledSalesAssistant : ISalesAssistantProvider
{
    public bool Available => false;
    public Task<string> Reply(AssistantMessage[] messages, CancellationToken ct) => throw new SalesFault(503, "assistant_unavailable", "AI chưa được cấu hình hoặc phê duyệt; không có cuộc gọi provider");
}
public sealed class SalesAssistant(SalesDbContext db, ISalesAssistantProvider provider, TimeProvider clock)
{
    public async Task<string> Chat(AssistantInput i, SalesActor a, CancellationToken ct)
    {
        if (!i.Consent || i.Messages is null || i.Messages.Length is < 1 or > SalesAssistantLimits.Messages || i.Messages.Any(m => m is null || m.Role is not ("user" or "assistant") || string.IsNullOrWhiteSpace(m.Content) || m.Content.Length > SalesAssistantLimits.MessageChars) || i.Messages[^1].Role != "user") throw new SalesFault(400, "assistant_consent_input", "Cần đồng ý gửi nội dung; tối đa 40 tin nhắn hợp lệ và kết thúc bằng tin của bạn");
        if (!provider.Available) throw new SalesFault(503, "assistant_unavailable", "AI chưa được cấu hình hoặc phê duyệt; không có cuộc gọi provider");
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({a.User.Id.ToString()}, 904042))", ct);
            var date = SalesRules.VietnamDate(clock.GetUtcNow()); var usage = await db.AssistantUsage.FindAsync([a.User.Id, date], ct);
            if (usage?.Calls >= SalesAssistantLimits.Daily) throw new SalesFault(429, "assistant_quota", "Đã đạt giới hạn 150 lượt/ngày Việt Nam");
            if (usage == null) { usage = new AssistantUsage { UserId = a.User.Id, Date = date }; db.AssistantUsage.Add(usage); } usage.Calls++;
            // Legacy counts attempts before the provider call. Prompt/reply remain transient.
            db.Set<AuditEvent>().Add(new AuditEvent { ActorId = a.User.Id, Action = "assistant_chat", ResourceType = "sales_assistant", CorrelationId = a.CorrelationId, Outcome = "requested" }); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        }
        try { return SalesRules.Text(await provider.Reply(i.Messages, ct), 30000); }
        catch { throw new SalesFault(502, "assistant_provider_failed", "Không nhận được phản hồi từ trợ lý; không hiển thị lỗi nội bộ provider"); }
    }
    public async Task<CareSummary> Submit(SummaryInput i, SalesActor a)
    {
        SalesService.Demand(CorePolicy.InScope(a.User, a.Grants, i.CompanyId, i.BusinessUnitId));
        if (!i.Consent) throw new SalesFault(400, "summary_consent", "Cần duyệt bản tóm tắt và đồng ý gửi");
        var text = SalesRules.Required(i.Text, "summary_text", 3000);
        if (!await db.Set<Company>().AnyAsync(c => c.Id == i.CompanyId && c.Active) || i.BusinessUnitId != null && !await db.Set<BusinessUnit>().AnyAsync(b => b.Id == i.BusinessUnitId && b.CompanyId == i.CompanyId && b.Active)) throw new SalesFault(400, "summary_scope", "Đơn vị không hợp lệ");
        await using var tx = await db.Database.BeginTransactionAsync(); await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({a.User.Id.ToString()}, 904043))");
        if (await db.CareSummaries.CountAsync(s => s.UserId == a.User.Id) >= 20) throw new SalesFault(409, "summary_limit", "Đã có 20 bản tóm tắt; cần quyết định retention, không tự xóa bản cũ");
        var summary = new CareSummary { UserId = a.User.Id, CompanyId = i.CompanyId, BusinessUnitId = i.BusinessUnitId, Text = text, ConsentedAt = clock.GetUtcNow() };
        db.CareSummaries.Add(summary); db.Set<AuditEvent>().Add(new AuditEvent { ActorId = a.User.Id, Action = "care_summary_consented", ResourceType = "care_summary", ResourceId = summary.Id, CompanyId = i.CompanyId, CorrelationId = a.CorrelationId }); await db.SaveChangesAsync(); await tx.CommitAsync(); return summary;
    }
    public IQueryable<CareSummary> Summaries(SalesActor a)
    {
        var q = db.CareSummaries.AsNoTracking().Where(s => db.Set<Company>().Any(c => c.Id == s.CompanyId && c.Active) && (s.BusinessUnitId == null || db.Set<BusinessUnit>().Any(b => b.Id == s.BusinessUnitId && b.Active)));
        if (a.User.Role == "director") return q;
        if (a.User.Role != "admin") return q.Where(s => s.UserId == a.User.Id);
        var wide = a.Grants.Where(m => m.BusinessUnitId == null).Select(m => m.CompanyId).ToArray(); var units = a.Grants.Where(m => m.BusinessUnitId != null).Select(m => m.BusinessUnitId!.Value).ToArray();
        return q.Where(s => s.UserId == a.User.Id || wide.Contains(s.CompanyId) || s.BusinessUnitId != null && units.Contains(s.BusinessUnitId.Value));
    }
}
