using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Intech.DataMigration;

public sealed class MigrationRun
{
    public Guid Id { get; set; }
    public string SnapshotId { get; set; } = "";
    public string ManifestSha256 { get; set; } = "";
    public string State { get; set; } = "Staging";
    public int Checkpoint { get; set; }
    public int RecordCount { get; set; }
    public int BlockingExceptions { get; set; }
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }
}
public sealed class StagedRecord
{
    public Guid RunId { get; set; }
    public Guid Reference { get; set; }
    public string Category { get; set; } = "";
    public string SourceSha256 { get; set; } = "";
    public byte[] Ciphertext { get; set; } = [];
}
public sealed class MigrationDbContext(DbContextOptions<MigrationDbContext> options) : DbContext(options)
{
    public DbSet<MigrationRun> Runs => Set<MigrationRun>();
    public DbSet<StagedRecord> Records => Set<StagedRecord>();
    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<MigrationRun>(e=>{
            e.ToTable("runs","migration",t=>t.HasCheckConstraint("CK_migration_state","\"State\" IN ('Staging','Staged','Blocked','Completed')"));
            e.HasKey(x=>x.Id);e.HasIndex(x=>x.SnapshotId).IsUnique();e.Property(x=>x.SnapshotId).HasMaxLength(32);e.Property(x=>x.ManifestSha256).HasMaxLength(64);e.Property(x=>x.State).HasMaxLength(16);
        });
        b.Entity<StagedRecord>(e=>{
            e.ToTable("records","migration");e.HasKey(x=>new{x.RunId,x.Reference});e.HasIndex(x=>new{x.RunId,x.Category});
            e.Property(x=>x.Category).HasMaxLength(32);e.Property(x=>x.SourceSha256).HasMaxLength(64);
            e.HasOne<MigrationRun>().WithMany().HasForeignKey(x=>x.RunId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
public sealed class MigrationDesignFactory : IDesignTimeDbContextFactory<MigrationDbContext>
{
    public MigrationDbContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<MigrationDbContext>()
        .UseNpgsql("Host=127.0.0.1;Database=intech_migration_design",n=>n.MigrationsHistoryTable("__MigrationMigrationsHistory","migration")).Options);
}
