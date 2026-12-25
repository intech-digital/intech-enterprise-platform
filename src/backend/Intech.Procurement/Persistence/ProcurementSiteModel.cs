using Intech.Procurement.Domain;
using Microsoft.EntityFrameworkCore;

namespace Intech.Procurement.Persistence;

internal static partial class ProcurementModel
{
    internal static void ConfigureSiteRecords(ModelBuilder model)
    {
        var material = Table<ProjectMaterial>(model, "project_materials");
        material.HasKey(x => new { x.ProjectId, x.MaterialId });
        material.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        material.HasOne<Material>().WithMany().HasForeignKey(x => x.MaterialId).OnDelete(DeleteBehavior.Restrict);
        Version(material);

        var inspection = Table<Inspection>(model, "inspections");
        inspection.HasIndex(x => new { x.ProjectId, x.RecordedAt });
        inspection.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        inspection.HasOne<ProposalLine>().WithMany().HasForeignKey(x => x.ProposalLineId).OnDelete(DeleteBehavior.Restrict);

        var evidence = Table<InspectionEvidence>(model, "inspection_evidence");
        evidence.HasKey(x => new { x.InspectionId, x.AssetId });
        evidence.HasOne<Inspection>().WithMany().HasForeignKey(x => x.InspectionId).OnDelete(DeleteBehavior.Restrict);

        var count = model.Entity<Stocktake>().ToTable("stocktakes", table => table.HasCheckConstraint("ck_stocktake_state",
            """ "State" IN ('draft', 'pending', 'approved', 'rejected') """));
        count.HasKey(row => row.ProjectId);
        count.Property(row => row.State).HasMaxLength(16);
        count.HasOne<Project>().WithOne().HasForeignKey<Stocktake>(row => row.ProjectId).OnDelete(DeleteBehavior.Restrict);
        Version(count);

        var counted = model.Entity<StocktakeLine>().ToTable("stocktake_lines", table =>
        {
            table.HasCheckConstraint("ck_stocktake_physical", """ "Physical" >= 0 """);
            table.HasCheckConstraint("ck_stocktake_condition", """ "Condition" IN ('tot', 'cu', 'hong') """);
            table.HasCheckConstraint("ck_stocktake_treatment", """ "Treatment" IN ('thu-hoi', 'thanh-ly', 'de-lai', 'tra-ncc') """);
        });
        counted.HasKey(row => new { row.ProjectId, row.MaterialId });
        counted.Property(row => row.Condition).HasMaxLength(16);
        counted.Property(row => row.Treatment).HasMaxLength(16);
        counted.HasOne<Stocktake>().WithMany().HasForeignKey(row => row.ProjectId).OnDelete(DeleteBehavior.Restrict);
        counted.HasOne<ProjectMaterial>().WithMany().HasForeignKey(row => new { row.ProjectId, row.MaterialId }).OnDelete(DeleteBehavior.Restrict);
    }
}
