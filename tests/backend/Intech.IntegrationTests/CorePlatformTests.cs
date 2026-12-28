using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Intech.Api.Core;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Xunit;

namespace Intech.IntegrationTests;

public sealed class CoreFixture : IAsyncLifetime
{
    public PostgreSqlContainer Pg { get; } = new PostgreSqlBuilder("postgres:17.9-alpine@sha256:c7526c0f6c3f30260a563d7bcf8ad778effac59a44f8ffa86678c35418338609")
        .WithDatabase("intech_test_" + Guid.NewGuid().ToString("N"))
        .WithCreateParameterModifier(p => { foreach (var ports in p.HostConfig!.PortBindings!.Values) foreach (var b in ports) b.HostIP = "127.0.0.1"; }).Build();
    public WebApplicationFactory<Program> Factory { get; private set; } = null!;
    public string Initial { get; } = Guid.NewGuid().ToString("N");
    public string Changed { get; } = Guid.NewGuid().ToString("N");
    public Guid Director { get; private set; }
    public FoundationDbContext Db() => new(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(Pg.GetConnectionString()).Options);
    public async Task InitializeAsync()
    {
        await Pg.StartAsync(); await using var db = Db(); await db.Database.MigrateAsync();
        await CoreBootstrap.CreateAsync(db, "fixture-director", Initial, "Test");
        Director = (await db.Users.SingleAsync()).Id;
        // This is fixture setup, not an HTTP bypass; bootstrap itself still requires a password change.
        var u = await db.Users.SingleAsync(); u.MustChangePassword = false;
        (await db.Credentials.SingleAsync()).Hash = Passwords.Hash(u, Changed); await db.SaveChangesAsync();
        Factory = new CoreFactory(Pg.GetConnectionString());
    }
    public async Task DisposeAsync() { await Factory.DisposeAsync(); await Pg.DisposeAsync(); }
    public async Task<HttpClient> Client(string? username = null, string? password = null)
    {
        var client = Factory.WithWebHostBuilder(_ => { }).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await Csrf(client);
        if (username is not null) { var r = await client.PostAsJsonAsync("/api/auth/login", new { username, password }); Assert.Equal(HttpStatusCode.OK, r.StatusCode); await Csrf(client); }
        return client;
    }
    public static async Task Csrf(HttpClient client)
    {
        var token = await client.GetFromJsonAsync<JsonElement>("/api/auth/csrf"); client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN"); client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", token.GetProperty("token").GetString());
    }
    public async Task<CoreUser> User(string role = "sale", Guid? company = null, bool must = false, bool active = true, string? hash = null)
    {
        await using var db = Db(); var u = new CoreUser { Username = "fixture-" + Guid.NewGuid().ToString("N"), DisplayName = "Same Synthetic Name", Role = role, MustChangePassword = must, Active = active };
        u.NormalizedUsername = u.Username.ToUpperInvariant(); db.Users.Add(u); db.Credentials.Add(new Credential { UserId = u.Id, Hash = hash ?? Passwords.Hash(u, Initial) });
        db.Memberships.Add(new Membership { UserId = u.Id, CompanyId = company ?? Guid.Parse("10000000-0000-0000-0000-000000000001") }); await db.SaveChangesAsync(); return u;
    }
    private sealed class CoreFactory(string connection) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.UseEnvironment("Test").ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Postgres"] = connection, ["Redis:Enabled"] = "false" }));
    }
}

[Trait("Category", "Docker")]
public sealed class CorePlatformTests(CoreFixture f) : IClassFixture<CoreFixture>
{
    [Fact]
    public async Task Registered_module_reuses_existing_account_and_appears_in_portal_and_directory()
    {
        var user = await f.User();
        var module = new ErpModule(new("fixture", "Synthetic module", "Synthetic registration", "/fixture", "data"),
            _ => true, (session, _) => Task.FromResult(session.User.Id == user.Id),
            (directory, _) => Task.FromResult<IReadOnlyDictionary<Guid, ModuleAssignment>>(directory.Users.Any(row => row.Id == user.Id)
                ? new Dictionary<Guid, ModuleAssignment> { [user.Id] = new("fixture_role") } : new Dictionary<Guid, ModuleAssignment>()),
            [new("fixture_role", "Synthetic role")], [new("fixture.read", "Synthetic permission")], ["Synthetic scope"]);
        using var factory = f.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton(module)));
        using var employee = factory.CreateClient();
        await CoreFixture.Csrf(employee);
        Assert.Equal(HttpStatusCode.OK, (await employee.PostAsJsonAsync("/api/auth/login", new { user.Username, Password = f.Initial })).StatusCode);
        var session = await employee.GetFromJsonAsync<JsonElement>("/api/auth/me");
        Assert.Contains(session.GetProperty("applications").EnumerateArray(), row => row.GetProperty("code").GetString() == "fixture");
        Assert.DoesNotContain(session.GetProperty("applications").EnumerateArray(), row => row.GetProperty("code").GetString() == "administration");
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync("/api/core/administration/modules")).StatusCode);

        using var admin = factory.CreateClient();
        await CoreFixture.Csrf(admin);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/api/auth/login", new { Username = "fixture-director", Password = f.Changed })).StatusCode);
        var catalog = await admin.GetFromJsonAsync<JsonElement>("/api/core/administration/modules");
        var definition = Assert.Single(catalog.GetProperty("modules").EnumerateArray(), row =>
            row.GetProperty("application").GetProperty("code").GetString() == "fixture");
        Assert.Equal("fixture.read", definition.GetProperty("permissions")[0].GetProperty("code").GetString());
        var directory = await admin.GetFromJsonAsync<JsonElement[]>("/api/core/account-directory");
        var account = Assert.Single(directory!, row => row.GetProperty("id").GetGuid() == user.Id);
        Assert.Equal("fixture_role", account.GetProperty("modules").GetProperty("fixture").GetProperty("role").GetString());
    }

    [Fact]
    public async Task Affiliation_is_independent_of_access_and_administrative_lock_revokes_session()
    {
        var target = await f.User();
        var company = Guid.Parse("10000000-0000-0000-0000-000000000001");
        using var actor = await f.Client("fixture-director", f.Changed);
        using var employee = await f.Client(target.Username, f.Initial);
        var latest = (await employee.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("user").GetProperty("version").GetInt64();
        var created = await actor.PostAsJsonAsync("/api/core/organization-directory/department", new { CompanyId = company,
            Code = "QA-" + Guid.NewGuid().ToString("N")[..8], Name = "Synthetic Department", Active = true });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var department = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var endpoint = $"/api/core/users/{target.Id}";
        actor.DefaultRequestHeaders.TryAddWithoutValidation("If-Match", $"\"{latest}\"");
        Assert.Equal(HttpStatusCode.BadRequest, (await actor.PostAsJsonAsync(endpoint + "/affiliations",
            new { CompanyId = company, PositionId = department })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await actor.PostAsJsonAsync(endpoint + "/affiliations",
            new { CompanyId = company, DepartmentId = department })).StatusCode);
        var session = await employee.GetFromJsonAsync<JsonElement>("/api/auth/me");
        Assert.Single(session.GetProperty("memberships").EnumerateArray());
        Assert.True(session.GetProperty("moduleAccess").GetProperty("sales").GetBoolean());
        var affiliations = await actor.GetFromJsonAsync<JsonElement>(endpoint + "/affiliations");
        Assert.Equal(department, affiliations.GetProperty("items")[0].GetProperty("departmentId").GetGuid());
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await actor.PostAsJsonAsync(endpoint + "/login-lock", new { Locked = true })).StatusCode);
        actor.DefaultRequestHeaders.Remove("If-Match");
        actor.DefaultRequestHeaders.TryAddWithoutValidation("If-Match", $"\"{affiliations.GetProperty("version").GetInt64()}\"");
        Assert.Equal(HttpStatusCode.NoContent, (await actor.PostAsJsonAsync(endpoint + "/login-lock", new { Locked = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await employee.GetAsync("/api/auth/me")).StatusCode);
        using var locked = await f.Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await locked.PostAsJsonAsync("/api/auth/login", new { target.Username, Password = f.Initial })).StatusCode);
        var details = await actor.GetFromJsonAsync<JsonElement>(endpoint + "/account-details");
        actor.DefaultRequestHeaders.Remove("If-Match");
        actor.DefaultRequestHeaders.TryAddWithoutValidation("If-Match", $"\"{details.GetProperty("user").GetProperty("version").GetInt64()}\"");
        Assert.Equal(HttpStatusCode.NoContent, (await actor.PostAsJsonAsync(endpoint + "/login-lock", new { Locked = false })).StatusCode);
        using var unlocked = await f.Client(target.Username, f.Initial);
        Assert.Equal(HttpStatusCode.OK, (await unlocked.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Parallel_failed_attempts_are_serialized_in_PostgreSQL()
    {
        var user = await f.User(); var clients = new List<HttpClient>();
        try
        {
            for (var i = 0; i < 5; i++) clients.Add(await f.Client());
            var responses = await Task.WhenAll(clients.Select(c => c.PostAsJsonAsync("/api/auth/login", new { username = user.Username, password = "wrong-synthetic" })));
            Assert.All(responses, r => Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode));
            await using var db = f.Db(); var state = await db.Users.SingleAsync(u => u.Id == user.Id); Assert.Equal(5, state.FailedAttempts); Assert.True(state.LockedUntil > DateTimeOffset.UtcNow);
        }
        finally { foreach (var c in clients) c.Dispose(); }
    }
    [Theory]
    [InlineData("director")][InlineData("admin")][InlineData("manager")][InlineData("sale")][InlineData("viewer")]
    public async Task Five_roles_have_verified_company_reads_and_default_denied_admin_routes(string role)
    {
        var u = await f.User(role); using var c = await f.Client(u.Username, f.Initial);
        var org = await c.GetFromJsonAsync<JsonElement>("/api/core/companies"); if (role == "director") Assert.True(org.GetArrayLength() >= 2); else Assert.Equal(1, org.GetArrayLength());
        Assert.Equal(role is "director" or "admin" ? HttpStatusCode.OK : HttpStatusCode.Forbidden, (await c.GetAsync("/api/core/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await (await f.Client()).GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(Microsoft.AspNetCore.Http.CookieSecurePolicy.Always, Intech.Api.Core.CoreSecurity.CookieSecurity("Production"));
    }
    [Fact]
    public async Task Permission_change_and_deactivation_revoke_sessions_and_admin_cannot_reset_director_or_self_elevate()
    {
        var co = Guid.Parse("10000000-0000-0000-0000-000000000001"); var target = await f.User(); var a = await f.User("admin");
        using var admin = await f.Client(a.Username, f.Initial); using var logged = await f.Client(target.Username, f.Initial);
        var self = await admin.GetFromJsonAsync<JsonElement>("/api/core/users/" + a.Id);
        var escalation = new HttpRequestMessage(HttpMethod.Put, "/api/core/users/" + a.Id) { Content = JsonContent.Create(new { username = a.Username, displayName = a.DisplayName, role = "director", active = true, memberships = new[] { new { companyId = co, businessUnitId = (Guid?)null } }, initialPassword = (string?)null }) }; escalation.Headers.TryAddWithoutValidation("If-Match", self.GetProperty("user").GetProperty("version").GetInt64().ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.SendAsync(escalation)).StatusCode);
        var resetDirector = new HttpRequestMessage(HttpMethod.Post, "/api/core/users/" + f.Director + "/reset-password") { Content = JsonContent.Create(new { password = f.Initial }) }; resetDirector.Headers.TryAddWithoutValidation("If-Match", "1"); Assert.Equal(HttpStatusCode.Forbidden, (await admin.SendAsync(resetDirector)).StatusCode);
        var before = await admin.GetFromJsonAsync<JsonElement>("/api/core/users/" + target.Id);
        var deactivate = new HttpRequestMessage(HttpMethod.Put, "/api/core/users/" + target.Id) { Content = JsonContent.Create(new { username = target.Username, displayName = target.DisplayName, role = "viewer", active = false, memberships = new[] { new { companyId = co, businessUnitId = (Guid?)null } }, initialPassword = (string?)null }) }; deactivate.Headers.TryAddWithoutValidation("If-Match", before.GetProperty("user").GetProperty("version").GetInt64().ToString());
        Assert.Equal(HttpStatusCode.OK, (await admin.SendAsync(deactivate)).StatusCode); Assert.Equal(HttpStatusCode.Unauthorized, (await logged.GetAsync("/api/auth/me")).StatusCode);
    }
    [Fact]
    public async Task Archived_accounts_retain_history_and_are_excluded_from_management()
    {
        var archived = await f.User(active: false);
        var inactive = await f.User(active: false);
        await using (var db = f.Db())
        {
            db.Credentials.Remove(await db.Credentials.SingleAsync(row => row.UserId == archived.Id));
            db.AuditEvents.Add(new AuditEvent { Action = "identity.account_archived", ResourceType = "user", ResourceId = archived.Id });
            await db.SaveChangesAsync();
        }

        using var director = await f.Client("fixture-director", f.Changed);
        var directory = await director.GetFromJsonAsync<JsonElement[]>("/api/core/users");
        Assert.DoesNotContain(directory!, row => row.GetProperty("id").GetGuid() == archived.Id);
        Assert.Contains(directory!, row => row.GetProperty("id").GetGuid() == inactive.Id);
        using var archivedDetail = await director.GetAsync($"/api/core/users/{archived.Id}");
        Assert.Equal(HttpStatusCode.NotFound, archivedDetail.StatusCode);
        using var reset = await director.PostAsJsonAsync($"/api/core/users/{archived.Id}/reset-password", new { password = f.Changed });
        Assert.Equal(HttpStatusCode.NotFound, reset.StatusCode);

        await using var history = f.Db();
        Assert.True(await history.Users.AnyAsync(row => row.Id == archived.Id && !row.Active));
        Assert.True(await history.AuditEvents.AnyAsync(row => row.ResourceId == archived.Id));
    }

    [Fact]
    public async Task Concurrent_bootstrap_creates_exactly_one_user_without_resetting_existing_databases()
    {
        var name = "intech_test_" + Guid.NewGuid().ToString("N"); var connection = new Npgsql.NpgsqlConnectionStringBuilder(f.Pg.GetConnectionString());
        await using (var admin = new Npgsql.NpgsqlConnection(connection.ConnectionString)) { await admin.OpenAsync(); await using var command = new Npgsql.NpgsqlCommand("CREATE DATABASE \"" + name + "\"", admin); await command.ExecuteNonQueryAsync(); }
        connection.Database = name; var options = new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(connection.ConnectionString).Options;
        await using (var db = new FoundationDbContext(options)) await db.Database.MigrateAsync();
        async Task<bool> Create() { await using var db = new FoundationDbContext(options); try { await CoreBootstrap.CreateAsync(db, "concurrent-fixture", f.Initial, "Test"); return true; } catch (InvalidOperationException) { return false; } }
        var result = await Task.WhenAll(Create(), Create()); Assert.Single(result, x => x);
        await using var verify = new FoundationDbContext(options); Assert.Equal(1, await verify.Users.CountAsync()); Assert.Equal(1, await verify.Credentials.CountAsync());
    }
    [Fact]
    public async Task Login_CSRF_cookie_logout_expiration_and_revocation()
    {
        using var client = await f.Client(); client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/login", new { username = "fixture-director", password = f.Changed })).StatusCode);
        await CoreFixture.Csrf(client);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login", new { username = "fixture-director", password = "wrong-synthetic" })).StatusCode);
        var login = await client.PostAsJsonAsync("/api/auth/login", new { username = "fixture-director", password = f.Changed }); Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var cookie = login.Headers.GetValues("Set-Cookie").First(); Assert.True(cookie.Contains("httponly", StringComparison.OrdinalIgnoreCase)); Assert.True(cookie.Contains("samesite=strict", StringComparison.OrdinalIgnoreCase));
        await CoreFixture.Csrf(client); Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode); Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        var u = await f.User(); using var expired = await f.Client(u.Username, f.Initial);
        await using (var db = f.Db()) { var s = await db.Sessions.SingleAsync(s => s.UserId == u.Id); s.ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1); await db.SaveChangesAsync(); }
        Assert.Equal(HttpStatusCode.Unauthorized, (await expired.GetAsync("/api/auth/me")).StatusCode);
        using var revoked = await f.Client(u.Username, f.Initial); await using (var db = f.Db()) { (await db.Users.SingleAsync(x => x.Id == u.Id)).SessionVersion++; await db.SaveChangesAsync(); }
        Assert.Equal(HttpStatusCode.Unauthorized, (await revoked.GetAsync("/api/auth/me")).StatusCode);
    }
    [Fact]
    public async Task Forced_change_inactive_lockout_and_legacy_rehash()
    {
        var u = await f.User(must: true); using var client = await f.Client(u.Username, f.Initial);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/core/companies")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/auth/password", new { oldPassword = f.Initial, password = f.Changed })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        using var relogged = await f.Client(u.Username, f.Changed); Assert.Equal(HttpStatusCode.OK, (await relogged.GetAsync("/api/core/companies")).StatusCode);
        var off = await f.User(active: false); using var anon = await f.Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/auth/login", new { username = off.Username, password = f.Initial })).StatusCode);
        var locked = await f.User(); for (var i = 0; i < 5; i++) await anon.PostAsJsonAsync("/api/auth/login", new { username = locked.Username, password = "wrong-synthetic" });
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/auth/login", new { username = locked.Username, password = f.Initial })).StatusCode);
        var vector = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "scrypt.synthetic.json"))).RootElement[1];
        var legacy = await f.User(hash: vector.GetProperty("hash").GetString()); using var migrated = await f.Client(legacy.Username, vector.GetProperty("password").GetString());
        await using var db2 = f.Db(); Assert.False((await db2.Credentials.SingleAsync(c => c.UserId == legacy.Id)).Hash.StartsWith("scrypt:", StringComparison.Ordinal));
    }
    [Fact]
    public async Task Administrative_scopes_concurrency_reset_and_append_only_audit()
    {
        using var director = await f.Client("fixture-director", f.Changed);
        var co1 = Guid.Parse("10000000-0000-0000-0000-000000000001"); var co2 = Guid.Parse("10000000-0000-0000-0000-000000000002");
        var target = await f.User(); var admin = await f.User("admin"); using var scoped = await f.Client(admin.Username, f.Initial);
        var cross = await f.User(company: co2);
        Assert.Equal(HttpStatusCode.Forbidden, (await scoped.GetAsync("/api/core/users/" + cross.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await scoped.PostAsJsonAsync("/api/core/users", new { username = "fixture-escalation", displayName = "Synthetic", role = "director", active = true, memberships = new[] { new { companyId = co1, businessUnitId = (Guid?)null } }, initialPassword = f.Initial })).StatusCode);
        var request = new HttpRequestMessage(HttpMethod.Put, "/api/core/users/" + target.Id) { Content = JsonContent.Create(new { username = target.Username, displayName = "Updated Synthetic", role = "viewer", active = true, memberships = new[] { new { companyId = co1, businessUnitId = (Guid?)null } }, initialPassword = (string?)null }) }; request.Headers.TryAddWithoutValidation("If-Match", "\"999\"");
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await scoped.SendAsync(request)).StatusCode);
        using var logged = await f.Client(target.Username, f.Initial);
        var reset = new HttpRequestMessage(HttpMethod.Post, "/api/core/users/" + target.Id + "/reset-password") { Content = JsonContent.Create(new { password = f.Changed }) }; reset.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        // Login updates concurrency version; read current metadata explicitly.
        var detail = await scoped.GetFromJsonAsync<JsonElement>("/api/core/users/" + target.Id); reset.Headers.Remove("If-Match"); reset.Headers.TryAddWithoutValidation("If-Match", detail.GetProperty("user").GetProperty("version").GetInt64().ToString());
        Assert.Equal(HttpStatusCode.NoContent, (await scoped.SendAsync(reset)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await logged.GetAsync("/api/auth/me")).StatusCode);
        await using var db = f.Db(); Assert.True(await db.AuditEvents.AnyAsync(e => e.Action == "password_reset" && e.ResourceId == target.Id));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM audit.events"));
        var body = await director.GetStringAsync("/api/core/audit"); Assert.False(body.Contains(f.Initial, StringComparison.Ordinal)); Assert.False(body.Contains("Hash", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await director.PutAsJsonAsync("/api/core/audit", new { })).StatusCode);
    }
    [Fact]
    public async Task Imported_user_can_receive_first_password_before_activation()
    {
        var company = Guid.Parse("10000000-0000-0000-0000-000000000001");
        var target = await f.User(role: "viewer", company: company, active: false);
        long version;
        await using (var db = f.Db())
        {
            var imported = await db.Users.SingleAsync(u => u.Id == target.Id);
            imported.LegacyKey = "synthetic/" + target.Id.ToString("N");
            imported.FailedAttempts = 5;
            imported.LockedUntil = DateTimeOffset.UtcNow.AddMinutes(5);
            db.Credentials.Remove(await db.Credentials.SingleAsync(c => c.UserId == target.Id));
            await db.SaveChangesAsync();
            version = imported.Version;
        }

        var path = "/api/core/users/" + target.Id;
        var otherAdmin = await f.User("admin", Guid.Parse("10000000-0000-0000-0000-000000000002"));
        using var scoped = await f.Client(otherAdmin.Username, f.Initial);
        using var outsideScope = new HttpRequestMessage(HttpMethod.Post, path + "/reset-password")
        {
            Content = JsonContent.Create(new { password = f.Initial })
        };
        outsideScope.Headers.TryAddWithoutValidation("If-Match", version.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await scoped.SendAsync(outsideScope)).StatusCode);

        using var director = await f.Client("fixture-director", f.Changed);
        using var provision = new HttpRequestMessage(HttpMethod.Post, path + "/reset-password")
        {
            Content = JsonContent.Create(new { password = f.Initial })
        };
        provision.Headers.TryAddWithoutValidation("If-Match", version.ToString());
        Assert.Equal(HttpStatusCode.NoContent, (await director.SendAsync(provision)).StatusCode);

        using var anonymous = await f.Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/auth/login",
            new { username = target.Username, password = f.Initial })).StatusCode);

        await using (var db = f.Db())
        {
            var imported = await db.Users.SingleAsync(u => u.Id == target.Id);
            Assert.False(imported.Active);
            Assert.True(imported.MustChangePassword);
            Assert.Null(imported.LockedUntil);
            Assert.Single(await db.Credentials.Where(c => c.UserId == target.Id).ToArrayAsync());
            version = imported.Version;
        }

        using var activate = new HttpRequestMessage(HttpMethod.Put, path)
        {
            Content = JsonContent.Create(new { username = target.Username, displayName = target.DisplayName,
                role = "viewer", active = true, memberships = new[] { new { companyId = company, businessUnitId = (Guid?)null } } })
        };
        activate.Headers.TryAddWithoutValidation("If-Match", version.ToString());
        Assert.Equal(HttpStatusCode.OK, (await director.SendAsync(activate)).StatusCode);

        using var initialSession = await f.Client(target.Username, f.Initial);
        Assert.Equal(HttpStatusCode.Forbidden, (await initialSession.GetAsync("/api/core/companies")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await initialSession.PostAsJsonAsync("/api/auth/password",
            new { oldPassword = f.Initial, password = f.Initial })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await initialSession.PostAsJsonAsync("/api/auth/password",
            new { oldPassword = f.Initial, password = f.Changed })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await initialSession.GetAsync("/api/auth/me")).StatusCode);

        using var userSession = await f.Client(target.Username, f.Changed);
        var companies = await userSession.GetFromJsonAsync<JsonElement>("/api/core/companies");
        Assert.Equal(company, companies.EnumerateArray().Single().GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.Forbidden, (await userSession.GetAsync("/api/core/users")).StatusCode);
    }

    [Fact]
    public async Task Company_unit_user_create_update_and_invalid_membership()
    {
        using var client = await f.Client("fixture-director", f.Changed);
        var company = await (await client.PostAsJsonAsync("/api/core/companies", new { code = "FX" + Guid.NewGuid().ToString("N")[..8], name = "Synthetic Company", active = true })).Content.ReadFromJsonAsync<JsonElement>(); var co = company.GetProperty("id").GetGuid();
        var unit = await (await client.PostAsJsonAsync("/api/core/units", new { companyId = co, code = "HN", name = "Synthetic Unit", line = "BT", location = "HN", active = true })).Content.ReadFromJsonAsync<JsonElement>(); var bu = unit.GetProperty("id").GetGuid();
        var payload = new { username = "fixture-" + Guid.NewGuid().ToString("N"), displayName = "Duplicate Display Name", role = "sale", active = true, memberships = new[] { new { companyId = co, businessUnitId = (Guid?)bu } }, initialPassword = f.Initial };
        var created = await client.PostAsJsonAsync("/api/core/users", payload); Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/core/users", payload)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/core/users", new { username = "fixture-invalid", displayName = "Synthetic", role = "sale", active = true, memberships = new[] { new { companyId = Guid.Parse("10000000-0000-0000-0000-000000000001"), businessUnitId = (Guid?)bu } }, initialPassword = f.Initial })).StatusCode);
        var update = new HttpRequestMessage(HttpMethod.Put, "/api/core/companies/" + co) { Content = JsonContent.Create(new { code = company.GetProperty("code").GetString(), name = "Archived Synthetic", active = false }) }; update.Headers.TryAddWithoutValidation("If-Match", "1");
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(update)).StatusCode);
    }
    [Fact]
    public async Task Bootstrap_refuses_repetition_and_rate_limiter_returns_429()
    {
        await using var db = f.Db(); await Assert.ThrowsAsync<InvalidOperationException>(() => CoreBootstrap.CreateAsync(db, "another-fixture", f.Initial, "Test"));
        using var anon = await f.Client(); var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 23; i++) statuses.Add((await anon.PostAsJsonAsync("/api/auth/login", new { username = "missing-fixture", password = "wrong-synthetic" })).StatusCode);
        Assert.Contains(HttpStatusCode.TooManyRequests, statuses);
    }
}
