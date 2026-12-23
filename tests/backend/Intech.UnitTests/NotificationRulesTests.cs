using System.Text.Json;
using Intech.Notifications;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Intech.UnitTests;

public sealed class NotificationRulesTests
{
    [Theory]
    [InlineData("http://push.example.invalid/subscriptions/abc123456")]
    [InlineData("https://127.0.0.1/subscriptions/abc123456")]
    [InlineData("https://169.254.169.254/latest/meta-data")]
    [InlineData("https://fcm.googleapis.com.evil.invalid/fcm/send/abc123456")]
    [InlineData("https://user@fcm.googleapis.com/fcm/send/abc123456")]
    [InlineData("https://fcm.googleapis.com:8443/fcm/send/abc123456")]
    [InlineData("https://fcm.googleapis.com/fcm/send/abc123456?redirect=https://127.0.0.1")]
    [InlineData("https://fcm.googleapis.com/fcm/send/abc%2f123456")]
    public void Endpoint_policy_refuses_private_targets_credentials_ports_redirects_and_encoded_variants(string url)=>Assert.Throws<NotificationFault>(()=>PushEndpointPolicy.Validate(url,true));
    [Theory]
    [InlineData("https://fcm.googleapis.com/fcm/send/synthetic-endpoint-token")]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/synthetic-endpoint-token")]
    [InlineData("https://web.push.apple.com/synthetic-endpoint-token")]
    public void Only_documented_provider_registrations_are_accepted(string url)=>Assert.Equal("https",PushEndpointPolicy.Validate(url).Scheme);
    [Fact]
    public void Push_payload_has_only_version_and_opaque_id_and_navigation_is_internal()
    {var id=Guid.NewGuid();using var payload=JsonDocument.Parse(NotificationRules.Payload(id));Assert.Equal(2,payload.RootElement.EnumerateObject().Count());Assert.Equal(id,payload.RootElement.GetProperty("id").GetGuid());Assert.Equal("/notifications/"+id,NotificationRules.Route(id));}
    [Theory][InlineData("Production","SyntheticFake",true)][InlineData("Development","SyntheticFake",false)][InlineData("Test","External",true)]
    public void Runtime_requires_synthetic_profiles_and_never_enables_external_push(string environment,string mode,bool worker)
    {var c=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"ConnectionStrings:Postgres","Host=127.0.0.1;Database=intech_test_0123456789abcdef0123456789abcdef"},{"Notifications:Transport",mode},{"Notifications:WorkerEnabled",worker.ToString()}}).Build();Assert.Throws<InvalidOperationException>(()=>new NotificationRuntime(c,environment).Validate());}
    [Theory]
    [InlineData("Production", "invalid-account", "Disabled", false)]
    [InlineData("Staging", "01234567-89ab-cdef-0123-456789abcdef", "Disabled", false)]
    [InlineData("Production", "01234567-89ab-cdef-0123-456789abcdef", "SyntheticFake", true)]
    [InlineData("Production", "01234567-89ab-cdef-0123-456789abcdef", "Disabled", false)]
    public void Apple_pilot_rejects_unapproved_deployment_configuration(string environment, string account, string transport, bool worker)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Deployment:AccessMode"] = "ProductionLoopback",
            ["Notifications:ApplePilotUserId"] = account,
            ["Notifications:Transport"] = transport,
            ["Notifications:WorkerEnabled"] = worker.ToString(),
            ["Notifications:VapidKeyFile"] = "/run/secrets/push-keys.json"
        }).Build();
        Assert.Throws<InvalidOperationException>(() => new NotificationRuntime(config, environment).Validate());
    }
    [Fact]
    public void Policy_does_not_allow_implicit_admin_viewer_broadcast_or_reminders()
    {var p=new PolicyInput(Guid.NewGuid(),null,true,30,["over"],["sale","manager","director"],false);NotificationRules.Validate(p);Assert.Throws<NotificationFault>(()=>NotificationRules.Validate(p with{Roles=["admin"]}));Assert.Throws<NotificationFault>(()=>NotificationRules.Validate(p with{Roles=["viewer"]}));Assert.Throws<NotificationFault>(()=>NotificationRules.Validate(p with{Categories=["none"]}));Assert.Throws<NotificationFault>(()=>NotificationRules.Validate(p with{ScanSeconds=1}));}
}
