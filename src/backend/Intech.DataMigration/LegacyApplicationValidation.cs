using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Intech.DataMigration;

public sealed record ApplicationValidationReport(int ProtectedOrigins,int QuarantinedCustomers,int QuarantinedOpportunities,int QuarantinedQuotes,int QuarantinedOpportunityHistory,int DisabledConfigurations,int FileMetadata,int OriginalFileMetadata,bool ExactOriginalSourceChecksums,bool FileChecksumsMatch,bool NoQuarantinedBusinessRows,bool ReadOnly=true);
public static class LegacyApplicationValidation
{
    public static async Task<ApplicationValidationReport> Verify(ProtectedWorkspace vault,LegacyImportPlan plan,string connection,CancellationToken ct=default)
    {
        // Caller verifies target receipt and exact approved plan; this method only issues SELECTs.
        await using var db=LegacyApplicationImport.Context(connection);var execution=Guid.ParseExact(plan.Snapshot.Id,"N");var origins=await db.Origins.AsNoTracking().Where(o=>o.ExecutionId==execution).ToArrayAsync(ct);
        var quarantined=plan.Origins.Where(o=>o.State=="Quarantined").ToArray();var quotes=0;var histories=0;
        foreach(var origin in plan.Origins){var stored=origins.SingleOrDefault(o=>o.Reference==origin.Reference)??throw new MigrationFault("validation_origin_missing");using var raw=JsonDocument.Parse(vault.OpenRecord(stored.ProtectedOriginal));
            var source=raw.RootElement.GetProperty("raw").GetString();if(source==null||SnapshotHash.Text(source)!=origin.RawSourceSha256||stored.State!=origin.State||stored.HistoricalCreatedAt!=origin.HistoricalCreatedAt||stored.CreationProvenance!=origin.CreationProvenance)throw new MigrationFault("validation_original_source_mismatch");
            if(origin.Category=="opportunity"&&origin.State=="Quarantined"){var record=plan.Evidence.Docs[origin.SourcePath];quotes+=LegacyProfile.A(record,"quotes").Count();histories+=LegacyProfile.A(record,"log").Count();}
        }
        var config=await db.Configurations.AsNoTracking().Where(c=>c.ExecutionId==execution).ToArrayAsync(ct);if(config.Length!=plan.Configurations.Count||config.Any(c=>c.Enabled))throw new MigrationFault("validation_configuration_mismatch");
        var files=await db.Files.AsNoTracking().Where(f=>f.ExecutionId==execution).ToArrayAsync(ct);if(files.Length!=plan.Files.Count)throw new MigrationFault("validation_file_count");foreach(var file in files){var original=JsonSerializer.Deserialize<PlannedFile>(vault.OpenRecord(file.ProtectedMetadata))??throw new MigrationFault("validation_file_metadata");var planned=plan.Files.Single(f=>f.Reference==file.Reference);if(original.Sha256!=planned.Sha256||original.Bytes!=planned.Bytes||file.State!="BlockedStorage")throw new MigrationFault("validation_file_checksum");}
        await using var sales=new Intech.Sales.Infrastructure.SalesDbContext(new DbContextOptionsBuilder<Intech.Sales.Infrastructure.SalesDbContext>().UseNpgsql(connection).Options);var ids=quarantined.Select(o=>o.Reference).ToArray();if(await sales.Customers.AnyAsync(c=>ids.Contains(c.Id),ct)||await sales.Opportunities.AnyAsync(o=>ids.Contains(o.Id),ct))throw new MigrationFault("validation_quarantine_promoted");
        return new(plan.Origins.Count,quarantined.Count(o=>o.Category=="customer"),quarantined.Count(o=>o.Category=="opportunity"),quotes,histories,config.Length,files.Length,origins.Count(o=>o.Category=="file_metadata"),true,true,true);
    }
}
