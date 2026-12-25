using System.Net;
using System.Text.Json;
using Intech.BuildingBlocks;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Intech.Notifications;

public sealed class NotificationRuntime(IConfiguration config,string environment)
{
    public string EnvironmentName=>environment;
    public string Mode=>config["Notifications:Transport"]??"Disabled";
    public bool WorkerEnabled=>config.GetValue<bool>("Notifications:WorkerEnabled");
    public Guid? ApplePilotUserId=>Guid.TryParse(config["Notifications:ApplePilotUserId"],out var id)&&id!=Guid.Empty?id:null;
    public bool Synthetic
    {
        get
        {
            if (environment == "Packaging") return PackagingSafety.IsSynthetic(config,environment);
            if (environment == "Staging") return DeploymentSafety.IsSynthetic(config,environment);
            var connectionString = config.GetConnectionString("Postgres");
            if (environment == "Test" && config.GetValue<bool>("Procurement:NotificationsEnabled") && ProcurementSyntheticTarget.Matches(connectionString))
                return true;
            try
            {
                var c = new NpgsqlConnectionStringBuilder(connectionString);
                return environment is "Demo" or "Test" && LocalSafety.IsLoopback(c.Host)
                    && System.Text.RegularExpressions.Regex.IsMatch(c.Database ?? "", "^intech_(demo|test)_[a-f0-9]{32}$");
            }
            catch { return false; }
        }
    }
    public void Validate()
    {
        if(Mode is not("Disabled" or "SyntheticFake"))throw new InvalidOperationException("External push is not authorized in this phase");
        if((WorkerEnabled||Mode!="Disabled")&&!Synthetic)throw new InvalidOperationException("Notification execution requires owned synthetic Test/Demo");
        if(config["Notifications:FakeOutcome"] is not(null or "Accepted" or "Expired" or "Retryable" or "Failed" or "Ambiguous"))throw new InvalidOperationException("Unknown synthetic push outcome");
        if(config["Notifications:ApplePilotUserId"] is null)return;
        if(!ApplePilotUserId.HasValue||!DeploymentSafety.IsProductionLoopback(config,environment)||Mode!="Disabled"||WorkerEnabled
            ||config["Notifications:VapidKeyFile"]!="/run/secrets/push-keys.json")
            throw new InvalidOperationException("Apple Push pilot configuration is invalid");
        DeploymentSafety.Validate(config,environment);
        _=ReadVapidKeys();
    }
    public object PublicStatus(bool pilot=false)=>new{transport=Mode,workerEnabled=WorkerEnabled,synthetic=Synthetic,externalPushAuthorized=pilot,physicalDeviceVerified=false};
    public void ConfigureAppleCertificateProxy()
    {
        if(!ApplePilotUserId.HasValue)return;
        var gateway=IPAddress.Parse(config["Deployment:TrustedProxy"]!);
        HttpClient.DefaultProxy=new AppleCertificateProxy(new UriBuilder("http",gateway.ToString(),8445).Uri,HttpClient.DefaultProxy);
    }
    public string? PublicKey()
    {
        var file=config["Notifications:VapidKeyFile"];if(string.IsNullOrEmpty(file))return null;
        try{using var json=JsonDocument.Parse(File.ReadAllBytes(file));var value=json.RootElement.GetProperty("publicKey").GetString()!;NotificationRules.Demand(NotificationRules.Decode(value).Length==65,500);return value;}catch{throw new InvalidOperationException("VAPID key configuration unavailable");}
    }
    internal (string PublicKey,string PrivateKey) ReadVapidKeys()
    {
        try
        {
            using var json=JsonDocument.Parse(File.ReadAllBytes(config["Notifications:VapidKeyFile"]!));
            var publicKey=json.RootElement.GetProperty("publicKey").GetString()!;
            var privateKey=json.RootElement.GetProperty("privateKey").GetString()!;
            NotificationRules.Demand(NotificationRules.Decode(publicKey) is {Length:65} point&&point[0]==4
                &&NotificationRules.Decode(privateKey).Length==32);
            return (publicKey,privateKey);
        }
        catch{throw new InvalidOperationException("VAPID key configuration unavailable");}
    }
    public IDataProtectionProvider Protection()
    {
        // Dedicated key ring: never change the existing Core cookie application's protection purposes.
        var c=new NpgsqlConnectionStringBuilder(config.GetConnectionString("Postgres"));
        if(!Synthetic&&!ApplePilotUserId.HasValue)return new EphemeralDataProtectionProvider();
        var directory=config["Notifications:KeyRingPath"]??Path.Combine(Path.GetTempPath(),"intech-notification-keys-"+c.Database);
        Directory.CreateDirectory(directory);if(!OperatingSystem.IsWindows())File.SetUnixFileMode(directory,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);
        return DataProtectionProvider.Create(new DirectoryInfo(directory),b=>{b.SetApplicationName("Intech.Notifications.v1");if(environment is "Staging" or "Production")DeploymentSafety.Protect(b,config);else if(OperatingSystem.IsWindows())b.ProtectKeysWithDpapi();});
    }

    private sealed class AppleCertificateProxy(Uri gateway,IWebProxy fallback):IWebProxy
    {
        public ICredentials? Credentials { get=>fallback.Credentials; set=>fallback.Credentials=value; }
        public bool IsBypassed(Uri host)=>!Allowed(host)&&fallback.IsBypassed(host);
        public Uri? GetProxy(Uri destination)=>Allowed(destination)?gateway:fallback.GetProxy(destination);
        private static bool Allowed(Uri uri)=>uri.AbsoluteUri is
            "http://crl.apple.com/apsecca11g1.crl" or "http://crl.comodoca.com/COMODOECCCertificationAuthority.crl";
    }
}
public static class NotificationRegistration
{
    public static IServiceCollection AddNotifications(this IServiceCollection services,string environment)
    {
        services.AddSingleton(sp=>new NotificationRuntime(sp.GetRequiredService<IConfiguration>(),environment));
        services.AddSingleton<NotificationSecrets>();services.AddSingleton<INotificationPushTransport,SyntheticPushTransport>();
        services.AddSingleton<ApplePilotPushTransport>();
        services.AddScoped<ApplePilotPush>();
        services.AddScoped<NotificationDevices>();services.AddScoped<NotificationInboxService>();services.AddScoped<NotificationCoordinator>();return services;
    }
}
public sealed class NotificationSecrets(NotificationRuntime runtime)
{
    private readonly Lazy<IDataProtector> protector=new(()=>runtime.Protection().CreateProtector("subscription-secrets-v1"));
    public string Protect(SubscriptionSecret value)=>protector.Value.Protect(JsonSerializer.Serialize(value));
    public SubscriptionSecret Unprotect(string value)=>JsonSerializer.Deserialize<SubscriptionSecret>(protector.Value.Unprotect(value))!;
}
public sealed class SyntheticPushTransport(NotificationRuntime runtime,IConfiguration config):INotificationPushTransport
{
    public string Mode=>runtime.Mode;
    public Task<PushOutcome> Send(PushEnvelope envelope,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();runtime.Validate();if(Mode=="Disabled")return Task.FromResult(new PushOutcome("Failed","push_disabled"));
        PushEndpointPolicy.Validate(envelope.Subscription.Endpoint,runtime.Synthetic);
        var outcome=config["Notifications:FakeOutcome"]??"Accepted";
        return Task.FromResult(new PushOutcome(outcome,outcome=="Accepted"?null:"synthetic_push_"+outcome.ToLowerInvariant(),outcome=="Retryable"?TimeSpan.FromSeconds(60):null));
    }
}
