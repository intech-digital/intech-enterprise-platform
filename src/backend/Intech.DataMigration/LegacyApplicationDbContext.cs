using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Intech.DataMigration;

public sealed class ApplicationExecution
{
    public Guid Id{get;set;}
    public string SnapshotChecksum{get;set;}="";
    public string MappingVersion{get;set;}="";
    public string PlanChecksum{get;set;}="";
    public string ApprovalChecksum{get;set;}="";
    public int Checkpoint{get;set;}
    public string State{get;set;}="Importing";
    public DateTimeOffset ImportedAt{get;set;}=DateTimeOffset.UtcNow;
}
public sealed class ApplicationImportedRow
{
    public Guid ExecutionId{get;set;}
    public string Kind{get;set;}="";
    public Guid Reference{get;set;}
    public string TargetChecksum{get;set;}="";
}
public sealed class ApplicationOrigin
{
    public Guid ExecutionId{get;set;}
    public Guid Reference{get;set;}
    public string Category{get;set;}="";
    public string State{get;set;}="";
    public string CreationProvenance{get;set;}="";
    public DateTimeOffset? HistoricalCreatedAt{get;set;}
    public DateTimeOffset ImportedAt{get;set;}
    public byte[] ProtectedOriginal{get;set;}=[];
}
public sealed class ApplicationConfiguration
{
    public Guid ExecutionId{get;set;}
    public string Key{get;set;}="";
    public bool Enabled{get;set;}
    public byte[] ProtectedConfiguration{get;set;}=[];
}
public sealed class ApplicationFile
{
    public Guid ExecutionId{get;set;}
    public Guid Reference{get;set;}
    public string State{get;set;}="BlockedStorage";
    public byte[] ProtectedMetadata{get;set;}=[];
}
public sealed class LegacyApplicationDbContext(DbContextOptions<LegacyApplicationDbContext> options):DbContext(options)
{
    public DbSet<ApplicationExecution> Executions=>Set<ApplicationExecution>();
    public DbSet<ApplicationImportedRow> ImportedRows=>Set<ApplicationImportedRow>();
    public DbSet<ApplicationOrigin> Origins=>Set<ApplicationOrigin>();
    public DbSet<ApplicationConfiguration> Configurations=>Set<ApplicationConfiguration>();
    public DbSet<ApplicationFile> Files=>Set<ApplicationFile>();
    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<ApplicationExecution>(e=>{e.ToTable("executions","migration_application",t=>t.HasCheckConstraint("CK_application_execution","\"State\" IN ('Importing','CompletedPartial','Completed')"));e.HasKey(x=>x.Id);e.Property(x=>x.SnapshotChecksum).HasMaxLength(64);e.Property(x=>x.MappingVersion).HasMaxLength(64);e.Property(x=>x.PlanChecksum).HasMaxLength(64);e.Property(x=>x.ApprovalChecksum).HasMaxLength(64);});
        b.Entity<ApplicationImportedRow>(e=>{e.ToTable("imported_rows","migration_application");e.HasKey(x=>new{x.ExecutionId,x.Kind,x.Reference});e.Property(x=>x.Kind).HasMaxLength(32);e.Property(x=>x.TargetChecksum).HasMaxLength(64);e.HasOne<ApplicationExecution>().WithMany().HasForeignKey(x=>x.ExecutionId).OnDelete(DeleteBehavior.Restrict);});
        b.Entity<ApplicationOrigin>(e=>{e.ToTable("origins","migration_application");e.HasKey(x=>new{x.ExecutionId,x.Reference});e.Property(x=>x.Category).HasMaxLength(32);e.Property(x=>x.State).HasMaxLength(32);e.Property(x=>x.CreationProvenance).HasMaxLength(100);e.HasOne<ApplicationExecution>().WithMany().HasForeignKey(x=>x.ExecutionId).OnDelete(DeleteBehavior.Restrict);});
        b.Entity<ApplicationConfiguration>(e=>{e.ToTable("configurations","migration_application",t=>t.HasCheckConstraint("CK_import_config_disabled","NOT \"Enabled\""));e.HasKey(x=>new{x.ExecutionId,x.Key});e.Property(x=>x.Key).HasMaxLength(120);e.HasOne<ApplicationExecution>().WithMany().HasForeignKey(x=>x.ExecutionId).OnDelete(DeleteBehavior.Restrict);});
        b.Entity<ApplicationFile>(e=>{e.ToTable("files","migration_application");e.HasKey(x=>new{x.ExecutionId,x.Reference});e.Property(x=>x.State).HasMaxLength(32);e.HasOne<ApplicationExecution>().WithMany().HasForeignKey(x=>x.ExecutionId).OnDelete(DeleteBehavior.Restrict);});
    }
}
public sealed class LegacyApplicationDesignFactory:IDesignTimeDbContextFactory<LegacyApplicationDbContext>
{
    public LegacyApplicationDbContext CreateDbContext(string[] args)=>new(new DbContextOptionsBuilder<LegacyApplicationDbContext>().UseNpgsql("Host=127.0.0.1;Database=intech_migration_design",n=>n.MigrationsHistoryTable("__LegacyApplicationMigrationsHistory","migration_application")).Options);
}
