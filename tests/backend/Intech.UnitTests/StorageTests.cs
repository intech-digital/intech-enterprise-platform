using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Intech.BuildingBlocks;
using Xunit;

namespace Intech.UnitTests;

public sealed class StorageTests
{
    [Fact]
    public async Task S3_adapter_preserves_stream_bytes_ownership_and_cancellation()
    {
        using var fake = new MemoryS3();
        var storage = new S3ObjectStorage(fake, "synthetic-bucket");
        using var input = new MemoryStream("Synthetic PDF bytes"u8.ToArray());
        await storage.PutAsync("fixture/file", input, "application/pdf", CancellationToken.None);
        Assert.True(input.CanRead);
        using var output = new MemoryStream();
        await storage.CopyToAsync("fixture/file", output, CancellationToken.None);
        Assert.Equal(input.ToArray(), output.ToArray());
        await Assert.ThrowsAsync<ArgumentException>(() => storage.PutAsync("../bad", input, "text/plain", CancellationToken.None));
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => storage.PutAsync("fixture/cancel", input, "text/plain", cancelled.Token));
        await storage.DeleteAsync("fixture/file", CancellationToken.None);
        Assert.Empty(fake.Bytes);
    }
    private sealed class MemoryS3() : AmazonS3Client(new AnonymousAWSCredentials(), RegionEndpoint.USEast1)
    {
        public byte[] Bytes { get; private set; } = [];
        public override async Task<PutObjectResponse> PutObjectAsync(PutObjectRequest request, CancellationToken cancellationToken = default)
        {
            using var memory = new MemoryStream(); await request.InputStream.CopyToAsync(memory, cancellationToken); Bytes = memory.ToArray();
            return new PutObjectResponse();
        }
        public override Task<GetObjectResponse> GetObjectAsync(string bucketName, string key, CancellationToken cancellationToken = default) =>
            Task.FromResult(new GetObjectResponse { ResponseStream = new MemoryStream(Bytes) });
        public override Task<DeleteObjectResponse> DeleteObjectAsync(string bucketName, string key, CancellationToken cancellationToken = default)
        { Bytes = []; return Task.FromResult(new DeleteObjectResponse()); }
    }
}
