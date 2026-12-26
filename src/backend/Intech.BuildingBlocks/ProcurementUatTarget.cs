using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Intech.BuildingBlocks;

public static class ProcurementUatTarget
{
    private const string Origin = "https://intech-erp-staging.pages.dev/";

    public static bool Matches(IConfiguration config, string environment, bool migration = false)
    {
        if (environment != "Staging") return false;

        try
        {
            DeploymentSafety.Validate(config, environment);
            var instance = config["Deployment:Instance"];
            var integrated = config.GetValue<bool>("Procurement:IntegratedStaging");
            if (!Guid.TryParseExact(instance, "N", out var id) || id == Guid.Empty || instance != id.ToString("N") ||
                !bool.TryParse(config["Deployment:Synthetic"], out var synthetic) ||
                (integrated ? !synthetic || config["Deployment:AccessMode"] is not ("LanTls" or "LoopbackTls")
                    : synthetic || config["Deployment:PublicOrigin"] != Origin) ||
                !config.GetValue<bool>("Procurement:AccessEnabled") || config.GetValue<bool>("Procurement:NotificationsEnabled"))
                return false;

            if (config.GetValue<bool>("Redis:Enabled") &&
                (config["Redis:Host"] != "intech-redis" || config.GetValue<int>("Redis:Port") != 6379)) return false;
            if (config.GetValue<bool>("Storage:Enabled") &&
                (config["Storage:Endpoint"] != "https://intech-storage:9000" || config["Storage:Bucket"] !=
                    (integrated ? $"intech-staging-{instance}" : $"intech-procurement-uat-{instance}"))) return false;

            var postgres = new NpgsqlConnectionStringBuilder(config.GetConnectionString("Postgres"));
            return postgres.Database == (integrated ? $"intech_staging_{instance}" : $"intech_procurement_uat_{instance}") && postgres.Host == "intech-postgres" &&
                postgres.Port == 5432 && postgres.RootCertificate == "/run/secrets/project-ca.crt" &&
                postgres.Username == (migration ? "intech_migration" : "intech_app");
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            return false;
        }
    }

    public static async Task<bool> HasReceipt(NpgsqlConnection connection, string? instance, CancellationToken ct = default, bool integrated = false)
    {
        if (string.IsNullOrEmpty(instance) || connection.Database != (integrated ? $"intech_staging_{instance}" : $"intech_procurement_uat_{instance}")) return false;
        await using var command = new NpgsqlCommand("""
            SELECT pg_catalog.shobj_description(oid, 'pg_database')
            FROM pg_catalog.pg_database WHERE datname = pg_catalog.current_database()
            """, connection) { CommandTimeout = 5 };
        return await command.ExecuteScalarAsync(ct) is string receipt && receipt == "intech-deployment:" + instance;
    }
}
