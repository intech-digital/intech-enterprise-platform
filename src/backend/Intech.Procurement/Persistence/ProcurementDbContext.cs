using Intech.Procurement.Domain;
using Microsoft.EntityFrameworkCore;

namespace Intech.Procurement.Persistence;

public sealed class ProcurementDbContext(DbContextOptions<ProcurementDbContext> options) : DbContext(options)
{
    public const string Schema = "procurement";
    public const string HistoryTable = "__ProcurementMigrationsHistory";

    public static void Configure(DbContextOptionsBuilder builder, string? connectionString) =>
        builder.UseNpgsql(connectionString, postgres => postgres.MigrationsHistoryTable(HistoryTable, Schema));

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema(Schema);
        ProcurementModel.ConfigureMasterData(model);
        ProcurementModel.ConfigurePurchasing(model);
        ProcurementModel.ConfigureExecution(model);
        ProcurementModel.ConfigureSiteRecords(model);
        ProcurementModel.ConfigureProvenance(model);
        ProcurementModel.ConfigureIdentity(model);
        ProcurementModel.ConfigureDocuments(model);
        ProcurementModel.ConfigureOrders(model);
        model.Entity<LegacyProposalAttribution>(table =>
        {
            table.ToTable("legacy_proposal_attribution");
            table.HasKey(row => row.ProposalRevisionId);
            table.HasOne<ProposalRevision>().WithOne().HasForeignKey<LegacyProposalAttribution>(row => row.ProposalRevisionId)
                .OnDelete(DeleteBehavior.Restrict);
            table.Property(row => row.RequestedByName).HasMaxLength(160);
            table.Property(row => row.SourceRevision).HasMaxLength(40);
        });
        model.Entity<LegacyEvaluationEvidence>(table =>
        {
            table.ToTable("legacy_evaluation_evidence");
            table.HasKey(row => row.EvaluationRevisionId);
            table.HasOne<EvaluationRevision>().WithOne().HasForeignKey<LegacyEvaluationEvidence>(row => row.EvaluationRevisionId)
                .OnDelete(DeleteBehavior.Restrict);
            table.HasOne<SupplierQuote>().WithMany().HasForeignKey(row => row.SelectedQuoteId).OnDelete(DeleteBehavior.Restrict);
            table.Property(row => row.State).HasMaxLength(20);
            table.Property(row => row.SubmittedByName).HasMaxLength(160);
            table.Property(row => row.Steps).HasColumnType("jsonb");
            table.Property(row => row.SourceRevision).HasMaxLength(40);
        });
        model.Entity<LegacyMaterialCatalogRow>(table =>
        {
            table.ToTable("legacy_material_catalog_rows");
            table.HasKey(row => new { row.SourceRevision, row.Ordinal });
            table.HasIndex(row => new { row.SourceRevision, row.NormalizedCode });
            table.Property(row => row.SourceRow).HasColumnType("jsonb");
        });
        model.Entity<LegacyNormCatalogMatch>(table =>
        {
            table.ToTable("legacy_norm_catalog_matches");
            table.HasKey(row => row.NormLineId);
            table.HasOne<NormLine>().WithOne().HasForeignKey<LegacyNormCatalogMatch>(row => row.NormLineId).OnDelete(DeleteBehavior.Restrict);
            table.HasOne<LegacyMaterialCatalogRow>().WithMany().HasForeignKey(row => new { row.SourceRevision, Ordinal = row.CatalogOrdinal })
                .OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<LegacyPaymentEvidence>(table =>
        {
            table.ToTable("legacy_payment_evidence");
            table.HasKey(row => row.Id);
            table.HasIndex(row => new { row.SourceRevision, row.Reference }).IsUnique();
            table.Property(row => row.SourceDetails).HasColumnType("jsonb");
        });
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configuration)
    {
        configuration.Properties<decimal>().HavePrecision(28, 8);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        AdvanceVersions();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        AdvanceVersions();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void AdvanceVersions()
    {
        foreach (var entry in ChangeTracker.Entries<IVersionedProcurementRecord>())
        {
            if (entry.State != EntityState.Modified)
                continue;

            var version = entry.Property(record => record.Version);
            version.CurrentValue = checked(version.OriginalValue + 1);
            version.IsModified = true;
        }
    }
}
