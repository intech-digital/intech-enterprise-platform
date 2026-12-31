using Intech.Procurement.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Intech.Procurement.Persistence;

internal static partial class ProcurementModel
{
    internal static void ConfigureDocuments(ModelBuilder model)
    {
        var document = Table<ProcurementDocument>(model, "documents");
        document.Property(row => row.Kind).HasMaxLength(24);
        document.HasIndex(row => new { row.ProjectId, row.Kind, row.TargetId, row.CreatedAt });
        document.HasOne<Project>().WithMany().HasForeignKey(row => row.ProjectId).OnDelete(DeleteBehavior.Restrict);
        Version(document);
        var notice = Table<ProcurementNotice>(model, "workflow_notices");
        notice.Property(row => row.Code).HasMaxLength(40);
        notice.HasIndex(row => new { row.RecipientId, row.RecordedAt });
        notice.HasIndex(row => row.RecordedAt);
        notice.HasOne<ApprovalRound>().WithMany().HasForeignKey(row => row.RoundId).OnDelete(DeleteBehavior.Restrict);
        notice.HasOne<SupplierOrder>().WithMany().HasForeignKey(row => row.OrderId).OnDelete(DeleteBehavior.Restrict);
        notice.Property(row => row.DocumentIds).HasDefaultValueSql("'{}'::uuid[]");
        notice.ToTable(table => table.HasCheckConstraint("ck_procurement_notice_subject", "num_nonnulls(\"RoundId\", \"OrderId\") = 1"));
        var fee = Table<QuoteFee>(model, "quote_fees");
        fee.Property(row => row.Description).HasMaxLength(400);
        fee.Property(row => row.Unit).HasMaxLength(160);
        fee.HasIndex(row => new { row.QuoteId, row.Position }).IsUnique();
        fee.HasOne<SupplierQuote>().WithMany().HasForeignKey(row => row.QuoteId).OnDelete(DeleteBehavior.Restrict);
    }

    internal static void ConfigureMasterData(ModelBuilder model)
    {
        var project = Table<Project>(model, "projects");
        project.Property(row => row.ProjectType).HasMaxLength(24);
        project.Property(row => row.ShortName).HasMaxLength(40);
        project.Property(row => row.TaxCode).HasMaxLength(14);
        project.Property(row => row.Address).HasMaxLength(400);
        project.Property(x => x.Code).HasMaxLength(120);
        project.Property(x => x.Name).HasMaxLength(400);
        project.HasIndex(x => new { x.CompanyId, x.BusinessUnitId, x.Code });
        Version(project);

        var supplier = Table<Supplier>(model, "suppliers");
        supplier.Property(x => x.Name).HasMaxLength(400);
        supplier.HasIndex(x => x.Name);
        Version(supplier);

        var projectSupplier = Table<ProjectSupplier>(model, "project_suppliers");
        projectSupplier.HasKey(x => new { x.ProjectId, x.SupplierId });
        projectSupplier.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        projectSupplier.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);

        var supplierAlias = Table<SupplierAlias>(model, "supplier_aliases");
        supplierAlias.HasKey(x => new { x.SupplierId, x.Name });
        supplierAlias.Property(x => x.Name).HasMaxLength(400);
        supplierAlias.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);

        var unit = Table<MaterialUnit>(model, "material_units");
        unit.Property(x => x.Code).HasMaxLength(80);
        unit.Property(x => x.Name).HasMaxLength(160);
        unit.HasIndex(x => x.Code).IsUnique();

        var material = Table<Material>(model, "materials");
        material.Property(x => x.Code).HasMaxLength(160);
        material.Property(x => x.Name).HasMaxLength(400);
        material.HasIndex(x => x.Code);
        material.HasOne<MaterialUnit>().WithMany().HasForeignKey(x => x.UnitId).OnDelete(DeleteBehavior.Restrict);
        Version(material);

        var materialAlias = Table<MaterialAlias>(model, "material_aliases");
        materialAlias.HasKey(x => new { x.MaterialId, x.Code });
        materialAlias.Property(x => x.Code).HasMaxLength(160);
        materialAlias.HasOne<Material>().WithMany().HasForeignKey(x => x.MaterialId).OnDelete(DeleteBehavior.Restrict);

        var warehouse = Table<Warehouse>(model, "warehouses");
        warehouse.HasAlternateKey(x => new { x.Id, x.ProjectId });
        warehouse.Property(x => x.Code).HasMaxLength(120);
        warehouse.Property(x => x.Name).HasMaxLength(400);
        warehouse.HasIndex(x => new { x.ProjectId, x.Code }).IsUnique();
        warehouse.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);

        var policy = Table<BusinessPolicy>(model, "business_policies");
        policy.Property(x => x.Key).HasMaxLength(120);
        policy.Property(x => x.Settings).HasColumnType("jsonb");
        policy.HasIndex(x => new { x.ProjectId, x.Key, x.Revision }).IsUnique().AreNullsDistinct(false);
        policy.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
    }

    internal static void ConfigurePurchasing(ModelBuilder model)
    {
        var norm = Table<NormRevision>(model, "norm_revisions");
        norm.HasAlternateKey(x => new { x.Id, x.ProjectId });
        norm.Property(x => x.SourceNumber).HasMaxLength(160);
        norm.Property(x => x.ChangeReason).HasMaxLength(1200);
        norm.HasIndex(x => new { x.ProjectId, x.Revision }).IsUnique();
        norm.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        norm.HasOne<NormRevision>().WithMany().HasForeignKey(x => new { x.PreviousRevisionId, x.ProjectId })
            .HasPrincipalKey(x => new { x.Id, x.ProjectId }).OnDelete(DeleteBehavior.Restrict);

        var normLine = Table<NormLine>(model, "norm_lines");
        normLine.Property(x => x.MaterialCode).HasMaxLength(160);
        normLine.Property(x => x.LineKey).HasDefaultValueSql("gen_random_uuid()");
        normLine.Property(x => x.Number).HasMaxLength(40);
        normLine.Property(x => x.DescriptionSnapshot).HasMaxLength(2000);
        normLine.Property(x => x.Specification).HasMaxLength(400);
        normLine.Property(x => x.Brand).HasMaxLength(160);
        normLine.Property(x => x.Origin).HasMaxLength(160);
        normLine.Property(x => x.Category).HasMaxLength(160);
        normLine.Property(x => x.ContractQuantity).HasPrecision(36, 16);
        normLine.Property(x => x.ContractQuantityText).HasMaxLength(160);
        normLine.Property(x => x.QuantityText).HasMaxLength(160);
        normLine.Property(x => x.Note).HasMaxLength(1200);
        normLine.Property(x => x.UnitSnapshot).HasMaxLength(160);
        normLine.Property(x => x.Quantity).HasPrecision(36, 16);
        normLine.Property(x => x.ReferencePrice).HasPrecision(36, 16);
        normLine.Property(x => x.AmountSnapshot).HasPrecision(36, 16);
        normLine.HasIndex(x => new { x.RevisionId, x.Position }).IsUnique();
        // The same material may repeat anywhere in a revision. Only the line identity is unique.
        normLine.HasIndex(x => new { x.RevisionId, x.LineKey }).IsUnique();
        normLine.HasIndex(x => new { x.RevisionId, x.GroupKey });
        normLine.HasOne<NormGroup>().WithMany().HasForeignKey(x => new { x.RevisionId, x.GroupKey })
            .HasPrincipalKey(x => new { x.RevisionId, x.GroupKey }).OnDelete(DeleteBehavior.Restrict);
        normLine.HasOne<NormRevision>().WithMany().HasForeignKey(x => x.RevisionId).OnDelete(DeleteBehavior.Restrict);
        normLine.HasOne<Material>().WithMany().HasForeignKey(x => x.MaterialId).OnDelete(DeleteBehavior.Restrict);

        var normGroup = Table<NormGroup>(model, "norm_groups");
        normGroup.HasKey(x => new { x.RevisionId, x.GroupKey });
        normGroup.Property(x => x.Number).HasMaxLength(40);
        normGroup.Property(x => x.Name).HasMaxLength(400);
        normGroup.Property(x => x.Note).HasMaxLength(1200);
        normGroup.HasIndex(x => new { x.RevisionId, x.Position }).IsUnique();
        normGroup.HasOne<NormRevision>().WithMany().HasForeignKey(x => x.RevisionId).OnDelete(DeleteBehavior.Restrict);
        normGroup.HasOne<NormGroup>().WithMany().HasForeignKey(x => new { x.RevisionId, x.ParentKey })
            .HasPrincipalKey(x => new { x.RevisionId, x.GroupKey }).OnDelete(DeleteBehavior.Restrict);

        var normDraft = Table<NormDraft>(model, "norm_drafts");
        normDraft.Property(x => x.SourceNumber).HasMaxLength(160);
        normDraft.Property(x => x.ChangeReason).HasMaxLength(1200);
        normDraft.Property(x => x.Content).HasColumnType("jsonb");
        normDraft.HasIndex(x => x.ProjectId).IsUnique();
        normDraft.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        normDraft.HasOne<NormRevision>().WithMany().HasForeignKey(x => x.BaseRevisionId).OnDelete(DeleteBehavior.Restrict);
        Version(normDraft);

        var normChange = Table<NormLineChange>(model, "norm_line_changes");
        normChange.Property(x => x.OldCode).HasMaxLength(160);
        normChange.Property(x => x.NewCode).HasMaxLength(160);
        normChange.Property(x => x.OldUnit).HasMaxLength(160);
        normChange.Property(x => x.NewUnit).HasMaxLength(160);
        normChange.Property(x => x.Reason).HasMaxLength(1200);
        normChange.HasIndex(x => new { x.ProjectId, x.LineKey, x.RecordedAt });
        normChange.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        normChange.HasOne<Material>().WithMany().HasForeignKey(x => x.OldMaterialId).OnDelete(DeleteBehavior.Restrict);
        normChange.HasOne<Material>().WithMany().HasForeignKey(x => x.NewMaterialId).OnDelete(DeleteBehavior.Restrict);

        var proposal = Table<Proposal>(model, "proposals");
        proposal.HasAlternateKey(x => new { x.Id, x.ProjectId });
        proposal.Property(x => x.BusinessNumber).HasMaxLength(160);
        proposal.Property(x => x.OrderNumber).HasMaxLength(40);
        proposal.HasIndex(x => new { x.ProjectId, x.BusinessNumber });
        proposal.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        proposal.HasOne<Proposal>().WithMany().HasForeignKey(x => new { x.ReplacesProposalId, x.ProjectId })
            .HasPrincipalKey(x => new { x.Id, x.ProjectId }).OnDelete(DeleteBehavior.Restrict);
        Version(proposal);

        var buyer = Table<ProposalBuyer>(model, "proposal_buyers");
        buyer.HasKey(x => new { x.ProposalId, x.BuyerId });
        buyer.HasIndex(x => new { x.ProposalId, x.Position }).IsUnique();
        buyer.HasIndex(x => new { x.BuyerId, x.ProposalId });
        buyer.HasOne<Proposal>().WithMany().HasForeignKey(x => x.ProposalId).OnDelete(DeleteBehavior.Restrict);

        var revision = Table<ProposalRevision>(model, "proposal_revisions");
        revision.Property(x => x.LegacyState).HasMaxLength(16);
        revision.HasAlternateKey(x => new { x.Id, x.ProposalId });
        revision.Property(x => x.SourceNumber).HasMaxLength(160);
        revision.Property(x => x.EngineerName).HasMaxLength(160);
        revision.Property(x => x.EngineerPhone).HasMaxLength(40);
        revision.Property(x => x.DeliveryAddress).HasMaxLength(400);
        revision.HasIndex(x => new { x.ProposalId, x.Revision }).IsUnique();
        revision.HasOne<Proposal>().WithMany().HasForeignKey(x => x.ProposalId).OnDelete(DeleteBehavior.Restrict);

        var line = Table<ProposalLine>(model, "proposal_lines");
        line.HasAlternateKey(x => new { x.Id, x.RevisionId });
        line.Property(x => x.UnitSnapshot).HasMaxLength(160);
        line.HasIndex(x => new { x.RevisionId, x.Position }).IsUnique();
        line.HasOne<ProposalRevision>().WithMany().HasForeignKey(x => x.RevisionId).OnDelete(DeleteBehavior.Restrict);
        line.HasOne<Material>().WithMany().HasForeignKey(x => x.MaterialId).OnDelete(DeleteBehavior.Restrict);

        var allocation = Table<ProposalLineAllocation>(model, "proposal_line_allocations");
        allocation.Property(x => x.Quantity).HasPrecision(28, 8);
        allocation.Property(x => x.NormQuantity).HasPrecision(36, 16);
        allocation.Property(x => x.PriorQuantity).HasPrecision(36, 16);
        allocation.HasIndex(x => new { x.ProposalLineId, x.LineKey }).IsUnique();
        allocation.HasIndex(x => x.LineKey);
        allocation.HasOne<ProposalLine>().WithMany().HasForeignKey(x => x.ProposalLineId).OnDelete(DeleteBehavior.Restrict);
        allocation.HasOne<NormLine>().WithMany().HasForeignKey(x => x.NormLineId).OnDelete(DeleteBehavior.Restrict);

        ConfigureEvaluations(model);

        var code = Table<CodeRequestRevision>(model, "code_request_revisions");
        code.Property(x => x.ProposedCode).HasMaxLength(160);
        code.HasIndex(x => new { x.RequestId, x.Revision }).IsUnique();
        code.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        code.HasOne<CodeRequestRevision>().WithMany().HasForeignKey(x => x.BatchAnchorRevisionId).OnDelete(DeleteBehavior.Restrict);
        code.HasOne<Material>().WithMany().HasForeignKey(x => x.MaterialId).OnDelete(DeleteBehavior.Restrict);
        code.HasOne<MaterialUnit>().WithMany().HasForeignKey(x => x.UnitId).OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureEvaluations(ModelBuilder model)
    {
        var evaluation = Table<Evaluation>(model, "evaluations");
        evaluation.HasAlternateKey(x => new { x.Id, x.ProposalId });
        evaluation.Property(x => x.BusinessNumber).HasMaxLength(160);
        evaluation.HasIndex(x => new { x.ProposalId, x.BusinessNumber });
        evaluation.HasOne<Proposal>().WithMany().HasForeignKey(x => x.ProposalId).OnDelete(DeleteBehavior.Restrict);
        Version(evaluation);

        var revision = Table<EvaluationRevision>(model, "evaluation_revisions");
        revision.Property(x => x.Title).HasMaxLength(160);
        revision.Property(x => x.Note).HasMaxLength(1200);
        revision.HasAlternateKey(x => new { x.Id, x.ProposalRevisionId });
        revision.HasIndex(x => new { x.EvaluationId, x.Revision }).IsUnique();
        revision.HasOne<Evaluation>().WithMany().HasForeignKey(x => new { x.EvaluationId, x.ProposalId })
            .HasPrincipalKey(x => new { x.Id, x.ProposalId }).OnDelete(DeleteBehavior.Restrict);
        revision.HasOne<ProposalRevision>().WithMany().HasForeignKey(x => new { x.ProposalRevisionId, x.ProposalId })
            .HasPrincipalKey(x => new { x.Id, x.ProposalId }).OnDelete(DeleteBehavior.Restrict);

        var quote = Table<SupplierQuote>(model, "supplier_quotes");
        quote.HasAlternateKey(x => new { x.Id, x.ProposalRevisionId });
        quote.Property(x => x.Currency).HasMaxLength(3);
        quote.Property(x => x.ShippingTaxRate).HasPrecision(9, 6);
        quote.HasIndex(x => new { x.EvaluationRevisionId, x.Position }).IsUnique();
        quote.HasIndex(x => x.EvaluationRevisionId).IsUnique().HasFilter("\"Selected\"");
        quote.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
        quote.HasOne<EvaluationRevision>().WithMany().HasForeignKey(x => new { x.EvaluationRevisionId, x.ProposalRevisionId })
            .HasPrincipalKey(x => new { x.Id, x.ProposalRevisionId }).OnDelete(DeleteBehavior.Restrict);

        var quoteLine = Table<QuoteLine>(model, "quote_lines");
        quoteLine.HasKey(x => new { x.QuoteId, x.ProposalLineId });
        quoteLine.Property(x => x.TaxRate).HasPrecision(9, 6);
        quoteLine.Property(x => x.Note).HasMaxLength(400);
        quoteLine.HasOne<SupplierQuote>().WithMany().HasForeignKey(x => new { x.QuoteId, x.ProposalRevisionId })
            .HasPrincipalKey(x => new { x.Id, x.ProposalRevisionId }).OnDelete(DeleteBehavior.Restrict);
        quoteLine.HasOne<ProposalLine>().WithMany().HasForeignKey(x => new { x.ProposalLineId, x.ProposalRevisionId })
            .HasPrincipalKey(x => new { x.Id, x.RevisionId }).OnDelete(DeleteBehavior.Restrict);
    }

    internal static void ConfigureProvenance(ModelBuilder model)
    {
        var source = Table<SourceRecord>(model, "source_records");
        source.Property(x => x.SourceSystem).HasMaxLength(64);
        source.Property(x => x.SourceDataset).HasMaxLength(128);
        source.Property(x => x.Generation).HasMaxLength(80);
        source.Property(x => x.Collection).HasMaxLength(64);
        source.Property(x => x.ExternalId).HasMaxLength(400);
        source.Property(x => x.SourceVersion).HasMaxLength(80);
        source.Property(x => x.Disposition).HasMaxLength(64);
        source.HasIndex(x => new { x.SourceSystem, x.SourceDataset, x.Generation, x.Collection, x.ExternalId, x.SourceVersion })
            .IsUnique().HasDatabaseName("ux_procurement_source_origin");

        var link = Table<SourceLink>(model, "source_links");
        link.HasKey(x => new { x.SourceRecordId, x.TargetKind, x.TargetId });
        link.Property(x => x.TargetKind).HasMaxLength(80);
        link.HasIndex(x => new { x.TargetKind, x.TargetId });
        link.HasOne<SourceRecord>().WithMany().HasForeignKey(x => x.SourceRecordId).OnDelete(DeleteBehavior.Restrict);

        var receipt = Table<CommandReceipt>(model, "command_receipts");
        receipt.HasKey(x => new { x.ActorId, x.Action, x.TargetId, x.IntentId });
        receipt.Property(x => x.Action).HasMaxLength(80);
        receipt.Property(x => x.Fingerprint).HasMaxLength(128);
    }

    private static EntityTypeBuilder<T> Table<T>(ModelBuilder model, string name) where T : class =>
        model.Entity<T>().ToTable(name);

    private static void Version<T>(EntityTypeBuilder<T> entity) where T : class, IVersionedProcurementRecord =>
        entity.Property(nameof(IVersionedProcurementRecord.Version)).IsConcurrencyToken();
}
