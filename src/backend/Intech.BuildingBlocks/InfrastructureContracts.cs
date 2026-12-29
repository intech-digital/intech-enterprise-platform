using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace Intech.BuildingBlocks;

public interface ICacheConnection
{
    Task<TimeSpan> PingAsync(CancellationToken cancellationToken);
}

public sealed class RedisConnection(string host, int port, bool tls = false, string? password = null, string? user = null) : ICacheConnection, IAsyncDisposable
{
    private ConnectionMultiplexer? connection;
    public async Task<TimeSpan> PingAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        connection ??= await ConnectionMultiplexer.ConnectAsync(new ConfigurationOptions
        {
            EndPoints = { { host, port } }, ConnectTimeout = 2000, AsyncTimeout = 2000, AbortOnConnectFail = true,
            Ssl = tls, SslHost = tls ? host : null, Password = password, User = user
        });
        return await connection.GetDatabase().PingAsync().WaitAsync(cancellationToken);
    }
    public async ValueTask DisposeAsync()
    {
        if (connection is not null) { await connection.CloseAsync(); connection.Dispose(); }
    }
}

public static class ObjectStorageServices
{
    public static void AddObjectStorage(this IServiceCollection services)
    {
        services.AddSingleton<IAmazonS3>(sp => Client(sp.GetRequiredService<IConfiguration>()));
        services.AddSingleton<IObjectStorage>(sp => new S3ObjectStorage(sp.GetRequiredService<IAmazonS3>(), sp.GetRequiredService<IConfiguration>()["Storage:Bucket"] ?? "intech-local"));
    }
    public static AmazonS3Client Client(IConfiguration config)
    {
        if (!config.GetValue<bool>("Storage:Enabled")) throw new InvalidOperationException("Storage is disabled.");
        return new AmazonS3Client(new Amazon.Runtime.BasicAWSCredentials(config["Storage:AccessKey"], config["Storage:SecretKey"]),
            new AmazonS3Config { ServiceURL = config["Storage:Endpoint"], ForcePathStyle = true, AuthenticationRegion = "us-east-1" });
    }
}

public interface IObjectStorage
{
    Task PutAsync(string key, Stream content, string contentType, CancellationToken cancellationToken);
    Task CopyToAsync(string key, Stream destination, CancellationToken cancellationToken);
    Task DeleteAsync(string key, CancellationToken cancellationToken);
}

public sealed class S3ObjectStorage(IAmazonS3 client, string bucket) : IObjectStorage
{
    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(key) || key.StartsWith('/') || key.Contains("..", StringComparison.Ordinal))
            throw new ArgumentException("Invalid object key.", nameof(key));
        await client.PutObjectAsync(new PutObjectRequest
        {
            BucketName = bucket, Key = key, InputStream = content, ContentType = contentType, AutoCloseStream = false
        }, cancellationToken);
    }
    public async Task CopyToAsync(string key, Stream destination, CancellationToken cancellationToken)
    {
        using var response = await client.GetObjectAsync(bucket, key, cancellationToken);
        await response.ResponseStream.CopyToAsync(destination, cancellationToken);
    }
    public async Task DeleteAsync(string key, CancellationToken cancellationToken) =>
        await client.DeleteObjectAsync(bucket, key, cancellationToken);
}
