using System.Net;
using System.Text.Json;
using Intech.BuildingBlocks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;
using Xunit;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Intech.IntegrationTests;

public sealed class ApiTests
{
    [Fact]
    [Trait("Category", "Http")]
    public async Task Unhandled_exception_response_does_not_expose_sensitive_message()
    {
        await using var factory = new Factory(new() { ["ConnectionStrings:Postgres"] = "", ["Redis:Enabled"] = "false" });
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider, TraceIdentifier = "safe-fixture-id" };
        using var output = new MemoryStream(); context.Response.Body = output;
        var handler = new SafeExceptionHandler(NullLogger<SafeExceptionHandler>.Instance);
        Assert.True(await handler.TryHandleAsync(context, new InvalidOperationException("synthetic-secret-provider-detail"), CancellationToken.None));
        var body = System.Text.Encoding.UTF8.GetString(output.ToArray());
        Assert.Equal(500, context.Response.StatusCode); Assert.Contains("server_error", body);
        Assert.Contains("safe-fixture-id", body); Assert.DoesNotContain("synthetic-secret", body);
    }
    private sealed class Factory(Dictionary<string, string?> settings) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseEnvironment("Test")
            .ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
    }
    [Fact]
    [Trait("Category", "Http")]
    public async Task Health_openapi_correlation_and_problem_contract()
    {
        await using var factory = new Factory(new() { ["ConnectionStrings:Postgres"] = "", ["Redis:Enabled"] = "false" });
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Correlation-ID", "fixture-correlation");
        var live = await client.GetAsync("/health/live"); Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal("fixture-correlation", live.Headers.GetValues("X-Correlation-ID").Single());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/health/ready")).StatusCode);
        var openapi = await client.GetStringAsync("/openapi/v1.json"); Assert.Contains("/health/live", openapi);
        var missing = await client.GetAsync("/api/v1/customers");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("application/problem+json", missing.Content.Headers.ContentType?.MediaType);
    }
    [Fact]
    [Trait("Category", "Docker")]
    public async Task Real_PostgreSQL_EF_migration_readiness_and_Redis()
    {
        await using var pg = new PostgreSqlBuilder("postgres:17.9-alpine@sha256:c7526c0f6c3f30260a563d7bcf8ad778effac59a44f8ffa86678c35418338609").WithDatabase("intech_test_" + Guid.NewGuid().ToString("N"))
            .WithCreateParameterModifier(p => { var ports = p.HostConfig?.PortBindings ?? throw new InvalidOperationException("Missing test port bindings"); foreach (var bindings in ports.Values) foreach (var b in bindings) b.HostIP = "127.0.0.1"; }).Build();
        await using var redis = new RedisBuilder("redis:7.4.8-alpine@sha256:7aec734b2bb298a1d769fd8729f13b8514a41bf90fcdd1f38ec52267fbaa8ee6")
            .WithCreateParameterModifier(p => { var ports = p.HostConfig?.PortBindings ?? throw new InvalidOperationException("Missing test port bindings"); foreach (var bindings in ports.Values) foreach (var b in bindings) b.HostIP = "127.0.0.1"; }).Build();
        await pg.StartAsync(); await redis.StartAsync();
        var options = new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(pg.GetConnectionString()).Options;
        await using var db = new FoundationDbContext(options);
        Assert.True(await db.Database.CanConnectAsync());
        await db.Database.MigrateAsync();
        Assert.Contains("202612160001_FoundationBaseline", await db.Database.GetAppliedMigrationsAsync());
        await db.Database.MigrateAsync(); // repeat safely against this disposable database only
        var scalar = await db.Database.SqlQuery<int>($"SELECT 1 AS \"Value\"").SingleAsync(); Assert.Equal(1, scalar);
        await using var cache = new RedisConnection(redis.Hostname, redis.GetMappedPublicPort(6379));
        Assert.True(await cache.PingAsync(CancellationToken.None) >= TimeSpan.Zero);
        await using var factory = new Factory(new()
        {
            ["ConnectionStrings:Postgres"] = pg.GetConnectionString(), ["Redis:Enabled"] = "true",
            ["Redis:Host"] = redis.Hostname, ["Redis:Port"] = redis.GetMappedPublicPort(6379).ToString()
        });
        using var client = factory.CreateClient();
        var response = await client.GetAsync("/health/ready"); Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Connected", json.RootElement.GetProperty("postgres").GetString());
        Assert.Equal("Connected", json.RootElement.GetProperty("redis").GetString());
    }
}
