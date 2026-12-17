using System.Net;
using System.Text;
using System.Text.Json;
using Intech.DataMigration;
using Xunit;

namespace Intech.UnitTests;

public sealed class MigrationSafetyTests
{
    [Theory]
    [InlineData("SET")][InlineData("HSET")][InlineData("DEL")][InlineData("UNLINK")][InlineData("FLUSHDB")][InlineData("FLUSHALL")]
    [InlineData("EXPIRE")][InlineData("CONFIG")][InlineData("EVAL")][InlineData("RESTORE")][InlineData("MULTI")][InlineData("EXEC")]
    [InlineData("KEYS")][InlineData("HGETALL")][InlineData("MIGRATE")][InlineData("DUMP")][InlineData("ACL")]
    public void Unsafe_or_unbounded_commands_are_rejected(string command)=>Assert.Throws<MigrationFault>(()=>RedisSource.DemandCommand([command,"qlkd:docs"],"qlkd:"));
    [Theory]
    [InlineData("127.0.0.1")][InlineData("10.1.2.3")][InlineData("169.254.169.254")][InlineData("192.168.1.1")]
    [InlineData("172.20.0.1")][InlineData("::1")][InlineData("fc00::1")][InlineData("::ffff:127.0.0.1")][InlineData("100.64.1.1")]
    public void Private_or_metadata_targets_are_not_egress_destinations(string address)=>Assert.False(RedisSource.IsPublic(IPAddress.Parse(address)));
    [Fact]
    public void Command_arity_namespace_and_sensitive_GET_are_guarded()
    {
        RedisSource.DemandCommand(["HSCAN","qlkd:docs","0","COUNT","20"],"qlkd:");RedisSource.DemandCommand(["SCAN","0","MATCH","qlkd:*","COUNT","20"],"qlkd:");
        foreach(var c in new[]{new[]{"GET","qlkd:pw"},["GET","other:rev"],["SCAN","0","MATCH","*","COUNT","20"],["HSCAN","qlkd:docs","0","COUNT","10000"],["GET","qlkd:rev","extra"]})Assert.Throws<MigrationFault>(()=>RedisSource.DemandCommand(c,"qlkd:"));
    }
    private static SourceCredentials Credentials=>new("https://synthetic.upstash.io","synthetic-token-not-real");
    private static SourceApproval Approval=>new(RedisSource.EndpointIdentity(Credentials.KV_REST_API_URL),"qlkd:",true,true,true,true,"synthetic-approval");
    [Fact]
    public void Endpoint_identity_readonly_attestation_and_strict_configuration_fail_closed()
    {
        RedisSource.Validate(Credentials,Approval);
        Assert.Throws<MigrationFault>(()=>RedisSource.Validate(Credentials,Approval with{ReadOnlyTokenConfirmed=false}));
        Assert.Throws<MigrationFault>(()=>RedisSource.Validate(Credentials,Approval with{EndpointSha256=new string('0',64)}));
        Assert.Throws<MigrationFault>(()=>RedisSource.Validate(Credentials with{KV_REST_API_URL="http://localhost/"},Approval));
        Assert.Throws<JsonException>(()=>JsonSerializer.Deserialize<SourceCredentials>("{\"KV_REST_API_URL\":\"synthetic\",\"KV_REST_API_READ_ONLY_TOKEN\":\"synthetic\",\"KV_REST_API_TOKEN\":\"forbidden\"}",Phase08Cli.Json));
    }
    [Theory][InlineData(302,"source_redirect_denied")][InlineData(403,"source_capability_denied")]
    public async Task HTTP_failures_are_redacted_and_never_followed(int status,string expected)
    {
        using var handler=new StubHandler(status);using var source=new RedisSource(Credentials,Approval,handler);
        var fault=await Assert.ThrowsAsync<MigrationFault>(()=>source.Read(["TYPE","qlkd:docs"]));Assert.Equal(expected,fault.Code);Assert.Equal(1,handler.Calls);Assert.DoesNotContain(Credentials.KV_REST_API_READ_ONLY_TOKEN,fault.ToString(),StringComparison.Ordinal);
    }
    [Fact]
    public async Task Source_write_attempt_never_reaches_HTTP_transport()
    {
        using var handler=new StubHandler(200);using var source=new RedisSource(Credentials,Approval,handler);
        await Assert.ThrowsAsync<MigrationFault>(()=>source.Read(["SET","qlkd:docs"]));Assert.Equal(0,handler.Calls);
    }
    [Fact]
    public async Task Denied_SCAN_preserves_known_key_metadata_without_claiming_complete_inventory()
    {
        var source=new FakeRedis();var inventory=await new SourceDiscovery(source,Approval).Inventory();Assert.True(inventory.KnownKeysInspected);Assert.False(inventory.CompleteNamespace);Assert.Contains("SCAN",inventory.RestrictedCapabilities);Assert.Equal(9,inventory.Keys.Count);Assert.All(source.Commands,c=>RedisSource.DemandCommand(c,"qlkd:"));
    }
    [Fact]
    public async Task Cursor_budget_and_interrupted_collection_are_explicit_not_partial_success()
    {
        var source=new FakeRedis{NeverEnd=true};var fault=await Assert.ThrowsAsync<MigrationFault>(()=>new SourceDiscovery(source,Approval).Hash("docs"));Assert.Equal("source_cursor_budget",fault.Code);
    }
    [Fact]
    public void Protected_staging_has_integrity_create_new_and_safe_path_guards()
    {
        var directory=Path.Combine(Path.GetTempPath(),"intech-vault-test-"+Guid.NewGuid().ToString("N"));var vault=new ProtectedWorkspace(directory);var id=vault.NewSnapshot();var bytes=Encoding.UTF8.GetBytes("synthetic-confidential-data");
        vault.Write(id,"docs.protected",bytes);Assert.Equal(bytes,vault.Read(id,"docs.protected"));Assert.DoesNotContain("synthetic-confidential-data",Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(directory,id,"docs.protected"))),StringComparison.Ordinal);
        Assert.Throws<IOException>(()=>vault.Write(id,"docs.protected",bytes));Assert.Throws<MigrationFault>(()=>vault.Read("../outside","docs.protected"));
        var location=Path.Combine(directory,id,"docs.protected");var tampered=File.ReadAllBytes(location);tampered[^1]^=1;File.WriteAllBytes(location,tampered);Assert.Throws<MigrationFault>(()=>vault.Read(id,"docs.protected"));
    }
    [Theory][InlineData("1.001",false)][InlineData("9007199254740993.01",true)][InlineData("-1",false)][InlineData("1,000",false)]
    public void Monetary_precision_is_validated_without_JS_double_roundtrip(string value,bool expected)
    {using var json=JsonDocument.Parse("\""+value+"\"");Assert.Equal(expected,LegacyProfile.Money(json.RootElement,out _));}
    [Fact]
    public void Quality_report_uses_opaque_references_and_never_record_values()
    {
        var docs=new SortedDictionary<string,string>{{"customers/private-identifier","{\"name\":\"Synthetic Private Customer\",\"unit\":\"UNKNOWN\",\"secret-untrusted-field-name\":true,\"privatePersonFieldName\":true}"},{"deals/synthetic","{\"name\":\"Synthetic Private Opportunity\",\"unit\":\"ISV\",\"cid\":\"missing\",\"stage\":\"unexpected-stage\",\"value\":1.001,\"close\":\"invalid\"}"}};
        var profile=LegacyProfile.Analyze(docs,"qlkd:");var report=JsonSerializer.Serialize(profile);Assert.True(profile.Blocking>0);foreach(var value in new[]{"Synthetic Private","private-identifier","secret-untrusted-field-name","privatePersonFieldName","unexpected-stage"})Assert.DoesNotContain(value,report,StringComparison.Ordinal);Assert.Contains(profile.Exceptions,e=>e.Category=="missing_customer_reference");Assert.Contains(profile.Exceptions,e=>e.Category=="invalid_money_or_precision");
    }
    private sealed class StubHandler(int status):HttpMessageHandler
    {
        public int Calls{get;private set;}
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken){Calls++;return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status){Content=new StringContent("{\"error\":\"NOPERM synthetic private error value\"}")});}
    }
    private sealed class FakeRedis:IReadOnlyRedis
    {
        public bool NeverEnd{get;init;}public List<string[]> Commands{get;}=[];
        public Task<JsonElement> Read(string[] command,CancellationToken ct=default)
        {
            Commands.Add(command);if(command[0]=="SCAN")throw new MigrationFault("source_capability_denied");
            var value=command[0]switch{"TYPE"=>"\"hash\"","TTL"=>"-1","HLEN"=>"0","HSCAN"=>NeverEnd?"[\"1\",[]]":"[\"0\",[]]",_=>"0"};return Task.FromResult(JsonDocument.Parse(value).RootElement.Clone());
        }
    }
}
