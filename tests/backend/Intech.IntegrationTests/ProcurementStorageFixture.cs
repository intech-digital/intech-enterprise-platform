using System.Net;
using Amazon.S3;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace Intech.IntegrationTests;

internal sealed class ProcurementStorageFixture : IAsyncDisposable
{
    private const string Image = "rustfs/rustfs:1.0.7@sha256:d56a18b722567850f35bb11f9767d145809e5a98548d4fd3b20fd77318db8774";
    private readonly string key = Guid.NewGuid().ToString("N");
    private readonly string secret = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
    private IContainer? provider;
    internal string Bucket { get; } = "proc-test-" + Guid.NewGuid().ToString("N");
    internal string Endpoint { get; private set; } = "";

    internal IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
    {
        ["Storage:Enabled"] = "true",
        ["Storage:RuntimeVerified"] = "true",
        ["Storage:Endpoint"] = Endpoint,
        ["Storage:AccessKey"] = key,
        ["Storage:SecretKey"] = secret,
        ["Storage:Bucket"] = Bucket
    };

    internal async Task Start()
    {
        provider = new ContainerBuilder(Image).WithName("intech-proc-test-storage-" + Guid.NewGuid().ToString("N"))
            .WithLabel("com.intech.synthetic.profile", "procurement-storage").WithEnvironment("RUSTFS_ACCESS_KEY", key)
            .WithEnvironment("RUSTFS_SECRET_KEY", secret).WithEnvironment("RUSTFS_CONSOLE_ENABLE", "false")
            .WithEnvironment("RUSTFS_OBS_LOGGER_LEVEL", "error").WithCommand("/data").WithPortBinding(9000, true)
            .WithCreateParameterModifier(container =>
            {
                foreach (var binding in container.HostConfig!.PortBindings!.Values.SelectMany(rows => rows)) binding.HostIP = "127.0.0.1";
                container.HostConfig.Memory = 1024L * 1024 * 1024;
            }).WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(req => req.ForPort(9000).ForPath("/health"))).Build();
        await provider.StartAsync();
        Endpoint = "http://127.0.0.1:" + provider.GetMappedPublicPort(9000);
        using var client = new AmazonS3Client(new Amazon.Runtime.BasicAWSCredentials(key, secret),
            new AmazonS3Config { ServiceURL = Endpoint, ForcePathStyle = true, AuthenticationRegion = "us-east-1" });
        for (var attempt = 0; ; attempt++)
        {
            try { await client.PutBucketAsync(Bucket); break; }
            catch (AmazonS3Exception error) when (error.StatusCode == HttpStatusCode.ServiceUnavailable && attempt < 15) { await Task.Delay(500); }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (provider is not null) await provider.DisposeAsync();
    }
}
