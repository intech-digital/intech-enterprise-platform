using System.Security.Cryptography;
using System.Text.Json;
using Amazon.S3;
using Amazon.S3.Model;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Notifications;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Intech.DataMigration;

public static class PackagingCli
{
    public static async Task<int> Run(string command)
    {
        var stage = "configuration";
        string? storageHash = null; var storageObjects = 0;
        try
        {
            if (command is not ("migrate" or "seed" or "status" or "storage-smoke" or "storage-fingerprint")) throw new ArgumentException();
            if (Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") != "Packaging") throw new ArgumentException();
            var config = new ConfigurationManager(); PackagingSafety.Load(config, "Packaging"); PackagingSafety.Validate(config);
            var connectionString = config.GetConnectionString("Postgres")!;
            var target = new NpgsqlConnectionStringBuilder(connectionString);
            await using var connection = new NpgsqlConnection(connectionString); await connection.OpenAsync();
            var marker = "intech-packaging:" + config["Packaging:Instance"];
            await using (var query = new NpgsqlCommand("SELECT shobj_description(oid, 'pg_database') FROM pg_database WHERE datname = current_database()", connection))
            {
                var existing = await query.ExecuteScalarAsync() as string;
                if (existing != marker)
                {
                    if (existing is not null || command != "migrate") throw new ArgumentException();
                    await using var tables = new NpgsqlCommand("SELECT count(*) FROM information_schema.tables WHERE table_schema NOT IN ('pg_catalog','information_schema')", connection);
                    if (Convert.ToInt64(await tables.ExecuteScalarAsync()) != 0) throw new ArgumentException();
                    // Both identifiers and marker are constrained to constants + 32 lowercase hex by Validate.
                    await using var own = new NpgsqlCommand($"COMMENT ON DATABASE \"{target.Database}\" IS '{marker}'", connection); await own.ExecuteNonQueryAsync();
                }
            }
            await using var core = new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(connectionString).Options);
            await using var sales = new SalesDbContext(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(connectionString, n => n.MigrationsHistoryTable("__SalesMigrationsHistory", "sales")).Options);
            await using var notifications = new NotificationDbContext(new DbContextOptionsBuilder<NotificationDbContext>().UseNpgsql(connectionString, n => n.MigrationsHistoryTable("__NotificationMigrationsHistory", "notifications")).Options);
            if (command == "migrate") { await core.Database.MigrateAsync(); await sales.Database.MigrateAsync(); await notifications.Database.MigrateAsync(); }
            if (command == "seed")
            {
                var report = await SalesImport.ImportPackaging(await File.ReadAllBytesAsync("/app/fixtures/sales.synthetic.json"), config);
                if (!report.Valid) throw new ArgumentException();
                var accounts = JsonSerializer.Deserialize<DemoAccount[]>(await File.ReadAllBytesAsync("/run/secrets/seed.json"), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
                var users = await core.Users.ToArrayAsync();
                if (users.Length != 12 || accounts.Length != 12 || accounts.Select(a => a.Username).Distinct().Count() != 12 || users.Any(u => accounts.All(a => a.Username != u.Username))) throw new ArgumentException();
                await using var tx = await core.Database.BeginTransactionAsync(); await core.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(910101)");
                foreach (var account in accounts)
                {
                    if (!Passwords.ValidNew(account.Password)) throw new ArgumentException();
                    var user = users.Single(u => u.Username == account.Username);
                    if (!await core.Credentials.AnyAsync(c => c.UserId == user.Id)) { core.Credentials.Add(new Credential { UserId = user.Id, Hash = Passwords.Hash(user, account.Password) }); user.MustChangePassword = true; }
                }
                await core.SaveChangesAsync(); await tx.CommitAsync();
            }
            if (command == "storage-smoke")
            {
                stage = "storage_list";
                using var s3 = new AmazonS3Client(config["Storage:AccessKey"], config["Storage:SecretKey"], new AmazonS3Config { ServiceURL = config["Storage:Endpoint"], ForcePathStyle = true, AuthenticationRegion = "us-east-1" });
                var bucket = config["Storage:Bucket"]!;
                if ((await s3.ListBucketsAsync()).Buckets?.Any(b => b.BucketName == bucket) != true) { stage = "storage_bucket"; await s3.PutBucketAsync(bucket); }
                stage = "storage_put";
                var bytes = RandomNumberGenerator.GetBytes(4096); var key = "rehearsal/" + Guid.NewGuid().ToString("N");
                await s3.PutObjectAsync(new PutObjectRequest { BucketName = bucket, Key = key, InputStream = new MemoryStream(bytes) });
                stage = "storage_get";
                using var response = await s3.GetObjectAsync(bucket, key); using var content = new MemoryStream(); await response.ResponseStream.CopyToAsync(content);
                if (!SHA256.HashData(bytes).SequenceEqual(SHA256.HashData(content.ToArray()))) throw new ArgumentException();
                stage = "storage_anonymous";
                using var http = new HttpClient(); if ((await http.GetAsync(config["Storage:Endpoint"] + "/" + bucket + "/" + key)).IsSuccessStatusCode) throw new ArgumentException();
                // Retain this synthetic object to verify restart and backup recovery. No deletion default.
            }
            if (command == "storage-fingerprint")
            {
                stage = "storage_fingerprint";
                using var s3 = new AmazonS3Client(config["Storage:AccessKey"], config["Storage:SecretKey"], new AmazonS3Config { ServiceURL = config["Storage:Endpoint"], ForcePathStyle = true, AuthenticationRegion = "us-east-1" });
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); string? token = null;
                do
                {
                    var listed = await s3.ListObjectsV2Async(new ListObjectsV2Request { BucketName = config["Storage:Bucket"], ContinuationToken = token });
                    foreach (var item in (listed.S3Objects ?? []).OrderBy(o => o.Key, StringComparer.Ordinal))
                    {
                        if (++storageObjects > 10000) throw new ArgumentException();
                        using var obj = await s3.GetObjectAsync(config["Storage:Bucket"], item.Key);
                        hash.AppendData(System.Text.Encoding.UTF8.GetBytes(item.Key + "\n")); hash.AppendData(await SHA256.HashDataAsync(obj.ResponseStream));
                    }
                    token = listed.IsTruncated == true ? listed.NextContinuationToken : null;
                } while (token is not null);
                storageHash = Convert.ToHexStringLower(hash.GetHashAndReset());
            }
            Console.WriteLine(JsonSerializer.Serialize(new { status = "PASS", command, storageHash, storageObjects, coreMigrations = (await core.Database.GetAppliedMigrationsAsync()).Count(), salesMigrations = (await sales.Database.GetAppliedMigrationsAsync()).Count(), notificationMigrations = (await notifications.Database.GetAppliedMigrationsAsync()).Count(), customers = await sales.Customers.CountAsync(), opportunities = await sales.Opportunities.CountAsync(), users = await core.Users.CountAsync() }));
            return 0;
        }
        catch (AmazonS3Exception ex) { Console.Error.WriteLine($"Packaging operation failed at {stage}; S3 HTTP status {(int)ex.StatusCode}; private details suppressed."); return 2; }
        catch { Console.Error.WriteLine($"Packaging operation refused or failed at {stage}; private details suppressed."); return 2; }
    }
}
