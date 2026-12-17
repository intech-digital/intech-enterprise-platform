using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Notifications;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Intech.DataMigration;

public static class DeploymentCli
{
    public static async Task<int> Run(string command)
    {
        try
        {
            var environment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");
            if (command != "migrate" || environment is not ("Staging" or "Production")) throw new ArgumentException();
            var config = new ConfigurationManager(); PackagingSafety.Load(config, environment); DeploymentSafety.Validate(config);
            await using var connection = new NpgsqlConnection(config.GetConnectionString("Postgres")); await connection.OpenAsync();
            // A DBA must provision this receipt separately during Phase 10.2. Never adopt an arbitrary database.
            await using var receipt = new NpgsqlCommand("SELECT shobj_description(oid, 'pg_database') FROM pg_database WHERE datname = current_database()", connection);
            if (await receipt.ExecuteScalarAsync() as string != "intech-deployment:" + config["Deployment:Instance"]) throw new ArgumentException();
            await using var core = new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(connection).Options);
            await using var sales = new SalesDbContext(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(connection,n=>n.MigrationsHistoryTable("__SalesMigrationsHistory","sales")).Options);
            await using var notifications = new NotificationDbContext(new DbContextOptionsBuilder<NotificationDbContext>().UseNpgsql(connection,n=>n.MigrationsHistoryTable("__NotificationMigrationsHistory","notifications")).Options);
            await core.Database.MigrateAsync(); await sales.Database.MigrateAsync(); await notifications.Database.MigrateAsync();
            Console.WriteLine("PASS: explicit deployment migrations applied to the verified receipt; no identities or schedules activated."); return 0;
        }
        catch { Console.Error.WriteLine("Deployment migration refused or failed; private details suppressed."); return 2; }
    }
}
