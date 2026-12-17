using System.Net;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Intech.BuildingBlocks;

// Configuration support, not authorization to deploy. Infrastructure acceptance is Phase 10.2.
public static class DeploymentSafety
{
    public static void Validate(IConfiguration config)
    {
        try
        {
            if (!config.GetValue<bool>("Deployment:Approved") || !Guid.TryParseExact(config["Deployment:Instance"], "N", out _)) throw new ArgumentException();
            var origin = new Uri(config["Deployment:PublicOrigin"]!);
            if (origin.Scheme != "https" || origin.AbsolutePath != "/" || origin.Query != "" || origin.Fragment != "" || origin.UserInfo != "" || Uri.CheckHostName(origin.Host) != UriHostNameType.Dns || LocalSafety.IsLoopback(origin.Host)) throw new ArgumentException();
            if (config["AllowedHosts"] != origin.Host || !IPAddress.TryParse(config["Deployment:TrustedProxy"], out var proxy) || IPAddress.IsLoopback(proxy) || proxy.Equals(IPAddress.Any) || proxy.Equals(IPAddress.IPv6Any)) throw new ArgumentException();
            var pg = new NpgsqlConnectionStringBuilder(config.GetConnectionString("Postgres"));
            if (string.IsNullOrWhiteSpace(pg.Host) || pg.Host != config["Deployment:PostgresHost"] || pg.Database != config["Deployment:Database"] || pg.Database?.StartsWith("intech_",StringComparison.Ordinal) != true || pg.SslMode != SslMode.VerifyFull || string.IsNullOrWhiteSpace(pg.Password)) throw new ArgumentException();
            if (config.GetValue<bool>("Redis:Enabled") && (config["Redis:Host"] != config["Deployment:RedisHost"] || string.IsNullOrWhiteSpace(config["Redis:Host"]) || !config.GetValue<bool>("Redis:Tls") || string.IsNullOrWhiteSpace(config["Redis:Password"]))) throw new ArgumentException();
            if (config.GetValue<bool>("Storage:Enabled"))
            {
                var storage = new Uri(config["Storage:Endpoint"]!);
                if (storage.Scheme != "https" || storage.UserInfo != "" || storage.Host != config["Deployment:StorageHost"] || string.IsNullOrWhiteSpace(config["Storage:AccessKey"]) || string.IsNullOrWhiteSpace(config["Storage:SecretKey"]) || string.IsNullOrWhiteSpace(config["Storage:Bucket"])) throw new ArgumentException();
            }
            foreach (var name in new[] { "Smtp", "Erp", "Ai", "Mqtt", "WebPush" }) if (config.GetValue<bool>($"External:{name}:Enabled")) throw new ArgumentException();
            if (config.GetValue<bool>("Reporting:WorkerEnabled") || config.GetValue<bool>("Notifications:WorkerEnabled") || config["Reporting:Transport"] is not (null or "Disabled") || config["Notifications:Transport"] is not (null or "Disabled")) throw new ArgumentException();
            if (config["DataProtection:Path"] != "/var/intech/keys/core" || config["Notifications:KeyRingPath"] != "/var/intech/keys/notifications" || config["DataProtection:CertificateFile"] != "/run/secrets/protection.pfx" || string.IsNullOrWhiteSpace(config["DataProtection:CertificatePassword"])) throw new ArgumentException();
            if (config["urls"] is not (null or "http://+:8080" or "http://0.0.0.0:8080")) throw new ArgumentException();
        }
        catch { throw new InvalidOperationException("Deployment security configuration is incomplete or unsafe."); }
    }
    public static void Protect(IDataProtectionBuilder builder, IConfiguration config)
    {
        var certificate = X509CertificateLoader.LoadPkcs12FromFile(config["DataProtection:CertificateFile"]!, config["DataProtection:CertificatePassword"]);
        if (!certificate.HasPrivateKey || certificate.NotAfter.ToUniversalTime() <= DateTime.UtcNow) throw new InvalidOperationException("Data Protection certificate unavailable.");
        builder.ProtectKeysWithCertificate(certificate);
    }
}
