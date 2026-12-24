using Intech.BuildingBlocks.Core;
using Intech.Sales.Domain;
using Microsoft.EntityFrameworkCore;

namespace Intech.Sales.Infrastructure;

public sealed class SalesDbContext(DbContextOptions<SalesDbContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Opportunity> Opportunities => Set<Opportunity>();
    public DbSet<Intake> Intakes => Set<Intake>();
    public DbSet<QuoteRound> Quotes => Set<QuoteRound>();
    public DbSet<CareActivity> Cares => Set<CareActivity>();
    public DbSet<SalesHistory> History => Set<SalesHistory>();
    public DbSet<SalesTarget> Targets => Set<SalesTarget>();
    public DbSet<QuoteFile> QuoteFiles => Set<QuoteFile>();
    public DbSet<OpportunityAttachment> Attachments => Set<OpportunityAttachment>();
    public DbSet<ImportRun> Imports => Set<ImportRun>();
    public DbSet<CareSummary> CareSummaries => Set<CareSummary>();
    public DbSet<AssistantUsage> AssistantUsage => Set<AssistantUsage>();
    public DbSet<SalesFormDraft> FormDrafts => Set<SalesFormDraft>();
    protected override void OnModelCreating(ModelBuilder b)
    {
        Intech.Sales.Automation.AutomationModel.Configure(b);
        b.Entity<OpportunityDraft>(e => {
            e.ToTable("opportunity_drafts", "sales", t => t.HasCheckConstraint("CK_draft_unit", "\"BusinessUnitId\" IS NULL OR \"CompanyId\" IS NOT NULL")); e.HasKey(x => x.Id); e.Property(x => x.Version).IsConcurrencyToken(); e.Property(x => x.Payload).HasColumnType("jsonb");
            e.HasOne<CoreUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<BusinessUnit>().WithMany().HasForeignKey(x => new { x.BusinessUnitId, x.CompanyId }).HasPrincipalKey(x => new { x.Id, x.CompanyId }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Opportunity>().WithMany().HasForeignKey(x => x.PromotedOpportunityId).OnDelete(DeleteBehavior.Restrict); e.HasIndex(x => x.PromotedOpportunityId).IsUnique(); e.HasIndex(x => new { x.UserId, x.Discarded, x.UpdatedAt });
        });
        b.Entity<SalesFormDraft>(e =>
        {
            e.ToTable("form_drafts", "sales", t =>
            {
                t.HasCheckConstraint("CK_form_draft_scope", "\"BusinessUnitId\" IS NULL OR \"CompanyId\" IS NOT NULL");
                t.HasCheckConstraint("CK_form_draft_kind", "(\"Kind\" = 'Customer' AND \"OpportunityId\" IS NULL) OR (\"Kind\" IN ('Quote','Care') AND \"OpportunityId\" IS NOT NULL AND \"CompanyId\" IS NOT NULL)");
            });
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.Property(x => x.Payload).HasColumnType("jsonb");
            e.HasOne<CoreUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<BusinessUnit>().WithMany().HasForeignKey(x => new { x.BusinessUnitId, x.CompanyId }).HasPrincipalKey(x => new { x.Id, x.CompanyId }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Opportunity>().WithMany().HasForeignKey(x => x.OpportunityId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.UserId, x.Kind, x.OpportunityId, x.UpdatedAt }).HasFilter("\"PromotedId\" IS NULL");
        });
        // Existing Core tables are references, never recreated/owned by Sales migrations.
        b.Entity<CoreUser>().ToTable("users", "identity", t => t.ExcludeFromMigrations()).HasKey(x => x.Id);
        b.Entity<Company>().ToTable("companies", "organization", t => t.ExcludeFromMigrations()).HasKey(x => x.Id);
        b.Entity<BusinessUnit>().ToTable("business_units", "organization", t => t.ExcludeFromMigrations()).HasKey(x => x.Id);
        b.Entity<BusinessUnit>().HasAlternateKey(x => new { x.Id, x.CompanyId });
        b.Entity<StoredFile>().ToTable("objects", "storage", t => t.ExcludeFromMigrations()).HasKey(x => x.Id);
        b.Entity<AuditEvent>().ToTable("events", "audit", t => t.ExcludeFromMigrations()).HasKey(x => x.Id);
        b.Entity<AuditEvent>().Property(x => x.Details).HasColumnType("jsonb");
        foreach (var type in new[] { typeof(Customer), typeof(Opportunity) })
        {
            b.Entity(type).HasKey(nameof(SalesRecord.Id));
            b.Entity(type).Property(nameof(SalesRecord.Version)).IsConcurrencyToken();
            b.Entity(type).HasOne(typeof(CoreUser)).WithMany().HasForeignKey(nameof(SalesRecord.OwnerId)).OnDelete(DeleteBehavior.Restrict);
            b.Entity(type).HasOne(typeof(Company)).WithMany().HasForeignKey(nameof(SalesRecord.CompanyId)).OnDelete(DeleteBehavior.Restrict);
            b.Entity(type).HasOne(typeof(BusinessUnit)).WithMany().HasForeignKey(nameof(SalesRecord.BusinessUnitId), nameof(SalesRecord.CompanyId)).HasPrincipalKey(nameof(BusinessUnit.Id), nameof(BusinessUnit.CompanyId)).OnDelete(DeleteBehavior.Restrict);
            b.Entity(type).HasIndex(nameof(SalesRecord.LegacyId)).IsUnique();
            b.Entity(type).HasIndex(nameof(SalesRecord.CompanyId), nameof(SalesRecord.BusinessUnitId), nameof(SalesRecord.OwnerId));
        }
        b.Entity<Customer>(e => {
            e.ToTable("customers", "sales", t => {
                t.HasCheckConstraint("CK_customer_scope", "\"ScopeKey\" = COALESCE(\"BusinessUnitId\", '00000000-0000-0000-0000-000000000000'::uuid)");
                t.HasCheckConstraint("CK_customer_legacy_owner", "\"LegacyId\" IS NOT NULL OR \"OwnerId\" IS NOT NULL");
            });
            e.HasAlternateKey(x => new { x.Id, x.CompanyId, x.ScopeKey });
            e.Property(x => x.Name).HasMaxLength(200); e.Property(x => x.NormalizedName).HasMaxLength(200); e.Property(x => x.TaxCode).HasMaxLength(13);
            e.HasIndex(x => new { x.CompanyId, x.NormalizedName }).IsUnique(); e.HasIndex(x => new { x.CompanyId, x.TaxCode }).IsUnique().HasFilter("\"TaxCode\" <> ''");
            e.HasIndex(x => x.CreatedAt);
        });
        b.Entity<Opportunity>(e => {
            e.ToTable("opportunities", "sales", t => {
                t.HasCheckConstraint("CK_opportunity_classification", "\"Classification\" IS NULL OR \"Classification\" IN ('urgent','potential','not_urgent')");
                t.HasCheckConstraint("CK_opportunity_stage", "\"Stage\" IN ('moi','khao_sat','bao_gia','cham_soc','thuong_thao','ket_thuc','trung','mat','khong_cs')");
                t.HasCheckConstraint("CK_opportunity_scope", "\"ScopeKey\" = COALESCE(\"BusinessUnitId\", '00000000-0000-0000-0000-000000000000'::uuid)");
                t.HasCheckConstraint("CK_opportunity_money", "\"Value\" >= 0 AND \"ContractValue\" >= 0 AND \"QuoteValue\" >= 0 AND \"PriceAsked\" >= 0 AND \"PriceOffered\" >= 0");
                t.HasCheckConstraint("CK_opportunity_legacy_relations", "\"LegacyId\" IS NOT NULL OR (\"CustomerId\" IS NOT NULL AND \"OwnerId\" IS NOT NULL)");
            });
            e.HasOne<Customer>().WithMany().HasForeignKey(x => new { x.CustomerId, x.CompanyId, x.ScopeKey }).HasPrincipalKey(x => new { x.Id, x.CompanyId, x.ScopeKey }).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Classification).HasMaxLength(16); e.HasIndex(x => new { x.CompanyId, x.Classification });
            e.HasAlternateKey(x => new { x.Id, x.CompanyId }); e.HasIndex(x => new { x.CompanyId, x.Stage, x.CloseDate }); e.HasIndex(x => new { x.OwnerId, x.WonDate }); e.HasIndex(x => x.CustomerId);
        });
        b.Entity<Intake>(e => { e.ToTable("intakes", "sales"); e.HasKey(x => x.OpportunityId); e.HasOne<Opportunity>().WithOne().HasForeignKey<Intake>(x => x.OpportunityId).OnDelete(DeleteBehavior.Restrict); });
        b.Entity<QuoteRound>(e => {
            e.ToTable("quotes", "sales", t => t.HasCheckConstraint("CK_quote_amount", "\"Amount\" >= 0")); e.HasKey(x => x.Id); e.HasAlternateKey(x => new { x.Id, x.OpportunityId });
            e.HasOne<Opportunity>().WithMany().HasForeignKey(x => x.OpportunityId).OnDelete(DeleteBehavior.Restrict); e.HasIndex(x => new { x.OpportunityId, x.Ordinal }).IsUnique();
        });
        b.Entity<CareActivity>(e => { e.ToTable("cares", "sales"); e.HasKey(x => x.Id); e.HasOne<Opportunity>().WithMany().HasForeignKey(x => x.OpportunityId).OnDelete(DeleteBehavior.Restrict); e.HasOne<CoreUser>().WithMany().HasForeignKey(x => x.ResponsibleId).OnDelete(DeleteBehavior.Restrict); e.HasIndex(x => new { x.OpportunityId, x.Ordinal }).IsUnique(); });
        b.Entity<SalesHistory>(e => {
            e.ToTable("history", "sales", t => t.HasCheckConstraint("CK_history_parent", "(\"CustomerId\" IS NULL) <> (\"OpportunityId\" IS NULL)")); e.HasKey(x => x.Id);
            e.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict); e.HasOne<Opportunity>().WithMany().HasForeignKey(x => x.OpportunityId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<CoreUser>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict); e.HasIndex(x => new { x.OpportunityId, x.At }); e.HasIndex(x => new { x.CustomerId, x.At }); e.HasIndex(x => x.LegacyId).IsUnique();
        });
        b.Entity<SalesTarget>(e => {
            e.ToTable("targets", "sales", t => t.HasCheckConstraint("CK_target_valid", "\"Year\" BETWEEN 2000 AND 2200 AND \"Month\" BETWEEN 1 AND 12 AND \"Amount\" >= 0")); e.HasKey(x => x.Id); e.Property(x => x.Version).IsConcurrencyToken();
            e.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict); e.HasOne<CoreUser>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<BusinessUnit>().WithMany().HasForeignKey(x => new { x.BusinessUnitId, x.CompanyId }).HasPrincipalKey(x => new { x.Id, x.CompanyId }).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.CompanyId, x.BusinessUnitId, x.OwnerId, x.Year, x.Month }).IsUnique().AreNullsDistinct(false);
        });
        b.Entity<QuoteFile>(e => {
            e.ToTable("quote_files", "sales"); e.HasKey(x => x.FileId); e.HasOne<StoredFile>().WithOne().HasForeignKey<QuoteFile>(x => x.FileId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<QuoteRound>().WithMany().HasForeignKey(x => new { x.QuoteId, x.OpportunityId }).HasPrincipalKey(x => new { x.Id, x.OpportunityId }).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<OpportunityAttachment>(e =>
        {
            e.ToTable("opportunity_attachments", "sales", t =>
            {
                t.HasCheckConstraint("CK_attachment_parent", "(\"DraftId\" IS NULL) <> (\"OpportunityId\" IS NULL)");
                t.HasCheckConstraint("CK_attachment_stage", "\"Stage\" IN ('moi','khao_sat','bao_gia','cham_soc','thuong_thao','ket_thuc') AND (\"DraftId\" IS NULL OR \"Stage\" = 'moi')");
            });
            e.HasKey(x => x.FileId);
            e.Property(x => x.Stage).HasMaxLength(20);
            e.HasOne<StoredFile>().WithOne().HasForeignKey<OpportunityAttachment>(x => x.FileId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<OpportunityDraft>().WithMany().HasForeignKey(x => x.DraftId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Opportunity>().WithMany().HasForeignKey(x => x.OpportunityId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.OpportunityId, x.Stage });
        });
        b.Entity<ImportRun>(e => { e.ToTable("import_runs", "sales"); e.HasKey(x => x.Source); });
        b.Entity<CareSummary>(e => {
            e.ToTable("care_summaries", "sales"); e.HasKey(x => x.Id); e.Property(x => x.Text).HasMaxLength(3000);
            e.HasOne<CoreUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<BusinessUnit>().WithMany().HasForeignKey(x => new { x.BusinessUnitId, x.CompanyId }).HasPrincipalKey(x => new { x.Id, x.CompanyId }).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.UserId, x.ConsentedAt }); e.HasIndex(x => new { x.CompanyId, x.BusinessUnitId });
        });
        b.Entity<AssistantUsage>(e => { e.ToTable("assistant_usage", "sales", t => t.HasCheckConstraint("CK_assistant_calls", "\"Calls\" BETWEEN 0 AND 150")); e.HasKey(x => new { x.UserId, x.Date }); e.HasOne<CoreUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict); });
        foreach (var entity in b.Model.GetEntityTypes().Where(t => t.GetSchema() == "sales"))
            foreach (var p in entity.GetProperties().Where(p => p.ClrType == typeof(decimal))) { p.SetPrecision(20); p.SetScale(2); }
    }
    public override Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        if (ChangeTracker.Entries().Any(e => (e.Entity is SalesHistory or AuditEvent or Intake or CareSummary or Intech.Sales.Automation.ReportSnapshot) && (e.State is EntityState.Modified or EntityState.Deleted))) throw new InvalidOperationException("History, audit, intake, summaries and report snapshots are append-only.");
        foreach (var e in ChangeTracker.Entries<Versioned>().Where(e => e.State == EntityState.Modified)) { e.Entity.Version++; e.Entity.UpdatedAt = DateTimeOffset.UtcNow; }
        return base.SaveChangesAsync(ct);
    }
}
