using System.Text.Json;
using Intech.BuildingBlocks;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Procurement;

internal static partial class ProcurementOperationalReports
{
    private static async Task<ReportSummary?> Summarize(ProcurementDbContext db, FoundationDbContext core,
        Project[] projects, ProposalRow[] proposals, TrackingLine[] lines, ProposalRow[] timeline,
        ILookup<Guid, TrackingLine> timelineLines, ReportOrder[] orders, HashSet<Guid> priceIds, HashSet<Guid> contractIds,
        HashSet<Guid> documentIds, IQueryable<Proposal> quoteReadable, Dictionary<Guid, TimelineRowState> timelineStates,
        bool construction, DateOnly today, DateOnly month, CancellationToken ct)
    {
        if (month.Year is < 1901 or > 9998) return null;
        var start = new DateOnly(month.Year, month.Month, 1);
        var byRevision = proposals.ToDictionary(row => row.RevisionId);
        var byProject = projects.ToDictionary(row => row.Id);
        var projectIds = projects.Select(row => row.Id).ToArray();
        var normIds = await EffectiveDashboardNorms(db, projectIds, ct);
        var budgets = await (from revision in db.Set<NormRevision>()
                             join line in db.Set<NormLine>() on revision.Id equals line.RevisionId
                             where normIds.Contains(revision.Id)
                             select new BudgetRow(revision.ProjectId, line.MaterialId, line.Quantity, line.ReferencePrice, line.AmountSnapshot))
            .Take(50001).ToArrayAsync(ct);
        if (budgets.Length > 50000) return null;
        var budgetByProject = budgets.ToLookup(row => row.ProjectId);
        var budgetByMaterial = budgets.Where(row => row.MaterialId.HasValue).ToLookup(row => (row.ProjectId, row.MaterialId));
        var revisions = db.Set<EvaluationRevision>();
        var ids = proposals.Select(row => row.RevisionId).ToArray();
        var prices = await (from line in db.Set<QuoteLine>()
                            join quote in db.Set<SupplierQuote>() on line.QuoteId equals quote.Id
                            join revision in revisions on quote.EvaluationRevisionId equals revision.Id
                            where ids.Contains(line.ProposalRevisionId) && quote.Selected && quoteReadable.Any(row => row.Id == revision.ProposalId)
                                && !revisions.Any(next => next.EvaluationId == revision.EvaluationId && next.Revision > revision.Revision)
                            select new { line.ProposalLineId, line.UnitPrice, quote.Currency })
            .Take(50001).ToArrayAsync(ct);
        if (prices.Length > 50000) return null;
        var pricesByLine = prices.ToLookup(row => row.ProposalLineId);
        var lossJson = await db.Set<BusinessPolicy>().Where(policy => policy.ProjectId == null && policy.Key == "legacy.loss-reasons")
            .OrderByDescending(policy => policy.Revision).Select(policy => policy.Settings).FirstOrDefaultAsync(ct);
        var lossReasons = lossJson is null ? null : JsonSerializer.Deserialize<string[]>(lossJson)?.ToHashSet(StringComparer.Ordinal);
        var classifications = await db.Set<BusinessPolicy>().Where(row => row.ProjectId.HasValue && priceIds.Contains(row.ProjectId.Value)
                && row.Key == ProcurementCatalogCommands.ReasonClassificationKey)
            .OrderByDescending(row => row.Revision).Take(5001).ToArrayAsync(ct);
        if (classifications.Length > 5000) return null;
        var byProjectPolicy = classifications.ToLookup(row => row.ProjectId);
        var parsed = classifications.ToDictionary(row => row.Id,
            row => JsonSerializer.Deserialize<Dictionary<string, bool>>(row.Settings) ?? []);
        var byProposalPolicy = proposals.ToDictionary(row => row.Id, row =>
        {
            var policy = row.LegacyState == null
                ? byProjectPolicy[row.ProjectId].FirstOrDefault(item => item.RecordedAt <= row.RecordedAt)
                : null;
            return policy == null ? null : parsed[policy.Id];
        });
        bool IsLoss(ProposalRow proposal, string reason) =>
            byProposalPolicy[proposal.Id]?.GetValueOrDefault(reason) == true ||
            byProposalPolicy[proposal.Id]?.ContainsKey(reason) != true && lossReasons?.Contains(reason) == true;
        var detail = lines.Select(line =>
        {
            var proposal = byRevision[line.RevisionId];
            var project = byProject[proposal.ProjectId];
            var candidates = pricesByLine[line.Id].Take(2).ToArray();
            var knownPrice = candidates.Length == 1 && candidates[0].Currency == "VND" ? candidates[0].UnitPrice : null;
            var bud = budgetByMaterial[(project.Id, line.MaterialId)].ToArray();
            var normQty = line.NormQuantity ?? (bud.Length == 0 ? null : bud.Sum(x => x.Quantity));
            var normPrice = bud.Length > 0 && bud.All(x => x.Price.HasValue) && bud.Sum(x => x.Quantity) > 0
                ? bud.Sum(x => x.Amount) / bud.Sum(x => x.Quantity) : null;
            var requested = line.Quantity;
            var delivered = line.DeliveredOn.HasValue;
            var late = line.NeededOn.HasValue && (line.DeliveredOn ?? today) > line.NeededOn;
            var risk = !delivered && line.NeededOn >= today &&
                (line.PromisedOn > line.NeededOn || !line.OrderedOn.HasValue && line.NeededOn <= today.AddDays(3));
            var commitment = line.CommittedOn.HasValue && (line.DeliveredOn ?? line.PromisedOn ?? today) > line.CommittedOn;
            var docs = documentIds.Contains(project.Id) && (((candidates.Length > 0 || delivered || line.OrderedOn.HasValue)
                && !line.QuoteStamped) || delivered && (!line.InvoiceReceived || !line.HandedOver)
                || line.OtherPapers);
            var prior = line.PriorQuantity ?? 0m;
            var excess = normQty.HasValue && requested.HasValue ? Math.Max(0, prior + requested.Value - normQty.Value)
                - Math.Max(0, prior - normQty.Value) : 0m;
            var outside = project.HasNorm == true && bud.Length == 0 && (normQty is null or 0) && budgetByProject[project.Id].Any();
            var overQty = project.HasNorm == true && !outside && excess > 0;
            var financial = priceIds.Contains(project.Id);
            var loss = line.VarianceReason != null && IsLoss(proposal, line.VarianceReason)
                ? (outside ? requested : excess) * (knownPrice ?? normPrice ?? 0m) : 0m;
            return new DashboardLine(proposal.Id, project.Id, line.MaterialId, requested, knownPrice * requested,
                candidates.Length == 0 ? normPrice * requested : knownPrice * requested, normPrice, delivered, line.OrderedOn.HasValue || delivered,
                late, risk, commitment, docs, overQty, outside, financial, line.OriginalNeed, loss);
        }).ToArray();
        var overPrices = detail.Where(row => row.Financial && row.MaterialId.HasValue && row.Committed.HasValue && row.NormPrice > 0)
            .GroupBy(row => (row.ProjectId, row.MaterialId)).Select(rows =>
            {
                var whole = budgetByMaterial[rows.Key].Sum(row => row.Amount);
                var actual = rows.Sum(row => row.Committed) ?? 0;
                var atQuantity = rows.Sum(row => row.NormPrice * row.Quantity) ?? 0;
                var variance = actual - atQuantity;
                var overTotal = actual - (whole ?? 0);
                return new { rows.Key, Amount = Math.Max(variance > .5m ? variance : 0, whole > 0 && overTotal > .5m ? overTotal : 0) };
            }).Where(row => row.Amount > 0).ToDictionary(row => row.Key, row => row.Amount);
        bool PriceFlag(DashboardLine row) => row.Committed.HasValue && overPrices.ContainsKey((row.ProjectId, row.MaterialId));

        var byProposal = detail.ToLookup(row => row.ProposalId);
        var byProjectLine = detail.ToLookup(row => row.ProjectId);
        var proposalIds = proposals.Select(row => row.Id).ToArray();
        var assignments = await db.Set<ProposalBuyer>().Where(row => proposalIds.Contains(row.ProposalId))
            .Select(row => new { row.ProposalId, row.BuyerId }).ToArrayAsync(ct);
        var buyerIds = assignments.Select(row => row.BuyerId).Distinct().ToArray();
        var names = await core.Users.Where(row => buyerIds.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.DisplayName, ct);
        var assigned = assignments.ToLookup(row => row.ProposalId, row => row.BuyerId);
        var buyers = detail.SelectMany(line => assigned[line.ProposalId].DefaultIfEmpty(Guid.Empty).Select(id => (id, line)))
            .GroupBy(row => row.id).Select(rows => new
            {
                id = rows.Key, name = names.GetValueOrDefault(rows.Key, "Chưa phân công"),
                proposals = rows.Select(row => row.line.ProposalId).Distinct().Count(), lines = rows.Count(),
                ordered = rows.Count(row => row.line.Ordered), delivered = rows.Count(row => row.line.Delivered),
                late = rows.Count(row => row.line.Late), overPrice = rows.Count(row => PriceFlag(row.line)), missingDocuments = rows.Count(row => row.line.Documents)
            }).OrderBy(row => row.id == Guid.Empty).ThenBy(row => row.name).ToArray();

        var rows = projects.Select(project =>
        {
            var group = byProjectLine[project.Id].ToArray();
            var price = priceIds.Contains(project.Id);
            var contract = contractIds.Contains(project.Id) ? project.ContractAfterVat : null;
            var budget = project.HasNorm == false ? contract
                : budgetByProject[project.Id].Any(row => row.Amount.HasValue) ? budgetByProject[project.Id].Sum(row => row.Amount) : null;
            return new ProjectSummary(project.Id, project.Code, project.Name, contract, price ? budget : null,
                price ? group.Where(row => row.Committed.HasValue).Sum(row => row.Committed) : null,
                price ? group.Where(row => row.Forecast.HasValue).Sum(row => row.Forecast) : null,
                price ? overPrices.Where(row => row.Key.ProjectId == project.Id).Sum(row => row.Value) : null,
                price && (lossReasons is not null || byProjectPolicy[project.Id].Any()) ? group.Sum(row => row.Loss) : null,
                group.Count(row => row.Late && !row.Delivered), group.Count(row => row.OverQty),
                group.Count(row => row.Outside), documentIds.Contains(project.Id) ? group.Count(row => row.Documents) : null);
        }).OrderBy(row => row.Code).ToArray();

        var thisMonth = timeline.Where(row => row.BusinessDate >= start && row.BusinessDate < start.AddMonths(1)).ToArray();
        var previousMonth = timeline.Where(row => row.BusinessDate >= start.AddMonths(-1) && row.BusinessDate < start).ToArray();
        var current = thisMonth.Where(row => row.BusinessDate <= today).ToArray();
        var daily = Enumerable.Range(1, DateTime.DaysInMonth(start.Year, start.Month)).Select(day =>
        {
            var date = new DateOnly(start.Year, start.Month, day);
            var active = date > today ? [] : current.Where(row => row.BusinessDate <= date).ToArray();
            return new { day, future = date > today, ok = active.Count(row => timelineStates[row.Id].Status == TimelineStatus.OnTime),
                risk = active.Count(row => timelineStates[row.Id].Status == TimelineStatus.Risk),
                late = active.Count(row => timelineStates[row.Id].Status == TimelineStatus.Late) };
        }).ToArray();
        bool Urgent(ProposalRow row) => row.Urgent == true || timelineLines[row.RevisionId].Any(line =>
            line.OriginalNeed.HasValue && line.OriginalNeed.Value.DayNumber - row.BusinessDate!.Value.DayNumber <= 3);
        bool Outside(ProposalRow row) => byProposal[row.Id].Any(line => line.Outside || line.OverQty);
        var unconfirmed = orders.Where(row => row.Unconfirmed > 0).Select(row => row.Id).ToHashSet();
        object Distribution(ProposalRow[] period) => new
        {
            total = period.Length, urgent = period.Count(Urgent), normal = period.Count(row => !Urgent(row)),
            outside = period.Count(Outside), unconfirmed = period.Count(row => unconfirmed.Contains(row.Id))
        };
        ConstructionSummary? constructionReport = null;
        if (construction)
        {
            var authorIds = timeline.Select(row => row.Author).OfType<Guid>().Distinct().ToArray();
            var authors = await core.Users.Where(row => authorIds.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.DisplayName, ct);
            var requests = timeline.Select(row =>
            {
                var need = timelineLines[row.RevisionId].Select(line => line.OriginalNeed).Min();
                var lead = need.HasValue && row.BusinessDate.HasValue ? need.Value.DayNumber - row.BusinessDate.Value.DayNumber : (int?)null;
                var name = row.AuthorName ?? (row.Author.HasValue ? authors.GetValueOrDefault(row.Author.Value) : null);
                var loss = priceIds.Contains(row.ProjectId) && (lossReasons is not null || byProposalPolicy.GetValueOrDefault(row.Id) is not null)
                    ? byProposal[row.Id].Sum(line => line.Loss) : null;
                return new ConstructionLine(row.Id, row.ProjectId, row.ProjectName, row.Number, row.Author, name ?? "(không rõ)",
                    row.BusinessDate, need, lead, row.Urgent == true, row.Urgent == true || lead <= 3, Outside(row),
                    unconfirmed.Contains(row.Id), loss, timelineStates[row.Id].Stage.ToString());
            }).ToArray();
            decimal? Cost(ConstructionLine[] eligible) => eligible.Length > 0 && eligible.All(row => row.Loss.HasValue)
                ? eligible.Sum(row => row.Loss) : null;
            var groups = requests.GroupBy(row => (row.AuthorId, row.Author)).Select(group =>
            {
                var items = group.ToArray();
                var urgent = items.Count(row => row.Urgent);
                var rate = (decimal)urgent / items.Length;
                var grade = rate >= .5m && urgent >= 2 ? "Hay đặt gấp" : rate >= .25m && urgent > 0 ? "Cần chú ý" : "Tốt";
                return new ConstructionRequester(group.Key.AuthorId, group.Key.Author, items.Select(row => row.Project).Distinct().Order().ToArray(),
                    items.Length, urgent, rate, items.Count(row => row.Lead is >= 0 and <= 3), items.Count(row => row.Lead < 0),
                    MeanLead(items), items.Count(row => row.Outside), items.Count(row => row.AwaitingReceipt), Cost(items), grade);
            }).OrderByDescending(row => row.Rate).ThenByDescending(row => row.Urgent).ThenByDescending(row => row.Count).ToArray();
            constructionReport = new ConstructionSummary(requests.Length, requests.Count(row => row.Urgent), MeanLead(requests),
                requests.Count(row => row.AwaitingReceipt), Cost(requests), groups,
                requests.Where(row => row.Urgent).OrderBy(row => row.Lead ?? int.MaxValue).ThenBy(row => row.Id).ToArray(),
                requests.Where(row => row.Date.HasValue).GroupBy(row => new DateOnly(row.Date!.Value.Year, row.Date.Value.Month, 1))
                    .OrderBy(group => group.Key).Select(group => new ConstructionMonth(group.Key, group.Count(), group.Count(row => row.Urgent))).ToArray());
        }
        var warnings = new[]
        {
            new { key = "late", count = detail.Count(row => row.Late) },
            new { key = "risk", count = detail.Count(row => row.Risk) },
            new { key = "commitment", count = detail.Count(row => row.Commitment) },
            new { key = "price", count = detail.Count(PriceFlag) },
            new { key = "quantity", count = detail.Count(row => row.OverQty) },
            new { key = "outside", count = detail.Count(row => row.Outside) },
            new { key = "documents", count = detail.Count(row => row.Documents) }
        };
        decimal? Total(Func<ProjectSummary, decimal?> select) => rows.Any(row => select(row).HasValue) ? rows.Sum(select) : null;
        return new ReportSummary(new
        {
            month = start, daily, previous = Distribution(previousMonth), distribution = Distribution(current), construction = constructionReport,
            incomplete = new { total = orders.Count(row => row.Lines > 0 && (row.Delivered < row.Lines || row.Unconfirmed > 0)),
                overdue = orders.Count(row => row.Overdue > 0), risk = orders.Count(row => row.Overdue == 0 && row.Risk > 0),
                stale = orders.Any(row => row.Stale.HasValue) ? orders.Count(row => row.Stale > 0) : (int?)null },
            warnings,
            warningLines = detail.Count(row => row.Late || row.Risk || row.Commitment || PriceFlag(row) || row.OverQty || row.Outside || row.Documents),
            buyers, projects = rows, totals = new { contract = Total(row => row.Contract), budget = Total(row => row.Budget),
                committed = Total(row => row.Committed), forecast = Total(row => row.Forecast), overPrice = Total(row => row.OverPrice), loss = Total(row => row.Loss),
                overdue = rows.Sum(row => row.Overdue), lateDelivered = detail.Count(row => row.Late && row.Delivered),
                risk = detail.Count(row => row.Risk), overQuantity = rows.Sum(row => row.OverQuantity),
                outside = rows.Sum(row => row.Outside), missingDocuments = rows.Any(row => row.MissingDocuments.HasValue) ? rows.Sum(row => row.MissingDocuments) : null }
        }, constructionReport);
    }

    private static decimal? MeanLead(IEnumerable<ConstructionLine> requests) => requests.Average(row => (decimal?)row.Lead);

    private sealed record ReportSummary(object Dashboard, ConstructionSummary? Construction);
    private sealed record ConstructionSummary(int Count, int Urgent, decimal? AverageLead, int AwaitingReceipt, decimal? Loss,
        ConstructionRequester[] Groups, ConstructionLine[] Orders, ConstructionMonth[] Months);
    private sealed record ConstructionMonth(DateOnly Month, int Count, int Urgent);
    private sealed record ConstructionRequester(Guid? AuthorId, string Author, string[] Projects, int Count, int Urgent, decimal Rate,
        int Near, int Late, decimal? AverageLead, int Outside, int AwaitingReceipt, decimal? Loss, string Grade);

    private sealed record BudgetRow(Guid ProjectId, Guid? MaterialId, decimal? Quantity, decimal? Price, decimal? Snapshot)
    {
        public decimal? Amount => Snapshot ?? Quantity * Price;
    }

    private sealed record ConstructionLine(Guid Id, Guid ProjectId, string Project, string? Number, Guid? AuthorId, string Author,
        DateOnly? Date, DateOnly? NeededOn, int? Lead, bool ExplicitlyUrgent, bool Urgent, bool Outside, bool AwaitingReceipt, decimal? Loss, string Stage);

    private sealed record DashboardLine(Guid ProposalId, Guid ProjectId, Guid? MaterialId, decimal? Quantity,
        decimal? Committed, decimal? Forecast, decimal? NormPrice, bool Delivered, bool Ordered,
        bool Late, bool Risk, bool Commitment, bool Documents, bool OverQty, bool Outside, bool Financial, DateOnly? OriginalNeed, decimal? Loss);

    private sealed record ProjectSummary(Guid Id, string Code, string Name, decimal? Contract, decimal? Budget,
        decimal? Committed, decimal? Forecast, decimal? OverPrice, decimal? Loss, int Overdue, int OverQuantity, int Outside, int? MissingDocuments);
}
