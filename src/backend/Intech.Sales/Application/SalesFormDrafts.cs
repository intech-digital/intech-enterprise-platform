using System.Text.Json;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Intech.Sales.Application;

public sealed record SalesFormDraftView(Guid Id, Dictionary<string, string> Fields, long Version, DateTimeOffset UpdatedAt, Guid? PromotedId);
public sealed record PromoteSalesFormDraft(long? ParentVersion);

public sealed class SalesFormDrafts(SalesDbContext db, FoundationDbContext core, SalesService sales, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly Dictionary<SalesFormKind, HashSet<string>> Keys = new()
    {
        [SalesFormKind.Customer] = FieldsOf<CustomerInput>(),
        [SalesFormKind.Quote] = FieldsOf<QuoteInput>(),
        [SalesFormKind.Care] = FieldsOf<CareInput>()
    };
    private static readonly Dictionary<SalesFormKind, string[]> Required = new()
    {
        [SalesFormKind.Customer] = ["companyId", "ownerId", "name", "taxCode", "phone", "address", "industry", "region", "source",
            "contactName", "contactPosition", "contactPhone", "email"],
        [SalesFormKind.Quote] = ["amount"],
        [SalesFormKind.Care] = ["date", "type", "responsibleId", "content", "completed"]
    };

    private static HashSet<string> FieldsOf<T>() => typeof(T).GetProperties()
        .Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name)).ToHashSet(StringComparer.Ordinal);

    private static Dictionary<string, string> Read(SalesFormDraft draft) =>
        JsonSerializer.Deserialize<Dictionary<string, string>>(draft.Payload)!;

    private static SalesFormDraftView View(SalesFormDraft draft) =>
        new(draft.Id, Read(draft), draft.Version, draft.UpdatedAt, draft.PromotedId);

    private IQueryable<SalesFormDraft> Owned(SalesFormKind kind, Guid? opportunityId, SalesActor actor)
    {
        var companies = actor.Grants.Where(g => g.BusinessUnitId == null).Select(g => g.CompanyId).ToArray();
        var units = actor.Grants.Where(g => g.BusinessUnitId != null).Select(g => g.BusinessUnitId!.Value).ToArray();
        var director = actor.User.Role == "director";
        return db.FormDrafts.Where(d => d.UserId == actor.User.Id && d.Kind == kind && d.OpportunityId == opportunityId
            && (d.CompanyId == null || db.Set<Company>().Any(c => c.Id == d.CompanyId && c.Active)
                && (director || companies.Contains(d.CompanyId.Value) || d.BusinessUnitId != null && units.Contains(d.BusinessUnitId.Value)))
            && (d.BusinessUnitId == null || db.Set<BusinessUnit>().Any(u => u.Id == d.BusinessUnitId && u.Active)));
    }

    private async Task<Opportunity?> Parent(Guid? opportunityId, SalesActor actor)
    {
        OpportunityDrafts.DemandEditor(actor);
        return opportunityId is Guid id ? await sales.Opportunity(id, actor, write: true) : null;
    }

    private static IQueryable<SalesFormDraft> InParentScope(IQueryable<SalesFormDraft> rows, Opportunity? parent) =>
        parent == null ? rows : rows.Where(d => d.CompanyId == parent.CompanyId && d.BusinessUnitId == parent.BusinessUnitId);

    private async Task<SalesFormDraft> Find(SalesFormKind kind, Guid id, Opportunity? parent, SalesActor actor) =>
        await InParentScope(Owned(kind, parent?.Id, actor), parent).SingleOrDefaultAsync(d => d.Id == id)
        ?? throw new SalesFault(404, "draft_not_found", "Không tìm thấy bản nháp của bạn");

    public async Task<SalesFormDraftView?> Latest(SalesFormKind kind, Guid? opportunityId, Guid? company, Guid? unit, SalesActor actor)
    {
        var parent = await Parent(opportunityId, actor);
        var rows = InParentScope(Owned(kind, opportunityId, actor), parent).AsNoTracking().Where(d => d.PromotedId == null);
        if (parent == null)
        {
            if (unit != null) await OpportunityDrafts.CheckScope(core, company, unit, actor);
            if (company != null && actor.User.Role != "director") SalesService.Demand(actor.Grants.Any(g => g.CompanyId == company));
            if (company != null) rows = rows.Where(d => d.CompanyId == company || d.CompanyId == null);
            if (unit != null) rows = rows.Where(d => d.BusinessUnitId == unit || d.CompanyId == null);
        }
        var result = await rows.OrderByDescending(d => d.UpdatedAt).ThenByDescending(d => d.Id).FirstOrDefaultAsync();
        return result == null ? null : View(result);
    }

    public async Task<SalesFormDraftView> Get(SalesFormKind kind, Guid? opportunityId, Guid id, SalesActor actor) =>
        View(await Find(kind, id, await Parent(opportunityId, actor), actor));

    public async Task<SalesFormDraftView> Save(SalesFormKind kind, Guid? opportunityId, Guid? id, DraftInput input, long version, SalesActor actor)
    {
        var parent = await Parent(opportunityId, actor);
        if ((id == null && (input.CreationId == null || input.CreationId == Guid.Empty)) || (id != null && input.CreationId != null))
            throw new SalesFault(400, "draft_creation", "Mã tạo bản nháp không hợp lệ");
        if (input.Fields == null || input.Fields.Count > Keys[kind].Count ||
            input.Fields.Any(p => !Keys[kind].Contains(p.Key) || p.Value == null || p.Value.Length > 4000))
            throw new SalesFault(400, "draft_payload", "Bản nháp có trường không hợp lệ hoặc quá dài");
        var payload = JsonSerializer.Serialize(input.Fields);
        if (payload.Length > 64000) throw new SalesFault(400, "draft_size", "Nội dung bản nháp quá dài");

        if (parent == null)
        {
            await OpportunityDrafts.CheckScope(core, input.CompanyId, input.BusinessUnitId, actor);
            if (input.Fields.GetValueOrDefault("companyId", "") != (input.CompanyId?.ToString() ?? "") ||
                input.Fields.GetValueOrDefault("businessUnitId", "") != (input.BusinessUnitId?.ToString() ?? ""))
                throw new SalesFault(400, "draft_scope", "Phạm vi bản nháp không khớp nội dung");
        }
        else if (input.CompanyId != null || input.BusinessUnitId != null)
            throw new SalesFault(400, "draft_scope", "Phạm vi bản nháp được xác định theo cơ hội");

        var company = parent?.CompanyId ?? input.CompanyId;
        var unit = parent?.BusinessUnitId ?? input.BusinessUnitId;
        var key = id ?? input.CreationId!.Value;
        await using var tx = await db.Database.BeginTransactionAsync();
        await OpportunityDrafts.Lock(db, key);
        if (id == null && !await db.FormDrafts.AnyAsync(d => d.Id == key))
        {
            var now = clock.GetUtcNow();
            var created = new SalesFormDraft { Id = key, UserId = actor.User.Id, Kind = kind, OpportunityId = opportunityId,
                CompanyId = company, BusinessUnitId = unit, Payload = payload, CreatedAt = now, UpdatedAt = now };
            db.FormDrafts.Add(created);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return View(created);
        }

        var draft = await Find(kind, key, parent, actor);
        if (draft.PromotedId != null) throw new SalesFault(409, "draft_closed", "Bản nháp đã được lưu thành hồ sơ");
        if (id == null)
        {
            var fields = Read(draft);
            if (draft.CompanyId != company || draft.BusinessUnitId != unit || fields.Count != input.Fields.Count ||
                input.Fields.Any(p => fields.GetValueOrDefault(p.Key) != p.Value))
                throw new SalesFault(412, "draft_creation_changed", "Bản nháp đã thay đổi sau khi tạo");
            return View(draft);
        }

        SalesService.Match(version, draft.Version);
        draft.CompanyId = company;
        draft.BusinessUnitId = unit;
        draft.Payload = payload;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return View(draft);
    }

    public async Task<Guid> Promote(SalesFormKind kind, Guid? opportunityId, Guid id, long version, long? parentVersion, SalesActor actor)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        await OpportunityDrafts.Lock(db, id);
        var parent = await Parent(opportunityId, actor);
        var draft = await Find(kind, id, parent, actor);
        if (draft.PromotedId is Guid saved) return saved;
        SalesService.Match(version, draft.Version);
        if (parent != null && parentVersion == null)
            throw new SalesFault(400, "draft_parent_version", "Thiếu phiên bản của cơ hội");
        var savedFields = Read(draft);
        if (Required[kind].Any(key => string.IsNullOrWhiteSpace(savedFields.GetValueOrDefault(key)))) throw Incomplete();
        var fields = savedFields.ToDictionary(p => p.Key, p => (object?)p.Value);
        var result = kind switch
        {
            SalesFormKind.Customer => (await sales.CreateCustomer(Decode<CustomerInput>(fields, "businessUnitId", "ownerId"), actor)).Id,
            SalesFormKind.Quote => (await sales.Quote(parent!.Id, null, Decode<QuoteInput>(fields, "date"), parentVersion!.Value, actor)).Id,
            SalesFormKind.Care => (await sales.Care(parent!.Id, null, DecodeCare(fields), parentVersion!.Value, actor)).Id,
            _ => throw new InvalidOperationException("Unexpected sales form.")
        };
        draft.PromotedId = result;
        draft.Payload = "{}";
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return result;
    }

    private static CareInput DecodeCare(Dictionary<string, object?> fields)
    {
        if (fields.GetValueOrDefault("completed") is not string value || !bool.TryParse(value, out var completed))
            throw Incomplete();
        fields["completed"] = completed;
        return Decode<CareInput>(fields, "nextDate");
    }

    private static T Decode<T>(Dictionary<string, object?> fields, params string[] nullable)
    {
        foreach (var key in nullable)
            if (fields.GetValueOrDefault(key) is "") fields[key] = null;
        try { return JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(fields), Json) ?? throw Incomplete(); }
        catch (JsonException) { throw Incomplete(); }
    }

    private static SalesFault Incomplete() => new(400, "draft_incomplete", "Bản nháp chưa đủ dữ liệu hợp lệ để lưu");
}
