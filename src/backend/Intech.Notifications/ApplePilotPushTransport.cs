using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;
using Microsoft.Extensions.Configuration;

namespace Intech.Notifications;

public sealed class ApplePilotPushTransport(NotificationRuntime runtime, IConfiguration config) : IDisposable
{
    internal const string Host = "web.push.apple.com";
    internal const int LifetimeSeconds = 120;
    private readonly Lazy<AppleConnection> connection = new(() => new AppleConnection(runtime, config));

    internal static Uri ValidateEndpoint(string endpoint)
    {
        var uri = PushEndpointPolicy.Validate(endpoint);
        NotificationRules.Demand(uri.IdnHost == Host, 400, "push_apple_only", "Hãy mở ERP từ màn hình chính của iPhone hoặc iPad.");
        return uri;
    }

    internal async Task<PushOutcome> Send(SubscriptionSecret secret, Guid testId, CancellationToken ct)
    {
        var endpoint = ValidateEndpoint(secret.Endpoint);
        var subscription = new PushSubscription { Endpoint = endpoint.AbsoluteUri };
        subscription.SetKey(PushEncryptionKeyName.P256DH, secret.P256dh);
        subscription.SetKey(PushEncryptionKeyName.Auth, secret.Auth);
        var payload = JsonSerializer.Serialize(new { version = 1, id = testId, test = true });
        try
        {
            await connection.Value.Push.RequestPushMessageDeliveryAsync(
                subscription, new PushMessage(payload) { TimeToLive = LifetimeSeconds }, ct);
            return new("Accepted");
        }
        catch (PushServiceClientException e)
        {
            if (e.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound) return new("Expired");
            return new("Failed");
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException)
        {
            return new("Ambiguous");
        }
    }

    public void Dispose()
    {
        if (connection.IsValueCreated) connection.Value.Dispose();
    }

    private sealed class AppleConnection : IDisposable
    {
        private readonly HttpClient client;
        private readonly VapidAuthentication vapid;
        private readonly X509Certificate2Collection roots = [];
        public PushServiceClient Push { get; }

        public AppleConnection(NotificationRuntime runtime, IConfiguration config)
        {
            // Use public trust roots on this connection alone. Database TLS keeps its project CA.
            roots.ImportFromPemFile("/etc/ssl/certs/ca-certificates.crt");
            var trustedGateway = IPAddress.Parse(config["Deployment:TrustedProxy"]!);
            var handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseProxy = false,
                ConnectTimeout = TimeSpan.FromSeconds(12),
                PooledConnectionLifetime = TimeSpan.FromMinutes(2),
                SslOptions = new()
                {
                    CertificateChainPolicy = new()
                    {
                        TrustMode = X509ChainTrustMode.CustomRootTrust,
                        RevocationMode = X509RevocationMode.Online,
                        UrlRetrievalTimeout = TimeSpan.FromSeconds(5)
                    }
                },
                ConnectCallback = async (context, ct) =>
                {
                    // The TCP relay only routes to Apple. HTTP and TLS (including SNI) use the Apple origin.
                    if (context.DnsEndPoint.Host != Host || context.DnsEndPoint.Port != 443)
                        throw new HttpRequestException("Unexpected Apple Push origin.");
                    var socket = new Socket(trustedGateway.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                    try
                    {
                        await socket.ConnectAsync(trustedGateway, 8444, ct);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch
                    {
                        socket.Dispose();
                        throw;
                    }
                }
            };
            handler.SslOptions.CertificateChainPolicy.CustomTrustStore.AddRange(roots);
            var keys = runtime.ReadVapidKeys();
            vapid = new(keys.PublicKey, keys.PrivateKey) { Subject = config["Deployment:PublicOrigin"]! };
            client = new(handler) { Timeout = TimeSpan.FromSeconds(20) };
            Push = new(client) { AutoRetryAfter = false, MaxRetriesAfter = 0, DefaultAuthentication = vapid };
        }

        public void Dispose()
        {
            client.Dispose();
            vapid.Dispose();
            foreach (var root in roots) root.Dispose();
        }
    }
}
