using Microsoft.EntityFrameworkCore;
using Intech.BuildingBlocks.Core;

namespace Intech.BuildingBlocks;

// One shared Core persistence context; no Sales tables or business workflows.
public sealed class FoundationDbContext(DbContextOptions<FoundationDbContext> options) : DbContext(options)
{
    public DbSet<CoreUser> Users => Set<CoreUser>();
    public DbSet<Credential> Credentials => Set<Credential>();
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<BusinessUnit> BusinessUnits => Set<BusinessUnit>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<CoreSession> Sessions => Set<CoreSession>();
    public DbSet<SalesModuleAccess> SalesAccess => Set<SalesModuleAccess>();
    public DbSet<SalesModuleScope> SalesScopes => Set<SalesModuleScope>();
    public DbSet<LegacyLogin> LegacyLogins => Set<LegacyLogin>();
    public DbSet<EmployeeProfile> EmployeeProfiles => Set<EmployeeProfile>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<StoredFile> Files => Set<StoredFile>();
    public DbSet<FilePolicySetting> FilePolicies => Set<FilePolicySetting>();
    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<CoreUser>(e => {
            e.ToTable("users", "identity"); e.HasKey(x => x.Id);
            e.Property(x => x.Username).HasMaxLength(80); e.Property(x => x.NormalizedUsername).HasMaxLength(80);
            e.Property(x => x.DisplayName).HasMaxLength(120); e.Property(x => x.Role).HasMaxLength(20);
            e.HasIndex(x => x.NormalizedUsername).IsUnique(); e.HasIndex(x => x.LegacyKey).IsUnique();
            e.HasOne<CoreRole>().WithMany().HasForeignKey(x => x.Role).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<CoreRole>(e => { e.ToTable("roles", "identity"); e.HasKey(x => x.Name); e.HasData(CorePolicy.Roles.Select(r => new CoreRole { Name = r })); });
        b.Entity<Credential>(e => { e.ToTable("credentials", "identity"); e.HasKey(x => x.UserId); e.HasOne<CoreUser>().WithOne().HasForeignKey<Credential>(x => x.UserId).OnDelete(DeleteBehavior.Restrict); });
        b.Entity<SalesModuleAccess>(e => {
            e.ToTable("sales_access", "identity", table => table.HasCheckConstraint("ck_sales_access_role",
                "\"Role\" IN ('viewer','sale','manager','admin')"));
            e.HasKey(x => x.UserId); e.Property(x => x.Role).HasMaxLength(20);
            e.HasOne<CoreUser>().WithOne().HasForeignKey<SalesModuleAccess>(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<SalesModuleScope>(e => {
            e.ToTable("sales_scopes", "identity"); e.HasKey(x => x.Id);
            e.HasOne<SalesModuleAccess>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<BusinessUnit>().WithMany().HasForeignKey(x => new { x.BusinessUnitId, x.CompanyId })
                .HasPrincipalKey(x => new { x.Id, x.CompanyId }).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.UserId, x.CompanyId, x.BusinessUnitId }).IsUnique().AreNullsDistinct(false);
        });
        b.Entity<LegacyLogin>(e => {
            e.ToTable("legacy_logins", "identity", table => table.HasCheckConstraint("ck_legacy_login_expiry",
                "(\"Verifier\" IS NULL AND \"ExpiresAt\" IS NULL) OR (\"Verifier\" IS NOT NULL AND \"ExpiresAt\" IS NOT NULL)"));
            e.HasKey(x => new { x.NormalizedUsername, x.Source });
            e.Property(x => x.NormalizedUsername).HasMaxLength(80); e.Property(x => x.Source).HasMaxLength(20);
            e.Property(x => x.Verifier).HasMaxLength(512); e.HasIndex(x => x.UserId);
            e.HasOne<CoreUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<EmployeeProfile>(e => {
            e.ToTable("employee_profiles", "identity"); e.HasKey(x => x.UserId);
            e.Property(x => x.EmployeeCode).HasMaxLength(64); e.Property(x => x.Email).HasMaxLength(254);
            e.Property(x => x.Phone).HasMaxLength(40); e.Property(x => x.Position).HasMaxLength(120);
            e.HasOne<CoreUser>().WithOne().HasForeignKey<EmployeeProfile>(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Company>(e => { e.ToTable("companies", "organization"); e.HasKey(x => x.Id); e.Property(x => x.Code).HasMaxLength(32); e.Property(x => x.Name).HasMaxLength(120); e.HasIndex(x => x.Code).IsUnique(); });
        b.Entity<BusinessUnit>(e => { e.ToTable("business_units", "organization"); e.HasKey(x => x.Id); e.HasAlternateKey(x => new { x.Id, x.CompanyId }); e.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict); e.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique(); });
        b.Entity<Membership>(e => {
            e.ToTable("memberships", "identity"); e.HasKey(x => x.Id);
            e.HasOne<CoreUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<BusinessUnit>().WithMany().HasForeignKey(x => new { x.BusinessUnitId, x.CompanyId }).HasPrincipalKey(x => new { x.Id, x.CompanyId }).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.UserId, x.CompanyId, x.BusinessUnitId }).IsUnique().AreNullsDistinct(false);
        });
        b.Entity<CoreSession>(e => { e.ToTable("sessions", "identity"); e.HasKey(x => x.Id); e.HasOne<CoreUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict); e.HasIndex(x => new { x.UserId, x.ExpiresAt }); });
        b.Entity<AuditEvent>(e => { e.ToTable("events", "audit"); e.HasKey(x => x.Id); e.HasIndex(x => x.At); e.HasIndex(x => new { x.ActorId, x.At }); e.Property(x => x.Details).HasColumnType("jsonb"); e.HasOne<CoreUser>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict); e.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict); });
        b.Entity<StoredFile>(e => {
            e.ToTable("objects", "storage", table => table.HasCheckConstraint("ck_objects_scope",
                $"(\"ResourceType\" = '{StoredFile.AccountSignatureResource}' AND \"CompanyId\" IS NULL AND \"BusinessUnitId\" IS NULL) OR "
                + $"(\"ResourceType\" <> '{StoredFile.AccountSignatureResource}' AND \"CompanyId\" IS NOT NULL)"));
            e.HasKey(x => x.Id); e.HasIndex(x => x.ObjectKey).IsUnique(); e.HasIndex(x => new { x.CompanyId, x.State });
            e.HasOne<CoreUser>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<BusinessUnit>().WithMany().HasForeignKey(x => new { x.BusinessUnitId, x.CompanyId }).HasPrincipalKey(x => new { x.Id, x.CompanyId }).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Sha256).HasMaxLength(64); e.Property(x => x.Name).HasMaxLength(128); e.Property(x => x.State).HasMaxLength(20);
            e.Property(x => x.ResourceType).HasDefaultValue("core-admin");
        });
        b.Entity<FilePolicySetting>(e => { e.ToTable("file_policy", "storage"); e.HasKey(x => x.Id); e.HasIndex(x => x.CompanyId).IsUnique().AreNullsDistinct(false); e.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict); });
        foreach (var type in new[] { typeof(CoreUser), typeof(Company), typeof(BusinessUnit), typeof(StoredFile), typeof(FilePolicySetting) }) b.Entity(type).Property(nameof(Versioned.Version)).IsConcurrencyToken();
    }
    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        if (ChangeTracker.Entries<AuditEvent>().Any(e => e.State is EntityState.Modified or EntityState.Deleted)) throw new InvalidOperationException("Audit is append-only.");
        foreach (var e in ChangeTracker.Entries<Versioned>().Where(e => e.State == EntityState.Modified)) { e.Entity.Version++; e.Entity.UpdatedAt = DateTimeOffset.UtcNow; }
        return base.SaveChangesAsync(cancellationToken);
    }
}
