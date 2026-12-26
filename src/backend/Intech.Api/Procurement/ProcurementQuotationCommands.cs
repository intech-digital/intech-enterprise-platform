using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Procurement.ProcurementCommandContext;

namespace Intech.Api.Procurement;

internal static class ProcurementQuotationCommands
{
    private static async Task<IResult> Suppliers(Guid? projectId, Guid? companyId, Guid? unitId, string? projectType,
        string? search, int? offset, int? limit, HttpContext http, ProcurementAccess access, ProcurementDbContext db, CancellationToken ct)
    {
        if (search?.Length > 120 || projectType is not (null or "xay-lap" or "bao-tri" or "do-kiem" or "bao-hanh"))
            return Results.BadRequest();
        var allowed = await access.ProjectIds(http.User, ProcurementAction.SupplierRead, ct);
        if (projectId.HasValue && !allowed.Contains(projectId.Value)) return Results.NotFound();
        if (allowed.Length == 0) return Results.Forbid();
        var links = from link in db.Set<ProjectSupplier>()
                    join project in db.Set<Project>() on link.ProjectId equals project.Id
                    where allowed.Contains(project.Id) && (!projectId.HasValue || project.Id == projectId)
                        && (!companyId.HasValue || project.CompanyId == companyId) && (!unitId.HasValue || project.BusinessUnitId == unitId)
                        && (projectType == null || project.ProjectType == projectType)
                    select link;
        var suppliers = db.Set<Supplier>().Where(supplier => links.Any(link => link.SupplierId == supplier.Id));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            suppliers = suppliers.Where(row => row.Name.Contains(term) || row.FullName != null && row.FullName.Contains(term)
                || row.TaxCode != null && row.TaxCode.Contains(term)
                || db.Set<SupplierAlias>().Any(alias => alias.SupplierId == row.Id && alias.Name.Contains(term)));
        }
        var count = await suppliers.CountAsync(ct);
        var items = await suppliers.OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Skip(Math.Max(0, offset ?? 0)).Take(Math.Clamp(limit ?? 25, 1, 100))
            .Select(row => new { row.Id, row.Name, row.FullName, row.Version, row.TaxCode, row.Address,
                ProjectIds = links.Where(link => link.SupplierId == row.Id).OrderBy(link => link.ProjectId).Select(link => link.ProjectId).ToArray() })
            .ToArrayAsync(ct);
        return Results.Ok(new { count, items });
    }

    internal static void MapQuotationCommands(this RouteGroupBuilder group)
    {
        group.MapPost("/projects/{projectId:guid}/suppliers", (Guid projectId, SupplierInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "supplier.register", projectId, input, c => c.ProjectPermission(projectId, ProcurementAction.SupplierWrite), async c =>
            {
                var supplier = new Supplier { Id = Guid.NewGuid(), Name = Text(input.Name, 400) };
                SaveSupplier(supplier, input);
                await ValidateSupplier(c, projectId, supplier);
                c.Db.Add(supplier);
                c.Db.Add(new ProjectSupplier { ProjectId = projectId, SupplierId = supplier.Id });
                return new CommandOutcome(supplier.Id, Version: 0);
            }));
        group.MapPut("/projects/{projectId:guid}/suppliers/{id:guid}", (Guid projectId, Guid id, SupplierUpdateInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "supplier.update", id, new { projectId, input }, c => SupplierPermission(c, projectId, id, true), async c =>
            {
                var supplier = await c.Db.Set<Supplier>().SingleAsync(row => row.Id == id, c.Ct);
                var version = c.Advance(supplier, input.ExpectedVersion);
                var previous = supplier.Name;
                SaveSupplier(supplier, input.Profile);
                await ValidateSupplier(c, projectId, supplier);
                if (previous != supplier.Name && !await c.Db.Set<SupplierAlias>().AnyAsync(row => row.SupplierId == id && row.Name == previous, c.Ct))
                    c.Db.Add(new SupplierAlias { SupplierId = id, Name = previous });
                return new(id, Version: version);
            }));
        group.MapPost("/projects/{projectId:guid}/suppliers/{id:guid}/link", (Guid projectId, Guid id, SupplierLinkInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "supplier.link", id, new { projectId, input }, async c =>
            {
                await SupplierPermission(c, input.SourceProjectId, id, false);
                await c.ProjectPermission(projectId, ProcurementAction.SupplierWrite);
                var sameOrganization = await (from source in c.Db.Set<Project>()
                                              from target in c.Db.Set<Project>()
                                              where source.Id == input.SourceProjectId && target.Id == projectId
                                                  && source.CompanyId == target.CompanyId && source.BusinessUnitId == target.BusinessUnitId
                                              select target.Id).AnyAsync(c.Ct);
                Require(sameOrganization, "resource_not_found", 404);
            }, async c =>
            {
                if (!await c.Db.Set<ProjectSupplier>().AnyAsync(row => row.ProjectId == projectId && row.SupplierId == id, c.Ct))
                    c.Db.Add(new ProjectSupplier { ProjectId = projectId, SupplierId = id });
                return new(id, projectId);
            }));
        group.MapGet("/projects/{projectId:guid}/suppliers", Suppliers);
        group.MapGet("/suppliers", Suppliers);
        group.MapPost("/proposals/{id:guid}/evaluations", (Guid id, QuoteInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "evaluation.create", id, input, c => c.ProposalPermission(id, ProcurementAction.EvaluationWrite),
                c => SaveQuote(c, id, input, null, null)));
        group.MapPut("/proposals/{id:guid}/evaluations/{evaluationId:guid}", (Guid id, Guid evaluationId, QuoteRevisionInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "evaluation.revise", evaluationId, new { id, input }, c => c.ProposalPermission(id, ProcurementAction.EvaluationWrite),
                c => SaveQuote(c, id, input.Quote, evaluationId, input)));
        group.MapPost("/proposals/{id:guid}/evaluations/{evaluationId:guid}/submit", (Guid id, Guid evaluationId, QuoteSubmitInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "evaluation.submit", evaluationId, new { id, input }, c => c.ProposalPermission(id, ProcurementAction.EvaluationWrite),
                c => Submit(c, id, evaluationId, input)));
        group.MapPost("/proposals/{id:guid}/evaluations/{evaluationId:guid}/rounds/{roundId:guid}/steps/{stepId:guid}/decision",
            (Guid id, Guid evaluationId, Guid roundId, Guid stepId, QuoteDecisionInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "evaluation.decide", roundId, new { id, evaluationId, stepId, input }, c => c.ProposalPermission(id, ProcurementAction.EvaluationApprove), async c =>
            {
                var proposal = await c.ProposalPermission(id, ProcurementAction.EvaluationApprove);
                ProcurementProposalCommands.Active(proposal);
                var revision = await LatestEvaluation(c, id, evaluationId, input.RevisionId);
                await ProcurementProposalCommands.Latest(c, id, revision.ProposalRevisionId);
                var current = await ProcurementRounds.Current(c, revision.Id, ProcurementRounds.Evaluation);
                Require(current.State == "pending" && current.Round?.Id == roundId, "invalid_evaluation_round", 409);
                var decision = input.Decision ?? throw new ProcurementCommandFault(400, "decision_required");
                if (decision.Approve)
                {
                    await SelectedSupplier(c, revision.Id, proposal.ProjectId);
                    await RequireExclusiveApprovedLines(c, revision.Id);
                }
                return await ProcurementRounds.Decide(c, current.Round!, stepId, decision, proposal.ProjectId);
            }));
        group.MapPost("/proposals/{id:guid}/evaluations/{evaluationId:guid}/rating", (Guid id, Guid evaluationId, RatingInput input, HttpContext http, ProcurementCommands commands) =>
            commands.Run(http, "supplier.rate", evaluationId, new { id, input }, c => c.ProposalPermission(id, ProcurementAction.ReceiptConfirm), async c =>
            {
                var proposal = await c.ProposalPermission(id, ProcurementAction.ReceiptConfirm);
                ProcurementProposalCommands.Active(proposal);
                var revision = await LatestEvaluation(c, id, evaluationId, input.RevisionId);
                var quote = await ApprovedQuote(c, revision.Id, proposal.ProjectId, requireProfile: false);
                var missing = await c.Db.Set<QuoteLine>().AnyAsync(line => line.QuoteId == quote.Id
                    && !c.Db.Set<ReceiptLine>().Any(receipt => receipt.ProposalLineId == line.ProposalLineId), c.Ct);
                Require(!missing && await c.Db.Set<QuoteLine>().AnyAsync(row => row.QuoteId == quote.Id, c.Ct), "delivery_not_fully_received", 409);
                Require(input.Quality is >= 1 and <= 5 && input.Schedule is >= 1 and <= 5, "invalid_rating");
                Require(!await c.Db.Set<SupplierRating>().AnyAsync(row => row.EvaluationRevisionId == revision.Id, c.Ct), "already_rated", 409);
                c.Db.Add(new SupplierRating { EvaluationRevisionId = revision.Id, RatedBy = c.UserId, RatedAt = c.Now,
                    Quality = input.Quality, Schedule = input.Schedule, Note = OptionalText(input.Note, 1200) });
                return new(revision.Id);
            }));
    }

    private static async Task ValidateSupplier(ProcurementCommandContext c, Guid projectId, Supplier supplier)
    {
        var name = supplier.Name.ToLowerInvariant();
        var tax = supplier.TaxCode?.ToLowerInvariant();
        var duplicate = await (from link in c.Db.Set<ProjectSupplier>()
                               join row in c.Db.Set<Supplier>() on link.SupplierId equals row.Id
                               where link.ProjectId == projectId && row.Id != supplier.Id
                                   && (row.Name.ToLower() == name || tax != null && row.TaxCode != null && row.TaxCode.ToLower() == tax
                                       || c.Db.Set<SupplierAlias>().Any(alias => alias.SupplierId == row.Id && alias.Name.ToLower() == name))
                               select row.Id).AnyAsync(c.Ct);
        Require(!duplicate, "duplicate_supplier", 409);
    }

    private static void SaveSupplier(Supplier supplier, SupplierInput input)
    {
        Require(input is not null, "invalid_supplier");
        supplier.Name = Text(input!.Name, 400);
        supplier.FullName = OptionalText(input.FullName, 400);
        supplier.TaxCode = OptionalText(input.TaxCode, 80);
        supplier.Address = OptionalText(input.Address, 400);
        supplier.BankAccount = OptionalText(input.BankAccount, 120);
        supplier.Bank = OptionalText(input.Bank, 160);
    }

    private static async Task SupplierPermission(ProcurementCommandContext c, Guid project, Guid supplier, bool allLinks)
    {
        var scopes = await c.Access.ProjectIds(c.Actor, ProcurementAction.SupplierWrite, c.Ct);
        var links = await c.Db.Set<ProjectSupplier>().Where(row => row.SupplierId == supplier).Select(row => row.ProjectId).ToArrayAsync(c.Ct);
        Require(scopes.Contains(project) && links.Contains(project) && (!allLinks || links.All(scopes.Contains)), "resource_not_found", 404);
    }

    internal static async Task<EvaluationRevision> LatestEvaluation(ProcurementCommandContext c, Guid proposal, Guid evaluation, Guid revision)
    {
        var row = await c.Db.Set<EvaluationRevision>().Where(item => item.ProposalId == proposal && item.EvaluationId == evaluation)
            .OrderByDescending(item => item.Revision).FirstOrDefaultAsync(c.Ct);
        if (row?.Id != revision) throw new ProcurementCommandFault(412, "evaluation_revision_not_current");
        return row;
    }

    internal static async Task<SupplierQuote> ApprovedQuote(ProcurementCommandContext c, Guid revision, Guid project, bool requireProfile)
    {
        Require((await ProcurementRounds.Current(c, revision, ProcurementRounds.Evaluation)).State == "approved", "evaluation_not_approved", 409);
        var quote = await c.Db.Set<SupplierQuote>().SingleOrDefaultAsync(row => row.EvaluationRevisionId == revision && row.Selected, c.Ct);
        Require(quote?.SupplierId is not null && quote.Total.HasValue, "selected_quote_missing", 409);
        await RequireExclusiveApprovedLines(c, revision);
        if (requireProfile) await SelectedSupplier(c, revision, project);
        return quote!;
    }

    private static async Task RequireExclusiveApprovedLines(ProcurementCommandContext c, Guid revision)
    {
        var selected = c.Db.Set<SupplierQuote>().Where(row => row.Selected);
        var lines = from line in c.Db.Set<QuoteLine>()
                    join quote in selected on line.QuoteId equals quote.Id
                    where quote.EvaluationRevisionId == revision
                    select line.ProposalLineId;
        var alternatives = await (from line in c.Db.Set<QuoteLine>()
                                  join quote in selected on line.QuoteId equals quote.Id
                                  where quote.EvaluationRevisionId != revision && lines.Contains(line.ProposalLineId)
                                  select quote.EvaluationRevisionId).Distinct().ToArrayAsync(c.Ct);
        foreach (var candidate in alternatives)
            Require((await ProcurementRounds.Current(c, candidate, ProcurementRounds.Evaluation)).State is not ("approved" or "unresolved"),
                "approved_quote_overlap", 409);
    }

    internal static async Task<Supplier> SelectedSupplier(ProcurementCommandContext c, Guid revision, Guid project)
    {
        var supplier = await (from quote in c.Db.Set<SupplierQuote>()
                            join link in c.Db.Set<ProjectSupplier>() on quote.SupplierId equals link.SupplierId
                            join item in c.Db.Set<Supplier>() on link.SupplierId equals item.Id
                            where quote.EvaluationRevisionId == revision && quote.Selected && link.ProjectId == project
                            select item).SingleOrDefaultAsync(c.Ct);
        Require(supplier is not null && !string.IsNullOrWhiteSpace(supplier.BankAccount) && !string.IsNullOrWhiteSpace(supplier.Bank),
            "supplier_bank_profile_required", 409);
        return supplier!;
    }

    private static async Task<CommandOutcome> Submit(ProcurementCommandContext c, Guid proposalId, Guid evaluationId, QuoteSubmitInput input)
    {
        var proposal = await c.ProposalPermission(proposalId, ProcurementAction.EvaluationWrite);
        ProcurementProposalCommands.Active(proposal);
        var revision = await LatestEvaluation(c, proposalId, evaluationId, input.RevisionId);
        var root = await c.Db.Set<Evaluation>().SingleAsync(row => row.Id == evaluationId, c.Ct);
        var version = c.Advance(root, input.ExpectedVersion);
        await RequireApprovedProposal(c, proposalId, revision.ProposalRevisionId);
        var state = await ProcurementRounds.Current(c, revision.Id, ProcurementRounds.Evaluation);
        Require(state.State is "draft" or "rejected" or "pending", "evaluation_already_approved", 409);
        Require(input.Signers is { Length: > 0 and <= 3 }, "invalid_signers");
        await ProcurementRounds.RequireSigners(c, proposal.ProjectId, input.Signers,
            Enumerable.Repeat(ProcurementAction.EvaluationApprove, input.Signers!.Length).ToArray(), true);
        var supplier = await SelectedSupplier(c, revision.Id, proposal.ProjectId);
        var selected = await c.Db.Set<SupplierQuote>().SingleAsync(row => row.EvaluationRevisionId == revision.Id && row.Selected, c.Ct);
        var terms = selected.TermsSnapshot?.Split(" | ");
        Require(terms is { Length: >= 3 } && terms.All(term => !string.IsNullOrWhiteSpace(term))
            && await c.Db.Set<QuoteLine>().AnyAsync(row => row.QuoteId == selected.Id, c.Ct)
            && !await c.Db.Set<QuoteLine>().AnyAsync(row => row.QuoteId == selected.Id && (row.UnitPrice == null || row.UnitPrice <= 0), c.Ct)
            && !await c.Db.Set<QuoteFee>().AnyAsync(row => row.QuoteId == selected.Id && row.UnitPrice == null, c.Ct),
            "selected_quote_incomplete", 409);
        var basis = await (from quote in c.Db.Set<SupplierQuote>()
                           join line in c.Db.Set<QuoteLine>() on quote.Id equals line.QuoteId
                           where quote.EvaluationRevisionId == revision.Id && quote.Selected && quote.SupplierId == supplier.Id
                           select (line.Quantity ?? 0) * (line.UnitPrice ?? 0)).SumAsync(c.Ct);
        basis += await c.Db.Set<QuoteFee>().Where(row => row.QuoteId == selected.Id)
            .SumAsync(row => row.Quantity * (row.UnitPrice ?? 0), c.Ct);
        var round = ProcurementRounds.Start(c, ProcurementRounds.Evaluation, revision.Id, input.Signers, [proposal.ProjectId], previous: state.Round?.Id, basis: Amount(basis));
        return new(round.Id, revision.Id, version, "pending");
    }

    private static async Task<CommandOutcome> SaveQuote(ProcurementCommandContext c, Guid id, QuoteInput input, Guid? evaluationId, QuoteRevisionInput? edit)
    {
        Require(input is not null && input.Options is { Length: > 0 and <= 3 } && input.Options.All(row => row is not null)
            && input.Options.Select(row => row.SupplierId).Distinct().Count() == input.Options.Length, "invalid_supplier_options");
        var proposal = await c.ProposalPermission(id, ProcurementAction.EvaluationWrite);
        ProcurementProposalCommands.Active(proposal);
        await RequireApprovedProposal(c, id, input!.ProposalRevisionId);
        var existing = await c.Db.Set<ProposalLine>().Where(row => row.RevisionId == input.ProposalRevisionId)
            .ToDictionaryAsync(row => row.Id, c.Ct);
        var supplierIds = input.Options.Select(row => row.SupplierId).ToArray();
        var suppliers = await (from link in c.Db.Set<ProjectSupplier>()
                               join supplier in c.Db.Set<Supplier>() on link.SupplierId equals supplier.Id
                               where link.ProjectId == proposal.ProjectId && supplierIds.Contains(supplier.Id)
                               select supplier).ToDictionaryAsync(row => row.Id, c.Ct);
        Require(suppliers.Count == supplierIds.Length
            && suppliers.Values.Select(row => row.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() == supplierIds.Length,
            "invalid_supplier_options");
        var selected = input.SelectedSupplierId ?? (suppliers.Count == 1 ? supplierIds[0] : (Guid?)null);
        Require(!selected.HasValue || suppliers.ContainsKey(selected.Value), "invalid_supplier_selection");

        var root = new Evaluation { Id = Guid.NewGuid(), ProposalId = id };
        var number = 1;
        var version = 0L;
        if (edit is not null && evaluationId.HasValue)
        {
            var prior = await LatestEvaluation(c, id, evaluationId.Value, edit.PreviousRevisionId);
            var status = await ProcurementRounds.Current(c, prior.Id, ProcurementRounds.Evaluation);
            Require(status.State is "draft" or "rejected", "evaluation_effective_revision_requires_review", 409);
            root = await c.Db.Set<Evaluation>().SingleAsync(row => row.Id == evaluationId.Value, c.Ct);
            version = c.Advance(root, edit.ExpectedVersion);
            number = prior.Revision + 1;
        }
        else
        {
            c.Db.Add(root);
        }
        var revision = new EvaluationRevision { Id = Guid.NewGuid(), EvaluationId = root.Id, ProposalId = id,
            ProposalRevisionId = input.ProposalRevisionId, Revision = number, RecordedBy = c.UserId, RecordedAt = c.Now };
        c.Db.Add(revision);
        Dictionary<Guid, decimal>? quantities = null;
        Guid[]? lineSet = null;
        for (var index = 0; index < input.Options.Length; index++)
        {
            var option = input.Options[index];
            Require(option.Lines is { Length: > 0 and <= 500 } && option.Lines.All(row => row is not null)
                && option.Lines.Select(row => row.ProposalLineId).Distinct().Count() == option.Lines.Length, "invalid_quote_lines");
            var ids = option.Lines!.Select(row => row.ProposalLineId).Order().ToArray();
            Require(lineSet is null || ids.SequenceEqual(lineSet), "quote_line_sets_differ");
            lineSet = ids;
            quantities ??= option.Lines.ToDictionary(row => row.ProposalLineId, row => row.Quantity);
            Require(option.Lines.All(row => quantities[row.ProposalLineId] == row.Quantity), "quote_quantities_differ");
            var positive = option.SupplierId == selected;
            var shipping = Amount(option.Shipping ?? 0);
            var shippingRate = TaxRate(option.ShippingVat ?? 8m);
            var subtotal = shipping;
            var tax = shipping * shippingRate / 100m;
            var quoteId = Guid.NewGuid();
            foreach (var item in option.Lines)
            {
                Require(existing.TryGetValue(item.ProposalLineId, out var line), "invalid_quote_line");
                var qty = Quantity(item.Quantity);
                var price = item.UnitPrice.HasValue ? Amount(item.UnitPrice.Value) : (decimal?)null;
                var rate = TaxRate(item.Vat ?? 8m);
                var reason = qty != line!.RequestedQuantity ? Text(item.QuantityChangeReason, 1200) : OptionalText(item.QuantityChangeReason, 1200);
                var extended = qty * (price ?? 0);
                subtotal += extended;
                tax += extended * rate / 100m;
                c.Db.Add(new QuoteLine { QuoteId = quoteId, ProposalRevisionId = input.ProposalRevisionId, ProposalLineId = item.ProposalLineId,
                    Quantity = qty, UnitPrice = price, TaxRate = rate, QuantityChangeReason = reason });
            }
            var fees = option.Fees ?? [];
            Require(fees.Length <= 100 && fees.All(fee => fee is not null), "invalid_quote_fees");
            for (var position = 0; position < fees.Length; position++)
            {
                var inputFee = fees[position];
                var quantity = Quantity(inputFee.Quantity);
                var price = inputFee.UnitPrice.HasValue ? Amount(inputFee.UnitPrice.Value) : (decimal?)null;
                var rate = TaxRate(inputFee.Vat ?? 8m);
                var extended = quantity * (price ?? 0);
                subtotal += extended;
                tax += extended * rate / 100m;
                c.Db.Add(new QuoteFee { Id = Guid.NewGuid(), QuoteId = quoteId, Position = position, SourceRow = inputFee.SourceRow,
                    Description = Text(inputFee.Description, 400), Unit = OptionalText(inputFee.Unit, 160), Quantity = quantity, UnitPrice = price, TaxRate = rate });
            }
            var terms = string.Join(" | ", OptionalText(option.DeliveryTerms, 400), OptionalText(option.PaymentTerms, 400), OptionalText(option.WarrantyTerms, 400));
            c.Db.Add(new SupplierQuote { Id = quoteId, EvaluationRevisionId = revision.Id, ProposalRevisionId = input.ProposalRevisionId,
                SupplierId = option.SupplierId, SupplierSnapshot = suppliers[option.SupplierId].Name, TermsSnapshot = terms, Currency = "VND",
                Position = index, Selected = positive, Shipping = shipping, ShippingTaxRate = shippingRate,
                Subtotal = Amount(subtotal), Tax = Amount(Round(tax)), Total = Amount(subtotal + Round(tax)) });
        }
        return new(root.Id, revision.Id, version, "draft");
    }

    private static decimal TaxRate(decimal value)
    {
        Require(value is >= 0 and <= 100 && value == decimal.Round(value, 6), "invalid_vat_rate");
        return value;
    }

    internal static async Task RequireApprovedProposal(ProcurementCommandContext c, Guid proposalId, Guid revisionId)
    {
        await ProcurementProposalCommands.Latest(c, proposalId, revisionId);
        Require((await ProcurementRounds.Current(c, revisionId, ProcurementApprovalAccess.ProposalWorkflow)).State == "approved",
            "proposal_not_approved", 409);
    }

    private sealed record SupplierInput(string Name, string? FullName, string? TaxCode, string? Address, string? BankAccount, string? Bank);
    private sealed record SupplierUpdateInput(long ExpectedVersion, SupplierInput Profile);
    private sealed record SupplierLinkInput(Guid SourceProjectId);
    internal static Task<CommandOutcome> ImportQuote(ProcurementCommandContext c, Guid proposal, QuoteInput quote) =>
        SaveQuote(c, proposal, quote, null, null);

    internal sealed record QuoteInput(Guid ProposalRevisionId, Guid? SelectedSupplierId, QuoteOptionInput[] Options);
    internal sealed record QuoteOptionInput(Guid SupplierId, decimal? Shipping, decimal? ShippingVat, string? DeliveryTerms,
        string? PaymentTerms, string? WarrantyTerms, QuoteLineInput[] Lines, QuoteFeeInput[]? Fees = null);
    internal sealed record QuoteFeeInput(string Description, string? Unit, decimal Quantity, decimal? UnitPrice, decimal? Vat, int? SourceRow = null);
    internal sealed record QuoteLineInput(Guid ProposalLineId, decimal Quantity, decimal? UnitPrice, decimal? Vat, string? QuantityChangeReason);
    private sealed record QuoteRevisionInput(Guid PreviousRevisionId, long ExpectedVersion, QuoteInput Quote);
    private sealed record QuoteSubmitInput(Guid RevisionId, long ExpectedVersion, Guid[] Signers);
    private sealed record QuoteDecisionInput(Guid RevisionId, DecisionInput Decision);
    private sealed record RatingInput(Guid RevisionId, int Quality, int Schedule, string? Note);
}
