using System.Net;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Intech.BuildingBlocks;

// Configuration support, not authorization to deploy. Infrastructure acceptance is Phase 10.2.
public static class DeploymentSafety
{
    public static void Validate(IConfiguration config, string environment = "Production")
    {
        try
        {
            if (!config.GetValue<bool>("Deployment:Approved") || !Guid.TryParseExact(config["Deployment:Instance"], "N", out _)) throw new ArgumentException();
            if (environment is not ("Staging" or "Production")) throw new ArgumentException();
            var loopbackTls = environment == "Staging" && config["Deployment:AccessMode"] == "LoopbackTls";
            var lanTls = environment == "Staging" && config["Deployment:AccessMode"] == "LanTls";
            var productionLoopback = environment == "Production" && config["Deployment:AccessMode"] == "ProductionLoopback";
            if (config["Deployment:AccessMode"] is not null && !loopbackTls && !lanTls && !productionLoopback) throw new ArgumentException();
            var origin = new Uri(config["Deployment:PublicOrigin"]!);
            if (origin.Scheme != "https" || origin.AbsolutePath != "/" || origin.Query != "" || origin.Fragment != "" || origin.UserInfo != "") throw new ArgumentException();
            if (lanTls)
            {
                if (!config.GetValue<bool>("Deployment:LanAccessApproved") || !config.GetValue<bool>("Deployment:Synthetic") || origin.Port != 18081
                    || !IPAddress.TryParse(origin.Host, out var lan) || !IsPrivateLan(lan) || origin.Host != config["Deployment:LanAddress"]) throw new ArgumentException();
            }
            else if (Uri.CheckHostName(origin.Host) != UriHostNameType.Dns || (loopbackTls ? origin.Host != "localhost" || origin.Port != 18081 : LocalSafety.IsLoopback(origin.Host))) throw new ArgumentException();
            if (config["AllowedHosts"] != (lanTls ? origin.Host + ";localhost" : origin.Host) || !IPAddress.TryParse(config["Deployment:TrustedProxy"], out var proxy) || IPAddress.IsLoopback(proxy) || proxy.Equals(IPAddress.Any) || proxy.Equals(IPAddress.IPv6Any)) throw new ArgumentException();
            var pg = new NpgsqlConnectionStringBuilder(config.GetConnectionString("Postgres"));
            if (string.IsNullOrWhiteSpace(pg.Host) || pg.Host != config["Deployment:PostgresHost"] || pg.Database != config["Deployment:Database"] || pg.Database?.StartsWith("intech_",StringComparison.Ordinal) != true || pg.SslMode != SslMode.VerifyFull || string.IsNullOrWhiteSpace(pg.Password)) throw new ArgumentException();
            if (config.GetValue<bool>("Redis:Enabled") && (config["Redis:Host"] != config["Deployment:RedisHost"] || string.IsNullOrWhiteSpace(config["Redis:Host"]) || !config.GetValue<bool>("Redis:Tls") || string.IsNullOrWhiteSpace(config["Redis:Password"]))) throw new ArgumentException();
            if (config.GetValue<bool>("Storage:Enabled"))
            {
                var storage = new Uri(config["Storage:Endpoint"]!);
                if (storage.Scheme != "https" || storage.UserInfo != "" || storage.Host != config["Deployment:StorageHost"] || string.IsNullOrWhiteSpace(config["Storage:AccessKey"]) || string.IsNullOrWhiteSpace(config["Storage:SecretKey"]) || string.IsNullOrWhiteSpace(config["Storage:Bucket"])) throw new ArgumentException();
            }
            foreach (var name in new[] { "Smtp", "Erp", "Ai", "Mqtt", "WebPush" }) if (config.GetValue<bool>($"External:{name}:Enabled")) throw new ArgumentException();
            var synthetic = config.GetValue<bool>("Deployment:Synthetic");
            if (synthetic)
            {
                if ((!loopbackTls && !lanTls) || pg.Database != "intech_staging_" + config["Deployment:Instance"] || pg.Host != "intech-postgres" || pg.Port != 5432) throw new ArgumentException();
                if (config["Reporting:Transport"] is not (null or "Disabled" or "SyntheticFake") || config["Notifications:Transport"] is not (null or "Disabled" or "SyntheticFake")) throw new ArgumentException();
                if (config.GetValue<bool>("Redis:Enabled") && (config["Redis:Host"] != "intech-redis" || config.GetValue<int>("Redis:Port") != 6379)) throw new ArgumentException();
                if (config.GetValue<bool>("Storage:Enabled") && (config["Storage:Endpoint"] != "https://intech-storage:9000" || config["Storage:Bucket"] != "intech-staging-" + config["Deployment:Instance"])) throw new ArgumentException();
            }
            else if (config.GetValue<bool>("Reporting:WorkerEnabled") || config.GetValue<bool>("Notifications:WorkerEnabled") || config["Reporting:Transport"] is not (null or "Disabled") || config["Notifications:Transport"] is not (null or "Disabled")) throw new ArgumentException();
            if (productionLoopback)
            {
                var instance = config["Deployment:Instance"];
                if (origin.AbsoluteUri != "https://erp.intechservice.vn/" || pg.Database != "intech_production_" + instance ||
                    pg.Host != "intech-postgres" || pg.Port != 5432 || pg.RootCertificate != "/run/secrets/project-ca.crt" ||
                    pg.Username is not ("intech_app" or "intech_migration")) throw new ArgumentException();
                if (!config.GetValue<bool>("Redis:Enabled") || config["Redis:Host"] != "intech-redis" || config.GetValue<int>("Redis:Port") != 6379 ||
                    !config.GetValue<bool>("Storage:Enabled") || config["Storage:Endpoint"] != "https://intech-storage:9000" ||
                    config["Storage:Bucket"] != "intech-production-" + instance) throw new ArgumentException();
            }
            if (config["DataProtection:Path"] != "/var/intech/keys/core" || config["Notifications:KeyRingPath"] != "/var/intech/keys/notifications" || config["DataProtection:CertificateFile"] != "/run/secrets/protection.pfx" || string.IsNullOrWhiteSpace(config["DataProtection:CertificatePassword"])) throw new ArgumentException();
            if (config["urls"] is not (null or "http://+:8080" or "http://0.0.0.0:8080")) throw new ArgumentException();
        }
        catch { throw new InvalidOperationException("Deployment security configuration is incomplete or unsafe."); }
    }
    private static bool IsPrivateLan(IPAddress address)
    {
        if (address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return false;
        var bytes = address.GetAddressBytes();
        return bytes[0] == 10 || bytes[0] == 172 && bytes[1] is >= 16 and <= 31 || bytes[0] == 192 && bytes[1] == 168;
    }
    public static bool IsSynthetic(IConfiguration config, string environment)
    {
        if (environment != "Staging") return false;
        try { Validate(config, environment); return config.GetValue<bool>("Deployment:Synthetic"); } catch { return false; }
    }
    public static bool IsProductionLoopback(IConfiguration config, string environment) =>
        environment == "Production" && config["Deployment:AccessMode"] == "ProductionLoopback";
    public static void Protect(IDataProtectionBuilder builder, IConfiguration config)
    {
        var certificate = X509CertificateLoader.LoadPkcs12FromFile(config["DataProtection:CertificateFile"]!, config["DataProtection:CertificatePassword"]);
        if (!certificate.HasPrivateKey || certificate.NotAfter.ToUniversalTime() <= DateTime.UtcNow) throw new InvalidOperationException("Data Protection certificate unavailable.");
        builder.ProtectKeysWithCertificate(certificate);
    }
}
