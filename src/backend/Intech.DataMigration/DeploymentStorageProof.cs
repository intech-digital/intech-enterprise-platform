using System.Security.Cryptography;
using System.Text;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Configuration;

namespace Intech.DataMigration;

public sealed record DeploymentStorageProofResult(string? Fingerprint, int Objects, bool? AnonymousDenied, bool? TestObjectRemoved = null);
public static class DeploymentStorageProof
{
    public static async Task<DeploymentStorageProofResult> Run(IConfiguration config, string command, bool productionLoopback = false)
    {
        using var s3 = new AmazonS3Client(config["Storage:AccessKey"], config["Storage:SecretKey"], new AmazonS3Config { ServiceURL = config["Storage:Endpoint"], ForcePathStyle = true, AuthenticationRegion = "us-east-1" });
        var bucket = config["Storage:Bucket"]!;
        if (command == "storage-smoke")
        {
            if ((await s3.ListBucketsAsync()).Buckets?.Any(b => b.BucketName == bucket) != true) await s3.PutBucketAsync(bucket);
            var bytes = RandomNumberGenerator.GetBytes(4096);
            var key = (productionLoopback ? "production-proof/" : "staging-proof/") + Guid.NewGuid().ToString("N");
            try
            {
                using var input = new MemoryStream(bytes);
                await s3.PutObjectAsync(new PutObjectRequest { BucketName = bucket, Key = key, InputStream = input });
                using var obj = await s3.GetObjectAsync(bucket, key);
                using var content = new MemoryStream();
                await obj.ResponseStream.CopyToAsync(content);
                if (!SHA256.HashData(bytes).SequenceEqual(SHA256.HashData(content.ToArray()))) throw new InvalidOperationException();
                using var http = new HttpClient();
                using var response = await http.GetAsync(config["Storage:Endpoint"] + "/" + bucket + "/" + key);
                if (response.StatusCode is not (System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.Unauthorized)) throw new InvalidOperationException();
            }
            finally
            {
                // This unique key is never reused. Delete it even if the upload committed before a network error.
                if (productionLoopback) await s3.DeleteObjectAsync(bucket, key);
            }
            if (productionLoopback)
            {
                var listed = await s3.ListObjectsV2Async(new ListObjectsV2Request { BucketName = bucket, Prefix = key });
                if (listed.S3Objects?.Count > 0) throw new InvalidOperationException();
            }
            return new(null, 1, true, productionLoopback ? true : null);
        }
        if (command != "storage-fingerprint") throw new ArgumentException();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); string? token = null; var count = 0;
        do
        {
            var listed = await s3.ListObjectsV2Async(new ListObjectsV2Request { BucketName = bucket, ContinuationToken = token });
            foreach (var item in (listed.S3Objects ?? []).OrderBy(o => o.Key, StringComparer.Ordinal))
            {
                if (++count > 10000) throw new InvalidOperationException();
                using var obj = await s3.GetObjectAsync(bucket, item.Key);
                hash.AppendData(Encoding.UTF8.GetBytes(item.Key + "\n")); hash.AppendData(await SHA256.HashDataAsync(obj.ResponseStream));
            }
            token = listed.IsTruncated == true ? listed.NextContinuationToken : null;
        } while (token is not null);
        return new(Convert.ToHexStringLower(hash.GetHashAndReset()), count, null);
    }
}
