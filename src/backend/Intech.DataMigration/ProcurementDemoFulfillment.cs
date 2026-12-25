using Intech.Procurement.Domain;
using static Intech.Procurement.Domain.ProcurementAction;

namespace Intech.DataMigration;

internal sealed partial class ProcurementDemoSetup
{
    private void SeedEvaluation(Project project, string key, Proposal proposal, ProposalRevision revision, Guid lineId,
        DemoMaterial material, decimal quantity, Team team, Dictionary<Guid, Guid> signatures, Supplier[] suppliers,
        int index, int wave, DateTimeOffset assigned, DateOnly needed)
    {
        var recorded = assigned.AddHours(1);
        var target = Id(key + "/evaluation/revision");
        var evaluation = new Evaluation { Id = Id(key + "/evaluation"), ProposalId = proposal.Id,
            BusinessNumber = "PĐG-DEMO-" + Number(index * 7 + wave + 1) };
        db.AddRange(evaluation, new EvaluationRevision { Id = target, EvaluationId = evaluation.Id,
            ProposalId = proposal.Id, ProposalRevisionId = revision.Id, Revision = 1, RecordedAt = recorded, RecordedBy = team.Buyer });
        var first = (wave + index) % suppliers.Length;
        var chosen = suppliers[first];
        decimal total = 0;
        for (var position = 0; position < 2; position++)
        {
            var supplier = suppliers[(first + position) % suppliers.Length];
            var quoteId = Id(key + "/quote/" + position);
            var taxRate = position == 0 ? 8m : 10m;
            var unitPrice = material.Price + (index % 3 - 1) * 7_000m + position * 14_000m;
            var shipping = 44_000m + position * 22_000m;
            const decimal unloading = 18_000m;
            var subtotal = quantity * unitPrice + shipping + unloading;
            var tax = Vnd((quantity * unitPrice + unloading) * taxRate / 100 + shipping * 8m / 100);
            db.AddRange(new QuoteLine { QuoteId = quoteId, ProposalRevisionId = revision.Id, ProposalLineId = lineId,
                    Quantity = quantity, UnitPrice = unitPrice, TaxRate = taxRate },
                new QuoteFee { Id = Id(key + "/fee/" + position), QuoteId = quoteId, Position = 0, Description = "Bốc dỡ tại công trình · Demo",
                    Unit = "Lần", Quantity = 1, UnitPrice = unloading, TaxRate = taxRate },
                new SupplierQuote { Id = quoteId, EvaluationRevisionId = target, ProposalRevisionId = revision.Id, Position = position,
                    SupplierId = supplier.Id, SupplierSnapshot = supplier.Name, Currency = "VND", Selected = position == 0,
                    TermsSnapshot = position == 0 ? "Giao công trình | Chuyển khoản 30 ngày | Bảo hành 12 tháng"
                        : "Nhận tại kho | Chuyển khoản 15 ngày | Bảo hành 6 tháng",
                    Shipping = shipping, ShippingTaxRate = 8, Subtotal = subtotal, Tax = tax, Total = subtotal + tax });
            if (position == 0) total = subtotal + tax;
        }

        var approvedSteps = wave is 0 or 6 && index % 5 < 2 ? index % 5 : 2;
        if (wave == 6 && index % 5 == 2) return; // A selected comparison still in draft.
        AddRound(project, "evaluation", target, team.Buyer, recorded, [team.Manager, team.Director], approvedSteps,
            EvaluationApprove, EvaluationWrite, signatures, basis: quantity * material.Price);
        if (approvedSteps != 2) return;

        var approvedAt = recorded.AddHours(2);
        var ordered = revision.BusinessDate!.Value.AddDays(1);
        var shipped = wave is >= 1 and <= 4 || wave == 5 && index % 3 == 0;
        var delivered = shipped ? ordered.AddDays(index % 4 == 0 ? 11 : 4) : (DateOnly?)null;
        var promised = wave == 6 && index % 3 == 0 ? needed.AddDays(4) : needed.AddDays(-1);
        var quoted = index % 5 != 0;
        var invoice = shipped && index % 4 != 1;
        var handedOver = shipped && index % 5 != 1;
        var receiptAt = handedOver ? Local(delivered!.Value, 17) : (DateTimeOffset?)null;
        db.Add(new PurchaseTracking { ProposalLineId = lineId, RequestedOn = needed, OrderedOn = ordered, CommittedOn = needed,
            PromisedOn = promised, DeliveredOn = delivered, QuoteStamped = quoted, InvoiceReceived = invoice,
            HandedOverAt = receiptAt, Version = receiptAt.HasValue ? 3 : shipped ? 2 : 1 });
        Track("order", 1, team.Buyer, Local(ordered, 9), null, null);
        if (delivered.HasValue) Track("delivery", 2, team.Buyer, Local(delivered.Value, 15), delivered, null);
        if (receiptAt.HasValue)
        {
            var receipt = Id(key + "/receipt");
            var attachment = assets.Add(core, db, project, Id(key + "/receipt/evidence"), team.Author, revision.Id, "receipt", receiptAt.Value);
            db.AddRange(new Receipt { Id = receipt, ProposalRevisionId = revision.Id, ConfirmedBy = team.Author,
                    ConfirmedAt = receiptAt, Note = "Đã xác nhận nguyên dòng · Demo" },
                new ReceiptLine { ReceiptId = receipt, ProposalRevisionId = revision.Id, ProposalLineId = lineId },
                new ReceiptEvidence { ReceiptId = receipt, AssetId = attachment });
            Track("receipt", 3, team.Author, receiptAt.Value, delivered, receiptAt);
            if (wave <= 2)
                db.Add(new SupplierRating { EvaluationRevisionId = target, RatedBy = team.Manager, RatedAt = receiptAt.Value.AddHours(1),
                    Quality = 3 + index % 3, Schedule = delivered > needed ? 2 : 5, Note = "Đánh giá giao hàng và chất lượng · Demo" });
        }

        var due = (delivered ?? needed).AddDays(20);
        db.Add(new PaymentSchedule { EvaluationId = evaluation.Id, DueOn = due });
        if (wave is >= 1 and <= 4)
            SeedPayment(project, key, target, chosen, total, team, signatures, wave, index, approvedAt, delivered!.Value);

        void Track(string action, long version, Guid actor, DateTimeOffset at, DateOnly? actual, DateTimeOffset? received) =>
            db.Add(new TrackingEvent { Id = Id(key + "/tracking/" + action), ProposalLineId = lineId, Version = version,
                Action = action, ActorId = actor, RecordedAt = at, RequestedOn = needed, OrderedOn = ordered,
                CommittedOn = needed, PromisedOn = promised, DeliveredOn = actual, HandedOverAt = received });
    }

    private void SeedPayment(Project project, string key, Guid evaluation, Supplier supplier, decimal total, Team team,
        Dictionary<Guid, Guid> signatures, int wave, int index, DateTimeOffset pricingApproved, DateOnly delivered)
    {
        var recorded = Local(delivered, 18);
        if (recorded < pricingApproved || recorded.AddHours(3) > now) return;
        var request = Id(key + "/payment");
        var revision = Id(key + "/payment/revision");
        var line = Id(key + "/payment/line");
        var posting = Id(key + "/payment/posting");
        var pending = wave == 4;
        var partial = index % 3 == 1;
        var amount = partial ? Vnd(total / 2) : total;
        var kind = partial ? "tam-ung" : "thanh-toan";
        db.AddRange(new PaymentRequest { Id = request, BusinessNumber = "ĐNTT-DEMO-" + Number(index * 7 + wave + 1), Version = pending ? 0 : 1 },
            new PaymentRequestRevision { Id = revision, RequestId = request, Revision = 1, SupplierId = supplier.Id,
                SupplierSnapshot = supplier.Name, SupplierFullName = supplier.FullName, SupplierTaxCode = supplier.TaxCode,
                SupplierBank = supplier.Bank, SupplierBankAccount = supplier.BankAccount, Kind = kind, Currency = "VND", RecordedBy = team.Finance,
                RecordedAt = recorded, RequestedOn = delivered.AddDays(7), Note = "Đề nghị thanh toán công trình · Demo" },
            new PaymentRequestLine { Id = line, RevisionId = revision, EvaluationRevisionId = evaluation,
                TotalSnapshot = total, OutstandingSnapshot = total, Amount = amount });
        AddRound(project, "payment", revision, team.Finance, recorded, [team.Director], pending ? 0 : 1,
            PaymentApprove, PaymentWrite, signatures);
        if (pending) return;
        var posted = recorded.AddHours(2);
        db.AddRange(new PaymentPosting { Id = posting, RequestId = request, RequestRevisionId = revision,
                RecordedBy = team.Finance, RecordedAt = posted },
            new PaymentEntry { Id = Id(key + "/payment/entry"), EvaluationRevisionId = evaluation, PostingId = posting,
                RequestRevisionId = revision, RequestLineId = line, Currency = "VND", Amount = amount, Kind = kind,
                PaidOn = delivered, RecordedBy = team.Finance, RecordedAt = posted });
    }

    private void AddRound(Project project, string workflow, Guid revision, Guid submitter, DateTimeOffset submitted,
        Guid[] signers, int approvals, ProcurementAction approveAction, ProcurementAction submitAction, Dictionary<Guid, Guid> signatures,
        bool reject = false, string[]? roles = null, ProcurementAction[]? signActions = null, decimal? basis = null)
    {
        var round = Id(revision.ToString("N") + "/approval");
        var complete = reject || approvals == signers.Length;
        var decisionCount = approvals + (reject ? 1 : 0);
        var closed = complete ? submitted.AddHours(decisionCount) : (DateTimeOffset?)null;
        db.Add(new ApprovalRound { Id = round, Workflow = workflow, SubmittedBy = submitter, SubmittedAt = submitted,
            ClosedAt = closed, ProposalRevisionId = workflow == "proposal" ? revision : null, Version = decisionCount,
            SubmitterSignatureAssetId = workflow == "proposal" ? signatures[submitter] : null,
            EvaluationRevisionId = workflow == "evaluation" ? revision : null, PaymentRequestRevisionId = workflow == "payment" ? revision : null,
            CodeRequestRevisionId = workflow == "catalog" ? revision : null,
            NormRevisionId = workflow.StartsWith("norm", StringComparison.Ordinal) ? revision : null, ApprovedBasisSnapshot = basis });
        for (var position = 0; position < signers.Length; position++)
        {
            var step = Id(round.ToString("N") + "/" + position);
            var signer = signers[position];
            db.Add(new ApprovalStep { Id = step, RoundId = round, Position = position, AssigneeId = signer, RoleSnapshot = roles?[position] });
            if (position <= decisionCount)
                Notice(step, signer, signActions?[position] ?? approveAction, submitted.AddHours(position), position == 0 ? workflow switch
                {
                    "proposal" => "proc_proposal_submitted", "payment" => "proc_payment_approval",
                    "evaluation" => "proc_quotation_approval", "catalog" => "proc_catalog_approval", _ => "proc_norm_approval"
                } : "proc_approval_assigned");
            if (position >= decisionCount) continue;
            var yes = position < approvals;
            db.Add(new ApprovalDecision { StepId = step, ActorId = signer, Outcome = yes ? "approved" : "rejected",
                RecordedAt = submitted.AddHours(position + 1),
                SignatureAssetId = yes && workflow != "payment" ? signatures[signer] : null,
                Reason = yes ? null : "Cần làm rõ quy cách vật tư · Demo" });
        }
        if (complete) Notice(null, submitter, submitAction, closed!.Value, reject ? "proc_rejected" : "proc_approved");

        void Notice(Guid? step, Guid recipient, ProcurementAction action, DateTimeOffset at, string code) =>
            db.Add(new ProcurementNotice { Id = Id(round.ToString("N") + "/notice/" + (step?.ToString("N") ?? "result")),
                RoundId = round, RecipientId = recipient, RequiredAction = action, ProjectIds = [project.Id], Code = code,
                RecordedAt = at, StepId = step });
    }
}
