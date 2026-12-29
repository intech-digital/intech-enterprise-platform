using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Intech.BuildingBlocks.Backup;

// Codes are safe to store and show; driver, path and process text never leaves the process.
public sealed class BackupFault(string code, bool retry = false) : Exception(code)
{
    public string Code { get; } = code;
    public bool Retry { get; } = retry;
}

public sealed record BackupKey(string Id, byte[] Material)
{
    public static BackupKey Read(string path)
    {
        try
        {
            var material = Convert.FromBase64String(File.ReadAllText(path).Trim());
            if (material.Length != 32) throw new FormatException();
            return new(Convert.ToHexStringLower(SHA256.HashData([.. "intech-backup-key:"u8, .. material]))[..16], material);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new BackupFault("key_missing"); }
        catch (FormatException) { throw new BackupFault("key_invalid"); }
    }
}

public sealed class BackupSettings(IConfiguration config, string environment)
{
    public string Environment { get; } = environment;
    public bool Enabled => config.GetValue<bool>("Backup:Enabled");
    public string Directory => config["Backup:Directory"] ?? "";
    public string? OffsiteDirectory => Blank(config["Backup:OffsiteDirectory"]);
    public string? PgBin => Blank(config["Backup:PgBin"]);
    public string? Container => Blank(config["Backup:Container"]);
    public long MinFreeBytes => config.GetValue<long?>("Backup:MinFreeBytes") ?? 1024L * 1024 * 1024;
    public long MaxImportBytes => config.GetValue<long?>("Backup:MaxImportBytes") ?? 2048L * 1024 * 1024;
    public TimeSpan Timeout => TimeSpan.FromMinutes(Math.Clamp(config.GetValue<int?>("Backup:TimeoutMinutes") ?? 60, 1, 720));
    public string SourceConnection => Blank(config["Backup:SourceConnection"]) ?? config.GetConnectionString("Postgres") ?? "";
    public string PlatformConnection => config.GetConnectionString("Postgres") ?? "";
    // Production must name an independent target; a rehearsal never lands on the live cluster by default there.
    public string RestoreConnection => Blank(config["Backup:RestoreConnection"])
        ?? (Environment == "Production" ? throw new BackupFault("restore_target_missing") : PlatformConnection);
    public string Instance => new NpgsqlConnectionStringBuilder(PlatformConnection).Database ?? "";
    public string Bucket => config["Storage:Bucket"] ?? "";
    public bool StorageEnabled => config.GetValue<bool>("Storage:Enabled");

    public BackupKey CurrentKey() => BackupKey.Read(config["Backup:KeyFile"] ?? "");
    public BackupKey Key(string id)
    {
        foreach (var path in new[] { config["Backup:KeyFile"] ?? "" }.Concat(config.GetSection("Backup:PreviousKeyFiles").Get<string[]>() ?? []))
        {
            var key = BackupKey.Read(path);
            if (key.Id == id) return key;
        }
        throw new BackupFault("key_unknown");
    }

    // The API only needs the package store; executing jobs also needs the PostgreSQL client tools.
    public string? StoreProblem()
    {
        if (!Enabled) return "disabled";
        if (Directory.Length == 0 || !Path.IsPathFullyQualified(Directory) || !System.IO.Directory.Exists(Directory)) return "directory_missing";
        return null;
    }
    public string? Problem()
    {
        if (StoreProblem() is { } store) return store;
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Directory)) + Path.DirectorySeparatorChar;
        if (Path.GetFullPath(config["Backup:KeyFile"] ?? ".").StartsWith(root, StringComparison.OrdinalIgnoreCase)) return "key_in_directory";
        try { CurrentKey(); } catch (BackupFault fault) { return fault.Code; }
        if (Container is not null)
        {
            // Local convenience only: a deployed Worker must carry its own client tools.
            if (Environment is not ("Development" or "Test" or "Demo")) return "container_refused";
        }
        else if (PgBin is null || !File.Exists(Path.Combine(PgBin, Executable("pg_dump"))) || !File.Exists(Path.Combine(PgBin, Executable("pg_restore"))))
            return "tool_missing";
        if (OffsiteDirectory is { } offsite && !System.IO.Directory.Exists(offsite)) return "offsite_missing";
        return null;
    }
    public static string Executable(string name) => OperatingSystem.IsWindows() ? name + ".exe" : name;
    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
