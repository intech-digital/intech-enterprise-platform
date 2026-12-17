using Intech.BuildingBlocks.Core;
using Microsoft.EntityFrameworkCore;

namespace Intech.Notifications;

public sealed class NotificationDbContext(DbContextOptions<NotificationDbContext> options):DbContext(options)
{
    public DbSet<NotificationPolicy> Policies=>Set<NotificationPolicy>();
    public DbSet<NotificationEvent> Events=>Set<NotificationEvent>();
    public DbSet<NotificationInbox> Inbox=>Set<NotificationInbox>();
    public DbSet<NotificationPreference> Preferences=>Set<NotificationPreference>();
    public DbSet<PushDevice> Devices=>Set<PushDevice>();
    public DbSet<PushDelivery> Deliveries=>Set<PushDelivery>();
    public DbSet<PushAttempt> Attempts=>Set<PushAttempt>();
    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema("notifications");
        b.Entity<CoreUser>().ToTable("users","identity",t=>t.ExcludeFromMigrations()).HasKey(u=>u.Id);
        b.Entity<Membership>().ToTable("memberships","identity",t=>t.ExcludeFromMigrations()).HasKey(u=>u.Id);
        b.Entity<CoreSession>().ToTable("sessions","identity",t=>t.ExcludeFromMigrations()).HasKey(u=>u.Id);
        b.Entity<Company>().ToTable("companies","organization",t=>t.ExcludeFromMigrations()).HasKey(u=>u.Id);
        b.Entity<BusinessUnit>().ToTable("business_units","organization",t=>t.ExcludeFromMigrations()).HasKey(u=>u.Id);
        b.Entity<BusinessUnit>().HasAlternateKey(u=>new{u.Id,u.CompanyId});
        b.Entity<AuditEvent>().ToTable("events","audit",t=>t.ExcludeFromMigrations()).HasKey(u=>u.Id);
        b.Entity<AuditEvent>().Property(u=>u.Details).HasColumnType("jsonb");
        b.Entity<NotificationPolicy>(e=>{
            e.ToTable("policies",t=>t.HasCheckConstraint("CK_notification_scan","\"ScanSeconds\" BETWEEN 30 AND 3600"));e.HasKey(p=>p.Id);
            e.HasIndex(p=>new{p.CompanyId,p.BusinessUnitId}).IsUnique().AreNullsDistinct(false);
            e.HasOne<Company>().WithMany().HasForeignKey(p=>p.CompanyId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<BusinessUnit>().WithMany().HasForeignKey(p=>new{p.BusinessUnitId,p.CompanyId}).HasPrincipalKey(p=>new{p.Id,p.CompanyId}).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<CoreUser>().WithMany().HasForeignKey(p=>p.CreatorId).OnDelete(DeleteBehavior.Restrict);e.HasIndex(p=>new{p.Enabled,p.NextScanAt});
        });
        b.Entity<IssueCursor>(e=>{e.ToTable("issue_cursors",t=>t.HasCheckConstraint("CK_cursor_episode","\"Episode\">=1"));e.HasKey(p=>new{p.PolicyId,p.IssueId});e.HasOne<NotificationPolicy>().WithMany().HasForeignKey(p=>p.PolicyId).OnDelete(DeleteBehavior.Restrict);});
        b.Entity<NotificationEvent>(e=>{
            e.ToTable("events",t=>t.HasCheckConstraint("CK_notification_event","\"Occurrence\">=1 AND \"Attempts\" BETWEEN 0 AND 3 AND \"State\" IN ('Pending','Processing','Completed','Failed','Cancelled')"));e.HasKey(p=>p.Id);
            e.HasIndex(p=>new{p.SourceModule,p.SourceId,p.Occurrence}).IsUnique();e.HasIndex(p=>new{p.State,p.LeaseUntil,p.CreatedAt});
            e.HasOne<NotificationPolicy>().WithMany().HasForeignKey(p=>p.PolicyId).OnDelete(DeleteBehavior.Restrict);e.HasOne<CoreUser>().WithMany().HasForeignKey(p=>p.OwnerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Company>().WithMany().HasForeignKey(p=>p.CompanyId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<BusinessUnit>().WithMany().HasForeignKey(p=>new{p.BusinessUnitId,p.CompanyId}).HasPrincipalKey(p=>new{p.Id,p.CompanyId}).OnDelete(DeleteBehavior.Restrict);
            e.Property(p=>p.SourceModule).HasMaxLength(32);e.Property(p=>p.ResourceKind).HasMaxLength(32);e.Property(p=>p.Category).HasMaxLength(16);e.Property(p=>p.Code).HasMaxLength(64);
        });
        b.Entity<NotificationInbox>(e=>{e.ToTable("inbox");e.HasKey(p=>p.Id);e.HasIndex(p=>new{p.EventId,p.UserId}).IsUnique();e.HasIndex(p=>new{p.UserId,p.ReadAt,p.CreatedAt});e.HasOne<NotificationEvent>().WithMany().HasForeignKey(p=>p.EventId).OnDelete(DeleteBehavior.Restrict);e.HasOne<CoreUser>().WithMany().HasForeignKey(p=>p.UserId).OnDelete(DeleteBehavior.Restrict);});
        b.Entity<NotificationPreference>(e=>{e.ToTable("preferences");e.HasKey(p=>p.Id);e.HasIndex(p=>p.UserId).IsUnique();e.HasOne<CoreUser>().WithMany().HasForeignKey(p=>p.UserId).OnDelete(DeleteBehavior.Restrict);});
        b.Entity<PushDevice>(e=>{
            e.ToTable("subscriptions");e.HasKey(p=>p.Id);e.HasIndex(p=>p.EndpointHash).IsUnique();e.HasIndex(p=>new{p.UserId,p.RevokedAt});e.HasIndex(p=>new{p.SessionId,p.RevokedAt});
            e.Property(p=>p.EndpointHash).HasMaxLength(64);e.Property(p=>p.BrowserHash).HasMaxLength(64);e.Property(p=>p.Name).HasMaxLength(100);e.HasOne<CoreUser>().WithMany().HasForeignKey(p=>p.UserId).OnDelete(DeleteBehavior.Restrict);e.HasOne<CoreSession>().WithMany().HasForeignKey(p=>p.SessionId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<PushDelivery>(e=>{e.ToTable("deliveries",t=>t.HasCheckConstraint("CK_push_state","\"AttemptCount\" BETWEEN 0 AND 10 AND \"State\" IN ('Pending','Processing','Accepted','RetryScheduled','Failed','Ambiguous','Cancelled','Expired')"));e.HasKey(p=>p.Id);e.HasIndex(p=>new{p.InboxId,p.DeviceId}).IsUnique();e.HasIndex(p=>new{p.State,p.NextAttemptAt,p.LeaseUntil});e.HasOne<NotificationInbox>().WithMany().HasForeignKey(p=>p.InboxId).OnDelete(DeleteBehavior.Restrict);e.HasOne<PushDevice>().WithMany().HasForeignKey(p=>p.DeviceId).OnDelete(DeleteBehavior.Restrict);});
        b.Entity<PushAttempt>(e=>{e.ToTable("delivery_attempts",t=>t.HasCheckConstraint("CK_push_attempt","\"Number\" BETWEEN 1 AND 10"));e.HasKey(p=>p.Id);e.HasIndex(p=>new{p.DeliveryId,p.Number}).IsUnique();e.HasOne<PushDelivery>().WithMany().HasForeignKey(p=>p.DeliveryId).OnDelete(DeleteBehavior.Restrict);e.Property(p=>p.CorrelationId).HasMaxLength(64);});
        foreach(var t in b.Model.GetEntityTypes().Where(t=>t.GetSchema()=="notifications")){
            if(typeof(Versioned).IsAssignableFrom(t.ClrType))b.Entity(t.ClrType).Property(nameof(Versioned.Version)).IsConcurrencyToken();
            foreach(var p in t.GetProperties().Where(p=>p.Name is "State" or "ErrorCode" or "RevocationReason"))p.SetMaxLength(100);
        }
    }
    public override Task<int> SaveChangesAsync(CancellationToken ct=default)
    {
        if(ChangeTracker.Entries<AuditEvent>().Any(e=>e.State is EntityState.Modified or EntityState.Deleted))throw new InvalidOperationException("Audit is append-only");
        foreach(var e in ChangeTracker.Entries<Versioned>().Where(e=>e.State==EntityState.Modified)){e.Entity.Version++;e.Entity.UpdatedAt=DateTimeOffset.UtcNow;}
        return base.SaveChangesAsync(ct);
    }
    public async Task<bool> SchemaExists(CancellationToken ct=default)=>await Database.SqlQueryRaw<bool>("SELECT to_regclass('notifications.subscriptions') IS NOT NULL AS \"Value\"").SingleAsync(ct);
}
