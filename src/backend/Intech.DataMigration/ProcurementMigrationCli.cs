using System.Text.Json;
using System.Text.Json.Serialization;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Intech.DataMigration;

public static class ProcurementMigrationCli
{
    public const string SyntheticUser = "procurement_test";
    public const string CommentPrefix = "intech:procurement:synthetic:";

    public static async Task<int> Run(TextReader input, TextWriter output, CancellationToken cancellationToken = default)
    {
        try
        {
            var line = await input.ReadLineAsync(cancellationToken);
            var target = line is { Length: > 0 and <= 4096 }
                ? JsonSerializer.Deserialize<SyntheticTarget>(line, new JsonSerializerOptions(JsonSerializerDefaults.Web)
                {
                    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
                })
                : null;

            if (target is null || target.Host != "127.0.0.1" || target.Port is < 1024 or > 65535
                || target.TargetId == Guid.Empty || target.Database != $"intech_proc_test_{target.TargetId:N}"
                || string.IsNullOrWhiteSpace(target.Password))
            {
                await output.WriteLineAsync("procurement_target_rejected");
                return 2;
            }

            var connectionOptions = new NpgsqlConnectionStringBuilder
            {
                Host = target.Host,
                Port = target.Port,
                Database = target.Database,
                Username = SyntheticUser,
                Password = target.Password,
                SslMode = SslMode.Disable,
                Pooling = false,
                Timeout = 5,
                CommandTimeout = 30
            };

            await using var connection = new NpgsqlConnection(connectionOptions.ConnectionString);
            await connection.OpenAsync(cancellationToken);
            await using var marker = new NpgsqlCommand("""
                SELECT pg_catalog.shobj_description(oid, 'pg_database')
                FROM pg_catalog.pg_database
                WHERE datname = pg_catalog.current_database() AND datname = @database
                """, connection);
            marker.Parameters.AddWithValue("database", target.Database);
            if (await marker.ExecuteScalarAsync(cancellationToken) is not string comment
                || comment != CommentPrefix + target.TargetId.ToString("N"))
            {
                await output.WriteLineAsync("procurement_target_rejected");
                return 2;
            }

            var options = new DbContextOptionsBuilder<ProcurementDbContext>().UseNpgsql(connection,
                postgres => postgres.MigrationsHistoryTable(ProcurementDbContext.HistoryTable, ProcurementDbContext.Schema));
            await using var database = new ProcurementDbContext(options.Options);
            await database.Database.MigrateAsync(cancellationToken);
            await output.WriteLineAsync("procurement_synthetic_migration_completed");
            return 0;
        }
        catch (Exception)
        {
            await output.WriteLineAsync("procurement_migration_failed");
            return 1;
        }
    }

    private sealed record SyntheticTarget(string Host, int Port, string Database, Guid TargetId, string Password);
}
