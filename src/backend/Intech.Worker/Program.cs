using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Backup;
using Intech.BuildingBlocks.Core;
using Intech.Notifications;
using Intech.Procurement;
using Intech.Procurement.Persistence;
using Intech.Sales.Application;
using Intech.Sales.Infrastructure;
using Intech.Sales.Automation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

if(args.SequenceEqual(new[]{"--container-health"}))
{
    var heartbeat=Environment.GetEnvironmentVariable("INTECH_HEARTBEAT_PATH");
    Environment.ExitCode=heartbeat is not null&&File.Exists(heartbeat)&&DateTime.UtcNow-File.GetLastWriteTimeUtc(heartbeat)<TimeSpan.FromSeconds(30)?0:1;
    return;
}
var builder=Host.CreateApplicationBuilder(args);
PackagingSafety.Load(builder.Configuration,builder.Environment.EnvironmentName);
PackagingSafety.AddProtection(builder.Services,builder.Configuration,builder.Environment.EnvironmentName);
if(builder.Environment.IsDevelopment())builder.Configuration.AddJsonFile("appsettings.Local.json",optional:true).AddEnvironmentVariables();
LocalSafety.Validate(builder.Configuration,builder.Environment.EnvironmentName);
ReportingRuntime.Validate(builder.Configuration,builder.Environment.EnvironmentName);
new NotificationRuntime(builder.Configuration,builder.Environment.EnvironmentName).Validate();
builder.Logging.ClearProviders();builder.Logging.AddProvider(new SafeLogProvider());
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDbContext<FoundationDbContext>(o=>o.UseNpgsql(builder.Configuration.GetConnectionString("Postgres")));
builder.Services.AddDbContext<SalesDbContext>(o=>o.UseNpgsql(builder.Configuration.GetConnectionString("Postgres"),n=>n.MigrationsHistoryTable("__SalesMigrationsHistory","sales")));
builder.Services.AddDbContext<NotificationDbContext>(o=>o.UseNpgsql(builder.Configuration.GetConnectionString("Postgres"),n=>n.MigrationsHistoryTable("__NotificationMigrationsHistory","notifications")));
builder.Services.AddScoped<SalesService>();builder.Services.AddScoped<SalesReports>();builder.Services.AddSalesAutomation(builder.Environment.EnvironmentName);
builder.Services.AddNotifications(builder.Environment.EnvironmentName);
builder.Services.AddScoped<SalesNotificationSource>();
var procurementNotices = builder.Configuration.GetValue<bool>("Procurement:NotificationsEnabled");
if (procurementNotices)
{
    var connection = builder.Configuration.GetConnectionString("Postgres");
    var syntheticTest = builder.Environment.IsEnvironment("Test") && ProcurementSyntheticTarget.Matches(connection);
    var syntheticDemo = builder.Environment.IsEnvironment("Demo") && await ProcurementSyntheticTarget.HasDemoReceipt(connection);
    if (!syntheticTest && !syntheticDemo)
        throw new InvalidOperationException("Procurement notifications require a verified synthetic Test or Demo target.");
    builder.Services.AddDbContext<ProcurementDbContext>(options =>
        ProcurementDbContext.Configure(options, connection));
    builder.Services.AddScoped<ProcurementAccess>();
    builder.Services.AddScoped<ProcurementNotificationSource>();
}
builder.Services.AddScoped<INotificationSource>(sp => new PlatformNotificationSource(sp.GetRequiredService<SalesNotificationSource>(),
    procurementNotices ? sp.GetRequiredService<ProcurementNotificationSource>() : null));
builder.Services.AddObjectStorage();
builder.Services.AddBackups(builder.Environment.EnvironmentName);
if (args.Contains("--backup-now") || args.Contains("--backup-restore"))
{
    using var host = builder.Build();
    Environment.ExitCode = await BackupCommand.Run(host.Services, args);
    return;
}
builder.Services.AddHostedService<PlatformWorker>();
builder.Services.AddHostedService<BackupWorker>();
using var cancellation=new CancellationTokenSource();if(args.Contains("--smoke"))cancellation.CancelAfter(TimeSpan.FromSeconds(1));
await builder.Build().RunAsync(cancellation.Token);

public sealed class PlatformWorker(ILogger<PlatformWorker> logger,IServiceScopeFactory scopes,IConfiguration config,TimeProvider clock):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (config["Deployment:AccessMode"] == "ProductionLoopback")
        {
            await using var scope = scopes.CreateAsyncScope();
            if (!await scope.ServiceProvider.GetRequiredService<FoundationDbContext>().Database.CanConnectAsync(stoppingToken))
                throw new InvalidOperationException("Production worker cannot connect to its database.");
        }
        logger.LogInformation(new EventId(100),"{Code}","worker_started_v0.1.0");
        var reporting=config.GetValue<bool>("Reporting:WorkerEnabled");var notifications=config.GetValue<bool>("Notifications:WorkerEnabled");
        try{
            do{
                var heartbeat=Environment.GetEnvironmentVariable("INTECH_HEARTBEAT_PATH");
                if(heartbeat=="/tmp/intech-worker-heartbeat")await File.WriteAllTextAsync(heartbeat,"alive",stoppingToken);
                if(reporting)try{
                    await using var scope=scopes.CreateAsyncScope();var s=scope.ServiceProvider.GetRequiredService<ReportCoordinator>();
                    await s.EvaluateSchedules(stoppingToken);await s.RefreshConfiguredAlerts(stoppingToken);
                    for(var i=0;i<4&&!stoppingToken.IsCancellationRequested;i++)if(!await s.GenerateOne(stoppingToken))break;
                    for(var i=0;i<20&&!stoppingToken.IsCancellationRequested;i++)if(!await s.DispatchOne(stoppingToken))break;
                }catch(OperationCanceledException)when(stoppingToken.IsCancellationRequested){break;}catch{logger.LogWarning(new EventId(505),"{Code}","report_worker_cycle_failed");}
                if(notifications)try{
                    await using var scope=scopes.CreateAsyncScope();var s=scope.ServiceProvider.GetRequiredService<NotificationCoordinator>();
                    await s.ScanDue(ct:stoppingToken);
                    for(var i=0;i<4&&!stoppingToken.IsCancellationRequested;i++)if(!await s.ProcessEvent(stoppingToken))break;
                    for(var i=0;i<20&&!stoppingToken.IsCancellationRequested;i++)if(!await s.Dispatch(stoppingToken))break;
                }catch(OperationCanceledException)when(stoppingToken.IsCancellationRequested){break;}catch{logger.LogWarning(new EventId(606),"{Code}","notification_worker_cycle_failed");}
                if(Environment.GetCommandLineArgs().Contains("--once"))break;
                await Task.Delay(TimeSpan.FromSeconds(5),clock,stoppingToken);
            }while(!stoppingToken.IsCancellationRequested);
        }catch(OperationCanceledException)when(stoppingToken.IsCancellationRequested){}
        logger.LogInformation(new EventId(101),"{Code}","worker_stopped");
    }
}
