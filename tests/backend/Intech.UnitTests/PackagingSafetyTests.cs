using Intech.BuildingBlocks;
using Intech.Sales.Automation;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Intech.UnitTests;

public sealed class PackagingSafetyTests
{
    private static Dictionary<string, string?> Valid() => new()
    {
        ["Packaging:Instance"] = new string('a',32), ["Packaging:Synthetic"] = "true",
        ["ConnectionStrings:Postgres"] = "Host=intech-postgres;Database=intech_package_" + new string('a',32) + ";Username=intech;Password=synthetic-test-only",
        ["DataProtection:Path"] = "/var/intech/keys/core", ["Notifications:KeyRingPath"] = "/var/intech/keys/notifications"
    };
    [Theory]
    [InlineData("ConnectionStrings:Postgres", "Host=remote.invalid;Database=intech_actual;Username=intech;Password=synthetic-test-only")]
    [InlineData("Packaging:Synthetic", "false")]
    [InlineData("Packaging:Instance", "../actual")]
    [InlineData("urls", "https://remote.invalid:443")]
    [InlineData("DataProtection:Path", "/tmp/ephemeral")]
    [InlineData("External:Smtp:Enabled", "true")]
    [InlineData("Reporting:Transport", "LocalSmtpSink")]
    public void Packaging_rejects_target_drift_and_delivery(string key, string value)
    {
        var values = Valid(); values[key] = value;
        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        Assert.Throws<InvalidOperationException>(() => LocalSafety.Validate(config,"Packaging"));
        Assert.False(ReportingRuntime.Synthetic(config,"Packaging"));
    }
    [Fact]
    public void Valid_packaging_does_not_enable_other_environments()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(Valid()).Build();
        LocalSafety.Validate(config,"Packaging"); Assert.True(ReportingRuntime.Synthetic(config,"Packaging"));
        Assert.Throws<InvalidOperationException>(() => LocalSafety.Validate(config,"Development"));
        Assert.Throws<InvalidOperationException>(() => LocalSafety.Validate(config,"Production"));
    }
}
