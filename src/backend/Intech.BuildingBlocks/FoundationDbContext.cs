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
    public DbSet<OrganizationEntry> OrganizationEntries => Set<OrganizationEntry>();
    public DbSet<EmployeeAffiliation> EmployeeAffiliations => Set<EmployeeAffiliation>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<CoreSession> Sessions => Set<CoreSession>();
    public DbSet<SalesModuleAccess> SalesAccess => Set<SalesModuleAccess>();
    public DbSet<SalesModuleScope> SalesScopes => Set<SalesModuleScope>();
    public DbSet<ErpScopedRole> ScopedRoles => Set<ErpScopedRole>();
    public DbSet<ErpScopedRoleAssignment> ScopedRoleAssignments => Set<ErpScopedRoleAssignment>();
    public DbSet<LegacyLogin> LegacyLogins => Set<LegacyLogin>();
    public DbSet<EmployeeProfile> EmployeeProfiles => Set<EmployeeProfile>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<StoredFile> Files => Set<StoredFile>();
    public DbSet<FilePolicySetting> FilePolicies => Set<FilePolicySetting>();
    public DbSet<BackupPolicy> BackupPolicies => Set<BackupPolicy>();
    public DbSet<BackupPackage> BackupPackages => Set<BackupPackage>();
    public DbSet<BackupJob> BackupJobs => Set<BackupJob>();
    public DbSet<BackupRunnerState> BackupRunners => Set<BackupRunnerState>();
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
        b.Entity<ErpScopedRole>(e => {
            e.ToTable("scoped_roles", "identity");
            e.Property(x => x.Module).HasMaxLength(32); e.Property(x => x.Code).HasMaxLength(32);
            e.Property(x => x.Name).HasMaxLength(120); e.Property(x => x.ScopeKind).HasMaxLength(32);
            e.HasIndex(x => new { x.Module, x.Code }).IsUnique();
            e.Property(x => x.Version).IsConcurrencyToken();
        });
        b.Entity<ErpScopedRoleAssignment>(e => {
            e.ToTable("scoped_role_assignments", "identity");
            e.HasOne<ErpScopedRole>().WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<CoreUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<CoreUser>().WithMany().HasForeignKey(x => x.GrantedBy).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.UserId, x.RoleId, x.ScopeId }).IsUnique();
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
        b.Entity<OrganizationEntry>(e => {
            e.ToTable("directory_entries", "organization", table => table.HasCheckConstraint("ck_org_directory_kind", "\"Kind\" IN ('department', 'position')"));
            e.HasAlternateKey(x => new { x.Id, x.CompanyId, x.Kind });
            e.Property(x => x.Kind).HasMaxLength(20); e.Property(x => x.Code).HasMaxLength(32); e.Property(x => x.Name).HasMaxLength(120);
            e.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.CompanyId, x.Kind, x.Code }).IsUnique();
        });
        b.Entity<EmployeeAffiliation>(e => {
            e.ToTable("employee_affiliations", "organization", table => table.HasCheckConstraint("ck_employee_affiliation_kind",
                "\"DepartmentKind\" = 'department' AND \"PositionKind\" = 'position' AND (\"DepartmentId\" IS NOT NULL OR \"PositionId\" IS NOT NULL)"));
            e.HasOne<CoreUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<OrganizationEntry>().WithMany().HasForeignKey(x => new { x.DepartmentId, x.CompanyId, x.DepartmentKind })
                .HasPrincipalKey(x => new { x.Id, x.CompanyId, x.Kind }).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<OrganizationEntry>().WithMany().HasForeignKey(x => new { x.PositionId, x.CompanyId, x.PositionKind })
                .HasPrincipalKey(x => new { x.Id, x.CompanyId, x.Kind }).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.UserId, x.CompanyId, x.DepartmentId, x.PositionId }).IsUnique().AreNullsDistinct(false);
        });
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
        b.Entity<BackupPolicy>(e => {
            e.ToTable("backup_policy", "storage", table => table.HasCheckConstraint("ck_backup_policy_schedule",
                "\"Frequency\" IN ('hourly','daily','weekly') AND \"MinuteOfDay\" BETWEEN 0 AND 1439 AND \"DayOfWeek\" BETWEEN 0 AND 6"));
            e.Property(x => x.Frequency).HasMaxLength(16);
        });
        b.Entity<BackupPackage>(e => {
            e.ToTable("backup_packages", "storage");
            e.HasIndex(x => x.FileName).IsUnique(); e.HasIndex(x => x.CreatedAt);
            e.Property(x => x.FileName).HasMaxLength(128); e.Property(x => x.Trigger).HasMaxLength(20);
            e.Property(x => x.Environment).HasMaxLength(40); e.Property(x => x.Instance).HasMaxLength(80);
            e.Property(x => x.KeyId).HasMaxLength(16); e.Property(x => x.Note).HasMaxLength(300);
            e.Property(x => x.State).HasMaxLength(16); e.Property(x => x.Sha256).HasMaxLength(64);
            e.Property(x => x.SchemaVersion).HasMaxLength(150);
        });
        b.Entity<BackupJob>(e => {
            e.ToTable("backup_jobs", "storage");
            e.HasIndex(x => x.SlotKey).IsUnique(); e.HasIndex(x => new { x.Status, x.NotBefore }); e.HasIndex(x => x.CreatedAt);
            e.Property(x => x.Kind).HasMaxLength(20); e.Property(x => x.Trigger).HasMaxLength(20); e.Property(x => x.Status).HasMaxLength(16);
            e.Property(x => x.Stage).HasMaxLength(40); e.Property(x => x.SlotKey).HasMaxLength(60); e.Property(x => x.Note).HasMaxLength(300);
            e.Property(x => x.ErrorCode).HasMaxLength(60); e.Property(x => x.Report).HasColumnType("jsonb");
            e.HasOne<BackupPackage>().WithMany().HasForeignKey(x => x.PackageId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<BackupRunnerState>(e => {
            e.ToTable("backup_runner", "storage");
            e.Property(x => x.Problem).HasMaxLength(60); e.Property(x => x.KeyId).HasMaxLength(16);
        });
        foreach (var type in new[] { typeof(CoreUser), typeof(Company), typeof(BusinessUnit), typeof(OrganizationEntry), typeof(StoredFile), typeof(FilePolicySetting), typeof(BackupPolicy) }) b.Entity(type).Property(nameof(Versioned.Version)).IsConcurrencyToken();
    }
    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        if (ChangeTracker.Entries<AuditEvent>().Any(e => e.State is EntityState.Modified or EntityState.Deleted)) throw new InvalidOperationException("Audit is append-only.");
        foreach (var e in ChangeTracker.Entries<Versioned>().Where(e => e.State == EntityState.Modified)) { e.Entity.Version++; e.Entity.UpdatedAt = DateTimeOffset.UtcNow; }
        return base.SaveChangesAsync(cancellationToken);
    }
}
