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
