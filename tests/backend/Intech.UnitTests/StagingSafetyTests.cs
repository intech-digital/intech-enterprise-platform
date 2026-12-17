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
}
