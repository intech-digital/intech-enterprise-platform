using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using Amazon.S3;
using Amazon.S3.Model;
using DotNet.Testcontainers.Builders;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Application;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Intech.IntegrationTests;

public sealed class QualityStorageTests
{
    [Fact,Trait("Category","Docker")]
    public async Task Pinned_isolated_RustFS_verifies_private_S3_bytes_API_scope_archive_and_restart()
    {
        var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();var port=((IPEndPoint)listener.LocalEndpoint).Port;listener.Stop();
        var key=Guid.NewGuid().ToString("N");var secret=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
        const string image="rustfs/rustfs:1.0.7@sha256:d56a18b722567850f35bb11f9767d145809e5a98548d4fd3b20fd77318db8774";
        await using var provider=new ContainerBuilder(image).WithName("intech-qa-storage-"+Guid.NewGuid().ToString("N")).WithLabel("com.intech.synthetic.profile","phase09-storage")
            .WithEnvironment("RUSTFS_ACCESS_KEY",key).WithEnvironment("RUSTFS_SECRET_KEY",secret).WithEnvironment("RUSTFS_CONSOLE_ENABLE","false").WithEnvironment("RUSTFS_OBS_LOGGER_LEVEL","error")
            .WithCommand("/data").WithPortBinding(port,9000).WithCreateParameterModifier(p=>{foreach(var b in p.HostConfig!.PortBindings!.Values.SelectMany(x=>x))b.HostIP="127.0.0.1";p.HostConfig.SecurityOpt=["no-new-privileges:true"];p.HostConfig.Memory=1024L*1024*1024;p.HostConfig.NanoCPUs=2000000000;})
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r=>r.ForPort(9000).ForPath("/health"))).Build();
        await provider.StartAsync();
        var endpoint = "http://127.0.0.1:" + port;
        using var s3 = new AmazonS3Client(new Amazon.Runtime.BasicAWSCredentials(key, secret),
            new AmazonS3Config { ServiceURL = endpoint, ForcePathStyle = true, AuthenticationRegion = "us-east-1" });
        var bucket = "qa-" + Guid.NewGuid().ToString("N");
        // The health endpoint can respond before the object layer accepts S3 operations.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await s3.PutBucketAsync(bucket);
                break;
            }
            catch (AmazonS3Exception error) when (error.StatusCode == HttpStatusCode.ServiceUnavailable && attempt < 39)
            {
                await Task.Delay(250);
            }
        }
        var bytes="%PDF-1.4\nSynthetic Phase09 private content\n%%EOF"u8.ToArray();var storage=new S3ObjectStorage(s3,bucket);await storage.PutAsync("qa/exact.pdf",new MemoryStream(bytes),"application/pdf",CancellationToken.None);using var copy=new MemoryStream();await storage.CopyToAsync("qa/exact.pdf",copy,CancellationToken.None);Assert.Equal(bytes,copy.ToArray());
        using(var anonymous=new HttpClient()){var r=await anonymous.GetAsync(endpoint+"/"+bucket+"/qa/exact.pdf");Assert.Contains(r.StatusCode,new[]{HttpStatusCode.Forbidden,HttpStatusCode.Unauthorized});}
        var restart=System.Diagnostics.Stopwatch.StartNew();await provider.StopAsync();await provider.StartAsync();
        // /health can be ready before the object layer finishes recovery. Bound the wait to this exact persisted object.
        for(var attempt=0;;attempt++)
        {
            copy.SetLength(0);
            try{await storage.CopyToAsync("qa/exact.pdf",copy,CancellationToken.None);break;}
            catch(AmazonS3Exception ex)when(ex.StatusCode==HttpStatusCode.ServiceUnavailable&&attempt<39){await Task.Delay(250);}
        }
        Assert.Equal(bytes,copy.ToArray());var restartMs=restart.Elapsed.TotalMilliseconds;
        var f=new CoreFixture();await f.InitializeAsync();try{
            // Direct protocol checks above establish this disposable endpoint before opting this Test host into real SDK DI.
            await using var host=f.Factory.WithWebHostBuilder(b=>b.ConfigureAppConfiguration((_,cfg)=>cfg.AddInMemoryCollection(new Dictionary<string,string?>{{"Storage:Enabled","true"},{"Storage:RuntimeVerified","true"},{"Storage:Endpoint",endpoint},{"Storage:AccessKey",key},{"Storage:SecretKey",secret},{"Storage:Bucket",bucket}})));using var c=host.CreateClient();await CoreFixture.Csrf(c);Assert.Equal(HttpStatusCode.OK,(await c.PostAsJsonAsync("/api/auth/login",new{username="fixture-director",password=f.Changed})).StatusCode);await CoreFixture.Csrf(c);
            var co=CoreBootstrap.CompanyId("ISV");var upload=new HttpRequestMessage(HttpMethod.Post,"/api/core/files?companyId="+co){Content=new ByteArrayContent(bytes)};upload.Content.Headers.ContentType=new("application/pdf");upload.Headers.Add("X-File-Name","qa-synthetic.pdf");var response=await c.SendAsync(upload);Assert.Equal(HttpStatusCode.OK,response.StatusCode);var meta=await response.Content.ReadFromJsonAsync<JsonElement>();var id=meta.GetProperty("id").GetGuid();Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)),meta.GetProperty("sha256").GetString());Assert.Equal(bytes,await c.GetByteArrayAsync("/api/core/files/"+id+"/content"));
            var other=await f.User("admin",CoreBootstrap.CompanyId("INSTI"));using var denied=host.CreateClient();await CoreFixture.Csrf(denied);Assert.Equal(HttpStatusCode.OK,(await denied.PostAsJsonAsync("/api/auth/login",new{username=other.Username,password=f.Initial})).StatusCode);Assert.Equal(HttpStatusCode.Forbidden,(await denied.GetAsync("/api/core/files/"+id+"/content")).StatusCode);
            var delete=new HttpRequestMessage(HttpMethod.Delete,"/api/core/files/"+id);delete.Headers.TryAddWithoutValidation("If-Match",meta.GetProperty("version").ToString());Assert.Equal(HttpStatusCode.NoContent,(await c.SendAsync(delete)).StatusCode);Assert.Equal(HttpStatusCode.Conflict,(await c.GetAsync("/api/core/files/"+id+"/content")).StatusCode);
            await using var db=f.Db();Assert.Equal("Archived",(await db.Files.SingleAsync(x=>x.Id==id)).State);

            await using var sales = new SalesDbContext(new DbContextOptionsBuilder<SalesDbContext>()
                .UseNpgsql(f.Pg.GetConnectionString(), n => n.MigrationsHistoryTable("__SalesMigrationsHistory", "sales")).Options);
            await sales.Database.MigrateAsync();
            var customerReply = await c.PostAsJsonAsync("/api/sales/customers", SalesPlatformTests.CustomerInput(f.Director));
            Assert.Equal(HttpStatusCode.OK, customerReply.StatusCode);
            var customer = (await customerReply.Content.ReadFromJsonAsync<Customer>())!;
            var draftReply = await c.PostAsJsonAsync("/api/sales/drafts", SalesDraftTests.Full(SalesPlatformTests.OpportunityInput(customer, f.Director)));
            Assert.Equal(HttpStatusCode.OK, draftReply.StatusCode);
            var draft = (await draftReply.Content.ReadFromJsonAsync<DraftView>())!;
            var draftPath = "/api/sales/drafts/" + draft.Id;
            using var attachment = new HttpRequestMessage(HttpMethod.Post, draftPath + "/attachments?stage=moi") { Content = new ByteArrayContent(bytes) };
            attachment.Content.Headers.ContentType = new("application/pdf");
            attachment.Headers.Add("X-File-Name", "synthetic-draft.pdf");
            attachment.Headers.Add("If-Match", $"\"{draft.Version}\"");
            var attachmentReply = await c.SendAsync(attachment);
            Assert.Equal(HttpStatusCode.OK, attachmentReply.StatusCode);
            var saved = await attachmentReply.Content.ReadFromJsonAsync<JsonElement>();
            var attachmentId = saved.GetProperty("id").GetGuid();
            var promoted = await SalesPlatformTests.Command(c, HttpMethod.Post, draftPath + "/promote", new { }, draft.Version);
            Assert.Equal(HttpStatusCode.OK, promoted.StatusCode);
            var opportunity = (await promoted.Content.ReadFromJsonAsync<Opportunity>())!;
            var targetPath = $"/api/sales/opportunities/{opportunity.Id}/attachments/{attachmentId}";
            Assert.Equal(bytes, await c.GetByteArrayAsync(targetPath + "/content"));
            var removed = await SalesPlatformTests.Command(c, HttpMethod.Delete, targetPath, null, saved.GetProperty("version").GetInt64());
            Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await c.GetAsync(targetPath + "/content")).StatusCode);
            await File.WriteAllTextAsync(QualityPerformanceTests.Artifact("phase09-storage-runtime.json"),JsonSerializer.Serialize(new{image,syntheticOnly=true,privateBucketAnonymousDenied=true,exactBytes=true,apiScopeDenied=true,archive=true,restartMs,consoleExposed=false,tls="HTTP loopback only; no certificate bypass; Production TLS NOT VERIFIED",actualMigrationAttachments="NOT IMPORTED",operatorDemoStorage="DISABLED"}));
        }finally{await f.DisposeAsync();}
    }
}
