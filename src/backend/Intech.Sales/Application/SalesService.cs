using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Intech.Sales.Application;

public sealed class SalesService(SalesDbContext db, FoundationDbContext core, TimeProvider clock) : ISalesService
{
    public IQueryable<Customer> Customers(SalesActor actor) => Scope(db.Customers, actor);
    public IQueryable<Opportunity> Opportunities(SalesActor actor) => Scope(db.Opportunities, actor);
    private IQueryable<T> Scope<T>(IQueryable<T> query, SalesActor a) where T : SalesRecord
    {
        if (!a.User.Active) return query.Where(_ => false);
        // Active organization checks also apply to the director.
        query = query.Where(x => coreCompanyIds.Contains(x.CompanyId));
        return ApplyScope(query, a);
    }
    private IQueryable<Guid> coreCompanyIds => db.Set<Company>().Where(c => c.Active).Select(c => c.Id);
    private IQueryable<T> ApplyScope<T>(IQueryable<T> query, SalesActor a) where T : SalesRecord
    {
        query = query.Where(x => x.BusinessUnitId == null || db.Set<BusinessUnit>().Any(b => b.Id == x.BusinessUnitId && b.Active));
        if (a.User.Role == "director") return query;
        var wide = a.Grants.Where(g => g.UserId == a.User.Id && g.BusinessUnitId == null).Select(g => g.CompanyId).ToArray();
        var units = a.Grants.Where(g => g.UserId == a.User.Id && g.BusinessUnitId != null).Select(g => g.BusinessUnitId!.Value).ToArray();
        return query.Where(x => wide.Contains(x.CompanyId) || (x.BusinessUnitId != null && units.Contains(x.BusinessUnitId.Value)));
    }
    public static void Demand(bool condition) { if (!condition) throw new SalesFault(403, "sales_forbidden", "Không có quyền thực hiện"); }
    public static void Match(long expected, long actual) { if (expected != actual) throw new SalesFault(412, "version_conflict", "Bản ghi đã thay đổi; cần tải lại"); }
    public static void Write(SalesActor a, SalesRecord d) => Demand(CanEdit(a, d));
    // Sales staff may work on, and take, an opportunity nobody is responsible for yet.
    public static bool Unassigned(SalesRecord record) => record is Opportunity { OwnerId: null };
    public static bool CanReassign(SalesActor actor, SalesRecord record) => CanEdit(actor, record)
        && (actor.User.Role is "director" or "admin" or "manager" || Unassigned(record));
    public static bool CanEdit(SalesActor actor, SalesRecord record) => !record.Archived && (record is Customer
        ? actor.User.Role != "viewer" && CorePolicy.InScope(actor.User, actor.Grants, record.CompanyId, record.BusinessUnitId)
        : CorePolicy.CanResource(actor.User, actor.Grants, record.CompanyId, record.BusinessUnitId, Unassigned(record) ? actor.User.Id : record.OwnerId, true));
    public static bool CanArchive(SalesActor actor, SalesRecord record, bool archive) => (!archive || actor.User.Role != "sale")
        && CorePolicy.CanResource(actor.User, actor.Grants, record.CompanyId, record.BusinessUnitId, record.OwnerId, true);
    public async Task<Customer> Customer(Guid id, SalesActor a, bool write = false)
    { var d = await Customers(a).SingleOrDefaultAsync(c => c.Id == id) ?? throw new SalesFault(404, "customer_not_found", "Không tìm thấy khách hàng"); if (write) Write(a, d); return d; }
    public async Task<Opportunity> Opportunity(Guid id, SalesActor a, bool write = false)
    { var d = await Opportunities(a).SingleOrDefaultAsync(c => c.Id == id) ?? throw new SalesFault(404, "opportunity_not_found", "Không tìm thấy cơ hội"); if (write) Write(a, d); return d; }
    private async Task Owner(Guid owner, Guid company, Guid? bu)
    {
        var user = await core.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == owner && u.Active);
        var target = user is null ? null : await SalesIdentity.Resolve(core, user, "owner-validation", inheritedAccess: true);
        if (target is null || target.User.Role == "viewer" || !await core.Companies.AnyAsync(c => c.Id == company && c.Active)
            || (bu != null && !await core.BusinessUnits.AnyAsync(b => b.Id == bu && b.CompanyId == company && b.Active)))
            throw new SalesFault(400, "invalid_owner_scope", "Người phụ trách hoặc đơn vị không hợp lệ");
        if (!CorePolicy.InScope(target.User, target.Grants, company, bu))
            throw new SalesFault(400, "invalid_owner_scope", "Người phụ trách không thuộc phạm vi");
    }
    private static void SameScope(SalesRecord d, Guid company, Guid? bu, Guid? owner)
    { if (d.CompanyId != company || d.BusinessUnitId != bu || d.OwnerId != owner) throw new SalesFault(400, "immutable_scope_owner", "Dùng thao tác phân công; không đổi công ty hoặc đơn vị qua cập nhật"); }
    private static string Catalog(string value, string[] allowed)
    { if (!allowed.Contains(value)) throw new SalesFault(400, "invalid_catalog", "Giá trị danh mục không hợp lệ"); return value; }
    private static void CustomerFields(Customer d, CustomerInput i)
    {
        d.Name = SalesRules.Required(i.Name, "customer_name"); d.NormalizedName = d.Name.ToLowerInvariant(); d.TaxCode = SalesRules.Tax(i.TaxCode);
        d.Phone = SalesRules.Phone(i.Phone); d.Address = SalesRules.Required(i.Address, "customer_address", 1000);
        d.Industry = SalesRules.Required(i.Industry, "customer_industry"); d.Region = SalesRules.Required(i.Region, "customer_region"); d.Source = Catalog(i.Source, SalesRules.Sources);
        d.SourceDetail = SalesRules.Text(i.SourceDetail, 500); d.Website = i.Source == "website" ? SalesRules.Website(i.SourceDetail) : "";
        d.ContactName = SalesRules.Required(i.ContactName, "contact_name"); d.ContactPosition = SalesRules.Required(i.ContactPosition, "contact_position");
        d.ContactPhone = SalesRules.Phone(i.ContactPhone); d.Email = SalesRules.Email(i.Email, true); d.Note = SalesRules.Text(i.Note);
    }
    private static void OpportunityFields(Opportunity d, OpportunityInput i)
    {
        d.Classification = SalesRules.Classification(i.Classification);
        if (i.CloseDate.Year is < 2000 or > 2200) throw new SalesFault(400, "invalid_close_date", "Ngày chốt phải thuộc năm2000–2200");
        d.Name = SalesRules.Required(i.Name, "opportunity_name"); d.Value = SalesRules.Money(i.Value, true); d.CloseDate = i.CloseDate;
        d.Service = Catalog(i.Service, SalesRules.Services); d.Team = Catalog(i.Team, SalesRules.Teams); d.Source = Catalog(i.Source, SalesRules.Sources); d.SourceDetail = SalesRules.Text(i.SourceDetail, 500);
        d.ContactName = SalesRules.Required(i.ContactName, "contact_name"); d.ContactPosition = SalesRules.Required(i.ContactPosition, "contact_position"); d.ContactPhone = SalesRules.Phone(i.ContactPhone); d.ContactEmail = SalesRules.Email(i.ContactEmail);
        d.Request = SalesRules.Text(i.Request); d.Note = SalesRules.Text(i.Note); d.NextAction = SalesRules.Text(i.NextAction, 1000); d.NextDate = d.NextAction.Length == 0 ? null : i.NextDate;
    }
    public async Task<Customer> ValidateCustomer(CustomerInput i, SalesActor a)
    {
        var d = new Customer { CompanyId = i.CompanyId, BusinessUnitId = i.BusinessUnitId, ScopeKey = i.BusinessUnitId ?? Guid.Empty, OwnerId = i.OwnerId, CreatedBy = a.User.Id, CreatedAt = clock.GetUtcNow() };
        Write(a, d); await Owner(i.OwnerId ?? Guid.Empty, d.CompanyId, d.BusinessUnitId); CustomerFields(d, i); return d;
    }
    public async Task<Customer> CreateCustomer(CustomerInput i, SalesActor a)
    {
        var d = await ValidateCustomer(i, a); db.Customers.Add(d);
        await Save(d, a, "customer_created"); return d;
    }
    public async Task<Customer> UpdateCustomer(Guid id, CustomerInput i, long version, SalesActor a)
    {
        var d = await Customer(id, a); Demand(CanEdit(a, d)); Match(version, d.Version);
        SameScope(d, i.CompanyId, i.BusinessUnitId, i.OwnerId); CustomerFields(d, i); await Save(d, a, "customer_updated"); return d;
    }
    public async Task<Opportunity> CreateOpportunity(OpportunityInput i, SalesActor a)
    {
        if (i.CustomerId is not Guid customerId) throw new SalesFault(400, "customer_required", "Cần chọn khách hàng");
        var c = await Customer(customerId, a); if (c.Archived || c.CompanyId != i.CompanyId || c.BusinessUnitId != i.BusinessUnitId) throw new SalesFault(400, "customer_scope_mismatch", "Khách hàng không cùng phạm vi hoặc đã lưu trữ");
        var now = clock.GetUtcNow(); var d = new Opportunity { CustomerId = c.Id, CompanyId = i.CompanyId, BusinessUnitId = i.BusinessUnitId, ScopeKey = i.BusinessUnitId ?? Guid.Empty, OwnerId = i.OwnerId, ReceivedBy = a.User.Id, ReceivedDate = SalesRules.VietnamDate(now), StageDate = SalesRules.VietnamDate(now), CreatedAt = now, CreatedBy = a.User.Id };
        Demand(d.OwnerId != null || a.User.Role != "sale");
        // Sales staff may hand a new opportunity to a colleague in their own scope; later changes stay with its owner.
        Demand(a.User.Role != "viewer" && CorePolicy.InScope(a.User, a.Grants, d.CompanyId, d.BusinessUnitId)); await Owner(i.OwnerId ?? Guid.Empty, d.CompanyId, d.BusinessUnitId); OpportunityFields(d, i); db.Opportunities.Add(d);
        db.Intakes.Add(new Intake { OpportunityId = d.Id, CustomerName = c.Name, ContactName = d.ContactName, ContactPosition = d.ContactPosition, ContactPhone = d.ContactPhone, ContactEmail = d.ContactEmail, Source = d.Source, Service = d.Service, Value = d.Value, Request = d.Request, Note = d.Note });
        await Save(d, a, "opportunity_created", next: "moi"); return d;
    }
    public async Task<Opportunity> UpdateOpportunity(Guid id, OpportunityInput i, long version, SalesActor a)
    {
        var d = await Opportunity(id, a, true); Match(version, d.Version); SameScope(d, i.CompanyId, i.BusinessUnitId, i.OwnerId);
        if (i.CustomerId != d.CustomerId) throw new SalesFault(400, "immutable_customer", "Không thay khách hàng của cơ hội đã tiếp nhận");
        if (!SalesRules.Open.Contains(d.Stage)) throw new SalesFault(409, "terminal_edit", "Cần mở lại cơ hội để sửa nội dung");
        OpportunityFields(d, i); SalesRules.Recalculate(d, await Rounds(id), d.Stage); await Save(d, a, "opportunity_updated"); return d;
    }
    public async Task<Opportunity> Transition(Guid id, TransitionInput i, long version, SalesActor a)
    {
        var d = await Opportunity(id, a, true); Match(version, d.Version); var before = d.Stage;
        if (!SalesRules.Open.Contains(before)) { Demand(a.User.Role is "director" or "admin" or "manager"); Reason(i.Reason); }
        var rounds = await Rounds(id); SalesRules.Transition(d, i.Stage, rounds); d.Stage = i.Stage; d.StageDate = SalesRules.VietnamDate(clock.GetUtcNow());
        SalesRules.Recalculate(d, rounds, before); await Save(d, a, "stage_changed", i.Reason, before, i.Stage); return d;
    }
    public async Task<Opportunity> Evaluate(Guid id, EvaluationInput i, long version, SalesActor a)
    {
        var d = await Opportunity(id, a, true); Match(version, d.Version);
        if (d.Stage != "moi" || i.Decision is not ("theo" or "bo")) throw new SalesFault(409, "invalid_evaluation", "Chỉ đánh giá theo/bo ở tiếp nhận");
        if (i.Decision == "bo") Reason(i.Reason);
        d.Evaluation = i.Decision; d.EvaluationReason = SalesRules.Text(i.Reason); d.EvaluatedBy = a.User.Id; d.EvaluatedDate = SalesRules.VietnamDate(clock.GetUtcNow());
        await Save(d, a, "intake_evaluated"); return d;
    }
    public async Task<Opportunity> Survey(Guid id, SurveyInput i, long version, SalesActor a)
    {
        var d = await Opportunity(id, a, true); Match(version, d.Version);
        if (d.Stage != "khao_sat" || i.Date > SalesRules.VietnamDate(clock.GetUtcNow())) throw new SalesFault(400, "invalid_survey_date", "Ngày khảo sát không hợp lệ hoặc sai giai đoạn");
        d.SurveyDate = i.Date; d.DecisionMaker = SalesRules.Text(i.DecisionMaker, 200); await Save(d, a, "survey_recorded"); return d;
    }
    public Task<QuoteRound[]> Rounds(Guid id) => db.Quotes.Where(q => q.OpportunityId == id && !q.Deleted).OrderBy(q => q.Ordinal).ToArrayAsync();
    public async Task<Opportunity> Quote(Guid id, Guid? quoteId, QuoteInput? i, long version, SalesActor a)
    {
        var d = await Opportunity(id, a, true); Match(version, d.Version); Open(d);
        var rounds = (await db.Quotes.Where(q => q.OpportunityId == id).OrderBy(q => q.Ordinal).ToArrayAsync()).ToList();
        var q = quoteId == null ? new QuoteRound { OpportunityId = id, Ordinal = rounds.Count == 0 ? 1 : rounds.Max(q => q.Ordinal) + 1 } : rounds.SingleOrDefault(q => q.Id == quoteId && !q.Deleted) ?? throw new SalesFault(404, "quote_not_found", "Không tìm thấy báo giá");
        if (i is null) q.Deleted = true;
        else { q.Number = SalesRules.Text(i.Number, 200); q.Date = i.Date; q.Amount = SalesRules.Money(i.Amount); q.Notes = SalesRules.Text(i.Notes); q.ExternalLink = Link(i.ExternalLink); }
        if (quoteId == null) { db.Quotes.Add(q); rounds.Add(q); }
        SalesRules.Recalculate(d, rounds, d.Stage); await Save(d, a, i is null ? "quote_archived" : "quote_saved", q.Id.ToString()); return d;
    }
    public static string Link(string value)
    { var s = SalesRules.Text(value, 2000); if (s.Length > 0 && (!Uri.TryCreate(s, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https"))) throw new SalesFault(400, "invalid_link", "Liên kết cần HTTP hoặc HTTPS"); return s; }
    private static void Open(Opportunity d) { if (!SalesRules.Open.Contains(d.Stage)) throw new SalesFault(409, "terminal_edit", "Cần mở lại trước khi sửa"); }
    public async Task<Opportunity> Care(Guid id, Guid? careId, CareInput i, long version, SalesActor a)
    {
        var d = await Opportunity(id, a, true); Match(version, d.Version); Open(d); await Owner(i.ResponsibleId, d.CompanyId, d.BusinessUnitId);
        if (i.Completed && i.Date > SalesRules.VietnamDate(clock.GetUtcNow()) || i.NextDate < i.Date) throw new SalesFault(400, "invalid_care_date", "Ngày chăm sóc hoặc hẹn tiếp theo không hợp lệ");
        var list = await db.Cares.Where(c => c.OpportunityId == id).OrderBy(c => c.Ordinal).ToListAsync();
        var c = careId == null ? new CareActivity { OpportunityId = id, Ordinal = list.Count == 0 ? 1 : list.Max(c => c.Ordinal) + 1 } : list.SingleOrDefault(c => c.Id == careId) ?? throw new SalesFault(404, "care_not_found", "Không tìm thấy chăm sóc");
        if (c.Completed) throw new SalesFault(409, "care_completed", "Lịch sử đã hoàn thành; tạo hoạt động bổ sung để đính chính");
        c.Date = i.Date; c.Type = Catalog(i.Type, SalesRules.Activities); c.ResponsibleId = i.ResponsibleId; c.Content = SalesRules.Required(i.Content, "care_content", 4000); c.NextAction = SalesRules.Text(i.NextAction, 1000); c.NextDate = c.NextAction.Length == 0 ? null : i.NextDate; c.Completed = i.Completed;
        if (careId == null) { db.Cares.Add(c); list.Add(c); }
        if (c.Completed && c.Ordinal == list.Max(x => x.Ordinal)) { d.NextAction = c.NextAction; d.NextDate = c.NextDate; }
        await Save(d, a, c.Completed ? "care_completed" : "care_saved", c.Id.ToString()); return d;
    }
    public async Task<Opportunity> Negotiate(Guid id, NegotiationInput i, long version, SalesActor a)
    {
        var d = await Opportunity(id, a, true); Match(version, d.Version); Open(d);
        d.PriceAsked = SalesRules.Money(i.PriceAsked); d.PriceOffered = SalesRules.Money(i.PriceOffered); d.PriceNote = SalesRules.Text(i.PriceNote); d.PaymentAsked = SalesRules.Text(i.PaymentAsked); d.PaymentOffered = SalesRules.Text(i.PaymentOffered); d.WarrantyAsked = SalesRules.Text(i.WarrantyAsked); d.WarrantyOffered = SalesRules.Text(i.WarrantyOffered); d.NegotiationOther = SalesRules.Text(i.Other);
        SalesRules.Recalculate(d, await Rounds(id), d.Stage); await Save(d, a, "negotiation_saved"); return d;
    }
    public async Task<Opportunity> Result(Guid id, ResultInput i, long version, SalesActor a)
    {
        var d = await Opportunity(id, a, true); Match(version, d.Version);
        if (!SalesRules.Open.Contains(d.Stage)) { Demand(a.User.Role is "director" or "admin" or "manager"); Reason(i.CorrectionReason); }
        if (i.WonDate > SalesRules.VietnamDate(clock.GetUtcNow())) throw new SalesFault(400, "invalid_won_date", "Ngày trúng không được ở tương lai");
        d.ContractNo = SalesRules.Text(i.ContractNo, 200); d.ContractValue = SalesRules.Money(i.ContractValue); d.WonDate = i.WonDate; d.LostReason = i.LostReason.Length == 0 ? "" : Catalog(i.LostReason, SalesRules.LossReasons); d.LostTo = SalesRules.Text(i.LostTo, 500);
        if (d.Stage == "trung" && (d.ContractNo.Length == 0 || d.ContractValue <= 0 || d.WonDate == null) || d.Stage == "mat" && d.LostReason.Length == 0) throw new SalesFault(400, "invalid_terminal_result", "Không được làm thiếu kết quả của cơ hội đã kết thúc");
        await Save(d, a, "result_saved", i.CorrectionReason); return d;
    }
    public async Task<SalesRecord> Reassign(Guid id, bool customer, ReassignInput i, long version, SalesActor a)
    {
        SalesRecord d = customer ? await Customer(id, a, true) : await Opportunity(id, a, true); Match(version, d.Version);
        Demand(CanReassign(a, d)); if (a.User.Role != "sale" || i.OwnerId != a.User.Id) Reason(i.Reason); await Owner(i.OwnerId, d.CompanyId, d.BusinessUnitId); d.OwnerId = i.OwnerId; await Save(d, a, "owner_reassigned", i.Reason); return d;
    }
    public async Task<SalesRecord> Archive(Guid id, bool customer, ArchiveInput i, long version, SalesActor a)
    {
        SalesRecord d = customer ? await Customer(id, a) : await Opportunity(id, a); Match(version, d.Version);
        Demand(CanArchive(a, d, i.Archived)); Reason(i.Reason);
        if (customer && i.Archived && await db.Opportunities.AnyAsync(o => o.CustomerId == id && !o.Archived)) throw new SalesFault(409, "customer_has_opportunities", "Cần lưu trữ các cơ hội trước");
        if (!customer && !i.Archived && await db.Customers.AnyAsync(c => c.Id == ((Opportunity)d).CustomerId && c.Archived)) throw new SalesFault(409, "customer_archived", "Khách hàng đang lưu trữ");
        d.Archived = i.Archived; await Save(d, a, "archive_changed", i.Reason); return d;
    }
    private static void Reason(string s) { if (SalesRules.Text(s).Length < 10) throw new SalesFault(400, "reason_required", "Lý do cần ít nhất 10 ký tự"); }
    public async Task Save(SalesRecord d, SalesActor a, string action, string text = "", string before = "", string next = "")
    {
        var now = clock.GetUtcNow(); d.UpdatedBy = a.User.Id;
        if (d is Opportunity opportunity) opportunity.LastActivityAt = now;
        db.ChangeTracker.DetectChanges();
        var entry = db.Entry(d);
        var fields = entry.Properties.Where(p => p.IsModified && p.Metadata.Name is not ("UpdatedAt" or "UpdatedBy" or "LastActivityAt" or "Version")).Select(p => p.Metadata.Name).Order(StringComparer.Ordinal).ToArray();
        var owner = entry.Property(x => x.OwnerId);
        var ownerChange = owner.IsModified ? $"owner:{owner.OriginalValue:D}->{owner.CurrentValue:D}; " : "";
        // Business history shows changed FIELD NAMES and stable IDs; audit never copies contact/financial field values.
        var historyText = ownerChange + (text.Length == 0 ? string.Join(", ", fields) : text);
        // Force the parent UPDATE even for child-only changes so all commands compete on one version.
        if (db.Entry(d).State != EntityState.Added) db.Entry(d).Property(x => x.UpdatedAt).IsModified = true;
        db.History.Add(new SalesHistory { CustomerId = d is Customer ? d.Id : null, OpportunityId = d is Opportunity ? d.Id : null, ActorId = a.User.Id, At = now, BusinessDate = SalesRules.VietnamDate(now), Action = action, Text = SalesRules.Text(historyText, 4500), PreviousStage = before, NewStage = next });
        db.Set<AuditEvent>().Add(new AuditEvent { ActorId = a.User.Id, Action = action, ResourceType = d is Customer ? "sales_customer" : "sales_opportunity", ResourceId = d.Id, CompanyId = d.CompanyId, CorrelationId = a.CorrelationId, At = now, Details = System.Text.Json.JsonSerializer.Serialize(new { fields }) });
        await db.SaveChangesAsync();
    }
    public async Task<Page<SalesHistory>> History(Guid id, bool customer, int page, int size, SalesActor a)
    {
        if (customer) await Customer(id, a); else await Opportunity(id, a); Bounds(page, size);
        var visibleOpps = Opportunities(a).Where(o => o.CustomerId == id).Select(o => o.Id);
        var q = db.History.AsNoTracking().Where(h => customer ? h.CustomerId == id || h.OpportunityId != null && visibleOpps.Contains(h.OpportunityId.Value) : h.OpportunityId == id);
        return new(page, size, await q.CountAsync(), await q.OrderByDescending(h => h.At).ThenBy(h => h.Id).Skip((page - 1) * size).Take(size).ToArrayAsync());
    }
    private static readonly string[] CareHistoryActions = ["care_saved", "care_completed", "Gọi điện", "Gặp mặt", "Khảo sát hiện trường", "Gửi báo giá", "Email / Zalo", "Đàm phán", "Nhắn tin", "Gặp trực tiếp"];

    private IQueryable<Opportunity> HistoryProjects(SalesActor actor, Guid? company, Guid? unit, Guid? owner)
    {
        var projects = Opportunities(actor).AsNoTracking();
        if (company != null) projects = projects.Where(d => d.CompanyId == company);
        if (unit != null) projects = projects.Where(d => d.BusinessUnitId == unit);
        if (owner != null) projects = projects.Where(d => d.OwnerId == owner);
        return projects;
    }

    public async Task<object> HistoryCustomers(string? search, int page, int size, SalesActor actor, Guid? company, Guid? unit, Guid? owner)
    {
        Bounds(page, size);
        var customers = Customers(actor).AsNoTracking().Where(row => !row.Archived);
        var projects = HistoryProjects(actor, company, unit, owner).Where(row => !row.Archived);
        if (company != null) customers = customers.Where(row => row.CompanyId == company);
        if (unit != null) customers = customers.Where(row => row.BusinessUnitId == unit);
        if (owner != null) customers = customers.Where(row => row.OwnerId == owner || projects.Any(project => project.CustomerId == row.Id));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = SalesRules.Text(search, 200).ToLowerInvariant();
            customers = customers.Where(row => row.NormalizedName.Contains(text) || row.TaxCode.Contains(text) || row.ContactName.ToLower().Contains(text) ||
                projects.Any(project => project.CustomerId == row.Id && project.Name.ToLower().Contains(text)));
        }
        var history = db.History.AsNoTracking().Where(log => !log.Text.StartsWith("Chuyển từ CRM"));
        var rows = customers.Select(row => new
        {
            row.Id, row.Name, row.NormalizedName,
            Projects = projects.Count(project => project.CustomerId == row.Id),
            Open = projects.Count(project => project.CustomerId == row.Id && SalesRules.Open.Contains(project.Stage)),
            Care = history.Count(log => CareHistoryActions.Contains(log.Action) && projects.Any(project => project.CustomerId == row.Id && project.Id == log.OpportunityId)),
            LastActivity = history.Where(log => log.OpportunityId == null ? log.CustomerId == row.Id : projects.Any(project => project.CustomerId == row.Id && project.Id == log.OpportunityId))
                .Select(log => (DateTimeOffset?)log.At).Max() ?? row.CreatedAt
        });
        return new { Total = await customers.CountAsync(), Items = await rows.OrderByDescending(row => row.LastActivity).ThenByDescending(row => row.Open)
            .ThenBy(row => row.NormalizedName).ThenBy(row => row.Id).Skip((page - 1) * size).Take(size).ToArrayAsync() };
    }

    public async Task<object> CustomerTimeline(Guid id, string? category, int page, int size, SalesActor actor, Guid? company, Guid? unit, Guid? owner)
    {
        await Customer(id, actor);
        Bounds(page, size);
        if (category is not (null or "care" or "opportunity" or "customer")) throw new SalesFault(400, "timeline_category", "Loại hoạt động không hợp lệ");
        var projects = HistoryProjects(actor, company, unit, owner).Where(d => d.CustomerId == id);
        var logs = db.History.AsNoTracking().Where(h => h.OpportunityId == null ? h.CustomerId == id : !h.Text.StartsWith("Chuyển từ CRM") && projects.Any(d => d.Id == h.OpportunityId));
        var categorized = logs.Select(h => new { History = h, Category = h.OpportunityId == null ? "customer" : CareHistoryActions.Contains(h.Action) ? "care" : "opportunity" });
        var counts = await categorized.GroupBy(x => x.Category).Select(g => new { Category = g.Key, Count = g.Count() }).ToArrayAsync();
        var selected = category == null ? categorized : categorized.Where(h => h.Category == category);
        var items = await selected.OrderByDescending(x => x.History.At).ThenBy(x => x.History.Id).Skip((page - 1) * size).Take(size)
            .Select(x => new { x.Category, x.History, OpportunityName = projects.Where(d => d.Id == x.History.OpportunityId).Select(d => d.Name).FirstOrDefault() }).ToArrayAsync();
        return new { Items = items, Counts = counts, Total = counts.Where(row => category == null || row.Category == category).Sum(row => row.Count) };
    }
    public static void Bounds(int page, int size) { if (page is < 1 or > 1000000 || size is < 1 or > 100) throw new SalesFault(400, "invalid_pagination", "Trang cần dương, kích thước tối đa 100"); }
}
