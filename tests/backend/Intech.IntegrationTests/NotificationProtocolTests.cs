using System.Net;
using System.Security.Cryptography;
using System.Text;
using Intech.Notifications;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Intech.IntegrationTests;

public sealed class NotificationProtocolTests
{
    private static string B64(byte[] bytes)=>Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');
    private static (string Public,string Private) Pair(){using var ec=ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);var p=ec.ExportParameters(true);return(B64(new byte[]{4}.Concat(p.Q.X!).Concat(p.Q.Y!).ToArray()),B64(p.D!));}
    [Theory][InlineData(201,"Accepted")][InlineData(410,"Expired")][InlineData(404,"Expired")][InlineData(429,"Retryable")][InlineData(503,"Retryable")][InlineData(400,"Failed")][InlineData(302,"Failed")][InlineData(0,"Ambiguous")]
    public async Task Encrypted_VAPID_protocol_uses_only_owned_loopback_sink_and_maps_status_without_internal_retry(int status,string expected)
    {
        var builder=WebApplication.CreateBuilder();builder.Logging.ClearProviders();builder.Configuration["AllowedHosts"]="push.example.invalid;127.0.0.1";builder.WebHost.ConfigureKestrel(o=>o.Listen(IPAddress.Loopback,0));await using var app=builder.Build();var calls=0;byte[] body=[];var vapidSigned=false;var encoding="";
        app.MapPost("/push-sink",async c=>{Interlocked.Increment(ref calls);using var bytes=new MemoryStream();await c.Request.Body.CopyToAsync(bytes);body=bytes.ToArray();vapidSigned=c.Request.Headers.Authorization.ToString().StartsWith("vapid ",StringComparison.Ordinal);encoding=c.Request.Headers.ContentEncoding.ToString();if(status==0){c.Abort();return;}c.Response.StatusCode=status;if(status is 429 or 503)c.Response.Headers.RetryAfter="125";if(status==302)c.Response.Headers.Location="http://127.0.0.1:1/forbidden-redirect";});await app.StartAsync();
        var port=new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single()).Port;var server=Pair();var device=Pair();var inbox=Guid.NewGuid();var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"ConnectionStrings:Postgres","Host=127.0.0.1;Database=intech_test_"+Guid.NewGuid().ToString("N")},{"Notifications:Transport","SyntheticFake"}}).Build();
        using var transport=new ProtocolPushTransport(new(config,"Test"),port,server.Public,server.Private,TimeProvider.System);var result=await transport.Send(new(Guid.NewGuid(),inbox,new("https://push.example.invalid/subscriptions/synthetic-protocol-endpoint",device.Public,B64(RandomNumberGenerator.GetBytes(16)))),CancellationToken.None);await app.StopAsync();
        Assert.Equal(expected,result.State);Assert.Equal(1,calls);Assert.True(vapidSigned);Assert.Equal("aes128gcm",encoding);Assert.True(body.Length>100);Assert.False(Encoding.UTF8.GetString(body).Contains(inbox.ToString(),StringComparison.Ordinal));if(status is 429 or 503)Assert.Equal(TimeSpan.FromSeconds(125),result.RetryAfter);
    }
}
