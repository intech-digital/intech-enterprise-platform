using Intech.BuildingBlocks;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Intech.UnitTests;

public sealed class DeploymentSafetyTests
{
    private static Dictionary<string,string?> Valid() => new()
    {
        ["Deployment:Approved"]="true",["Deployment:Instance"]=new string('b',32),["Deployment:PublicOrigin"]="https://enterprise.example.invalid",
        ["Deployment:TrustedProxy"]="172.30.10.2",["AllowedHosts"]="enterprise.example.invalid",
        ["Deployment:PostgresHost"]="postgres.example.invalid",["Deployment:Database"]="intech_staging",
        ["ConnectionStrings:Postgres"]="Host=postgres.example.invalid;Database=intech_staging;Username=intech;Password=synthetic-test-only;SSL Mode=VerifyFull",
        ["DataProtection:Path"]="/var/intech/keys/core",["Notifications:KeyRingPath"]="/var/intech/keys/notifications",
        ["DataProtection:CertificateFile"]="/run/secrets/protection.pfx",["DataProtection:CertificatePassword"]="synthetic-test-only"
    };
    [Theory]
    [InlineData("Deployment:Approved","false")]
    [InlineData("Deployment:PublicOrigin","http://enterprise.example.invalid")]
    [InlineData("Deployment:TrustedProxy","0.0.0.0")]
    [InlineData("AllowedHosts","*")]
    [InlineData("DataProtection:CertificatePassword","")]
    [InlineData("Reporting:WorkerEnabled","true")]
    [InlineData("External:WebPush:Enabled","true")]
    [InlineData("Deployment:PostgresHost","another.example.invalid")]
    public void Deployment_rejects_missing_security_and_target_drift(string key,string value)
    {
        var values=Valid();values[key]=value;
        Assert.Throws<InvalidOperationException>(()=>DeploymentSafety.Validate(new ConfigurationBuilder().AddInMemoryCollection(values).Build()));
    }
    [Fact]
    public void Deployment_requires_verified_tls_and_never_becomes_synthetic()
    {
        var values=Valid();var config=new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        DeploymentSafety.Validate(config);Assert.False(PackagingSafety.IsSynthetic(config,"Production"));
        values["ConnectionStrings:Postgres"]=values["ConnectionStrings:Postgres"]!.Replace("VerifyFull","Require",StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(()=>DeploymentSafety.Validate(new ConfigurationBuilder().AddInMemoryCollection(values).Build()));
    }
}
