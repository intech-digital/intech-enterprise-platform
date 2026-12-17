using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Intech.BuildingBlocks;

public static class LocalSafety
{
    public static bool IsLoopback(string? host) => host is "localhost" or "127.0.0.1" or "::1";

    // Foundation is Local/Test only. Production configuration requires a later acceptance gate.
    public static void Validate(IConfiguration config, string environment)
    {
        if (environment == "Packaging") { PackagingSafety.Validate(config); return; }
        if (environment is "Staging" or "Production") { DeploymentSafety.Validate(config, environment); return; }
        if (environment is not ("Development" or "Test" or "Demo"))
            throw new InvalidOperationException("Only Development/Test is supported in Phase 01.");
        var urls = config["urls"];
        if (!string.IsNullOrWhiteSpace(urls))
            foreach (var url in urls.Split(';'))
                if (!Uri.TryCreate(url, UriKind.Absolute, out var bind) || !IsLoopback(bind.Host))
                    throw new InvalidOperationException("Only loopback HTTP bindings are supported.");
        foreach (var integration in new[] { "Smtp", "Erp", "Ai", "Mqtt", "WebPush" })
            if (config.GetValue<bool>($"External:{integration}:Enabled"))
                throw new InvalidOperationException("External integrations must remain disabled.");
        var pg = config.GetConnectionString("Postgres");
        if (environment == "Demo" && string.IsNullOrWhiteSpace(pg)) throw new InvalidOperationException("Demo requires an isolated owned synthetic database.");
        if (!string.IsNullOrWhiteSpace(pg))
        {
            try
            {
                var b = new NpgsqlConnectionStringBuilder(pg);
                if (!IsLoopback(b.Host) || b.Database?.StartsWith("intech_", StringComparison.Ordinal) != true || environment == "Demo" && !System.Text.RegularExpressions.Regex.IsMatch(b.Database ?? "", "^intech_demo_[a-f0-9]{32}$"))
                    throw new ArgumentException();
            }
            catch { throw new InvalidOperationException("Unsafe PostgreSQL configuration."); }
        }
        if (config.GetValue<bool>("Redis:Enabled"))
        {
            if (!IsLoopback(config["Redis:Host"] ?? "") || config.GetValue<int>("Redis:Port") is < 1 or > 65535)
                throw new InvalidOperationException("Unsafe Redis configuration.");
        }
        if (config.GetValue<bool>("Storage:Enabled"))
        {
            if (!Uri.TryCreate(config["Storage:Endpoint"], UriKind.Absolute, out var uri)
                || !IsLoopback(uri.Host) || uri.Scheme is not ("http" or "https")
                || !string.IsNullOrEmpty(uri.UserInfo) || string.IsNullOrWhiteSpace(config["Storage:AccessKey"])
                || string.IsNullOrWhiteSpace(config["Storage:SecretKey"]))
                throw new InvalidOperationException("Unsafe Local storage configuration.");
        }
    }
}
