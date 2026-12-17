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
    public bool Synthetic
    {
        get{if(environment=="Packaging")return PackagingSafety.IsSynthetic(config,environment);if(environment=="Staging")return DeploymentSafety.IsSynthetic(config,environment);try{var c=new NpgsqlConnectionStringBuilder(config.GetConnectionString("Postgres"));return environment is "Demo" or "Test"&&LocalSafety.IsLoopback(c.Host)&&System.Text.RegularExpressions.Regex.IsMatch(c.Database??"","^intech_(demo|test)_[a-f0-9]{32}$");}catch{return false;}}
    }
    public void Validate()
    {
        if(Mode is not("Disabled" or "SyntheticFake"))throw new InvalidOperationException("External push is not authorized in this phase");
        if((WorkerEnabled||Mode!="Disabled")&&!Synthetic)throw new InvalidOperationException("Notification execution requires owned synthetic Test/Demo");
        if(config["Notifications:FakeOutcome"] is not(null or "Accepted" or "Expired" or "Retryable" or "Failed" or "Ambiguous"))throw new InvalidOperationException("Unknown synthetic push outcome");
    }
    public object PublicStatus()=>new{transport=Mode,workerEnabled=WorkerEnabled,synthetic=Synthetic,externalPushAuthorized=false,physicalDeviceVerified=false};
    public string? PublicKey()
    {
        var file=config["Notifications:VapidKeyFile"];if(string.IsNullOrEmpty(file))return null;
        try{using var json=JsonDocument.Parse(File.ReadAllBytes(file));var value=json.RootElement.GetProperty("publicKey").GetString()!;NotificationRules.Demand(NotificationRules.Decode(value).Length==65,500);return value;}catch{throw new InvalidOperationException("VAPID key configuration unavailable");}
    }
    public IDataProtectionProvider Protection()
    {
        // Dedicated key ring: never change the existing Core cookie application's protection purposes.
        var c=new NpgsqlConnectionStringBuilder(config.GetConnectionString("Postgres"));
        if(!Synthetic)return new EphemeralDataProtectionProvider();
        var directory=config["Notifications:KeyRingPath"]??Path.Combine(Path.GetTempPath(),"intech-notification-keys-"+c.Database);
        Directory.CreateDirectory(directory);if(!OperatingSystem.IsWindows())File.SetUnixFileMode(directory,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);
        return DataProtectionProvider.Create(new DirectoryInfo(directory),b=>{b.SetApplicationName("Intech.Notifications.v1");if(environment=="Staging")DeploymentSafety.Protect(b,config);else if(OperatingSystem.IsWindows())b.ProtectKeysWithDpapi();});
    }
}
public static class NotificationRegistration
{
    public static IServiceCollection AddNotifications(this IServiceCollection services,string environment)
    {
        services.AddSingleton(sp=>new NotificationRuntime(sp.GetRequiredService<IConfiguration>(),environment));
        services.AddSingleton<NotificationSecrets>();services.AddSingleton<INotificationPushTransport,SyntheticPushTransport>();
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
