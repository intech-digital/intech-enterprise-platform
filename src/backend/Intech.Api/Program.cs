using Intech.Notifications;
using Intech.Procurement.Persistence;
using Intech.Api.Procurement;
using Intech.Api.Notifications;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Intech.BuildingBlocks;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Amazon.S3;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Intech.Api.Core;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Infrastructure;
using Intech.Sales.Application;
using Intech.Sales.Domain;
using Intech.Api.Sales;
using Intech.Sales.Automation;
using Microsoft.AspNetCore.HttpOverrides;

if (args.SequenceEqual(new[] { "--container-health" }))
{
    try
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        using var request = new HttpRequestMessage(HttpMethod.Get, "http://127.0.0.1:8080/health/live");
        request.Headers.Host = Environment.GetEnvironmentVariable("INTECH_HEALTH_HOST") ?? "127.0.0.1";
        Environment.ExitCode = (await client.SendAsync(request)).IsSuccessStatusCode ? 0 : 1;
    }
    catch { Environment.ExitCode = 1; }
    return;
}
var builder = WebApplication.CreateBuilder(args);
PackagingSafety.Load(builder.Configuration, builder.Environment.EnvironmentName);
PackagingSafety.AddProtection(builder.Services, builder.Configuration, builder.Environment.EnvironmentName);
if (builder.Environment.EnvironmentName is "Staging" or "Production")
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.ForwardLimit = 1;
        o.KnownProxies.Clear(); o.KnownIPNetworks.Clear();
        o.KnownProxies.Add(System.Net.IPAddress.Parse(builder.Configuration["Deployment:TrustedProxy"]!));
    });
// No legacy env files, cloud credentials, developer exception page or remote telemetry exporter.
if (builder.Environment.IsDevelopment()) builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true).AddEnvironmentVariables();
builder.Logging.ClearProviders();
builder.Logging.AddProvider(new SafeLogProvider());
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    context.ProblemDetails.Extensions["correlationId"] = context.HttpContext.TraceIdentifier;
});
builder.Services.AddExceptionHandler<SafeExceptionHandler>();
builder.AddCoreSecurity();
builder.Services.AddOpenApi();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow);
builder.Services.AddOpenTelemetry().ConfigureResource(r => r.AddService("Intech.Api", serviceVersion: "0.1.0"))
    .WithTracing(t => t.AddAspNetCoreInstrumentation());
// Resolve configuration through DI after the host has applied all providers (including Test host overrides).
builder.Services.AddDbContext<FoundationDbContext>((sp, o) => o.UseNpgsql(sp.GetRequiredService<IConfiguration>().GetConnectionString("Postgres")));
builder.Services.AddDbContext<SalesDbContext>((sp, o) => o.UseNpgsql(sp.GetRequiredService<IConfiguration>().GetConnectionString("Postgres"), n => n.MigrationsHistoryTable("__SalesMigrationsHistory", "sales")));
builder.Services.AddDbContext<NotificationDbContext>((sp,o)=>o.UseNpgsql(sp.GetRequiredService<IConfiguration>().GetConnectionString("Postgres"),n=>n.MigrationsHistoryTable("__NotificationMigrationsHistory","notifications")));
builder.Services.AddDbContext<ProcurementDbContext>((sp, options) =>
    ProcurementDbContext.Configure(options, sp.GetRequiredService<IConfiguration>().GetConnectionString("Postgres")));
builder.Services.AddScoped<ProcurementAccess>();
builder.Services.AddScoped<ProcurementApprovalAccess>();
builder.Services.AddScoped<ProcurementResources>();
builder.Services.AddScoped<ProcurementCommands>();
builder.Services.AddNotifications(builder.Environment.EnvironmentName);
builder.Services.AddScoped<SalesNotificationSource>();
builder.Services.AddScoped<ProcurementNotificationSource>();
builder.Services.AddScoped<INotificationSource>(sp => new PlatformNotificationSource(sp.GetRequiredService<SalesNotificationSource>(),
    sp.GetRequiredService<IConfiguration>().GetValue<bool>("Procurement:NotificationsEnabled") ? sp.GetRequiredService<ProcurementNotificationSource>() : null));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<SalesService>();
builder.Services.AddScoped<ISalesService>(sp => sp.GetRequiredService<SalesService>());
builder.Services.AddScoped<SalesReports>();
builder.Services.AddScoped<OpportunityDrafts>();
builder.Services.AddScoped<SalesFormDrafts>();
builder.Services.AddSalesAutomation(builder.Environment.EnvironmentName);
builder.Services.AddSingleton<ISalesAssistantProvider, DisabledSalesAssistant>();
builder.Services.AddScoped<SalesAssistant>();
builder.Services.AddSingleton<ICacheConnection>(sp =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    return new RedisConnection(config["Redis:Host"]!, config.GetValue<int>("Redis:Port"), config.GetValue<bool>("Redis:Tls"), config["Redis:Password"], config["Redis:User"]);
});
builder.Services.AddSingleton<IAmazonS3>(sp =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    if (!config.GetValue<bool>("Storage:Enabled")) throw new InvalidOperationException("Storage is disabled.");
    return new AmazonS3Client(new Amazon.Runtime.BasicAWSCredentials(config["Storage:AccessKey"], config["Storage:SecretKey"]),
        new AmazonS3Config { ServiceURL = config["Storage:Endpoint"], ForcePathStyle = true, AuthenticationRegion = "us-east-1" });
});
builder.Services.AddSingleton<IObjectStorage>(sp => new S3ObjectStorage(sp.GetRequiredService<IAmazonS3>(), sp.GetRequiredService<IConfiguration>()["Storage:Bucket"] ?? "intech-local"));
builder.Services.AddHealthChecks().AddCheck("self", () => HealthCheckResult.Healthy());
builder.Services.AddErpModules();
var app = builder.Build();
ReportingRuntime.Validate(app.Configuration,app.Environment.EnvironmentName);
var notificationRuntime = app.Services.GetRequiredService<NotificationRuntime>();
notificationRuntime.Validate();
notificationRuntime.ConfigureAppleCertificateProxy();
LocalSafety.Validate(app.Configuration, app.Environment.EnvironmentName);
if (app.Environment.EnvironmentName is "Staging" or "Production")
{
    app.UseForwardedHeaders();
    app.Use(async (context, next) => { if (!context.Request.IsHttps && !context.Request.Path.StartsWithSegments("/health")) { context.Response.StatusCode = 400; return; } await next(context); });
}
app.Use(async (context, next) =>
{
    var supplied = context.Request.Headers["X-Correlation-ID"].ToString();
    context.TraceIdentifier = Regex.IsMatch(supplied, "^[a-zA-Z0-9-]{1,64}$") ? supplied : Guid.NewGuid().ToString("N");
    context.Response.Headers["X-Correlation-ID"] = context.TraceIdentifier;
    context.Response.Headers.CacheControl = "no-store";
    context.Response.Headers.XContentTypeOptions = "nosniff";
    await next(context);
    app.Logger.LogInformation(new EventId(200), "{Code} {CorrelationId} {StatusCode}", "http_completed", context.TraceIdentifier, context.Response.StatusCode);
});
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCoreSecurity();
var procurementConnection = app.Configuration.GetConnectionString("Postgres");
var procurementTarget = ProcurementSyntheticHost.IsSyntheticTarget(procurementConnection);
var procurementEnabled = app.Configuration.GetValue<bool>("Procurement:AccessEnabled");
var procurementTest = app.Environment.IsEnvironment("Test") && procurementTarget;
var procurementDemo = procurementEnabled && app.Environment.IsEnvironment("Demo") &&
    await ProcurementSyntheticTarget.HasDemoReceipt(procurementConnection);
var procurementUat = procurementEnabled && ProcurementUatTarget.Matches(app.Configuration, app.Environment.EnvironmentName);
if (procurementUat)
    await ProcurementSyntheticHost.VerifyUatSchema(procurementConnection, app.Configuration["Deployment:Instance"],
        app.Configuration.GetValue<bool>("Procurement:IntegratedStaging"));
if (app.Configuration.GetValue<bool>("Procurement:NotificationsEnabled") && (!procurementEnabled || !procurementTest && !procurementDemo))
    throw new InvalidOperationException("Procurement notifications require a verified synthetic Test or Demo target.");
if (procurementEnabled && !procurementTest && !procurementDemo && !procurementUat)
    throw new InvalidOperationException("Procurement access requires a verified target with the applicable deployment profile.");
var enforceProcurementIsolation = procurementTarget || procurementDemo || procurementUat;
app.UseSalesIdentity(enforceProcurementIsolation);
if (enforceProcurementIsolation)
    app.UseProcurementIsolation();
if (procurementEnabled)
    app.MapProcurement();
app.MapOpenApi();
app.MapGet("/health/live", async (HealthCheckService health, CancellationToken ct) =>
{
    var result = await health.CheckHealthAsync(ct);
    return Results.Ok(new { status = result.Status.ToString(), version = "0.1.0" });
});
app.MapGet("/health/ready", async (IServiceProvider services, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Postgres"))) return Results.Json(new { status = "Unhealthy", postgres = "NotConfigured", redis = "Disabled" }, statusCode: 503);
    try
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FoundationDbContext>();
        var ok = await db.Database.CanConnectAsync(ct);
        var redis = app.Configuration.GetValue<bool>("Redis:Enabled") ? services.GetRequiredService<ICacheConnection>() : null;
        if (redis is not null) await redis.PingAsync(ct);
        return Results.Json(new { status = ok ? "Healthy" : "Unhealthy", postgres = ok ? "Connected" : "Unavailable", redis = redis is null ? "Disabled" : "Connected" }, statusCode: ok ? 200 : 503);
    }
    catch { return Results.Json(new { status = "Unhealthy", postgres = "DependencyUnavailable", redis = "DependencyUnavailable" }, statusCode: 503); }
});
app.MapCoreAuth(enforceProcurementIsolation, procurementEnabled);
app.MapCoreAdmin(enforceProcurementIsolation, procurementEnabled);
app.MapCoreStorage();
app.MapSales();
app.MapSalesFiles();
app.MapOpportunityAttachments();
app.MapSalesWorkspace();
app.MapSalesTransfer();
app.MapSalesActions();
app.MapSalesSnapshot();
app.MapSalesDrafts();
app.MapSalesReporting();
app.MapNotifications();
var legacyTestData = procurementUat && app.Configuration.GetValue<bool>("Procurement:IntegratedStaging");
app.MapGet("/api/environment", () => Results.Ok(new
{
    profile = app.Environment.EnvironmentName switch
    {
        "Demo" => "Demo", "Test" => "Test", "Staging" => "Staging", "Production" => "Production", "Packaging" => "Packaging", _ => "Local"
    },
    legacyTestData
}));
if (args.Contains("--core-test-host")) await CoreTestHost.Prepare(app, args[Array.IndexOf(args, "--core-test-host") + 1]);
// Explicit CLI operations only; no automatic migrations and no HTTP bootstrap route.
if (args.Contains("--core-migrate") || args.Contains("--core-bootstrap"))
{
    try
    {
        using var scope = app.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<FoundationDbContext>();
        var connection = new Npgsql.NpgsqlConnectionStringBuilder(app.Configuration.GetConnectionString("Postgres"));
        if (connection.Database != "intech_foundation" || connection.Port != 55432 || !LocalSafety.IsLoopback(connection.Host)) throw new InvalidOperationException();
        if (args.Contains("--core-migrate")) { await db.Database.MigrateAsync(); await scope.ServiceProvider.GetRequiredService<SalesDbContext>().Database.MigrateAsync(); await scope.ServiceProvider.GetRequiredService<NotificationDbContext>().Database.MigrateAsync(); Console.WriteLine("Verified Local Core, Sales and Notifications migrations applied."); }
        else
        {
            var index = Array.IndexOf(args, "--core-bootstrap");
            using var json = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(args[index + 1]));
            await CoreBootstrap.CreateAsync(db, json.RootElement.GetProperty("username").GetString()!, json.RootElement.GetProperty("password").GetString()!, app.Environment.EnvironmentName);
            Console.WriteLine("Local bootstrap completed; initial password change required.");
        }
    }
    catch { Console.Error.WriteLine("Local Core command refused or failed; no credentials displayed."); Environment.ExitCode = 1; }
    return;
}
app.Run();

public partial class Program;
public sealed class SafeExceptionHandler(ILogger<SafeExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        var status = exception switch { NotificationFault n => n.Status, SalesFault f => f.Status, CoreFault f => f.Status, DbUpdateConcurrencyException => 412, DbUpdateException { InnerException: Npgsql.PostgresException { SqlState: "23505" } } => 409, DbUpdateException { InnerException: Npgsql.PostgresException { SqlState: "23503" or "23514" or "22003" } } => 400, _ => 500 };
        if (status == 403) await CoreAuthEndpoints.RecordDenial(context);
        if (status == 500) logger.LogError(new EventId(500), "{Code} {CorrelationId}", "unhandled_error", context.TraceIdentifier);
        else logger.LogWarning(new EventId(status), "{Code} {CorrelationId} {StatusCode}", "core_request_rejected", context.TraceIdentifier, status);
        await Results.Problem(statusCode: status, title: exception is NotificationFault notification ? notification.Message : exception is SalesFault sales ? sales.Message : exception is CoreFault safe ? safe.Message : status == 500 ? "Lỗi máy chủ" : "Bản ghi trùng, thay đổi đồng thời hoặc quan hệ không hợp lệ", extensions: new Dictionary<string, object?>
        { ["code"] = exception is NotificationFault notificationError ? notificationError.Code : exception is SalesFault fault ? fault.Code : status == 500 ? "server_error" : "core_request_rejected", ["correlationId"] = context.TraceIdentifier }).ExecuteAsync(context);
        return true;
    }
}
