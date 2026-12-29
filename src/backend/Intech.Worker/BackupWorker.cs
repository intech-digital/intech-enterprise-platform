using Amazon.S3.Model;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Backup;
using Intech.BuildingBlocks.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// Separate from PlatformWorker so a long backup never delays reports or notifications.
public sealed class BackupWorker(BackupRunner runner, TimeProvider clock, ILogger<BackupWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
            try
            {
                while (await runner.Cycle(stoppingToken)) { }
                if (Environment.GetCommandLineArgs().Contains("--once")) return;
                await Task.Delay(TimeSpan.FromSeconds(5), clock, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception)
            {
                logger.LogWarning(new EventId(702), "{Code}", "backup_worker_cycle_failed");
                try { await Task.Delay(TimeSpan.FromSeconds(30), clock, stoppingToken); } catch (OperationCanceledException) { return; }
            }
    }
}

// Operator commands for release and recovery. Output carries codes and counts only.
public static class BackupCommand
{
    public static async Task<int> Run(IServiceProvider services, string[] args)
    {
        try
        {
            if (services.GetRequiredService<BackupSettings>().Problem() is { } problem) throw new BackupFault(problem);
            using var limit = new CancellationTokenSource(services.GetRequiredService<BackupSettings>().Timeout);
            return args.Contains("--backup-now") ? await Now(services, limit.Token)
                : await Restore(services, args[Array.IndexOf(args, "--backup-restore") + 1], args[Array.IndexOf(args, "--backup-restore") + 2], limit.Token);
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("backup_command_failed: " + (error is BackupFault fault ? fault.Code : "unexpected"));
            return 1;
        }
    }

    private static async Task<int> Now(IServiceProvider services, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FoundationDbContext>();
        var now = DateTimeOffset.UtcNow;
        var job = new BackupJob { Trigger = "pre-migration", CreatedAt = now, NotBefore = now, Note = "Trước khi nâng cấp cơ sở dữ liệu" };
        db.BackupJobs.Add(job);
        await db.SaveChangesAsync(ct);
        while (true)
        {
            // A running Worker may pick the job up first; either way only its recorded outcome counts.
            await services.GetRequiredService<BackupRunner>().Cycle(ct);
            var state = await db.BackupJobs.AsNoTracking().SingleAsync(row => row.Id == job.Id, ct);
            var pending = state.PackageId is null ? null : await db.BackupJobs.AsNoTracking().Where(row => row.PackageId == state.PackageId && row.Kind == "restore-test").OrderByDescending(row => row.CreatedAt).FirstOrDefaultAsync(ct);
            if (state.Status == "failed" || pending?.Status == "failed") { Console.Error.WriteLine("backup_command_failed: " + (pending?.ErrorCode ?? state.ErrorCode)); return 1; }
            if (state.Status is "succeeded" or "warning" && pending is null or { Status: "succeeded" })
            {
                Console.WriteLine($"backup_{state.Status} package={state.PackageId:N} restore_test={(pending is null ? "off" : "passed")}");
                return state.Status == "succeeded" ? 0 : 2;
            }
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
        }
    }

    private static async Task<int> Restore(IServiceProvider services, string package, string targetFile, CancellationToken ct)
    {
        var target = new ConfigurationBuilder().AddJsonFile(Path.GetFullPath(targetFile), optional: false).Build();
        using var client = ObjectStorageServices.Client(target);
        var bucket = target["Storage:Bucket"] ?? throw new BackupFault("target_invalid");
        var connection = target.GetConnectionString("Postgres") ?? throw new BackupFault("target_invalid");
        var report = await services.GetRequiredService<BackupEngine>().RestoreInto(Path.GetFullPath(package), connection, new S3ObjectStorage(client, bucket),
            async () => (await client.ListObjectsV2Async(new ListObjectsV2Request { BucketName = bucket, MaxKeys = 1 }, ct)).KeyCount is null or 0,
            stage => { Console.WriteLine("stage=" + stage); return Task.CompletedTask; }, ct);
        Console.WriteLine($"restore_verified tables={report.TablesMatched}/{report.Tables} rows={report.Rows} files={report.ObjectsMatched}/{report.Objects} users={report.Users} active={report.ActiveUsers}");
        return 0;
    }
}
