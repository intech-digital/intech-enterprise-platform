using Intech.Sales.Automation;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Intech.Sales.Application;

public sealed record AmountGroup(string Key, int Count, decimal Value);
public sealed record OwnerResult(Guid OwnerId, int Won, int Lost, decimal MonthActual, decimal YtdActual, decimal YearActual, decimal MonthTarget, decimal YtdTarget, decimal YearTarget, int Open, decimal Pipeline, decimal NearValue, decimal? WinRate, int Slow = 0, decimal Idle = 0, string Risk = "", string Load = "", decimal AverageOpen = 0);
public sealed record ReportingSettings(int DueDays = 3, int SlowHours = 24, int StaleDays = 30);
public sealed record TrendRow(string Key, int Year, int Month, int Count);
public sealed record TrendGroup(string Key, int Customers, int NewCustomers, int Opportunities, int Won, decimal OpenValue, decimal WonValue);
public sealed record TrendCustomer(Guid Id, string Name, string Industry, string Region, string Source, int NewOpportunities, int Opportunities, int Won, decimal Value);
public sealed record TrendSummary(IReadOnlyList<TrendGroup> Groups, IReadOnlyList<TrendCustomer> TopCustomers);
public sealed record TargetMatrixRow(Guid CompanyId, Guid? BusinessUnitId, Guid OwnerId, string Name, decimal[] Months, long[] Versions, decimal[] ActualMonths, bool CanEdit);
public sealed record RevenueOpportunity(Guid Id, string Name, string Stage, DateOnly? ResultDate, decimal Value);
public sealed record BlockResult(Guid CompanyId, int Salespeople, int Open, decimal Pipeline, int Slow, decimal MonthActual, decimal MonthTarget, decimal YtdActual, decimal YtdTarget, decimal NearValue, string Risk);
public sealed record BreakdownResult(string Key, int Open, decimal Pipeline, int Won, int Lost, decimal WonValue, decimal? WinRate);
public sealed record Dashboard(int Year, int Month, IReadOnlyList<AmountGroup> Stages, int Won, int Lost, decimal WonValue, decimal? WinRate, decimal ActivePipeline, decimal WaitingValue, decimal ExplicitWonYear, int CustomerCount, IReadOnlyList<OwnerResult> Salespeople, IReadOnlyList<AmountGroup> Services, IReadOnlyList<AmountGroup> Sources, IReadOnlyList<AmountGroup> Companies, IReadOnlyList<AmountGroup> BusinessUnits, IReadOnlyList<AmountGroup> CustomerMonths, IReadOnlyList<AmountGroup> OpportunityMonths, IReadOnlyList<BlockResult> Blocks, IReadOnlyList<BreakdownResult> ServiceStats, IReadOnlyList<BreakdownResult> SourceStats, IReadOnlyList<AmountGroup> CustomerSources);

public sealed class SalesReports(SalesDbContext db, FoundationDbContext core, SalesService service, TimeProvider clock, AlertEngine? alerts=null)
{
    private IQueryable<Opportunity> ScopedOpportunities(SalesActor actor, Guid? company, Guid? unit, Guid? owner)
    {
        var query = service.Opportunities(actor).AsNoTracking().Where(row => !row.Archived);
        if (company != null) query = query.Where(row => row.CompanyId == company);
        if (unit != null) query = query.Where(row => row.BusinessUnitId == unit);
        if (owner != null) query = query.Where(row => row.OwnerId == owner);
        return query;
    }

    public async Task<object> Activity(SalesActor actor, Guid? company, Guid? unit, Guid? owner)
    {
        var now = clock.GetUtcNow();
        var projects = ScopedOpportunities(actor, company, unit, owner);
        var figures = await projects.GroupBy(row => row.OwnerId ?? Guid.Empty).Select(group => new
        {
            Owner = group.Key, Open = group.Count(row => SalesRules.Open.Contains(row.Stage)),
            OpenValue = group.Sum(row => SalesRules.Open.Contains(row.Stage) ? row.Value : 0),
            Won = group.Count(row => row.Stage == "trung"), Lost = group.Count(row => row.Stage == "mat"), NoFollow = group.Count(row => row.Stage == "khong_cs"),
            WonValue = group.Sum(row => row.Stage == "trung" ? row.ContractValue != 0 ? row.ContractValue : row.Value : 0),
            LastStageDate = group.Max(row => row.StageDate)
        }).OrderByDescending(row => row.OpenValue).ThenBy(row => row.Owner).ToArrayAsync();
        var events = await (from log in db.History.AsNoTracking()
                            join project in projects on log.OpportunityId equals project.Id
                            where !log.Text.StartsWith("Chuyển từ CRM")
                            group log by (project.OwnerId ?? Guid.Empty) into owned
                            select new { Owner = owned.Key, Care7Days = owned.Count(log => log.At >= now.AddDays(-7) && log.At <= now), Last = owned.Max(log => log.At) })
            .ToDictionaryAsync(row => row.Owner);
        var findings = await (alerts ?? new AlertEngine(db, service, clock)).Current(actor, company, unit, owner);
        var status = findings.GroupBy(row => row.OwnerId).ToDictionary(group => group.Key, group =>
        {
            var overdue = group.Where(row => row.Category == "over").Select(row => row.OpportunityId).ToHashSet();
            return new { Overdue = overdue.Count, Due = group.Where(row => row.Category == "due" && !overdue.Contains(row.OpportunityId)).Select(row => row.OpportunityId).Distinct().Count(), Stale = group.Where(row => row.Category == "stale").Select(row => row.OpportunityId).Distinct().Count() };
        });
        return figures.Select(row =>
        {
            var log = events.GetValueOrDefault(row.Owner);
            var state = status.GetValueOrDefault(row.Owner);
            var eventDay = log == null ? null : (DateOnly?)SalesRules.VietnamDate(log.Last);
            var last = eventDay == null || row.LastStageDate > eventDay ? row.LastStageDate : eventDay;
            return new { OwnerId = row.Owner, row.Open, row.OpenValue, row.Won, row.WonValue, row.Lost, row.NoFollow,
                WinRate = SalesRules.WinRate(row.Won, row.Lost), Overdue = state?.Overdue ?? 0, Due = state?.Due ?? 0,
                Stale = state?.Stale ?? 0, Care7Days = log?.Care7Days ?? 0, LastActivity = last };
        }).ToArray();
    }

    private static (DateOnly Start, DateOnly End) RevenuePeriod(string period, DateOnly today)
    {
        var month = new DateOnly(today.Year, today.Month, 1);
        var quarter = new DateOnly(today.Year, (today.Month - 1) / 3 * 3 + 1, 1);
        var year = new DateOnly(today.Year, 1, 1);
        return period switch
        {
            "month" => (month, month.AddMonths(1)), "quarter" => (quarter, quarter.AddMonths(3)),
            "year" => (year, year.AddYears(1)), "previous-year" => (year.AddYears(-1), year),
            "all" => (DateOnly.MinValue, DateOnly.MaxValue),
            _ => throw new SalesFault(400, "revenue_period", "Kỳ doanh số không hợp lệ")
        };
    }

    public async Task<object> Revenue(SalesActor actor, string period, Guid? company, Guid? unit, Guid? owner)
    {
        var today = SalesRules.VietnamDate(clock.GetUtcNow());
        var (start, end) = RevenuePeriod(period, today);
        var values = ScopedOpportunities(actor, company, unit, owner).Select(row => new
        {
            row.OwnerId, row.Value, row.Stage,
            Won = row.Stage == "trung" && (row.WonDate ?? row.StageDate ?? DateOnly.FromDateTime(row.UpdatedAt.UtcDateTime)) >= start
                && (row.WonDate ?? row.StageDate ?? DateOnly.FromDateTime(row.UpdatedAt.UtcDateTime)) < end,
            Lost = row.Stage == "mat" && (row.StageDate ?? DateOnly.FromDateTime(row.UpdatedAt.UtcDateTime)) >= start
                && (row.StageDate ?? DateOnly.FromDateTime(row.UpdatedAt.UtcDateTime)) < end,
            Contract = row.ContractValue != 0 ? row.ContractValue : row.Value,
            Open = SalesRules.Open.Contains(row.Stage), Waiting = row.Stage == "ket_thuc"
        });
        var figures = await values.GroupBy(row => row.OwnerId ?? Guid.Empty).Select(group => new
        {
            OwnerId = group.Key, Won = group.Count(row => row.Won), Lost = group.Count(row => row.Lost),
            Open = group.Count(row => row.Open), Waiting = group.Count(row => row.Waiting),
            WonValue = group.Sum(row => row.Won ? row.Contract : 0), LostValue = group.Sum(row => row.Lost ? row.Value : 0),
            OpenValue = group.Sum(row => row.Open ? row.Value : 0), WaitingValue = group.Sum(row => row.Waiting ? row.Value : 0)
        }).Where(row => row.Won + row.Lost + row.Open + row.Waiting > 0).OrderByDescending(row => row.WonValue).ThenByDescending(row => row.OpenValue).ThenBy(row => row.OwnerId).ToArrayAsync();
        var won = figures.Sum(row => row.Won);
        var lost = figures.Sum(row => row.Lost);
        return new { Year = today.Year, Month = today.Month, Rows = figures,
            Totals = new { OwnerId = Guid.Empty, Won = won, Lost = lost, Open = figures.Sum(row => row.Open), Waiting = figures.Sum(row => row.Waiting),
                WonValue = figures.Sum(row => row.WonValue), LostValue = figures.Sum(row => row.LostValue), OpenValue = figures.Sum(row => row.OpenValue), WaitingValue = figures.Sum(row => row.WaitingValue) } };
    }

    public async Task<Page<RevenueOpportunity>> RevenueDetails(SalesActor actor, string period, string result, Guid owner, Guid? company, Guid? unit, int page, int size)
    {
        SalesService.Bounds(page, size);
        var (start, end) = RevenuePeriod(period, SalesRules.VietnamDate(clock.GetUtcNow()));
        var opportunities = ScopedOpportunities(actor, company, unit, owner == Guid.Empty ? null : owner);
        if (owner == Guid.Empty) opportunities = opportunities.Where(row => row.OwnerId == null);
        var details = opportunities.Select(row => new
        {
            row.Id, row.Name, row.Stage, row.Value, row.UpdatedAt,
            WonDate = row.WonDate ?? row.StageDate ?? DateOnly.FromDateTime(row.UpdatedAt.UtcDateTime),
            LostDate = row.StageDate ?? DateOnly.FromDateTime(row.UpdatedAt.UtcDateTime),
            WonValue = row.ContractValue != 0 ? row.ContractValue : row.Value
        });
        var matched = result switch
        {
            "won" => details.Where(row => row.Stage == "trung" && row.WonDate >= start && row.WonDate < end),
            "lost" => details.Where(row => row.Stage == "mat" && row.LostDate >= start && row.LostDate < end),
            "waiting" => details.Where(row => row.Stage == "ket_thuc"),
            "open" => details.Where(row => SalesRules.Open.Contains(row.Stage)),
            _ => throw new SalesFault(400, "revenue_result", "Nhóm doanh số không hợp lệ")
        };
        var total = await matched.CountAsync();
        var rows = await matched.OrderByDescending(row => result == "won" ? row.WonDate : result == "lost" ? row.LostDate : DateOnly.FromDateTime(row.UpdatedAt.UtcDateTime))
            .ThenBy(row => row.Id).Skip((page - 1) * size).Take(size)
            .Select(row => new RevenueOpportunity(row.Id, row.Name, row.Stage, result == "won" ? row.WonDate : result == "lost" ? row.LostDate : null,
                result == "won" ? row.WonValue : row.Value)).ToArrayAsync();
        return new(page, size, total, rows);
    }
    public async Task<Dashboard> Dashboard(SalesActor a, int year, int month, Guid? company, Guid? bu, Guid? owner)
    {
        if (year is < 2000 or > 2200 || month is < 1 or > 12) throw new SalesFault(400, "invalid_period", "Năm hoặc tháng không hợp lệ");
        var activeStages = SalesRules.Open.Take(5).ToArray(); var start = new DateOnly(year, 1, 1); var end = start.AddYears(1); var monthStart = new DateOnly(year, month, 1); var monthEnd = monthStart.AddMonths(1);
        var now = clock.GetUtcNow(); var today = SalesRules.VietnamDate(now); var asOf = today.Year == year && today.Month == month ? today : monthEnd.AddDays(-1);
        var q = service.Opportunities(a).AsNoTracking().Where(d => !d.Archived);
        var customers = service.Customers(a).AsNoTracking().Where(c => !c.Archived);
        if (company != null) { q = q.Where(d => d.CompanyId == company); customers = customers.Where(c => c.CompanyId == company); }
        if (bu != null) { q = q.Where(d => d.BusinessUnitId == bu); customers = customers.Where(c => c.BusinessUnitId == bu); }
        if (owner != null) { q = q.Where(d => d.OwnerId == owner); customers = customers.Where(c => c.OwnerId == owner); }
        // Match legacy date-only fallback (UTC ISO updatedAt slice), distinct from VN server business dates.
        var values = q.Select(d => new { d.OwnerId, d.CompanyId, d.BusinessUnitId, d.Stage, d.Service, d.Value, WonValue = d.ContractValue != 0 ? d.ContractValue : d.Value, WonDate = d.WonDate ?? d.StageDate ?? DateOnly.FromDateTime(d.UpdatedAt.UtcDateTime), LostDate = d.StageDate ?? DateOnly.FromDateTime(d.UpdatedAt.UtcDateTime) });
        var stages = await q.GroupBy(d => d.Stage).Select(g => new AmountGroup(g.Key, g.Count(), g.Sum(d => d.Value))).ToArrayAsync();
        var result = await values.Where(d => d.Stage == "trung" && d.WonDate >= monthStart && d.WonDate < monthEnd || d.Stage == "mat" && d.LostDate >= monthStart && d.LostDate < monthEnd).GroupBy(_ => 1).Select(g => new { Won = g.Count(d => d.Stage == "trung"), Lost = g.Count(d => d.Stage == "mat"), Value = g.Sum(d => d.Stage == "trung" ? d.WonValue : 0) }).SingleOrDefaultAsync();
        var owners = await values.GroupBy(d => d.OwnerId ?? Guid.Empty).Select(g => new { Owner = g.Key, Won = g.Count(d => d.Stage == "trung"), Lost = g.Count(d => d.Stage == "mat"), Month = g.Sum(d => d.Stage == "trung" && d.WonDate >= monthStart && d.WonDate < monthEnd ? d.WonValue : 0), Ytd = g.Sum(d => d.Stage == "trung" && d.WonDate >= start && d.WonDate < monthEnd ? d.WonValue : 0), Year = g.Sum(d => d.Stage == "trung" && d.WonDate >= start && d.WonDate < end ? d.WonValue : 0), Open = g.Count(d => SalesRules.Open.Contains(d.Stage)), Pipeline = g.Sum(d => SalesRules.Open.Contains(d.Stage) ? d.Value : 0), Near = g.Sum(d => d.Stage == "thuong_thao" || d.Stage == "ket_thuc" ? d.Value : 0) }).ToArrayAsync();
        var tq = Targets(a).Where(t => t.Year == year);
        if (company != null) tq = tq.Where(t => t.CompanyId == company); if (bu != null) tq = tq.Where(t => t.BusinessUnitId == bu); if (owner != null) tq = tq.Where(t => t.OwnerId == owner);
        var targets = await tq.GroupBy(t => t.OwnerId).Select(g => new { Owner = g.Key, Month = g.Sum(t => t.Month == month ? t.Amount : 0), Ytd = g.Sum(t => t.Month <= month ? t.Amount : 0), Year = g.Sum(t => t.Amount) }).ToArrayAsync();
        // Only aggregate rows are materialized; no per-opportunity N+1 queries.
        var overdueIds=(await (alerts??new AlertEngine(db,service,clock)).Current(a,company,bu,owner,asOf)).Where(r=>r.Category=="over").Select(r=>r.OpportunityId).Distinct().ToArray();
        var slowQuery = q.Where(d=>overdueIds.Contains(d.Id));
        var slow = await slowQuery.GroupBy(d => d.OwnerId ?? Guid.Empty).Select(g => new { Owner = g.Key, Count = g.Count(), Idle = g.Average(d => d.LastActivityAt == null ? (double?)null : (now - d.LastActivityAt.Value).TotalDays) }).ToArrayAsync();
        var people = owners.Select(o => o.Owner).Union(targets.Select(t => t.Owner)).Select(id => { var o = owners.SingleOrDefault(x => x.Owner == id); var t = targets.SingleOrDefault(x => x.Owner == id); var sl = slow.SingleOrDefault(x => x.Owner == id); var gap = (t?.Ytd ?? 0) - (o?.Ytd ?? 0); return new OwnerResult(id, o?.Won ?? 0, o?.Lost ?? 0, o?.Month ?? 0, o?.Ytd ?? 0, o?.Year ?? 0, t?.Month ?? 0, t?.Ytd ?? 0, t?.Year ?? 0, o?.Open ?? 0, o?.Pipeline ?? 0, o?.Near ?? 0, SalesRules.WinRate(o?.Won ?? 0, o?.Lost ?? 0), sl?.Count ?? 0, (decimal)Math.Round(sl?.Idle ?? 0, 0, MidpointRounding.AwayFromZero), (t?.Ytd ?? 0) == 0 ? "" : gap <= 0 ? "low" : gap > (o?.Near ?? 0) ? "high" : "mid"); }).OrderBy(x => x.OwnerId).ToArray();
        var avg = people.Length == 0 ? 0 : people.Sum(p => p.Open) / (decimal)people.Length;
        people = people.Select(p => p with { Load = avg == 0 ? "" : p.Open >= avg * 1.5m && p.Open >= 3 ? "nhiều" : p.Open <= avg * .5m ? "ít" : "bình thường", AverageOpen = Math.Round(avg, 1, MidpointRounding.AwayFromZero) }).ToArray();
        var services = await values.GroupBy(d => d.Service).Select(g => new AmountGroup(g.Key, g.Count(), g.Sum(d => d.Stage == "trung" ? d.WonValue : 0))).ToArrayAsync();
        // srcTable uses CUSTOMER source, not opportunity source.
        var classifiedSources = from d in q
                                join customer in customers on d.CustomerId equals customer.Id into related
                                from customer in related.DefaultIfEmpty()
                                where customer != null || d.CustomerId == null
                                select new { Key = customer == null ? d.Source : customer.Source, d.Stage, d.Value, d.ContractValue };
        var sources = await classifiedSources.GroupBy(d => d.Key).Select(g => new AmountGroup(g.Key, g.Count(), g.Sum(d => d.Stage == "trung" ? (d.ContractValue != 0 ? d.ContractValue : d.Value) : 0))).ToArrayAsync();
        var companies = await values.GroupBy(d => d.CompanyId).Select(g => new AmountGroup(g.Key.ToString(), g.Count(), g.Sum(d => d.Stage == "trung" ? d.WonValue : 0))).ToArrayAsync();
        var units = await values.GroupBy(d => d.BusinessUnitId).Select(g => new AmountGroup(g.Key == null ? "unassigned" : g.Key.Value.ToString(), g.Count(), g.Sum(d => d.Stage == "trung" ? d.WonValue : 0))).ToArrayAsync();
        var fromUtc = new DateTimeOffset(year, 1, 1, 0, 0, 0, TimeSpan.Zero); var untilUtc = fromUtc.AddYears(1);
        var cm = await customers.Where(c => c.CreatedAt >= fromUtc && c.CreatedAt < untilUtc).GroupBy(c => c.CreatedAt.Month).Select(g => new AmountGroup(g.Key.ToString(), g.Count(), 0)).ToArrayAsync();
        var om = await q.Select(d => new { Date = d.ReceivedDate ?? DateOnly.FromDateTime(d.CreatedAt.UtcDateTime) }).Where(d => d.Date >= start && d.Date < end).GroupBy(d => d.Date.Month).Select(g => new AmountGroup(g.Key.ToString(), g.Count(), 0)).ToArrayAsync();
        var explicitYear = await q.Where(d => d.Stage == "trung" && d.WonDate >= start && d.WonDate < end).SumAsync(d => d.ContractValue != 0 ? d.ContractValue : d.Value);
        var blockValues = await values.GroupBy(d => d.CompanyId).Select(g => new { Company = g.Key, People = g.Select(d => d.OwnerId).Distinct().Count(), Open = g.Count(d => SalesRules.Open.Contains(d.Stage)), Pipeline = g.Sum(d => SalesRules.Open.Contains(d.Stage) ? d.Value : 0), Month = g.Sum(d => d.Stage == "trung" && d.WonDate >= monthStart && d.WonDate < monthEnd ? d.WonValue : 0), Ytd = g.Sum(d => d.Stage == "trung" && d.WonDate >= start && d.WonDate < monthEnd ? d.WonValue : 0), Near = g.Sum(d => d.Stage == "thuong_thao" || d.Stage == "ket_thuc" ? d.Value : 0) }).ToArrayAsync();
        var blockTargets = await tq.GroupBy(t => t.CompanyId).Select(g => new { Company = g.Key, People = g.Select(t => t.OwnerId).Distinct().Count(), Month = g.Sum(t => t.Month == month ? t.Amount : 0), Ytd = g.Sum(t => t.Month <= month ? t.Amount : 0) }).ToArrayAsync();
        var blockSlow = await slowQuery.GroupBy(d => d.CompanyId).Select(g => new { Company = g.Key, Count = g.Count() }).ToArrayAsync();
        var blocks = blockValues.Select(b => b.Company).Union(blockTargets.Select(b => b.Company)).Select(id => { var v = blockValues.SingleOrDefault(b => b.Company == id); var t = blockTargets.SingleOrDefault(b => b.Company == id); var sl = blockSlow.SingleOrDefault(b => b.Company == id); var gap = (t?.Ytd ?? 0) - (v?.Ytd ?? 0); return new BlockResult(id, t?.People ?? v?.People ?? 0, v?.Open ?? 0, v?.Pipeline ?? 0, sl?.Count ?? 0, v?.Month ?? 0, t?.Month ?? 0, v?.Ytd ?? 0, t?.Ytd ?? 0, v?.Near ?? 0, (t?.Ytd ?? 0) == 0 ? "" : gap <= 0 ? "low" : gap > (v?.Near ?? 0) ? "high" : "mid"); }).ToArray();
        var serviceRows = await values.GroupBy(d => d.Service).Select(g => new { Key = g.Key, Open = g.Count(d => SalesRules.Open.Contains(d.Stage)), Pipeline = g.Sum(d => SalesRules.Open.Contains(d.Stage) ? d.Value : 0), Won = g.Count(d => d.Stage == "trung"), Lost = g.Count(d => d.Stage == "mat"), Revenue = g.Sum(d => d.Stage == "trung" ? d.WonValue : 0) }).ToArrayAsync();
        var serviceStats = serviceRows.Select(r => new BreakdownResult(r.Key, r.Open, r.Pipeline, r.Won, r.Lost, r.Revenue, SalesRules.WinRate(r.Won, r.Lost))).ToArray();
        var sourceRows = await classifiedSources.GroupBy(d => d.Key).Select(g => new { Key = g.Key, Open = g.Count(d => activeStages.Contains(d.Stage)), Pipeline = g.Sum(d => activeStages.Contains(d.Stage) ? d.Value : 0), Won = g.Count(d => d.Stage == "trung"), Lost = g.Count(d => d.Stage == "mat"), Revenue = g.Sum(d => d.Stage == "trung" ? (d.ContractValue != 0 ? d.ContractValue : d.Value) : 0) }).ToArrayAsync();
        var sourceStats = sourceRows.Select(r => new BreakdownResult(r.Key, r.Open, r.Pipeline, r.Won, r.Lost, r.Revenue, SalesRules.WinRate(r.Won, r.Lost))).ToArray();
        var customerSources = await customers.GroupBy(c => c.Source).Select(g => new AmountGroup(g.Key, g.Count(), 0)).ToArrayAsync();
        return new(year, month, stages, result?.Won ?? 0, result?.Lost ?? 0, result?.Value ?? 0, SalesRules.WinRate(result?.Won ?? 0, result?.Lost ?? 0), stages.Where(s => activeStages.Contains(s.Key)).Sum(s => s.Value), stages.Where(s => s.Key == "ket_thuc").Sum(s => s.Value), explicitYear, await customers.CountAsync(), people, services, sources, companies, units, cm, om, blocks, serviceStats, sourceStats, customerSources);
    }
    public IQueryable<SalesTarget> Targets(SalesActor a)
    {
        var q = db.Targets.AsNoTracking().Where(t => db.Set<Company>().Any(c => c.Id == t.CompanyId && c.Active) && (t.BusinessUnitId == null || db.Set<BusinessUnit>().Any(b => b.Id == t.BusinessUnitId && b.Active)));
        if (!a.User.Active) return q.Where(_ => false); if (a.User.Role == "director") return q;
        var wide = a.Grants.Where(g => g.BusinessUnitId == null).Select(g => g.CompanyId).ToArray(); var units = a.Grants.Where(g => g.BusinessUnitId != null).Select(g => g.BusinessUnitId!.Value).ToArray();
        return q.Where(t => wide.Contains(t.CompanyId) || t.BusinessUnitId != null && units.Contains(t.BusinessUnitId.Value));
    }
    public async Task<AmountGroup[]> TargetActuals(SalesActor actor, int year, Guid company, Guid? unit, Guid owner)
    {
        if (year is < 2000 or > 2200) throw new SalesFault(400, "invalid_period", "Năm không hợp lệ");
        var start = new DateOnly(year, 1, 1);
        var end = start.AddYears(1);
        var projects = ScopedOpportunities(actor, company, unit, owner).Where(row => row.Stage == "trung");
        return await projects.Select(row => new
        {
            Date = row.WonDate ?? row.StageDate ?? DateOnly.FromDateTime(row.UpdatedAt.UtcDateTime),
            Value = row.ContractValue != 0 ? row.ContractValue : row.Value
        }).Where(row => row.Date >= start && row.Date < end).GroupBy(row => row.Date.Month)
            .Select(group => new AmountGroup(group.Key.ToString(), group.Count(), group.Sum(row => row.Value))).ToArrayAsync();
    }

    private sealed record TargetScope(Guid CompanyId, Guid? BusinessUnitId, Guid OwnerId, string Name)
    {
        public (Guid Company, Guid? Unit, Guid Owner) Key => (CompanyId, BusinessUnitId, OwnerId);
    }

    public async Task<Page<TargetMatrixRow>> TargetMatrix(SalesActor actor, int year, Guid? company, Guid? unit, Guid? owner, int page, int size, CancellationToken ct)
    {
        SalesService.Bounds(page, size);
        if (year is < 2000 or > 2200) throw new SalesFault(400, "invalid_period", "Năm không hợp lệ");
        if (unit is Guid unitId)
        {
            var unitCompany = await core.BusinessUnits.Where(b => b.Id == unitId && b.Active).Select(b => (Guid?)b.CompanyId).SingleOrDefaultAsync(ct);
            if (unitCompany == null || company != null && company != unitCompany) throw new SalesFault(400, "invalid_unit", "Đơn vị không thuộc công ty đã chọn");
            SalesService.Demand(CorePolicy.InScope(actor.User, actor.Grants, unitCompany.Value, unitId));
            company = unitCompany;
        }

        var director = actor.User.Role == "director";
        var wide = actor.Grants.Where(m => m.BusinessUnitId == null).Select(m => m.CompanyId).ToArray();
        var allowedUnits = actor.Grants.Where(m => m.BusinessUnitId != null).Select(m => m.BusinessUnitId!.Value).ToArray();
        var memberships = from grant in core.Memberships.AsNoTracking()
                          join person in core.Users.AsNoTracking() on grant.UserId equals person.Id
                          where person.Active && person.Role == "sale" && (company == null || grant.CompanyId == company) && (owner == null || person.Id == owner)
                              && (unit == null || grant.BusinessUnitId == null || grant.BusinessUnitId == unit)
                              && (director || wide.Contains(grant.CompanyId) || unit != null || grant.BusinessUnitId != null && allowedUnits.Contains(grant.BusinessUnitId.Value))
                              && core.Companies.Any(c => c.Id == grant.CompanyId && c.Active)
                              && (grant.BusinessUnitId == null || core.BusinessUnits.Any(b => b.Id == grant.BusinessUnitId && b.Active))
                          select new { grant.CompanyId, BusinessUnitId = unit ?? grant.BusinessUnitId, OwnerId = person.Id, Name = person.DisplayName };
        var available = await memberships.Distinct().Take(1001).ToArrayAsync(ct);
        var stored = Targets(actor).Where(t => t.Year == year);
        if (company != null) stored = stored.Where(t => t.CompanyId == company);
        if (unit != null) stored = stored.Where(t => t.BusinessUnitId == unit);
        if (owner != null) stored = stored.Where(t => t.OwnerId == owner);
        var history = await (from target in stored
                             join person in db.Set<CoreUser>() on target.OwnerId equals person.Id
                             select new { target.CompanyId, target.BusinessUnitId, target.OwnerId, Name = person.DisplayName })
            .Distinct().Take(1001).ToArrayAsync(ct);
        var candidates = available.Select(row => new TargetScope(row.CompanyId, row.BusinessUnitId, row.OwnerId, row.Name)).ToArray();
        var writable = candidates.Select(row => row.Key).ToHashSet();
        var scopes = candidates.Concat(history.Select(row => new TargetScope(row.CompanyId, row.BusinessUnitId, row.OwnerId, row.Name))).DistinctBy(row => row.Key).ToArray();
        if (scopes.Length > 1000) throw new SalesFault(409, "target_scope_limit", "Thu hẹp công ty hoặc nhân viên để xem chỉ tiêu");
        var visible = scopes.OrderBy(row => row.Name).ThenBy(row => row.OwnerId).ThenBy(row => row.CompanyId).ThenBy(row => row.BusinessUnitId).Skip((page - 1) * size).Take(size).ToArray();
        if (visible.Length == 0) return new(page, size, scopes.Length, []);

        var owners = visible.Select(row => row.OwnerId).Distinct().ToArray();
        var targets = (await stored.Where(t => owners.Contains(t.OwnerId)).ToArrayAsync(ct))
            .ToLookup(t => (t.CompanyId, t.BusinessUnitId, t.OwnerId));
        var start = new DateOnly(year, 1, 1);
        var end = start.AddYears(1);
        var actuals = (await ScopedOpportunities(actor, company, unit, owner).Where(row => row.OwnerId.HasValue && owners.Contains(row.OwnerId.Value) && row.Stage == "trung")
            .Select(row => new {
                row.CompanyId, row.BusinessUnitId, row.OwnerId,
                Date = row.WonDate ?? row.StageDate ?? DateOnly.FromDateTime(row.UpdatedAt.UtcDateTime),
                Value = row.ContractValue != 0 ? row.ContractValue : row.Value
            }).Where(row => row.Date >= start && row.Date < end)
            .GroupBy(row => new { row.CompanyId, row.BusinessUnitId, row.OwnerId, row.Date.Month })
            .Select(group => new { group.Key.CompanyId, group.Key.BusinessUnitId, group.Key.OwnerId, group.Key.Month, Value = group.Sum(row => row.Value) })
            .ToArrayAsync(ct)).ToLookup(row => (row.CompanyId, row.OwnerId));

        var editor = actor.User.Role is "director" or "admin" or "manager";
        var rows = visible.Select(row => {
            var monthly = targets[row.Key].ToDictionary(t => t.Month);
            var achieved = actuals[(row.CompanyId, row.OwnerId)].Where(a => row.BusinessUnitId == null || a.BusinessUnitId == row.BusinessUnitId)
                .GroupBy(a => a.Month).ToDictionary(g => g.Key, g => g.Sum(a => a.Value));
            return new TargetMatrixRow(row.CompanyId, row.BusinessUnitId, row.OwnerId, row.Name,
                Enumerable.Range(1, 12).Select(month => monthly.GetValueOrDefault(month)?.Amount ?? 0).ToArray(),
                Enumerable.Range(1, 12).Select(month => monthly.GetValueOrDefault(month)?.Version ?? 0).ToArray(),
                Enumerable.Range(1, 12).Select(month => achieved.GetValueOrDefault(month)).ToArray(),
                editor && writable.Contains(row.Key) && CorePolicy.InScope(actor.User, actor.Grants, row.CompanyId, row.BusinessUnitId));
        }).ToArray();
        return new(page, size, scopes.Length, rows);
    }
    public async Task<IReadOnlyList<TrendRow>> Trends(SalesActor a, int year, int month, string dimension, Guid? company, Guid? bu, int months = 12, Guid? owner = null)
    {
        var (fromUtc, until) = TrendPeriod(year, month, months);
        var customers = TrendCustomers(a, dimension, company, bu, owner);
        return await customers.Where(c => c.CreatedAt >= fromUtc && c.CreatedAt < until)
            .GroupBy(c => new { c.Key, c.CreatedAt.Year, c.CreatedAt.Month })
            .OrderBy(g => g.Key.Year).ThenBy(g => g.Key.Month).ThenBy(g => g.Key.Key)
            .Select(g => new TrendRow(g.Key.Key, g.Key.Year, g.Key.Month, g.Count())).ToArrayAsync();
    }

    private static (DateTimeOffset From, DateTimeOffset Until) TrendPeriod(int year, int month, int months)
    {
        if (year is < 2000 or > 2200 || month is < 1 or > 12) throw new SalesFault(400, "invalid_period", "Kỳ không hợp lệ");
        if (months is not (6 or 12 or 24)) throw new SalesFault(400, "invalid_window", "Khoảng thời gian phải là 6, 12 hoặc 24 tháng");
        var until = new DateTimeOffset(year, month, 1, 0, 0, 0, TimeSpan.Zero).AddMonths(1);
        return (until.AddMonths(-months), until);
    }

    private sealed class TrendCustomerRow
    {
        public Guid Id { get; init; }
        public required string Key { get; init; }
        public required string Name { get; init; }
        public required string Industry { get; init; }
        public required string Region { get; init; }
        public required string Source { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
    }

    private IQueryable<TrendCustomerRow> TrendCustomers(SalesActor a, string dimension, Guid? company, Guid? bu, Guid? owner)
    {
        if (dimension is not ("source" or "industry" or "region" or "company" or "line" or "location"))
            throw new SalesFault(400, "invalid_dimension", "Chiều thống kê không hợp lệ");
        var customers = service.Customers(a).AsNoTracking().Where(c => !c.Archived);
        if (company != null) customers = customers.Where(c => c.CompanyId == company); if (bu != null) customers = customers.Where(c => c.BusinessUnitId == bu);
        if (owner != null) customers = customers.Where(c => c.OwnerId == owner);
        return from c in customers
               join unit in db.Set<BusinessUnit>() on c.BusinessUnitId equals unit.Id into units
               from u in units.DefaultIfEmpty()
               select new TrendCustomerRow
               {
                   Id = c.Id, Name = c.Name, Industry = c.Industry, Region = c.Region, Source = c.Source, CreatedAt = c.CreatedAt,
                   Key = dimension == "source" ? c.Source : dimension == "industry" ? c.Industry : dimension == "region" ? c.Region : dimension == "company" ? c.CompanyId.ToString() : dimension == "line" ? (u == null ? "unassigned" : u.Line) : (u == null ? "unassigned" : u.Location)
               };
    }

    public async Task<TrendSummary> TrendsSummary(SalesActor a, int year, int month, string dimension, Guid? company, Guid? bu, int months, Guid? owner)
    {
        var (fromUtc, until) = TrendPeriod(year, month, months);
        var customers = TrendCustomers(a, dimension, company, bu, owner);
        var projects = ScopedOpportunities(a, company, bu, owner);
        var startDate = DateOnly.FromDateTime(fromUtc.UtcDateTime);
        var endDate = DateOnly.FromDateTime(until.UtcDateTime);
        var totals = from d in projects
                     group d by d.CustomerId into g
                     select new
                     {
                         CustomerId = g.Key, Opportunities = g.Count(),
                         NewOpportunities = g.Count(d => (d.ReceivedDate ?? DateOnly.FromDateTime(d.CreatedAt.UtcDateTime)) >= startDate && (d.ReceivedDate ?? DateOnly.FromDateTime(d.CreatedAt.UtcDateTime)) < endDate),
                         Won = g.Count(d => d.Stage == "trung"),
                         OpenValue = g.Sum(d => SalesRules.Open.Contains(d.Stage) ? d.Value : 0),
                         WonValue = g.Sum(d => d.Stage == "trung" ? d.ContractValue != 0 ? d.ContractValue : d.Value : 0)
                     };
        var groups = await (from customer in customers
                            join total in totals on customer.Id equals total.CustomerId into stats
                            from total in stats.DefaultIfEmpty()
                            group new { customer, total } by customer.Key into g
                            select new TrendGroup(g.Key, g.Count(), g.Count(row => row.customer.CreatedAt >= fromUtc && row.customer.CreatedAt < until),
                                g.Sum(row => (int?)row.total!.Opportunities) ?? 0, g.Sum(row => (int?)row.total!.Won) ?? 0,
                                g.Sum(row => (decimal?)row.total!.OpenValue) ?? 0, g.Sum(row => (decimal?)row.total!.WonValue) ?? 0)).ToArrayAsync();
        var top = await (from customer in customers
                         join total in totals on customer.Id equals total.CustomerId
                         orderby total.NewOpportunities descending, total.OpenValue + total.WonValue descending, customer.Id
                         select new TrendCustomer(customer.Id, customer.Name, customer.Industry, customer.Region, customer.Source,
                             total.NewOpportunities, total.Opportunities, total.Won, total.OpenValue + total.WonValue)).Take(15).ToArrayAsync();
        return new(groups.OrderByDescending(g => g.NewCustomers).ThenByDescending(g => g.Customers).ThenBy(g => g.Key).ToArray(), top);
    }
    public async Task<TargetYear> SetTarget(TargetInput i, long[] versions, SalesActor a)
    {
        SalesService.Demand((a.User.Role is "director" or "admin" or "manager") && CorePolicy.InScope(a.User, a.Grants, i.CompanyId, i.BusinessUnitId));
        if (i.Year is < 2000 or > 2200 || i.Months is null || i.Months.Length != 12 || versions.Length != 12) throw new SalesFault(400, "invalid_target", "Cần 12 tháng và phiên bản tương ứng");
        if (!await core.Users.AnyAsync(u => u.Id == i.OwnerId && u.Active && u.Role == "sale") || !await core.Memberships.AnyAsync(m => m.UserId == i.OwnerId && m.CompanyId == i.CompanyId && (m.BusinessUnitId == null || m.BusinessUnitId == i.BusinessUnitId))) throw new SalesFault(400, "invalid_target_owner", "Chỉ giao chỉ tiêu cho nhân viên kinh doanh trong phạm vi");
        var existing = await db.Targets.Where(t => t.CompanyId == i.CompanyId && t.BusinessUnitId == i.BusinessUnitId && t.OwnerId == i.OwnerId && t.Year == i.Year).OrderBy(t => t.Month).ToListAsync();
        for (var month = 1; month <= 12; month++) { var t = existing.SingleOrDefault(t => t.Month == month); SalesService.Match(versions[month - 1], t?.Version ?? 0); if (t == null) { t = new SalesTarget { CompanyId = i.CompanyId, BusinessUnitId = i.BusinessUnitId, OwnerId = i.OwnerId, Year = i.Year, Month = month }; db.Targets.Add(t); existing.Add(t); } t.Amount = SalesRules.Money(i.Months[month - 1]); db.Entry(t).Property(t => t.UpdatedAt).CurrentValue = clock.GetUtcNow(); }
        db.Set<AuditEvent>().Add(new AuditEvent { ActorId = a.User.Id, Action = "sales_target_updated", ResourceType = "sales_target", ResourceId = i.OwnerId, CompanyId = i.CompanyId, CorrelationId = a.CorrelationId }); await db.SaveChangesAsync();
        return new(i.OwnerId, i.Year, existing.OrderBy(t => t.Month).Select(t => t.Amount).ToArray(), existing.OrderBy(t => t.Month).Select(t => t.Version).ToArray());
    }
}
