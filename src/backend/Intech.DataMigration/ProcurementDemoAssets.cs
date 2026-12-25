using System.Net;
using System.Security.Cryptography;
using Amazon.Runtime;
using Amazon.S3;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;

namespace Intech.DataMigration;

internal sealed class ProcurementDemoAssets(AmazonS3Client client, string bucket) : IDisposable
{
    // A visible "DEMO ERP / SYNTHETIC" PNG. It contains no employee signature or legacy evidence.
    private static readonly byte[] Image = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAIQAAAAwCAYAAADQH9LEAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAANrSURBVHhe7Zi9bfMwEIa9UdZw5WyQIQwPkCIbuFDj2q28QRqn8wAqAwRI5R34QRJJ3R3vaNmgPkjO+wDMD3WiqLtHpOyVA4Cw6n68v6OhcSHA3wZCAAaEAAwIARgQAjAgBGBACMCAEIBRQIjG7ZQvN1bV2X3fiqFx17Nby76OqztUIb5yh2s8wM/xbdeQ4wkj5pGJWZ/Dxa2Y2n2y6y2P9j663/Sf+/DJUQUICdJiBKy4JLGsnwjR1KJIzn2fq6SPM2IeRsxnTa+vxIR5ZseePxMJIQtmxFDE0x6f9G6cyq27VSJTEA8vnMQ+b8CIGXE/+Wsvg+mECP11W1krhhCEqOsuNjzlfZJrt6PJVlaHiD+mbx0j5mHFQIix6Mnh/f5vpcWiRiHO/TtDd55/f6gbluywNahFz8kyZh7G/WDLGI2SnKTfiiFEIRpf8Modmr6vLVZRIXLzMKWhT74Rkx13GUwvxN1bRjMUtfJiXMUTmit67tiYecgYPx7/BDFmnGUynRAj9lwGFYI9gX0hbi7Znvw+bp83kMb0Y4a56THPwkRChO8OHvjY2SWdfPfgi5AUOjy5sUhTfuwcBO23KS3mOSgnhGxGQtPmpWFCpMVNhKDnkKa+V0RGzMMqNts6jJgnoL3H7jf9B/xdIARgQAjAgBCAASEAA0IARjkhfk/ubbNxL6+vfdue3I8/9LXv+z8u7AR33NL+i/toz99s3fF3iPo5bWNMGEdt+3YQPwa5thwjxsjzyZxvXifca3dNgsxBcs/zp5AQohCXPSkSSdRm777iKSKGFookmhczoBfe6leFSM7VMGI1Ifz9vJ0Gm8N1ad/cKSOEliABT45fHdhqwJ/cIMAyhPBxmftfCmWFEE83J2wJe3dUnxyxlPsiLEIIZXVYKmWEUPZdde8M20Tb6PbRH4zJP5J3joeEoHt+Mic7Ji2ocR0hhD7HZVJMiJaQGDvB8kWSQpOfriZ3CfGfVwgIcYO4WiSrgD8mPkn08ORLueYsBLaMm4SXxseFkEv7rIUIceb703IoIkT68cpI5F1CDE/e/IXQV4k0L/OniBAtcolPkui5SwjznUOLtftVIZSXynRF08dThaD95lY3f4oJAZ4DCAEYEAIwIARgQAjAgBCAASEAA0IABoQADAgBGIkQaGhRCAAC/wAqLXh2RvZ68wAAAABJRU5ErkJggg==");
    private static readonly string ImageDigest = Convert.ToHexStringLower(SHA256.HashData(Image));
    private readonly S3ObjectStorage storage = new(client, bucket);
    private readonly List<string> keys = [];

    internal static async Task<ProcurementDemoAssets> Open(string database, bool allowCreate)
    {
        var endpoint = Environment.GetEnvironmentVariable("Storage__Endpoint");
        var bucket = Environment.GetEnvironmentVariable("Storage__Bucket");
        var accessKey = Environment.GetEnvironmentVariable("Storage__AccessKey");
        var secretKey = Environment.GetEnvironmentVariable("Storage__SecretKey");
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != "http" || uri.Host != "127.0.0.1"
            || uri.Port < 1024 || uri.PathAndQuery != "/" || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0
            || bucket != "proc-demo-" + database["intech_demo_".Length..]
            || string.IsNullOrWhiteSpace(accessKey) || string.IsNullOrWhiteSpace(secretKey))
            throw new InvalidOperationException("Unverified private object storage for Demo.");

        var client = new AmazonS3Client(new BasicAWSCredentials(accessKey, secretKey), new AmazonS3Config
        {
            ServiceURL = endpoint, ForcePathStyle = true, AuthenticationRegion = "us-east-1"
        });
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    var listing = await client.ListBucketsAsync(new Amazon.S3.Model.ListBucketsRequest(), timeout.Token);
                    if (listing.Buckets?.Any(row => row.BucketName == bucket) != true)
                    {
                        if (!allowCreate) throw new InvalidOperationException("The persisted Demo bucket is unavailable.");
                        await client.PutBucketAsync(bucket, timeout.Token);
                    }
                    return new ProcurementDemoAssets(client, bucket);
                }
                catch (AmazonS3Exception error) when (error.StatusCode == HttpStatusCode.ServiceUnavailable && attempt < 15)
                {
                    await Task.Delay(500, timeout.Token);
                }
            }
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    internal Guid Add(FoundationDbContext core, ProcurementDbContext procurement, Project project,
        Guid id, Guid owner, Guid target, string kind, DateTimeOffset at)
    {
        var key = "procurement-demo/v1/" + id.ToString("N");
        core.Files.Add(new StoredFile
        {
            Id = id, OwnerId = owner, CompanyId = project.CompanyId, BusinessUnitId = project.BusinessUnitId,
            ResourceType = "procurement-" + kind, ObjectKey = key, Name = "DEMO-" + kind + ".png", State = "Ready",
            ContentType = "image/png", Bytes = Image.Length, Sha256 = ImageDigest, UpdatedAt = at
        });
        procurement.Add(new ProcurementDocument { Id = id, ProjectId = project.Id, TargetId = target, Kind = kind, CreatedAt = at });
        keys.Add(key);
        return id;
    }

    internal async Task Flush()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        await Parallel.ForEachAsync(keys, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = timeout.Token },
            async (key, ct) =>
            {
                using var input = new MemoryStream(Image, writable: false);
                await storage.PutAsync(key, input, "image/png", ct);
                using var verification = await client.GetObjectAsync(bucket, key, ct);
                var received = new byte[Image.Length];
                if (verification.ContentLength != received.Length)
                    throw new InvalidOperationException("Demo attachment size verification failed.");
                await verification.ResponseStream.ReadExactlyAsync(received, ct);
                if (!received.AsSpan().SequenceEqual(Image))
                    throw new InvalidOperationException("Demo attachment verification failed.");
            });
    }

    public void Dispose() => client.Dispose();
}
