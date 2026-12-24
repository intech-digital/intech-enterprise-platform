using System.Text.Json;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Intech.Sales.Application;

public sealed record DraftInput(Guid? CompanyId, Guid? BusinessUnitId, Dictionary<string, string> Fields, Guid? CreationId = null);
public sealed record DraftView(Guid Id, Guid? CompanyId, Guid? BusinessUnitId, Dictionary<string, string> Fields, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, long Version, Guid? PromotedOpportunityId, bool Discarded);
public sealed class OpportunityDrafts(SalesDbContext db, FoundationDbContext core, SalesService sales, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly HashSet<string> Keys = typeof(OpportunityInput).GetProperties().Where(p=>p.Name != "DraftId").Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name)).ToHashSet(StringComparer.Ordinal);
    public static DraftView View(OpportunityDraft d) => new(d.Id, d.CompanyId, d.BusinessUnitId, JsonSerializer.Deserialize<Dictionary<string, string>>(d.Payload)!, d.CreatedAt, d.UpdatedAt, d.Version, d.PromotedOpportunityId, d.Discarded);
    public IQueryable<OpportunityDraft> Owned(SalesActor a)
    {
        var companies = a.Grants.Where(g => g.BusinessUnitId == null).Select(g => g.CompanyId).ToArray(); var units = a.Grants.Where(g => g.BusinessUnitId != null).Select(g => g.BusinessUnitId!.Value).ToArray();
        return db.Set<OpportunityDraft>().Where(d => d.UserId == a.User.Id && (d.CompanyId == null || db.Set<Company>().Any(c => c.Id == d.CompanyId && c.Active) && (a.User.Role == "director" || companies.Contains(d.CompanyId.Value) || d.BusinessUnitId != null && units.Contains(d.BusinessUnitId.Value))) && (d.BusinessUnitId == null || db.Set<BusinessUnit>().Any(u => u.Id == d.BusinessUnitId && u.Active)));
    }
    private Task Scope(Guid? company, Guid? unit, SalesActor a) => CheckScope(core, company, unit, a);

    internal static async Task CheckScope(FoundationDbContext core, Guid? company, Guid? unit, SalesActor a)
    {
        DemandEditor(a);
        if (company == null) { if (unit != null) throw new SalesFault(400, "draft_scope", "Chọn công ty trước đơn vị"); return; }
        SalesService.Demand(CorePolicy.InScope(a.User, a.Grants, company.Value, unit));
        if (!await core.Companies.AnyAsync(c => c.Id == company && c.Active) || unit != null && !await core.BusinessUnits.AnyAsync(u => u.Id == unit && u.CompanyId == company && u.Active)) throw new SalesFault(400, "draft_scope", "Đơn vị không hợp lệ");
    }
    public static void DemandEditor(SalesActor a) => SalesService.Demand(a.User.Active && a.User.Role != "viewer");
    public static Task Lock(SalesDbContext db, Guid id, CancellationToken ct = default) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({id.ToString()}, 905001))", ct);

    private IQueryable<StoredFile> Files(Guid id) =>
        from attachment in db.Attachments
        join file in db.Set<StoredFile>() on attachment.FileId equals file.Id
        where attachment.DraftId == id && file.State != "Archived" && file.State != "Failed"
        select file;

    public async Task<DraftView?> Latest(SalesActor actor, Guid? companyId, Guid? businessUnitId)
    {
        DemandEditor(actor);
        if (businessUnitId != null) await Scope(companyId, businessUnitId, actor);
        if (companyId != null && actor.User.Role != "director") SalesService.Demand(actor.Grants.Any(g => g.CompanyId == companyId));
        var drafts = Owned(actor).AsNoTracking().Where(d => !d.Discarded && d.PromotedOpportunityId == null);
        if (companyId != null) drafts = drafts.Where(d => d.CompanyId == companyId || d.CompanyId == null);
        if (businessUnitId != null) drafts = drafts.Where(d => d.BusinessUnitId == businessUnitId || d.CompanyId == null);
        var draft = await drafts.OrderByDescending(d => d.UpdatedAt).ThenByDescending(d => d.Id).FirstOrDefaultAsync();
        return draft == null ? null : View(draft);
    }
    public async Task<OpportunityDraft> Get(Guid id, SalesActor a)
    {
        var d = await Owned(a).SingleOrDefaultAsync(d => d.Id == id) ?? throw new SalesFault(404, "draft_not_found", "Không tìm thấy bản nháp của bạn");
        await Scope(d.CompanyId, d.BusinessUnitId, a); return d;
    }
    public async Task<DraftView> Save(Guid? id, DraftInput i, long version, SalesActor a)
    {
        await Scope(i.CompanyId, i.BusinessUnitId, a);
        if (i.CreationId == Guid.Empty || id != null && i.CreationId != null) throw new SalesFault(400, "draft_creation", "Mã tạo bản nháp không hợp lệ");
        if (i.Fields == null || i.Fields.Count > Keys.Count || i.Fields.Any(p => !Keys.Contains(p.Key) || p.Value == null || p.Value.Length > 4000)) throw new SalesFault(400, "draft_payload", "Bản nháp có trường không hợp lệ hoặc quá dài");
        if (i.Fields.TryGetValue("classification", out var classification)) SalesRules.Classification(classification.Length == 0 ? null : classification);
        if (i.Fields.GetValueOrDefault("companyId", "") != (i.CompanyId?.ToString() ?? "") || i.Fields.GetValueOrDefault("businessUnitId", "") != (i.BusinessUnitId?.ToString() ?? "")) throw new SalesFault(400, "draft_scope", "Phạm vi bản nháp không khớp nội dung");
        var payload = JsonSerializer.Serialize(i.Fields); if (payload.Length > 32000) throw new SalesFault(400, "draft_size", "Bản nháp vượt giới hạn32k ký tự");
        // Retry the same creation after a lost response without writing over a newer revision.
        await using var transaction = i.CreationId == null && id == null ? null : await db.Database.BeginTransactionAsync();
        if (id != null) await Lock(db, id.Value);
        if (i.CreationId is Guid key)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key.ToString()}, 905002))");
            if (await db.Set<OpportunityDraft>().AnyAsync(d => d.Id == key))
            {
                var existing = await Get(key, a);
                if (existing.Discarded || existing.PromotedOpportunityId != null) throw new SalesFault(409, "draft_closed", "Bản nháp đã được tiếp nhận hoặc bỏ");
                var existingFields = View(existing).Fields;
                if (existingFields.Count != i.Fields.Count || i.Fields.Any(field => existingFields.GetValueOrDefault(field.Key) != field.Value)
                    || existing.CompanyId != i.CompanyId || existing.BusinessUnitId != i.BusinessUnitId)
                    throw new SalesFault(412, "draft_creation_changed", "Bản nháp đã thay đổi sau khi tạo");
                return View(existing);
            }
        }
        var d = id == null ? new OpportunityDraft { Id = i.CreationId ?? Guid.NewGuid(), UserId = a.User.Id, CreatedAt = clock.GetUtcNow(), UpdatedAt = clock.GetUtcNow() } : await Get(id.Value, a);
        if (id != null) SalesService.Match(version, d.Version);
        if (d.Discarded || d.PromotedOpportunityId != null) throw new SalesFault(409, "draft_closed", "Bản nháp đã được tiếp nhận hoặc bỏ");
        if (id != null && (d.CompanyId != i.CompanyId || d.BusinessUnitId != i.BusinessUnitId) && await Files(d.Id).AnyAsync())
            throw new SalesFault(409, "draft_attachment_scope", "Gỡ tệp đính kèm trước khi đổi công ty hoặc đơn vị.");
        d.CompanyId = i.CompanyId; d.BusinessUnitId = i.BusinessUnitId; d.Payload = payload; if (id == null) db.Add(d);
        await db.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
        return View(d);
    }
    public async Task Discard(Guid id, long version, SalesActor a)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        await Lock(db, id);
        var d = await Get(id, a); SalesService.Match(version, d.Version);
        if (d.PromotedOpportunityId != null) throw new SalesFault(409, "draft_promoted", "Bản nháp đã thành cơ hội");
        if (await Files(id).AnyAsync()) throw new SalesFault(409, "draft_attachments", "Gỡ tệp đính kèm trước khi bỏ bản nháp.");
        d.Discarded = true; db.Set<AuditEvent>().Add(new AuditEvent { ActorId = a.User.Id, Action = "draft_discarded", ResourceType = "opportunity_draft", ResourceId = d.Id, CompanyId = d.CompanyId, CorrelationId = a.CorrelationId }); await db.SaveChangesAsync();
        await tx.CommitAsync();
    }
    public async Task<Opportunity> Promote(Guid id, long version, SalesActor a)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        await Lock(db, id);
        var d = await Get(id, a);
        if (d.PromotedOpportunityId != null) return await sales.Opportunity(d.PromotedOpportunityId.Value, a);
        SalesService.Match(version, d.Version); if (d.Discarded) throw new SalesFault(409, "draft_closed", "Bản nháp đã bỏ");
        if (await Files(id).AnyAsync(f => f.State != "Ready"))
            throw new SalesFault(409, "draft_attachment_pending", "Chờ tệp tải xong hoặc gỡ tệp tải lỗi rồi tạo cơ hội.");
        OpportunityInput input;
        try
        {
            var fields = JsonSerializer.Deserialize<Dictionary<string, string>>(d.Payload)!;
            if (new[] { "customerId", "companyId", "ownerId", "name", "value", "closeDate", "service", "team", "source", "contactName", "contactPosition", "contactPhone" }.Any(k => string.IsNullOrWhiteSpace(fields.GetValueOrDefault(k)))) throw new JsonException();
            var data = fields.ToDictionary(p => p.Key, p => (object?)p.Value);
            foreach (var key in new[] { "businessUnitId", "nextDate", "classification" }) if (data.GetValueOrDefault(key) is "") data[key] = null;
            input = JsonSerializer.Deserialize<OpportunityInput>(JsonSerializer.Serialize(data), Json) ?? throw new JsonException();
        }
        catch (JsonException) { throw new SalesFault(400, "draft_incomplete", "Bản nháp chưa đủ dữ liệu hợp lệ để tiếp nhận"); }
        var opportunity = await sales.CreateOpportunity(input, a);
        await db.Attachments.Where(row => row.DraftId == id && Files(id).Any(file => file.Id == row.FileId && file.State == "Ready"))
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.DraftId, (Guid?)null).SetProperty(row => row.OpportunityId, (Guid?)opportunity.Id));
        d.PromotedOpportunityId = opportunity.Id; await db.SaveChangesAsync(); await tx.CommitAsync(); return opportunity;
    }
}
