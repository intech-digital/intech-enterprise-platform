using Intech.BuildingBlocks;
using Intech.Notifications;
using Intech.Sales.Automation;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Intech.UnitTests;

public sealed class StagingSafetyTests
{
    private static Dictionary<string,string?> Valid() => new()
    {
        ["Deployment:Approved"]="true",["Deployment:Instance"]=new string('c',32),["Deployment:AccessMode"]="LoopbackTls",["Deployment:Synthetic"]="true",
        ["Deployment:PublicOrigin"]="https://localhost:18081",["AllowedHosts"]="localhost",["Deployment:TrustedProxy"]="172.30.20.3",
        ["Deployment:PostgresHost"]="intech-postgres",["Deployment:Database"]="intech_staging_"+new string('c',32),
        ["ConnectionStrings:Postgres"]="Host=intech-postgres;Database=intech_staging_"+new string('c',32)+";Username=intech_app;Password=synthetic-test-only;SSL Mode=VerifyFull",
        ["DataProtection:Path"]="/var/intech/keys/core",["Notifications:KeyRingPath"]="/var/intech/keys/notifications",
        ["DataProtection:CertificateFile"]="/run/secrets/protection.pfx",["DataProtection:CertificatePassword"]="synthetic-test-only",
        ["Redis:Enabled"]="true",["Redis:Host"]="intech-redis",["Deployment:RedisHost"]="intech-redis",["Redis:Port"]="6379",["Redis:Tls"]="true",["Redis:Password"]="synthetic-test-only",
        ["Storage:Enabled"]="true",["Storage:Endpoint"]="https://intech-storage:9000",["Deployment:StorageHost"]="intech-storage",["Storage:Bucket"]="intech-staging-"+new string('c',32),["Storage:AccessKey"]="synthetic-access",["Storage:SecretKey"]="synthetic-test-only",
        ["Reporting:WorkerEnabled"]="true",["Reporting:Transport"]="SyntheticFake",["Notifications:WorkerEnabled"]="true",["Notifications:Transport"]="SyntheticFake"
    };
    private static IConfiguration Config(Dictionary<string,string?> values)=>new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    [Fact]
    public void Staging_tls_synthetic_does_not_enable_other_environments()
    {
        var c=Config(Valid());LocalSafety.Validate(c,"Staging");ReportingRuntime.Validate(c,"Staging");new NotificationRuntime(c,"Staging").Validate();
        Assert.True(DeploymentSafety.IsSynthetic(c,"Staging"));
        Assert.False(DeploymentSafety.IsSynthetic(c,"Production"));Assert.False(ReportingRuntime.Synthetic(c,"Production"));
        Assert.Throws<InvalidOperationException>(()=>LocalSafety.Validate(c,"Production"));
        Assert.Throws<InvalidOperationException>(()=>LocalSafety.Validate(c,"Demo"));
    }
    [Theory]
    [InlineData("Deployment:PublicOrigin","http://localhost:18081")]
    [InlineData("Deployment:PublicOrigin","https://127.0.0.1:18081")]
    [InlineData("Deployment:PublicOrigin","https://localhost:443")]
    [InlineData("Deployment:PublicOrigin","https://external.example.invalid:18081")]
    [InlineData("Deployment:Database","intech_migration_actual")]
    [InlineData("Deployment:Synthetic","false")]
    [InlineData("Redis:Tls","false")]
    [InlineData("Storage:Endpoint","http://intech-storage:9000")]
    [InlineData("Reporting:Transport","LocalSmtpSink")]
    [InlineData("External:Smtp:Enabled","true")]
    public void Staging_rejects_target_tls_and_transport_drift(string key,string value)
    {
        var values=Valid();values[key]=value;var c=Config(values);
        Assert.Throws<InvalidOperationException>(()=>LocalSafety.Validate(c,"Staging"));Assert.False(DeploymentSafety.IsSynthetic(c,"Staging"));
    }
    private static Dictionary<string,string?> Lan()
    {
        var values=Valid();values["Deployment:AccessMode"]="LanTls";values["Deployment:LanAccessApproved"]="true";
        values["Deployment:LanAddress"]="192.168.20.15";values["Deployment:PublicOrigin"]="https://192.168.20.15:18081";values["AllowedHosts"]="192.168.20.15;localhost";return values;
    }
    [Fact]
    public void Approved_private_lan_preserves_synthetic_guards_and_rejects_production()
    {
        var c=Config(Lan());LocalSafety.Validate(c,"Staging");ReportingRuntime.Validate(c,"Staging");new NotificationRuntime(c,"Staging").Validate();
        Assert.True(DeploymentSafety.IsSynthetic(c,"Staging"));Assert.False(DeploymentSafety.IsSynthetic(c,"Production"));
        Assert.Throws<InvalidOperationException>(()=>DeploymentSafety.Validate(c,"Production"));
    }
    [Theory]
    [InlineData("Deployment:LanAccessApproved","false")]
    [InlineData("Deployment:LanAddress","192.168.20.16")]
    [InlineData("Deployment:PublicOrigin","http://192.168.20.15:18081")]
    [InlineData("Deployment:PublicOrigin","https://192.168.20.15:443")]
    [InlineData("AllowedHosts","*")]
    [InlineData("AllowedHosts","192.168.20.15;localhost;unapproved.invalid")]
    [InlineData("Deployment:Synthetic","false")]
    [InlineData("Deployment:Database","intech_migration_actual")]
    [InlineData("External:Smtp:Enabled","true")]
    public void Lan_access_rejects_unapproved_origin_target_and_delivery(string key,string value)
    {
        var values=Lan();values[key]=value;Assert.Throws<InvalidOperationException>(()=>DeploymentSafety.Validate(Config(values),"Staging"));
    }
    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("0.0.0.0")]
    [InlineData("127.0.0.1")]
    [InlineData("169.254.1.2")]
    [InlineData("100.64.0.1")]
    [InlineData("172.32.0.1")]
    [InlineData("192.169.1.2")]
    [InlineData("example.invalid")]
    public void Lan_profile_cannot_expose_a_public_loopback_or_unverified_dns_origin(string host)
    {
        var values=Lan();values["Deployment:LanAddress"]=host;values["Deployment:PublicOrigin"]="https://"+host+":18081";values["AllowedHosts"]=host+";localhost";
        Assert.Throws<InvalidOperationException>(()=>DeploymentSafety.Validate(Config(values),"Staging"));
    }

    private static Dictionary<string, string?> ProcurementUat()
    {
        var values = Valid();
        const string host = "intech-erp-staging.pages.dev";
        var database = "intech_procurement_uat_" + values["Deployment:Instance"];
        values.Remove("Deployment:AccessMode");
        values["Deployment:PublicOrigin"] = "https://" + host + "/";
        values["AllowedHosts"] = host;
        values["Deployment:Database"] = database;
        values["Deployment:Synthetic"] = "false";
        values["Procurement:AccessEnabled"] = "true";
        values["Reporting:WorkerEnabled"] = "false";
        values["Notifications:WorkerEnabled"] = "false";
        values["Reporting:Transport"] = "Disabled";
        values["Notifications:Transport"] = "Disabled";
        values["Storage:Bucket"] = "intech-procurement-uat-" + values["Deployment:Instance"];
        values["ConnectionStrings:Postgres"] = $"Host=intech-postgres;Database={database};Username=intech_app;Password=synthetic-test-only;SSL Mode=VerifyFull;Root Certificate=/run/secrets/project-ca.crt";
        return values;
    }

    [Fact]
    public void Integrated_procurement_requires_explicit_staging_profile_and_owned_database()
    {
        var values = Lan();
        values["ConnectionStrings:Postgres"] += ";Root Certificate=/run/secrets/project-ca.crt";
        values["Procurement:AccessEnabled"] = "true";
        Assert.False(ProcurementUatTarget.Matches(Config(values), "Staging"));
        values["Procurement:IntegratedStaging"] = "true";
        Assert.True(ProcurementUatTarget.Matches(Config(values), "Staging"));
        Assert.False(ProcurementUatTarget.Matches(Config(values), "Production"));
        Assert.False(ProcurementUatTarget.Matches(Config(values), "Staging", migration: true));
        values["ConnectionStrings:Postgres"] = values["ConnectionStrings:Postgres"]!.Replace("Username=intech_app", "Username=intech_migration", StringComparison.Ordinal);
        Assert.True(ProcurementUatTarget.Matches(Config(values), "Staging", migration: true));
        values["Deployment:Database"] = "intech_staging_" + new string('d', 32);
        Assert.False(ProcurementUatTarget.Matches(Config(values), "Staging", migration: true));
    }

    [Fact]
    public void Procurement_uat_separates_runtime_and_migration_roles_and_rejects_other_environments()
    {
        var values = ProcurementUat();
        var runtime = Config(values);
        Assert.True(ProcurementUatTarget.Matches(runtime, "Staging"));
        Assert.False(ProcurementUatTarget.Matches(runtime, "Production"));
        Assert.False(ProcurementUatTarget.Matches(runtime, "Test"));
        Assert.False(ProcurementUatTarget.Matches(runtime, "Staging", migration: true));
        values["ConnectionStrings:Postgres"] = values["ConnectionStrings:Postgres"]!.Replace("Username=intech_app", "Username=intech_migration", StringComparison.Ordinal);
        var maintenance = Config(values);
        Assert.True(ProcurementUatTarget.Matches(maintenance, "Staging", migration: true));
        Assert.False(ProcurementUatTarget.Matches(maintenance, "Staging"));
    }

    [Theory]
    [InlineData("Deployment:Approved", "false")]
    [InlineData("Deployment:Synthetic", "true")]
    [InlineData("Deployment:Synthetic", "")]
    [InlineData("Deployment:PublicOrigin", "https://unapproved.invalid/")]
    [InlineData("Procurement:AccessEnabled", "false")]
    [InlineData("Procurement:NotificationsEnabled", "true")]
    [InlineData("Notifications:WorkerEnabled", "true")]
    [InlineData("External:Smtp:Enabled", "true")]
    [InlineData("Storage:Bucket", "other-environment-storage")]
    [InlineData("Redis:Port", "6380")]
    public void Procurement_uat_rejects_unapproved_target_or_delivery(string key, string value)
    {
        var values = ProcurementUat();
        values[key] = value;
        Assert.False(ProcurementUatTarget.Matches(Config(values), "Staging"));
    }

    [Theory]
    [InlineData("intech_procurement_uat_", "intech_staging_")]
    [InlineData("intech_procurement_uat_", "intech_production_")]
    [InlineData("VerifyFull", "Require")]
    [InlineData("/run/secrets/project-ca.crt", "/run/secrets/unreviewed.crt")]
    public void Procurement_uat_rejects_other_databases_and_unverified_tls(string original, string replacement)
    {
        var values = ProcurementUat();
        values["Deployment:Database"] = values["Deployment:Database"]!.Replace(original, replacement, StringComparison.Ordinal);
        values["ConnectionStrings:Postgres"] = values["ConnectionStrings:Postgres"]!.Replace(original, replacement, StringComparison.Ordinal);
        Assert.False(ProcurementUatTarget.Matches(Config(values), "Staging"));
    }
}
