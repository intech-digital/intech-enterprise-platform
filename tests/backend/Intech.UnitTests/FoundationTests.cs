using System.Text;
using System.Text.Json.Nodes;
using Intech.BuildingBlocks;
using Intech.DataMigration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Intech.UnitTests;

public sealed class FoundationTests
{
    [Theory]
    [InlineData("Production", "", false)]
    [InlineData("Development", "Host=remote.invalid;Database=intech_test", false)]
    [InlineData("Test", "Host=127.0.0.1;Database=unrelated", false)]
    [InlineData("Development", "Host=127.0.0.1;Database=intech_test", true)]
    public void Environment_and_database_fail_closed(string environment, string connection, bool allowed)
    {
        var c = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Postgres"] = connection }).Build();
        if (allowed) LocalSafety.Validate(c, environment);
        else Assert.Throws<InvalidOperationException>(() => LocalSafety.Validate(c, environment));
    }
    [Theory]
    [InlineData("Smtp")][InlineData("Erp")][InlineData("Ai")][InlineData("Mqtt")][InlineData("WebPush")]
    public void External_integrations_are_rejected(string name)
    {
        var c = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [$"External:{name}:Enabled"] = "true" }).Build();
        Assert.Throws<InvalidOperationException>(() => LocalSafety.Validate(c, "Test"));
    }
    [Theory]
    [InlineData("urls", "http://0.0.0.0:5180")]
    [InlineData("Redis:Host", "remote.invalid")]
    [InlineData("Storage:Endpoint", "https://remote.invalid")]
    public void Remote_service_bindings_are_rejected(string key, string value)
    {
        var values = new Dictionary<string, string?> { [key] = value, ["Redis:Enabled"] = "true", ["Redis:Host"] = "127.0.0.1", ["Redis:Port"] = "56379" };
        values[key] = value;
        if (key.StartsWith("Storage", StringComparison.Ordinal)) values["Storage:Enabled"] = "true";
        var c = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        Assert.Throws<InvalidOperationException>(() => LocalSafety.Validate(c, "Test"));
    }
    [Fact]
    public void Manifest_is_repeatable_and_detects_invalid_data_without_source_mutation()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "business.synthetic.json");
        var bytes = File.ReadAllBytes(file);
        var a = SnapshotValidator.Validate(bytes); var b = SnapshotValidator.Validate(bytes);
        Assert.True(a.Valid); Assert.Equal((24, 45, 12), (a.Customers, a.Opportunities, a.Users));
        Assert.Equal(a.SourceSha256, b.SourceSha256); Assert.Equal(a.Mappings, b.Mappings);
        Assert.Equal(bytes, File.ReadAllBytes(file));
        var root = JsonNode.Parse(bytes)!;
        root["docs"]!["unrecognized/key"] = new JsonObject();
        root["docs"]!["deals/fixture-0"]!["cid"] = "missing";
        root["docs"]!["cfg/app"]!["password"] = "synthetic-only";
        var invalid = SnapshotValidator.Validate(Encoding.UTF8.GetBytes(root.ToJsonString()));
        Assert.False(invalid.Valid); Assert.Contains("unknown_document_key", invalid.Issues);
        Assert.Contains("missing_customer_reference", invalid.Issues); Assert.Contains("forbidden_credential_field", invalid.Issues);
        Assert.DoesNotContain("synthetic-only", string.Join(',', invalid.Issues));
    }
    [Fact]
    public void Unreviewed_snapshots_are_rejected() => Assert.Throws<ArgumentException>(() => SnapshotValidator.Validate("{}"u8.ToArray()));
    [Fact]
    public void Structured_log_drops_sensitive_fields_and_exception_message()
    {
        using var provider = new SafeLogProvider();
        var logger = provider.CreateLogger("test");
        using var output = new StringWriter(); var original = Console.Out;
        try
        {
            Console.SetOut(output);
            logger.LogError(new InvalidOperationException("synthetic-secret-message"), "{Code} {Password}", "safe_code", "synthetic-secret-value");
        }
        finally { Console.SetOut(original); }
        Assert.Contains("safe_code", output.ToString()); Assert.DoesNotContain("synthetic-secret", output.ToString());
    }
}
