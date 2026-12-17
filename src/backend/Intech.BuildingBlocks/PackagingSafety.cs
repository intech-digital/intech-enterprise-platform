using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Intech.BuildingBlocks;

// This profile is exclusively for a new synthetic Compose project. Deployment remains gated.
public static class PackagingSafety
{
    public static void Load(ConfigurationManager config, string environment)
    {
        var path = Environment.GetEnvironmentVariable("INTECH_CONFIG_FILE");
        if (path is null) return;
        if (environment is not ("Packaging" or "Staging" or "Production") || !path.StartsWith("/run/secrets/", StringComparison.Ordinal) || Path.GetFullPath(path) != path)
            throw new InvalidOperationException("Unsupported private configuration source.");
        config.AddJsonFile(path, optional: false, reloadOnChange: false);
    }

    public static bool IsSynthetic(IConfiguration config, string environment)
    {
        if (environment != "Packaging") return false;
        try { Validate(config); return true; } catch { return false; }
    }

    public static void Validate(IConfiguration config)
    {
        try
        {
            var id = config["Packaging:Instance"] ?? "";
            var pg = new NpgsqlConnectionStringBuilder(config.GetConnectionString("Postgres"));
            if (!Regex.IsMatch(id, "^[a-f0-9]{32}$") || !config.GetValue<bool>("Packaging:Synthetic")
                || pg.Host != "intech-postgres" || pg.Port != 5432 || pg.Database != "intech_package_" + id
                || string.IsNullOrWhiteSpace(pg.Password) || pg.Username != "intech") throw new ArgumentException();
            if (config["urls"] is not (null or "http://+:8080" or "http://0.0.0.0:8080")) throw new ArgumentException();
            foreach (var name in new[] { "Smtp", "Erp", "Ai", "Mqtt", "WebPush" })
                if (config.GetValue<bool>($"External:{name}:Enabled")) throw new ArgumentException();
            if (config.GetValue<bool>("Redis:Enabled") && (config["Redis:Host"] != "intech-redis" || config.GetValue<int>("Redis:Port") != 6379)) throw new ArgumentException();
            if (config.GetValue<bool>("Storage:Enabled") && (config["Storage:Endpoint"] != "http://intech-storage:9000"
                || config["Storage:Bucket"] != "intech-package-" + id || string.IsNullOrWhiteSpace(config["Storage:AccessKey"])
                || string.IsNullOrWhiteSpace(config["Storage:SecretKey"]))) throw new ArgumentException();
            if (config["DataProtection:Path"] != "/var/intech/keys/core" || config["Notifications:KeyRingPath"] != "/var/intech/keys/notifications") throw new ArgumentException();
            if (config["Reporting:Transport"] is not (null or "Disabled" or "SyntheticFake") || config["Notifications:Transport"] is not (null or "Disabled" or "SyntheticFake")) throw new ArgumentException();
        }
        catch { throw new InvalidOperationException("Unsafe synthetic packaging configuration."); }
    }

    public static void AddProtection(IServiceCollection services, IConfiguration config, string environment)
    {
        if (environment is not ("Packaging" or "Staging" or "Production")) return;
        if (environment == "Packaging") Validate(config); else DeploymentSafety.Validate(config, environment);
        var directory = config["DataProtection:Path"]!;
        Directory.CreateDirectory(directory);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var protection = services.AddDataProtection().SetApplicationName("Intech.Core.v1").PersistKeysToFileSystem(new DirectoryInfo(directory));
        if (environment != "Packaging") DeploymentSafety.Protect(protection, config);
    }
}
