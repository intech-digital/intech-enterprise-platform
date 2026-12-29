using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Npgsql;

namespace Intech.BuildingBlocks.Backup;

public sealed record BackupTable(string Name, long Rows, string Digest);
public sealed record BackupInventory(BackupTable[] Tables, int Constraints, int Indexes, int Triggers, int Sequences,
    Dictionary<string, string[]> Migrations, int Users, int ActiveUsers, int Directors);

// Runs the official PostgreSQL client tools and reads comparable facts about a database.
public sealed class BackupDatabase(BackupSettings settings)
{
    private const string RestoreReceipt = "intech:backup:restore-test:";
    private static readonly NpgsqlCommandBuilder Quote = new();

    public async Task<string> Dump(string connection, string snapshot, Stream output, CancellationToken ct)
    {
        await Run("pg_dump", connection, ["--format=custom", "--no-owner", "--no-acl", "--snapshot=" + snapshot], null, output, ct);
        return snapshot;
    }
    public Task Restore(string connection, Func<Stream, Task> input, CancellationToken ct) =>
        Run("pg_restore", connection, ["--no-owner", "--no-acl", "--exit-on-error"], input, Stream.Null, ct);

    private async Task Run(string tool, string connection, string[] options, Func<Stream, Task>? input, Stream output, CancellationToken ct)
    {
        var target = new NpgsqlConnectionStringBuilder(connection);
        var start = new ProcessStartInfo { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        if (settings.Container is { } container)
        {
            await VerifyContainer(container, target, ct);
            start.FileName = "docker";
            foreach (var arg in new[] { "exec", "-i", container, tool, "-U", target.Username!, "-d", target.Database! }) start.ArgumentList.Add(arg);
        }
        else
        {
            start.FileName = Path.Combine(settings.PgBin!, BackupSettings.Executable(tool));
            foreach (var arg in new[] { "-h", target.Host!, "-p", target.Port.ToString(System.Globalization.CultureInfo.InvariantCulture), "-U", target.Username!, "-d", target.Database!, "--no-password" })
                start.ArgumentList.Add(arg);
            start.Environment["PGPASSWORD"] = target.Password;
            // The Worker image carries the client next to its own libraries; keep them out of the .NET process.
            var libraries = Path.Combine(settings.PgBin!, "..", "client-lib");
            if (OperatingSystem.IsLinux() && Directory.Exists(libraries)) start.Environment["LD_LIBRARY_PATH"] = Path.GetFullPath(libraries);
            start.Environment["PGSSLMODE"] = target.SslMode switch { SslMode.VerifyFull => "verify-full", SslMode.VerifyCA => "verify-ca", SslMode.Require => "require", SslMode.Disable => "disable", _ => "prefer" };
            if (!string.IsNullOrEmpty(target.RootCertificate)) start.Environment["PGSSLROOTCERT"] = target.RootCertificate;
        }
        foreach (var option in options) start.ArgumentList.Add(option);
        Process process;
        try { process = Process.Start(start) ?? throw new BackupFault("tool_missing"); }
        catch (System.ComponentModel.Win32Exception) { throw new BackupFault("tool_missing"); }
        using (process)
        try
        {
            // Tool errors can quote record values. Drain and discard them.
            var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null, ct);
            var read = process.StandardOutput.BaseStream.CopyToAsync(output, 256 * 1024, ct);
            try { if (input is not null) await input(process.StandardInput.BaseStream); }
            finally { try { process.StandardInput.Close(); } catch (IOException) { } }
            await Task.WhenAll(errors, read);
            await process.WaitForExitAsync(ct);
            if (process.ExitCode != 0) throw new BackupFault(tool == "pg_dump" ? "dump_failed" : "restore_failed", tool == "pg_dump");
        }
        catch (IOException) when (tool == "pg_restore") { throw new BackupFault("restore_failed"); }
        finally { if (!process.HasExited) try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } }
    }

    private static async Task VerifyContainer(string container, NpgsqlConnectionStringBuilder target, CancellationToken ct)
    {
        if (!Regex.IsMatch(container, "^[a-zA-Z0-9][a-zA-Z0-9_.-]{1,127}$") || !LocalSafety.IsLoopback(target.Host)) throw new BackupFault("container_refused");
        var start = new ProcessStartInfo("docker") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in new[] { "inspect", "--type", "container", "--format", "{{json .HostConfig.PortBindings}}|{{json .NetworkSettings.Ports}}", container }) start.ArgumentList.Add(arg);
        try
        {
            using var process = Process.Start(start) ?? throw new BackupFault("tool_missing");
            var errors = process.StandardError.ReadToEndAsync(ct);
            var text = await process.StandardOutput.ReadToEndAsync(ct);
            await errors; await process.WaitForExitAsync(ct);
            using var ports = JsonDocument.Parse(text[(text.IndexOf('|') + 1)..]);
            var published = ports.RootElement.GetProperty("5432/tcp").EnumerateArray().Any(row =>
                row.GetProperty("HostIp").GetString() == "127.0.0.1" && row.GetProperty("HostPort").GetString() == target.Port.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (!published) throw new BackupFault("container_refused");
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or JsonException or KeyNotFoundException or InvalidOperationException) { throw new BackupFault("container_refused"); }
    }

    public static async Task<NpgsqlConnection> Open(string connection, CancellationToken ct)
    {
        var builder = new NpgsqlConnectionStringBuilder(connection) { Pooling = false, CommandTimeout = 0, KeepAlive = 30, Timezone = "UTC" };
        var opened = new NpgsqlConnection(builder.ConnectionString);
        try { await opened.OpenAsync(ct); return opened; }
        catch (Exception error) when (error is NpgsqlException or TimeoutException) { await opened.DisposeAsync(); throw new BackupFault("database_unavailable", true); }
    }

    public static async Task<BackupInventory> Inventory(NpgsqlConnection connection, CancellationToken ct)
    {
        const string user = "n.nspname NOT IN ('pg_catalog','information_schema') AND n.nspname NOT LIKE 'pg_toast%' AND n.nspname NOT LIKE 'pg_temp%'";
        var names = await Rows(connection, $"SELECT n.nspname, c.relname FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace WHERE c.relkind='r' AND {user} ORDER BY 1,2", ct);
        var tables = new List<BackupTable>();
        var migrations = new Dictionary<string, string[]>();
        foreach (var name in names)
        {
            var qualified = Quote.QuoteIdentifier(name[0]) + "." + Quote.QuoteIdentifier(name[1]);
            // Order-independent and streamed, so the comparison needs neither a sort key nor memory for the whole table.
            var row = (await Rows(connection, $"SELECT count(*)::text, coalesce(sum(('x'||left(md5(to_jsonb(t)::text),16))::bit(64)::bigint::numeric),0)::text FROM {qualified} t", ct))[0];
            tables.Add(new(name[0] + "." + name[1], long.Parse(row[0], System.Globalization.CultureInfo.InvariantCulture), row[1]));
            if (name[1].StartsWith("__", StringComparison.Ordinal))
                migrations[name[0] + "." + name[1]] = (await Rows(connection, $"SELECT \"MigrationId\" FROM {qualified} ORDER BY 1", ct)).Select(value => value[0]).ToArray();
        }
        async Task<int> Count(string sql) => int.Parse((await Rows(connection, sql, ct))[0][0], System.Globalization.CultureInfo.InvariantCulture);
        return new([.. tables],
            await Count($"SELECT count(*)::text FROM pg_constraint x JOIN pg_namespace n ON n.oid=x.connamespace WHERE x.convalidated AND {user}"),
            await Count($"SELECT count(*)::text FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace WHERE c.relkind='i' AND {user}"),
            await Count($"SELECT count(*)::text FROM pg_trigger g JOIN pg_class c ON c.oid=g.tgrelid JOIN pg_namespace n ON n.oid=c.relnamespace WHERE NOT g.tgisinternal AND {user}"),
            await Count($"SELECT count(*)::text FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace WHERE c.relkind='S' AND {user}"),
            migrations,
            await Count("SELECT count(*)::text FROM identity.users"),
            await Count("SELECT count(*)::text FROM identity.users WHERE \"Active\""),
            await Count("SELECT count(*)::text FROM identity.users u JOIN identity.credentials c ON c.\"UserId\"=u.\"Id\" WHERE u.\"Active\" AND u.\"Role\"='director'"));
    }

    public static async Task<List<string[]>> Rows(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<string[]>();
        while (await reader.ReadAsync(ct))
        {
            var row = new string[reader.FieldCount];
            for (var i = 0; i < row.Length; i++) row[i] = reader.IsDBNull(i) ? "" : reader.GetFieldValue<string>(i);
            rows.Add(row);
        }
        return rows;
    }

    public async Task<string> CreateRestoreDatabase(CancellationToken ct)
    {
        var name = "intech_restore_" + Guid.NewGuid().ToString("N");
        await using var connection = await Open(settings.RestoreConnection, ct);
        try
        {
            await using var create = new NpgsqlCommand($"CREATE DATABASE {Quote.QuoteIdentifier(name)}", connection);
            await create.ExecuteNonQueryAsync(ct);
            await using var receipt = new NpgsqlCommand($"COMMENT ON DATABASE {Quote.QuoteIdentifier(name)} IS '{RestoreReceipt}{name}'", connection);
            await receipt.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException) { throw new BackupFault("restore_database_denied"); }
        return new NpgsqlConnectionStringBuilder(settings.RestoreConnection) { Database = name }.ConnectionString;
    }

    // Only databases carrying this service's own receipt are ever dropped.
    public async Task<int> DropRestoreDatabases(CancellationToken ct)
    {
        await using var connection = await Open(settings.RestoreConnection, ct);
        var owned = await Rows(connection, "SELECT datname::text FROM pg_database WHERE datname ~ '^intech_restore_[0-9a-f]{32}$' AND shobj_description(oid,'pg_database') = '" + RestoreReceipt + "'||datname AND pg_get_userbyid(datdba)=current_user", ct);
        foreach (var row in owned)
        {
            await using var drop = new NpgsqlCommand($"DROP DATABASE {Quote.QuoteIdentifier(row[0])} WITH (FORCE)", connection);
            await drop.ExecuteNonQueryAsync(ct);
        }
        return owned.Count;
    }
}
