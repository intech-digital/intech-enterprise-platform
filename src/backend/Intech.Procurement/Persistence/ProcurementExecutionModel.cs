using Intech.Procurement.Domain;
using Microsoft.EntityFrameworkCore;

namespace Intech.Procurement.Persistence;

internal static partial class ProcurementModel
{
    internal static void ConfigureExecution(ModelBuilder model)
    {
        ConfigureApprovals(model);
        ConfigureReceiptsAndStock(model);
        ConfigurePayments(model);
    }

    private static void ConfigureApprovals(ModelBuilder model)
    {
        var round = model.Entity<ApprovalRound>().ToTable("approval_rounds", table => table.HasCheckConstraint(
            "ck_procurement_approval_revision",
            """num_nonnulls("NormRevisionId", "ProposalRevisionId", "EvaluationRevisionId", "CodeRequestRevisionId", "PaymentRequestRevisionId") = 1"""));
        round.Property(x => x.Workflow).HasMaxLength(80);
        round.HasOne<NormRevision>().WithMany().HasForeignKey(x => x.NormRevisionId).OnDelete(DeleteBehavior.Restrict);
        round.HasOne<ProposalRevision>().WithMany().HasForeignKey(x => x.ProposalRevisionId).OnDelete(DeleteBehavior.Restrict);
        round.HasOne<EvaluationRevision>().WithMany().HasForeignKey(x => x.EvaluationRevisionId).OnDelete(DeleteBehavior.Restrict);
        round.HasOne<CodeRequestRevision>().WithMany().HasForeignKey(x => x.CodeRequestRevisionId).OnDelete(DeleteBehavior.Restrict);
        round.HasOne<PaymentRequestRevision>().WithMany().HasForeignKey(x => x.PaymentRequestRevisionId).OnDelete(DeleteBehavior.Restrict);
        round.HasOne<ApprovalRound>().WithMany().HasForeignKey(x => x.PreviousRoundId).OnDelete(DeleteBehavior.Restrict);
        Version(round);

        var step = model.Entity<ApprovalStep>().ToTable("approval_steps", table =>
            table.HasCheckConstraint("ck_procurement_approval_position", "\"Position\" >= 0"));
        step.Property(x => x.RoleSnapshot).HasMaxLength(160);
        step.HasIndex(x => new { x.RoundId, x.Position }).IsUnique();
        step.HasIndex(x => new { x.AssigneeId, x.RoundId });
        step.HasOne<ApprovalRound>().WithMany().HasForeignKey(x => x.RoundId).OnDelete(DeleteBehavior.Restrict);

        var decision = Table<ApprovalDecision>(model, "approval_decisions");
        decision.HasKey(x => x.StepId);
        decision.Property(x => x.Outcome).HasMaxLength(64);
        decision.HasOne<ApprovalStep>().WithOne().HasForeignKey<ApprovalDecision>(x => x.StepId).OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureReceiptsAndStock(ModelBuilder model)
    {
        var track = Table<PurchaseTracking>(model, "purchase_tracking");
        track.HasKey(x => x.ProposalLineId);
        track.HasOne<ProposalLine>().WithOne().HasForeignKey<PurchaseTracking>(x => x.ProposalLineId).OnDelete(DeleteBehavior.Restrict);
        Version(track);

        var trackingEvent = Table<TrackingEvent>(model, "tracking_events");
        trackingEvent.HasIndex(x => new { x.ProposalLineId, x.Version }).IsUnique();
        trackingEvent.HasOne<ProposalLine>().WithMany().HasForeignKey(x => x.ProposalLineId).OnDelete(DeleteBehavior.Restrict);

        var receipt = Table<Receipt>(model, "receipts");
        receipt.HasAlternateKey(x => new { x.Id, x.ProposalRevisionId });
        receipt.HasOne<ProposalRevision>().WithMany().HasForeignKey(x => x.ProposalRevisionId).OnDelete(DeleteBehavior.Restrict);

        var line = Table<ReceiptLine>(model, "receipt_lines");
        line.HasKey(x => new { x.ReceiptId, x.ProposalLineId });
        line.HasOne<Receipt>().WithMany().HasForeignKey(x => new { x.ReceiptId, x.ProposalRevisionId })
            .HasPrincipalKey(x => new { x.Id, x.ProposalRevisionId }).OnDelete(DeleteBehavior.Restrict);
        line.HasOne<ProposalLine>().WithMany().HasForeignKey(x => new { x.ProposalLineId, x.ProposalRevisionId })
            .HasPrincipalKey(x => new { x.Id, x.RevisionId }).OnDelete(DeleteBehavior.Restrict);

        var evidence = Table<ReceiptEvidence>(model, "receipt_evidence");
        evidence.HasKey(x => new { x.ReceiptId, x.AssetId });
        evidence.HasOne<Receipt>().WithMany().HasForeignKey(x => x.ReceiptId).OnDelete(DeleteBehavior.Restrict);

        var movement = Table<StockMovement>(model, "stock_movements");
        movement.HasAlternateKey(x => new { x.Id, x.ProjectId });
        movement.Property(x => x.Kind).HasMaxLength(64);
        movement.Property(x => x.UnitSnapshot).HasMaxLength(160);
        movement.HasIndex(x => new { x.ProjectId, x.MaterialId, x.BusinessDate });
        movement.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<Warehouse>().WithMany().HasForeignKey(x => new { x.WarehouseId, x.ProjectId })
            .HasPrincipalKey(x => new { x.Id, x.ProjectId }).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<Material>().WithMany().HasForeignKey(x => x.MaterialId).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<Receipt>().WithMany().HasForeignKey(x => x.ReceiptId).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<StockMovement>().WithMany().HasForeignKey(x => new { x.ReversesMovementId, x.ProjectId })
            .HasPrincipalKey(x => new { x.Id, x.ProjectId }).OnDelete(DeleteBehavior.Restrict);

        var rating = model.Entity<SupplierRating>().ToTable("supplier_ratings", table =>
            table.HasCheckConstraint("ck_procurement_rating", """
                "Quality" BETWEEN 1 AND 5 AND "Schedule" BETWEEN 1 AND 5
                """));
        rating.HasKey(x => x.EvaluationRevisionId);
        rating.HasOne<EvaluationRevision>().WithOne().HasForeignKey<SupplierRating>(x => x.EvaluationRevisionId).OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigurePayments(ModelBuilder model)
    {
        var request = Table<PaymentRequest>(model, "payment_requests");
        request.Property(x => x.BusinessNumber).HasMaxLength(160);
        request.HasIndex(x => x.BusinessNumber);
        Version(request);

        var revision = Table<PaymentRequestRevision>(model, "payment_request_revisions");
        revision.HasAlternateKey(x => new { x.Id, x.RequestId });
        revision.HasIndex(x => new { x.RequestId, x.Revision }).IsUnique();
        revision.Property(x => x.Kind).HasMaxLength(64);
        revision.Property(x => x.Currency).HasMaxLength(3);
        revision.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
        revision.HasOne<PaymentRequest>().WithMany().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Restrict);

        var line = Table<PaymentRequestLine>(model, "payment_request_lines");
        line.HasAlternateKey(x => new { x.Id, x.RevisionId, x.EvaluationRevisionId });
        line.HasIndex(x => new { x.RevisionId, x.EvaluationRevisionId }).IsUnique();
        line.HasOne<PaymentRequestRevision>().WithMany().HasForeignKey(x => x.RevisionId).OnDelete(DeleteBehavior.Restrict);
        line.HasOne<EvaluationRevision>().WithMany().HasForeignKey(x => x.EvaluationRevisionId).OnDelete(DeleteBehavior.Restrict);

        var posting = Table<PaymentPosting>(model, "payment_postings");
        posting.HasAlternateKey(x => new { x.Id, x.RequestRevisionId });
        posting.HasIndex(x => x.RequestId).IsUnique();
        posting.HasOne<PaymentRequestRevision>().WithMany().HasForeignKey(x => new { x.RequestRevisionId, x.RequestId })
            .HasPrincipalKey(x => new { x.Id, x.RequestId }).OnDelete(DeleteBehavior.Restrict);

        var entry = model.Entity<PaymentEntry>().ToTable("payment_entries", table => table.HasCheckConstraint(
            "ck_procurement_payment_posting_link",
            """num_nonnulls("PostingId", "RequestRevisionId", "RequestLineId") IN (0, 3)"""));
        entry.HasAlternateKey(x => new { x.Id, x.EvaluationRevisionId });
        entry.Property(x => x.Currency).HasMaxLength(3);
        entry.HasIndex(x => new { x.EvaluationRevisionId, x.PaidOn });
        entry.HasIndex(x => x.RequestLineId).IsUnique().HasFilter("\"RequestLineId\" IS NOT NULL");
        entry.HasOne<EvaluationRevision>().WithMany().HasForeignKey(x => x.EvaluationRevisionId).OnDelete(DeleteBehavior.Restrict);
        entry.HasOne<PaymentPosting>().WithMany().HasForeignKey(x => new { x.PostingId, x.RequestRevisionId })
            .HasPrincipalKey(x => new { x.Id, x.RequestRevisionId }).OnDelete(DeleteBehavior.Restrict);
        entry.HasOne<PaymentRequestLine>().WithMany().HasForeignKey(x => new { x.RequestLineId, x.RequestRevisionId, x.EvaluationRevisionId })
            .HasPrincipalKey(x => new { x.Id, x.RevisionId, x.EvaluationRevisionId }).OnDelete(DeleteBehavior.Restrict);
        entry.HasOne<PaymentEntry>().WithMany().HasForeignKey(x => new { x.ReversesEntryId, x.EvaluationRevisionId })
            .HasPrincipalKey(x => new { x.Id, x.EvaluationRevisionId }).OnDelete(DeleteBehavior.Restrict);

        var schedule = Table<PaymentSchedule>(model, "payment_schedules");
        schedule.HasKey(x => x.EvaluationId);
        schedule.HasOne<Evaluation>().WithOne().HasForeignKey<PaymentSchedule>(x => x.EvaluationId).OnDelete(DeleteBehavior.Restrict);
        Version(schedule);
    }
}
