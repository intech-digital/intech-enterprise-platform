using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Intech.BuildingBlocks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;
using Xunit;

namespace Intech.IntegrationTests;

public sealed class QualityRecoveryTests
{
    private sealed class Factory(Dictionary<string,string?> settings):WebApplicationFactory<Program>
    {protected override void ConfigureWebHost(IWebHostBuilder b)=>b.UseEnvironment("Test").ConfigureAppConfiguration((_,c)=>c.AddInMemoryCollection(settings));}
    private static int FreePort(){var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();var port=((IPEndPoint)listener.LocalEndpoint).Port;listener.Stop();return port;}
    [Fact,Trait("Category","Docker")]
    public async Task Same_endpoint_database_and_Redis_outages_recover_readiness_without_data_reset()
    {
        var pgPort=FreePort();var redisPort=FreePort();
        await using var pg=new PostgreSqlBuilder("postgres:17.9-alpine@sha256:c7526c0f6c3f30260a563d7bcf8ad778effac59a44f8ffa86678c35418338609").WithDatabase("intech_test_"+Guid.NewGuid().ToString("N")).WithPortBinding(pgPort,5432).WithCreateParameterModifier(p=>{foreach(var b in p.HostConfig!.PortBindings!.Values.SelectMany(x=>x))b.HostIP="127.0.0.1";}).Build();
        await using var redis=new RedisBuilder("redis:7.4.8-alpine@sha256:7aec734b2bb298a1d769fd8729f13b8514a41bf90fcdd1f38ec52267fbaa8ee6").WithPortBinding(redisPort,6379).WithCreateParameterModifier(p=>{foreach(var b in p.HostConfig!.PortBindings!.Values.SelectMany(x=>x))b.HostIP="127.0.0.1";}).Build();
        await pg.StartAsync();await redis.StartAsync();
        await using(var db=new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(pg.GetConnectionString()).Options)){await db.Database.MigrateAsync();await db.Database.ExecuteSqlRawAsync("CREATE TABLE public.qa_recovery_marker(id int PRIMARY KEY); INSERT INTO public.qa_recovery_marker VALUES(1)");}
        await using var host=new Factory(new(){{"ConnectionStrings:Postgres",pg.GetConnectionString()},{"Redis:Enabled","true"},{"Redis:Host","127.0.0.1"},{"Redis:Port",redisPort.ToString(System.Globalization.CultureInfo.InvariantCulture)}});using var c=host.CreateClient();
        Assert.Equal(HttpStatusCode.OK,(await c.GetAsync("/health/ready")).StatusCode);
        var measurements=new List<object>();
        foreach(var dependency in new[]{"postgres","redis"}){
            var timer=System.Diagnostics.Stopwatch.StartNew();if(dependency=="postgres")await pg.StopAsync();else await redis.StopAsync();
            try{Assert.Equal(HttpStatusCode.ServiceUnavailable,(await c.GetAsync("/health/ready")).StatusCode);Assert.Equal(HttpStatusCode.OK,(await c.GetAsync("/health/live")).StatusCode);}
            finally{if(dependency=="postgres")await pg.StartAsync();else await redis.StartAsync();}
            var recovered=false;for(var n=0;n<30;n++){if((await c.GetAsync("/health/ready")).StatusCode==HttpStatusCode.OK){recovered=true;break;}await Task.Delay(250);}
            Assert.True(recovered);measurements.Add(new{dependency,stopDetectRestartRecoverMs=timer.Elapsed.TotalMilliseconds});
        }
        await using(var db=new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(pg.GetConnectionString()).Options))Assert.Equal(1,await db.Database.SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM public.qa_recovery_marker").SingleAsync());
        await File.WriteAllTextAsync(QualityPerformanceTests.Artifact("phase09-dependency-recovery.json"),JsonSerializer.Serialize(new{synthetic=true,fixedLoopbackEndpoints=true,measurements,productionRto="NOT VERIFIED"}));
    }
}
