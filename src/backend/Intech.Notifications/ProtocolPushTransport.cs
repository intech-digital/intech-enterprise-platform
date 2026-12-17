using System.Net;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;

namespace Intech.Notifications;

// Standards implementation exercised only through a dedicated loopback protocol sink in this phase.
// This adapter is deliberately not registered as an external-network transport in API/Worker DI.
public sealed class ProtocolPushTransport:INotificationPushTransport,IDisposable
{
    private readonly HttpClient client;
    private readonly PushServiceClient push;
    private readonly VapidAuthentication vapid;
    private readonly TimeProvider clock;
    public string Mode=>"IsolatedProtocol";
    public ProtocolPushTransport(NotificationRuntime runtime,int ownedSinkPort,string publicKey,string privateKey,TimeProvider clock)
    {
        NotificationRules.Demand(runtime.Synthetic&&ownedSinkPort is >=1024 and <=65535,403,"protocol_sink","Cần sink loopback synthetic riêng");
        this.clock=clock;client=new HttpClient(new LoopbackOnlyHandler(ownedSinkPort)){Timeout=TimeSpan.FromSeconds(10)};
        vapid=new(publicKey,privateKey){Subject="mailto:notifications@example.invalid"};push=new(client){AutoRetryAfter=false,MaxRetriesAfter=0,DefaultAuthentication=vapid,DefaultTimeToLive=300};
    }
    public async Task<PushOutcome> Send(PushEnvelope envelope,CancellationToken ct)
    {
        var uri=PushEndpointPolicy.Validate(envelope.Subscription.Endpoint,true);NotificationRules.Demand(uri.Host=="push.example.invalid",400,"protocol_sink","Sink chỉ nhận endpoint synthetic");
        NotificationRules.SubscriptionKeys(envelope.Subscription.P256dh,envelope.Subscription.Auth);
        var subscription=new PushSubscription{Endpoint=envelope.Subscription.Endpoint};subscription.SetKey(PushEncryptionKeyName.P256DH,envelope.Subscription.P256dh);subscription.SetKey(PushEncryptionKeyName.Auth,envelope.Subscription.Auth);
        try{await push.RequestPushMessageDeliveryAsync(subscription,new PushMessage(NotificationRules.Payload(envelope.InboxId)){TimeToLive=300},ct);return new("Accepted");}
        catch(PushServiceClientException e){
            if(e.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound)return new("Expired","push_subscription_expired");
            if((int)e.StatusCode==429||(int)e.StatusCode>=500){var retry=e.Headers?.RetryAfter;var wait=retry?.Delta??(retry?.Date is {} date?date-clock.GetUtcNow():null);return new("Retryable","push_provider_temporary",wait>TimeSpan.Zero?wait:null);}
            return new("Failed","push_provider_rejected");
        }catch(Exception e)when(e is HttpRequestException or OperationCanceledException or IOException){return new("Ambiguous","push_protocol_outcome_unknown");}
    }
    public void Dispose(){vapid.Dispose();client.Dispose();}
    private sealed class LoopbackOnlyHandler(int port):DelegatingHandler(new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false})
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)
        {
            // No DNS, configurable host, redirects or arbitrary destination. Signature was built for the logical endpoint.
            var logical=request.RequestUri??throw new InvalidOperationException();if(logical.Scheme!="https"||logical.Host!="push.example.invalid"||logical.Port!=443)throw new InvalidOperationException("Unapproved protocol destination");
            request.RequestUri=new Uri("http://127.0.0.1:"+port+"/push-sink");request.Headers.Host="push.example.invalid";return base.SendAsync(request,cancellationToken);
        }
    }
}
