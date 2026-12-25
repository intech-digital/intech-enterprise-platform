using Intech.Procurement.Domain;
using Microsoft.EntityFrameworkCore;

namespace Intech.Procurement.Persistence;

internal static partial class ProcurementModel
{
    internal static void ConfigureIdentity(ModelBuilder model)
    {
        var enrollment = model.Entity<ProcurementEnrollment>().ToTable("module_access", table =>
            table.HasCheckConstraint("CK_proc_module_provenance", """
                "UserId" <> '00000000-0000-0000-0000-000000000000' AND
                "GrantedBy" <> '00000000-0000-0000-0000-000000000000' AND "GrantedBy" <> "UserId" AND
                (("RevokedBy" IS NULL AND "RevokedAt" IS NULL) OR
                 ("RevokedBy" IS NOT NULL AND "RevokedBy" NOT IN ("UserId", '00000000-0000-0000-0000-000000000000') AND
                  "RevokedAt" IS NOT NULL AND "RevokedAt" >= "GrantedAt"))
                """));
        enrollment.HasKey(row => row.UserId);
        Version(enrollment);

        var grant = model.Entity<ProcurementProjectGrant>().ToTable("project_action_grants", table =>
        {
            table.HasCheckConstraint("CK_proc_grant_provenance", """
                "GrantedBy" <> "UserId" AND "GrantedBy" <> '00000000-0000-0000-0000-000000000000' AND
                (("RevokedBy" IS NULL AND "RevokedAt" IS NULL) OR
                 ("RevokedBy" IS NOT NULL AND "RevokedBy" NOT IN ("UserId", '00000000-0000-0000-0000-000000000000') AND
                  "RevokedAt" IS NOT NULL AND "RevokedAt" >= "GrantedAt"))
                """);
            table.HasCheckConstraint("CK_proc_grant_reach", "\"Reach\" IN ('Project','Owner','Assigned')");
        });
        grant.Property(row => row.Action).HasConversion<string>().HasMaxLength(40);
        grant.Property(row => row.Reach).HasConversion<string>().HasMaxLength(12);
        grant.HasOne<ProcurementEnrollment>().WithMany().HasForeignKey(row => row.UserId).OnDelete(DeleteBehavior.Restrict);
        grant.HasOne<Project>().WithMany().HasForeignKey(row => row.ProjectId).OnDelete(DeleteBehavior.Restrict);
        grant.HasIndex(row => new { row.UserId, row.Action, row.ProjectId, row.Reach })
            .IsUnique().HasFilter("\"RevokedAt\" IS NULL").HasDatabaseName("UX_proc_active_project_action");
        Version(grant);

        var projectCreation = model.Entity<ProjectCreationGrant>().ToTable("project_creation_grants", table =>
            table.HasCheckConstraint("CK_proc_project_creation_issuer", """
                "GrantedBy" NOT IN ("UserId", '00000000-0000-0000-0000-000000000000') AND
                ("RevokedAt" IS NULL OR "RevokedAt" >= "GrantedAt")
                """));
        projectCreation.HasOne<ProcurementEnrollment>().WithMany().HasForeignKey(row => row.UserId).OnDelete(DeleteBehavior.Restrict);
        projectCreation.HasIndex(row => new { row.UserId, row.CompanyId, row.BusinessUnitId }).IsUnique().AreNullsDistinct(false)
            .HasFilter("\"RevokedAt\" IS NULL");

        var link = model.Entity<LegacyIdentityLink>().ToTable("legacy_identity_links", table =>
            table.HasCheckConstraint("CK_proc_identity_resolution", """
                ("Status" = 'Verified' AND "ErpUserId" IS NOT NULL AND
                 length(btrim(coalesce("VerifiedEmployeeIdentifier", ''))) > 0 AND
                 "ReviewedBy" IS NOT NULL AND "ReviewedBy" <> "ErpUserId" AND "ReviewedAt" IS NOT NULL AND
                 length(btrim(coalesce("ResolutionReference", ''))) > 0)
                OR ("Status" IN ('Unresolved','Conflict','HistoricalOnly') AND "ErpUserId" IS NULL
                    AND "VerifiedEmployeeIdentifier" IS NULL)
                """));
        link.Property(row => row.SourceSystem).HasMaxLength(64);
        link.Property(row => row.SourceSubject).HasMaxLength(400);
        link.Property(row => row.VerifiedEmployeeIdentifier).HasMaxLength(120);
        link.Property(row => row.HistoricalActorReference).HasMaxLength(200);
        link.Property(row => row.ResolutionReference).HasMaxLength(200);
        link.Property(row => row.Status).HasConversion<string>().HasMaxLength(24);
        link.HasIndex(row => new { row.SourceSystem, row.SourceSubject }).IsUnique();
        link.HasOne<SourceRecord>().WithMany().HasForeignKey(row => row.SourceRecordId).OnDelete(DeleteBehavior.Restrict);
        Version(link);
    }
}
