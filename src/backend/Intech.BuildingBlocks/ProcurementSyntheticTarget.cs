using Npgsql;

namespace Intech.BuildingBlocks;

public static class ProcurementSyntheticTarget
{
    public const string DemoReceiptPrefix = "intech:procurement:demo:";

    public static async Task<bool> HasDemoReceipt(string? connectionString, CancellationToken ct = default)
    {
        if (!MatchesProfile(connectionString, "intech_demo_", "intech_demo")) return false;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            SELECT pg_catalog.shobj_description(oid, 'pg_database')
            FROM pg_catalog.pg_database WHERE datname = pg_catalog.current_database()
            """, connection);
        return await command.ExecuteScalarAsync(ct) is string receipt && receipt == DemoReceiptPrefix + connection.Database;
    }

    public static bool Matches(string? connectionString)
        => MatchesProfile(connectionString, "intech_proc_test_", "procurement_test");

    private static bool MatchesProfile(string? connectionString, string prefix, string username)
    {
        if (string.IsNullOrEmpty(connectionString)) return false;
        try
        {
            var connection = new NpgsqlConnectionStringBuilder(connectionString);
            var database = connection.Database;
            return connection.Host == "127.0.0.1" && connection.Username == username && connection.Port >= 1024
                && database?.StartsWith(prefix, StringComparison.Ordinal) == true
                && Guid.TryParseExact(database.AsSpan(prefix.Length), "N", out var id)
                && id != Guid.Empty && database == prefix + id.ToString("N");
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
