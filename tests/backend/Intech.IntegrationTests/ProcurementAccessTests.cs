using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Intech.Api.Procurement;
using Intech.Api.Core;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Procurement.Domain;
using Intech.Procurement;
using Intech.Procurement.Persistence;
using Intech.Sales.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace Intech.IntegrationTests;

[Trait("Category", "Docker")]
public sealed class ProcurementAccessTests(ProcurementFixture fixture) : IClassFixture<ProcurementFixture>
{
    [Fact]
    public async Task Scoped_proposal_author_can_create_draft_without_permission_to_edit_other_proposals()
    {
        await using var scenario = await Scenario.Create(fixture);
        var employee = await scenario.AddUser();
        var other = await scenario.AddUser();
        await scenario.Grant(employee, scenario.Project, ProcurementAction.ProposalWrite, ProcurementReach.Owner);
        await scenario.Grant(employee, scenario.Project, ProcurementAction.ProposalRead);
        var existing = await scenario.Purchase(scenario.Project, other.Id);
        using var client = await scenario.Login(employee);
        await CoreFixture.Csrf(client);

        var draft = new { engineerName = "Synthetic", engineerPhone = "0912345678", deliveryAddress = "Synthetic site", lines = Array.Empty<object>() };
        async Task<HttpStatusCode> Execute(HttpMethod method, string path, object body)
        {
            using var request = new HttpRequestMessage(method, "/api/procurement" + path) { Content = JsonContent.Create(body) };
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            using var response = await client.SendAsync(request);
            return response.StatusCode;
        }
        Assert.Equal(HttpStatusCode.OK, await Execute(HttpMethod.Post, $"/projects/{scenario.Project.Id}/proposals", draft));
        Assert.Equal(HttpStatusCode.NotFound, await Execute(HttpMethod.Post, $"/projects/{scenario.OtherProject.Id}/proposals", draft));
        Assert.Equal(HttpStatusCode.NotFound, await Execute(HttpMethod.Put, $"/proposals/{existing.Proposal.Id}/draft",
            new { revisionId = existing.Revision.Id, expectedVersion = 0, draft }));
        Assert.True(await scenario.Db.Set<ProposalRevision>().AnyAsync(row => row.RecordedBy == employee.Id));
    }

    [Fact]
    public async Task Access_inventory_reports_effective_rights_without_changing_data()
    {
        await using var scenario = await Scenario.Create(fixture);
        var employee = await scenario.AddUser(mustChange: true);
        await scenario.Grant(employee, scenario.Project, ProcurementAction.ProposalRead, ProcurementAction.HandoverWrite);
        await using var connection = new NpgsqlConnection(scenario.Db.Database.GetConnectionString());
        await connection.OpenAsync();
        var row = (await Intech.DataMigration.LegacyAccessCli.ReadInventory(connection)).Accounts.Single(account => account.Id == employee.Id);
        Assert.Equal(["handover.write", "proposal.read"], row.Procurement!.Projects[scenario.Project.Id]);
        Assert.Empty(row.Procurement.Everywhere);
        var access = new ProcurementAccess(scenario.Db, scenario.Core, TimeProvider.System);
        Assert.Empty(await access.WorkspaceActions(employee.Id, default));
    }

    [Fact]
    public async Task Erp_director_needs_no_module_enrollment_and_role_assignments_keep_permissions_on_their_own_projects()
    {
        await using var scenario = await Scenario.Create(fixture);
        var director = await scenario.AddUser(role: "director");
        var employee = await scenario.AddUser();
        await scenario.Enroll(employee, procurementOnly: true);
        using var admin = await scenario.Login(director);
        using var staff = await scenario.Login(employee);
        var session = await admin.GetFromJsonAsync<JsonElement>("/api/auth/me");
        Assert.True(session.GetProperty("moduleAccess").GetProperty("sales").GetBoolean());
        Assert.True(session.GetProperty("moduleAccess").GetProperty("procurement").GetBoolean());
        var workspace = await admin.GetFromJsonAsync<JsonElement>("/api/procurement/workspace");
        var outside = Assert.Single(workspace.GetProperty("projects").EnumerateArray(), row => row.GetProperty("id").GetGuid() == scenario.OtherCompanyProject.Id);
        Assert.Contains(outside.GetProperty("grants").EnumerateArray(), right => right.GetProperty("key").GetString() == "price.read");
        Assert.Contains(outside.GetProperty("grants").EnumerateArray(), right => right.GetProperty("key").GetString() == "proposal.write");
        Assert.Contains(workspace.GetProperty("creation").EnumerateArray(), scope => scope.GetProperty("companyId").GetGuid() == scenario.OtherCompanyProject.CompanyId);
        await CoreFixture.Csrf(admin);
        await CoreFixture.Csrf(staff);
        const string roles = "/api/core/scoped-roles/procurement";
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsJsonAsync(roles,
            new { Code = "forbidden", Name = "Synthetic prohibited", Permissions = new[] { "price.read" }, Active = true })).StatusCode);
        async Task<Guid> Role(string code, string permission)
        {
            var response = await admin.PostAsJsonAsync(roles, new { Code = code, Name = code, Permissions = new[] { permission }, Active = true });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        }
        var writer = await Role("qa-writer", "proposal.write");
        var price = await Role("qa-price", "price.read");
        var endpoint = $"/api/core/users/{employee.Id}/procurement-roles";
        async Task<HttpStatusCode> Assign(Guid role, Guid scope)
        {
            var current = await admin.GetFromJsonAsync<JsonElement>(endpoint);
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = JsonContent.Create(new { RoleId = role, ScopeId = scope }) };
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{current.GetProperty("version").GetInt64()}\"");
            return (await admin.SendAsync(request)).StatusCode;
        }
        Assert.Equal(HttpStatusCode.Forbidden, await Assign(price, scenario.OtherCompanyProject.Id));
        Assert.Equal(HttpStatusCode.NoContent, await Assign(writer, scenario.Project.Id));
        Assert.Equal(HttpStatusCode.NoContent, await Assign(price, scenario.OtherProject.Id));
        var staffWorkspace = await staff.GetFromJsonAsync<JsonElement>("/api/procurement/workspace");
        var assignments = staffWorkspace.GetProperty("projects").EnumerateArray().ToDictionary(row => row.GetProperty("id").GetGuid(), row =>
            row.GetProperty("grants").EnumerateArray().Select(right => right.GetProperty("key").GetString()).ToArray());
        Assert.Equal(new[] { "proposal.write" }, assignments[scenario.Project.Id]);
        Assert.Equal(new[] { "price.read" }, assignments[scenario.OtherProject.Id]);
        var current = await admin.GetFromJsonAsync<JsonElement>(endpoint);
        var entry = Assert.Single(current.GetProperty("items").EnumerateArray(), row => row.GetProperty("roleId").GetGuid() == price);
        using var revoke = new HttpRequestMessage(HttpMethod.Delete, endpoint + '/' + entry.GetProperty("id").GetGuid());
        revoke.Headers.TryAddWithoutValidation("If-Match", $"\"{current.GetProperty("version").GetInt64()}\"");
        Assert.Equal(HttpStatusCode.NoContent, (await admin.SendAsync(revoke)).StatusCode);
        staffWorkspace = await staff.GetFromJsonAsync<JsonElement>("/api/procurement/workspace");
        Assert.DoesNotContain(staffWorkspace.GetProperty("projects").EnumerateArray(), row => row.GetProperty("id").GetGuid() == scenario.OtherProject.Id);
    }

    [Fact]
    public async Task Procurement_overview_uses_proposal_scope_without_administrative_reports_or_prices()
    {
        await using var scenario = await Scenario.Create(fixture);
        var employee = await scenario.AddUser();
        var other = await scenario.AddUser();
        await scenario.Grant(employee, scenario.Project, ProcurementAction.ProposalRead, ProcurementReach.Owner);
        await scenario.Purchase(scenario.Project, employee.Id);
        await scenario.Purchase(scenario.Project, other.Id);
        await scenario.Purchase(scenario.OtherCompanyProject, other.Id);
        using var client = await scenario.Login(employee);

        var overview = await client.GetFromJsonAsync<JsonElement>("/api/procurement/overview");
        Assert.Equal(1, overview.GetProperty("workflow").EnumerateArray().Sum(row => row.GetProperty("count").GetInt32()));
        var project = Assert.Single(overview.GetProperty("summary").GetProperty("projects").EnumerateArray());
        Assert.Equal(scenario.Project.Id, project.GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.Null, project.GetProperty("contract").ValueKind);
        Assert.Equal(JsonValueKind.Null, project.GetProperty("budget").ValueKind);
        Assert.Equal(JsonValueKind.Null, project.GetProperty("committed").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/procurement/overview?projectId={scenario.OtherCompanyProject.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/procurement/reports/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/procurement/legacy-material-catalog")).StatusCode);
    }

    [Fact]
    public async Task Verified_catalog_matches_are_visible_without_changing_read_only_norm_history()
    {
        await using var scenario = await Scenario.Create(fixture);
        var reader = await scenario.AddUser();
        await scenario.Grant(reader, scenario.Project, ProcurementAction.NormRead, ProcurementAction.CatalogRead);
        var norm = new NormRevision { Id = Guid.NewGuid(), Revision = 1, ProjectId = scenario.Project.Id };
        var line = new NormLine { Id = Guid.NewGuid(), RevisionId = norm.Id, Position = 1, MaterialCode = "SYN-CODE" };
        var catalog = new LegacyMaterialCatalogRow { SourceRevision = 1937, Ordinal = 1, Code = line.MaterialCode,
            NormalizedCode = line.MaterialCode, SourceRow = "[]" };
        scenario.Db.AddRange(norm, line, catalog,
            new LegacyNormCatalogMatch { NormLineId = line.Id, SourceRevision = catalog.SourceRevision, CatalogOrdinal = catalog.Ordinal });
        await scenario.Db.SaveChangesAsync();
        using var client = await scenario.Login(reader);
        var catalogData = await client.GetFromJsonAsync<JsonElement>("/api/procurement/legacy-material-catalog?search=syn");
        Assert.Equal(1, catalogData.GetProperty("allCodes").GetInt32());
        Assert.Equal(line.MaterialCode, Assert.Single(catalogData.GetProperty("items").EnumerateArray()).GetProperty("code").GetString());
        var normData = await client.GetFromJsonAsync<JsonElement>($"/api/procurement/projects/{scenario.Project.Id}/norms/{norm.Id}");
        var normLine = Assert.Single(normData.GetProperty("lines").EnumerateArray());
        Assert.Equal(line.MaterialCode, normLine.GetProperty("legacyCatalogCode").GetString());
        Assert.Equal(JsonValueKind.Null, normLine.GetProperty("materialId").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/procurement/legacy-material-catalog?projectId={scenario.OtherProject.Id}")).StatusCode);
    }

    [Fact]
    public async Task Legacy_payment_evidence_requires_all_projects_and_separate_price_grants()
    {
        await using var scenario = await Scenario.Create(fixture);
        var reader = await scenario.AddUser();
        await scenario.Grant(reader, scenario.Project, ProcurementAction.PaymentRead);
        var receipt = new LegacyPaymentEvidence { Id = Guid.NewGuid(), BusinessNumber = "SYN-REQ",
            Supplier = "Synthetic supplier", Kind = "tam-ung", Reference = "synthetic-payment", ProjectIds = [scenario.Project.Id],
            SourceDetails = """{"Requester":"Synthetic requester","Lines":[],"Steps":[]}""",
            SourceRevision = 1937, CreatedAt = DateTimeOffset.UtcNow, Amount = 123m };
        var outside = new LegacyPaymentEvidence { Id = Guid.NewGuid(), BusinessNumber = "SYN-OUT",
            Supplier = receipt.Supplier, Kind = receipt.Kind, Reference = "synthetic-out",
            ProjectIds = [scenario.Project.Id, scenario.OtherCompanyProject.Id], SourceDetails = receipt.SourceDetails,
            SourceRevision = receipt.SourceRevision, CreatedAt = receipt.CreatedAt, Amount = 456m };
        scenario.Db.AddRange(receipt, outside);
        await scenario.Db.SaveChangesAsync();
        using var client = await scenario.Login(reader);
        var result = await client.GetFromJsonAsync<JsonElement>("/api/procurement/legacy-payment-requests");
        var visible = Assert.Single(result.GetProperty("items").EnumerateArray());
        Assert.Equal(receipt.Id, visible.GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.Null, visible.GetProperty("amount").ValueKind);
        var detail = await client.GetFromJsonAsync<JsonElement>($"/api/procurement/legacy-payment-requests/{receipt.Id}");
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("amount").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/procurement/legacy-payment-requests/{outside.Id}")).StatusCode);
        await scenario.Grant(reader, scenario.Project, ProcurementAction.PriceRead);
        detail = await client.GetFromJsonAsync<JsonElement>($"/api/procurement/legacy-payment-requests/{receipt.Id}");
        Assert.Equal(receipt.Amount, detail.GetProperty("amount").GetDecimal());
    }

    [Fact]
    public async Task Merged_account_uses_scoped_sales_role_in_one_session_and_retires_legacy_password()
    {
        await using var scenario = await Scenario.Create(fixture, sales: true);
        var employee = await scenario.AddUser();
        await scenario.Enroll(employee, procurementOnly: true);
        await scenario.Grant(employee, scenario.Project, ProcurementAction.ProposalRead);
        using var purchase = await scenario.Login(employee);
        Assert.Equal(HttpStatusCode.Forbidden, (await purchase.GetAsync("/api/sales/storage-status")).StatusCode);
        var alias = "legacy-" + Guid.NewGuid().ToString("N");
        const string legacy = "synthetic-legacy-secret";
        const string replacement = "synthetic-replacement-secret";
        scenario.Core.SalesAccess.Add(new SalesModuleAccess { UserId = employee.Id, Role = "sale", Enabled = true });
        scenario.Core.SalesScopes.Add(new SalesModuleScope { UserId = employee.Id, CompanyId = scenario.Unit.CompanyId, BusinessUnitId = scenario.Unit.Id });
        scenario.Core.LegacyLogins.Add(new LegacyLogin { UserId = employee.Id, NormalizedUsername = alias.ToUpperInvariant(), Source = "sales",
            Verifier = Passwords.Hash(employee, legacy), ExpiresAt = DateTimeOffset.UtcNow.AddDays(1) });
        await scenario.Core.SaveChangesAsync();
        var login = await purchase.GetFromJsonAsync<JsonElement>("/api/auth/me");
        Assert.True(login.GetProperty("moduleAccess").GetProperty("sales").GetBoolean());
        Assert.True(login.GetProperty("moduleAccess").GetProperty("procurement").GetBoolean());
        Assert.Equal("viewer", login.GetProperty("user").GetProperty("role").GetString());
        Assert.Equal("sale", login.GetProperty("salesRole").GetString());
        Assert.Equal(scenario.Unit.Id, Assert.Single(login.GetProperty("salesMemberships").EnumerateArray()).GetProperty("businessUnitId").GetGuid());
        var lookups = await purchase.GetFromJsonAsync<JsonElement>("/api/sales/lookups");
        Assert.Equal(scenario.Unit.CompanyId, Assert.Single(lookups.GetProperty("companies").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Empty(lookups.GetProperty("currentUser").GetProperty("companyWideIds").EnumerateArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await purchase.GetAsync("/api/core/account-directory")).StatusCode);
        using var bridge = scenario.Host.CreateClient();
        await CoreFixture.Csrf(bridge);
        Assert.Equal(HttpStatusCode.OK, (await bridge.PostAsJsonAsync("/api/auth/login", new { username = alias, password = legacy })).StatusCode);
        using var canonical = await scenario.Login(employee);
        Assert.Equal(HttpStatusCode.OK, (await canonical.GetAsync("/api/procurement/workspace")).StatusCode);
        await CoreFixture.Csrf(bridge);
        Assert.Equal(HttpStatusCode.NoContent, (await bridge.PostAsJsonAsync("/api/auth/password",
            new { oldPassword = legacy, password = replacement })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await canonical.GetAsync("/api/auth/me")).StatusCode);
        await CoreFixture.Csrf(bridge);
        Assert.Equal(HttpStatusCode.Unauthorized, (await bridge.PostAsJsonAsync("/api/auth/login", new { username = alias, password = legacy })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await bridge.PostAsJsonAsync("/api/auth/login", new { username = alias, password = replacement })).StatusCode);
        Assert.False(await scenario.Core.LegacyLogins.AnyAsync(row => row.UserId == employee.Id && row.Verifier != null));
    }

    [Fact]
    public async Task Sales_grant_is_scoped_and_revocation_blocks_module_without_removing_procurement()
    {
        await using var scenario = await Scenario.Create(fixture);
        var director = await scenario.AddUser(role: "director");
        var employee = await scenario.AddUser();
        var admin = await scenario.AddUser(role: "admin");
        await scenario.Enroll(employee, procurementOnly: true);
        await scenario.Grant(employee, scenario.Project, ProcurementAction.ProposalRead);
        using var directorSession = await scenario.Login(director);
        using var employeeSession = await scenario.Login(employee);
        using var adminSession = await scenario.Login(admin);
        async Task<HttpStatusCode> Change(HttpClient client, Guid id, long version, bool enabled)
        {
            await CoreFixture.Csrf(client);
            using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/core/users/{id}/sales-access")
            { Content = JsonContent.Create(new { enabled, role = "manager", scopes = new[] { new { companyId = scenario.Unit.CompanyId, businessUnitId = scenario.Unit.Id } } }) };
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
            using var response = await client.SendAsync(request);
            return response.StatusCode;
        }
        await scenario.Core.Entry(director).ReloadAsync();
        await scenario.Core.Entry(employee).ReloadAsync();
        Assert.Equal(HttpStatusCode.Forbidden, await Change(adminSession, employee.Id, employee.Version, true));
        Assert.Equal(HttpStatusCode.Forbidden, await Change(directorSession, director.Id, director.Version, true));
        Assert.Equal(HttpStatusCode.NoContent, await Change(directorSession, employee.Id, employee.Version, true));
        Assert.Equal(HttpStatusCode.Unauthorized, (await employeeSession.GetAsync("/api/auth/me")).StatusCode);
        using var saved = await scenario.Login(employee);
        Assert.Equal(HttpStatusCode.OK, (await saved.GetAsync("/api/sales/storage-status")).StatusCode);
        await scenario.Core.Entry(employee).ReloadAsync();
        Assert.Equal(HttpStatusCode.NoContent, await Change(directorSession, employee.Id, employee.Version, false));
        using var revoked = await scenario.Login(employee);
        Assert.Equal(HttpStatusCode.Forbidden, (await revoked.GetAsync("/api/sales/storage-status")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await revoked.GetAsync("/api/procurement/workspace")).StatusCode);
    }

    [Fact]
    public async Task Legacy_sales_activation_honors_lock_and_requires_a_new_password()
    {
        await using var scenario = await Scenario.Create(fixture);
        var employee = await scenario.AddUser();
        scenario.Core.Credentials.Remove(await scenario.Core.Credentials.SingleAsync(row => row.UserId == employee.Id));
        scenario.Core.Memberships.RemoveRange(await scenario.Core.Memberships.Where(row => row.UserId == employee.Id).ToArrayAsync());
        scenario.Core.SalesAccess.Add(new SalesModuleAccess { UserId = employee.Id, Enabled = true, Role = "viewer" });
        scenario.Core.SalesScopes.Add(new SalesModuleScope { UserId = employee.Id, CompanyId = scenario.Unit.CompanyId, BusinessUnitId = scenario.Unit.Id });
        const string previous = "synthetic-initial-bridge";
        scenario.Core.LegacyLogins.Add(new LegacyLogin { UserId = employee.Id, NormalizedUsername = employee.NormalizedUsername,
            Source = "sales", Verifier = Passwords.Hash(employee, previous), ExpiresAt = DateTimeOffset.UtcNow.AddDays(1) });
        employee.LockedUntil = DateTimeOffset.UtcNow.AddMinutes(3);
        await scenario.Core.SaveChangesAsync();
        using var client = scenario.Host.CreateClient();
        await CoreFixture.Csrf(client);
        var credentials = new { username = employee.Username, password = previous };
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login", credentials)).StatusCode);
        employee.LockedUntil = DateTimeOffset.UtcNow.AddMinutes(-3);
        await scenario.Core.SaveChangesAsync();
        var activation = await client.PostAsJsonAsync("/api/auth/login", credentials);
        Assert.Equal(HttpStatusCode.OK, activation.StatusCode);
        Assert.True((await activation.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("mustChangePassword").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/sales/storage-status")).StatusCode);
        await CoreFixture.Csrf(client);
        const string next = "synthetic-erp-only-password";
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/auth/password",
            new { oldPassword = previous, password = next })).StatusCode);
        await CoreFixture.Csrf(client);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/login", new { username = employee.Username, password = next })).StatusCode);
        var account = await client.GetFromJsonAsync<JsonElement>("/api/auth/me");
        Assert.True(account.GetProperty("moduleAccess").GetProperty("sales").GetBoolean());
        Assert.False(account.GetProperty("moduleAccess").GetProperty("procurement").GetBoolean());
    }

    [Fact]
    public async Task Imported_password_retention_is_limited_to_staging_scope_and_the_reviewed_enrollment()
    {
        await using var scenario = await Scenario.Create(fixture);
        var imported = await scenario.AddUser(role: "viewer");
        imported.LegacyKey = "synthetic-import";
        await scenario.Core.SaveChangesAsync();
        var ordinary = await scenario.AddUser(role: "viewer");
        var enrollment = new ProcurementEnrollment { UserId = imported.Id, ProcurementOnly = true,
            GrantedBy = ProcurementEnrollment.LegacyImportIssuer, GrantedAt = DateTimeOffset.UtcNow };
        scenario.Db.Add(enrollment);
        await scenario.Db.SaveChangesAsync();
        Assert.True(await CoreAuthEndpoints.CanRetainImportedPassword(true, imported, scenario.Db, default));
        Assert.False(await CoreAuthEndpoints.CanRetainImportedPassword(false, imported, scenario.Db, default));
        Assert.False(await CoreAuthEndpoints.CanRetainImportedPassword(true, ordinary, scenario.Db, default));
        enrollment.Revoke(Guid.NewGuid(), DateTimeOffset.UtcNow);
        await scenario.Db.SaveChangesAsync();
        Assert.False(await CoreAuthEndpoints.CanRetainImportedPassword(true, imported, scenario.Db, default));
    }

    [Fact]
    public async Task Cookie_module_session_and_password_requirements_are_enforced()
    {
        await using var scenario = await Scenario.Create(fixture);
        using var anonymous = scenario.Host.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/procurement/projects")).StatusCode);

        var user = await scenario.AddUser();
        using var client = await scenario.Login(user);
        var salesOnly = (await client.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("moduleAccess");
        Assert.True(salesOnly.GetProperty("sales").GetBoolean());
        Assert.False(salesOnly.GetProperty("procurement").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/procurement/projects")).StatusCode);
        await scenario.Grant(user, scenario.Project, ProcurementAction.ProjectRead);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/procurement/projects")).StatusCode);
        var both = (await client.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("moduleAccess");
        Assert.True(both.GetProperty("sales").GetBoolean());
        Assert.True(both.GetProperty("procurement").GetBoolean());

        var procurementOnlyUser = await scenario.AddUser();
        var enrollment = new ProcurementEnrollment { UserId = procurementOnlyUser.Id, ProcurementOnly = true,
            GrantedBy = ProcurementEnrollment.LegacyImportIssuer, GrantedAt = DateTimeOffset.UtcNow };
        scenario.Db.Add(enrollment);
        await scenario.Db.SaveChangesAsync();
        using var procurementOnlyClient = await scenario.Login(procurementOnlyUser);
        var procurementOnly = (await procurementOnlyClient.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("moduleAccess");
        Assert.False(procurementOnly.GetProperty("sales").GetBoolean());
        Assert.True(procurementOnly.GetProperty("procurement").GetBoolean());
        enrollment.Revoke(Guid.NewGuid(), DateTimeOffset.UtcNow);
        await scenario.Db.SaveChangesAsync();
        var neither = (await procurementOnlyClient.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("moduleAccess");
        Assert.False(neither.GetProperty("sales").GetBoolean());
        Assert.False(neither.GetProperty("procurement").GetBoolean());

        user.SessionVersion++;
        await scenario.Core.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/procurement/projects")).StatusCode);

        using var renewed = await scenario.Login(user);
        user.Active = false;
        await scenario.Core.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await renewed.GetAsync("/api/procurement/projects")).StatusCode);

        var passwordChange = await scenario.AddUser(mustChange: true);
        await scenario.Grant(passwordChange, scenario.Project, ProcurementAction.ProjectRead);
        using var forced = await scenario.Login(passwordChange);
        var denied = await forced.GetAsync("/api/procurement/projects");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var problem = await denied.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("password_change_required", problem.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Employee_directory_separates_module_role_and_hides_other_scopes()
    {
        await using var scenario = await Scenario.Create(fixture);
        var admin = await scenario.AddUser(role: "admin");
        var employee = await scenario.AddUser();
        var outside = await scenario.AddUser();
        var salesOnly = await scenario.AddUser();
        var membership = await scenario.Core.Memberships.SingleAsync(row => row.UserId == outside.Id);
        scenario.Core.Memberships.Remove(membership);
        scenario.Core.Memberships.Add(new Membership { UserId = outside.Id, CompanyId = scenario.OtherCompanyProject.CompanyId });
        scenario.Core.AuditEvents.Add(new AuditEvent { Action = "identity.legacy_procurement_profile", ResourceType = "user",
            ResourceId = employee.Id, Details = """{"role":"maintLead","label":"Trưởng nhóm bảo trì"}""" });
        await scenario.Core.SaveChangesAsync();
        await scenario.Enroll(admin);
        await scenario.Enroll(employee);
        await scenario.Enroll(outside);

        using var client = await scenario.Login(admin);
        var directory = await client.GetFromJsonAsync<JsonElement[]>("/api/procurement/employees");
        var row = Assert.Single(directory!, row => row.GetProperty("id").GetGuid() == employee.Id);
        Assert.Equal("viewer", row.GetProperty("coreRole").GetString());
        Assert.Equal("Trưởng nhóm bảo trì", row.GetProperty("procurementRole").GetString());
        Assert.DoesNotContain(directory!, row => row.GetProperty("id").GetGuid() == outside.Id);
        Assert.DoesNotContain(directory!, row => row.GetProperty("id").GetGuid() == salesOnly.Id);
        using var employeeClient = await scenario.Login(employee);
        Assert.Equal(HttpStatusCode.Forbidden, (await employeeClient.GetAsync("/api/procurement/employees")).StatusCode);
    }

    [Fact]
    public async Task Account_access_preview_uses_authoritative_grants_and_project_scope()
    {
        await using var scenario = await Scenario.Create(fixture);
        var director = await scenario.AddUser(role: "director");
        var admin = await scenario.AddUser(role: "admin");
        var manager = await scenario.AddUser(role: "manager");
        var employee = await scenario.AddUser();
        scenario.Core.Memberships.Add(new Membership { UserId = employee.Id, CompanyId = scenario.OtherCompanyProject.CompanyId });
        await scenario.Core.SaveChangesAsync();
        foreach (var actor in new[] { director, admin, manager })
            await scenario.Grant(actor, scenario.Project, ProcurementAction.ProjectRead, ProcurementAction.ProjectAccessManage, ProcurementAction.ProposalAssign);
        await scenario.Grant(director, scenario.OtherProject, ProcurementAction.ProjectRead);
        await scenario.Grant(employee, scenario.Project, ProcurementAction.ProposalWrite, ProcurementReach.Owner);
        await scenario.Grant(employee, scenario.OtherProject, ProcurementAction.ProjectRead);
        await scenario.Grant(employee, scenario.OtherCompanyProject, ProcurementAction.PriceRead);
        var target = $"/api/core/users/{employee.Id}/procurement-access";

        using var directorClient = await scenario.Login(director);
        var access = await directorClient.GetFromJsonAsync<JsonElement>(target);
        Assert.True(access.GetProperty("enrolled").GetBoolean());
        var projects = access.GetProperty("projects").EnumerateArray().ToArray();
        Assert.Equal(3, projects.Length);
        var project = Assert.Single(projects, row => row.GetProperty("id").GetGuid() == scenario.Project.Id);
        var grant = Assert.Single(project.GetProperty("grants").EnumerateArray());
        Assert.Equal("proposal.write", grant.GetProperty("key").GetString());
        Assert.Equal("Owner", grant.GetProperty("reach").GetString());
        Assert.True(grant.GetProperty("effective").GetBoolean());
        Assert.True(grant.GetProperty("canRevoke").GetBoolean());
        Assert.Contains(project.GetProperty("permissions").EnumerateArray(), row => row.GetString() == "proposal.assign");
        Assert.DoesNotContain(project.GetProperty("permissions").EnumerateArray(), row => row.GetString() == "project.access.manage");
        Assert.Contains(projects, row => row.GetProperty("id").GetGuid() == scenario.OtherCompanyProject.Id);

        using var adminClient = await scenario.Login(admin);
        Assert.Equal(HttpStatusCode.Forbidden, (await adminClient.GetAsync(target)).StatusCode);
        var staff = await scenario.AddUser();
        await scenario.Grant(staff, scenario.Project, ProcurementAction.ProjectRead);
        var scoped = await adminClient.GetFromJsonAsync<JsonElement>($"/api/core/users/{staff.Id}/procurement-access");
        Assert.Single(scoped.GetProperty("projects").EnumerateArray());
        var options = await adminClient.GetFromJsonAsync<JsonElement>("/api/core/account-directory/options");
        Assert.DoesNotContain(options.GetProperty("coreRoles").EnumerateArray(), role => role.GetString() is "admin" or "director");
        using var managerClient = await scenario.Login(manager);
        var managerSession = await managerClient.GetFromJsonAsync<JsonElement>("/api/auth/me");
        var administration = managerSession.GetProperty("administration");
        Assert.True(administration.GetProperty("procurementProjects").GetBoolean());
        Assert.False(administration.GetProperty("users").GetBoolean());
        Assert.Contains(managerSession.GetProperty("applications").EnumerateArray(), app => app.GetProperty("code").GetString() == "administration");
        Assert.Equal(HttpStatusCode.Forbidden, (await managerClient.GetAsync("/api/core/account-directory")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await managerClient.GetAsync("/api/procurement/access/matrix")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await managerClient.GetAsync(target)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await managerClient.GetAsync($"/api/procurement/projects/{scenario.Project.Id}/access")).StatusCode);
        await CoreFixture.Csrf(managerClient);
        async Task<HttpStatusCode> Delegate(Guid projectId, string action)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/procurement/projects/{projectId}/access/accounts/{staff.Id}/grants")
            { Content = JsonContent.Create(new { action }) };
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            using var response = await managerClient.SendAsync(request);
            return response.StatusCode;
        }
        Assert.Equal(HttpStatusCode.OK, await Delegate(scenario.Project.Id, "proposal.assign"));
        Assert.Equal(HttpStatusCode.NotFound, await Delegate(scenario.OtherProject.Id, "proposal.assign"));
        Assert.Equal(HttpStatusCode.Forbidden, await Delegate(scenario.Project.Id, "project.access.manage"));
    }

    [Fact]
    public async Task Cross_company_bu_and_project_are_filtered_before_count_and_detail()
    {
        await using var scenario = await Scenario.Create(fixture);
        var user = await scenario.AddUser();
        await scenario.Grant(user, scenario.OtherCompanyProject, ProcurementAction.ProjectRead);
        await scenario.Grant(user, scenario.OtherBuProject, ProcurementAction.ProjectRead);
        await scenario.Grant(user, scenario.Project, ProcurementAction.ProjectRead);
        using var client = await scenario.Login(user);

        var page = await client.GetFromJsonAsync<JsonElement>("/api/procurement/projects?limit=1&offset=0");
        Assert.Equal(1, page.GetProperty("count").GetInt32());
        Assert.Equal(scenario.Project.Id, page.GetProperty("items")[0].GetProperty("id").GetGuid());
        foreach (var hidden in new[] { scenario.OtherCompanyProject, scenario.OtherBuProject, scenario.OtherProject })
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/procurement/projects/{hidden.Id}")).StatusCode);

        scenario.Core.Memberships.Add(new Membership { UserId = user.Id, CompanyId = scenario.OtherCompanyProject.CompanyId });
        scenario.Unit.Active = false;
        await scenario.Core.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/procurement/projects/{scenario.Project.Id}")).StatusCode);
    }

    [Fact]
    public async Task Price_and_attachments_need_their_own_actions_and_the_stored_relationship()
    {
        await using var scenario = await Scenario.Create(fixture);
        var user = await scenario.AddUser();
        var purchase = await scenario.Purchase(scenario.Project, user.Id);
        await scenario.Grant(user, scenario.Project, ProcurementAction.ProjectRead);
        using var client = await scenario.Login(user);
        var proposal = $"/api/procurement/proposals/{purchase.Proposal.Id}";
        var prices = $"/api/procurement/evaluation-revisions/{purchase.Evaluation.Id}/prices";
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(proposal)).StatusCode);
        await scenario.Grant(user, scenario.Project, ProcurementAction.ProposalRead, ProcurementReach.Assigned);
        // Procurement staff see every record of a granted project, not only the ones assigned to them.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(proposal)).StatusCode);

        var ownerOnly = await scenario.AddUser();
        await scenario.Grant(ownerOnly, scenario.Project, ProcurementAction.ProposalRead, ProcurementReach.Owner);
        using var ownerClient = await scenario.Login(ownerOnly);
        Assert.Equal(HttpStatusCode.NotFound, (await ownerClient.GetAsync(proposal)).StatusCode);
        var owned = await scenario.Purchase(scenario.Project, ownerOnly.Id);
        Assert.Equal(HttpStatusCode.OK, (await ownerClient.GetAsync($"/api/procurement/proposals/{owned.Proposal.Id}")).StatusCode);

        await scenario.Grant(user, scenario.Project, ProcurementAction.EvaluationRead);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(prices)).StatusCode);
        await scenario.Grant(user, scenario.Project, ProcurementAction.PriceRead);
        var quote = await client.GetFromJsonAsync<JsonElement>(prices);
        Assert.Equal(125m, quote[0].GetProperty("total").GetDecimal());

        var receipt = new Receipt { Id = Guid.NewGuid(), ProposalRevisionId = purchase.Revision.Id };
        var file = await scenario.File(user.Id, "procurement-receipt");
        var unrelated = await scenario.File(user.Id, "procurement-receipt");
        scenario.Db.AddRange(receipt, new ReceiptEvidence { ReceiptId = receipt.Id, AssetId = file.Id });
        await scenario.Db.SaveChangesAsync();

        var evidence = $"/api/procurement/receipts/{receipt.Id}/attachments";
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{evidence}/{file.Id}")).StatusCode);
        await scenario.Grant(user, scenario.Project, ProcurementAction.AttachmentRead);
        var metadata = await client.GetFromJsonAsync<JsonElement>($"{evidence}/{file.Id}");
        Assert.Equal(file.Id, metadata.GetProperty("id").GetGuid());
        Assert.False(metadata.TryGetProperty("objectKey", out _));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{evidence}/{unrelated.Id}")).StatusCode);
    }

    [Fact]
    public async Task Approvals_require_the_current_step_assignee_revision_and_owned_signature()
    {
        await using var scenario = await Scenario.Create(fixture);
        var creator = await scenario.AddUser();
        var signer = await scenario.AddUser();
        var lead = await scenario.AddUser();
        var purchase = await scenario.Purchase(scenario.Project, creator.Id);
        var approval = new ApprovalRound { Id = Guid.NewGuid(), ProposalRevisionId = purchase.Revision.Id,
            Workflow = ProcurementApprovalAccess.ProposalWorkflow, SubmittedAt = DateTimeOffset.UtcNow, SubmittedBy = creator.Id };
        var controllerStep = new ApprovalStep { Id = Guid.NewGuid(), RoundId = approval.Id, Position = 0,
            AssigneeId = signer.Id, RoleSnapshot = "Kiểm soát viên" };
        var leadStep = new ApprovalStep { Id = Guid.NewGuid(), RoundId = approval.Id, Position = 1,
            AssigneeId = lead.Id, RoleSnapshot = "Chỉ huy trưởng" };
        scenario.Db.AddRange(approval, controllerStep, leadStep, new ApprovalStep
        {
            Id = Guid.NewGuid(), RoundId = approval.Id, Position = 2, AssigneeId = Guid.NewGuid(), RoleSnapshot = "Giám đốc"
        });
        await scenario.Db.SaveChangesAsync();
        await scenario.Grant(signer, scenario.Project, ProcurementAction.ProposalSignController);
        await scenario.Grant(lead, scenario.Project, ProcurementAction.ProposalSignController, ProcurementAction.ProposalSignSiteLead);
        var signature = await scenario.File(signer.Id, ProcurementApprovalAccess.SignatureResource);
        var wrongSignature = await scenario.File(lead.Id, ProcurementApprovalAccess.SignatureResource);
        Guid? asset = signature.Id;

        using var scope = scenario.Host.Services.CreateScope();
        var access = scope.ServiceProvider.GetRequiredService<ProcurementApprovalAccess>();
        Task<bool> Decide(CoreUser actor, Guid revision, Guid step, Guid? signatureId, bool approve = true) =>
            access.CanDecideProposal(Actor(actor.Id), approval.Id, revision, step, approve, signatureId, default);

        Assert.False(await Decide(lead, purchase.Revision.Id, controllerStep.Id, wrongSignature.Id));
        Assert.False(await Decide(lead, purchase.Revision.Id, leadStep.Id, wrongSignature.Id));
        Assert.False(await Decide(signer, Guid.NewGuid(), controllerStep.Id, asset));
        Assert.False(await Decide(signer, purchase.Revision.Id, controllerStep.Id, wrongSignature.Id));
        Assert.False(await Decide(signer, purchase.Revision.Id, controllerStep.Id, null));
        Assert.True(await Decide(signer, purchase.Revision.Id, controllerStep.Id, null, approve: false));
        Assert.True(await Decide(signer, purchase.Revision.Id, controllerStep.Id, asset));

        scenario.Db.Add(new ApprovalDecision { StepId = controllerStep.Id, ActorId = signer.Id,
            Outcome = "approved", SignatureAssetId = signature.Id, RecordedAt = DateTimeOffset.UtcNow });
        await scenario.Db.SaveChangesAsync();
        Assert.False(await Decide(signer, purchase.Revision.Id, controllerStep.Id, asset));
        Assert.True(await Decide(lead, purchase.Revision.Id, leadStep.Id, wrongSignature.Id));

        await scenario.Grant(lead, scenario.Project, ProcurementAction.ProposalRead);
        using var client = await scenario.Login(lead);
        var url = $"/api/procurement/proposals/{purchase.Proposal.Id}/signatures/{signature.Id}";
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(url)).StatusCode);
        await scenario.Grant(lead, scenario.Project, ProcurementAction.SignatureRead);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(
            $"/api/procurement/proposals/{purchase.Proposal.Id}/signatures/{wrongSignature.Id}")).StatusCode);

        scenario.Db.Add(new ProposalRevision { Id = Guid.NewGuid(), ProposalId = purchase.Proposal.Id, Revision = 2 });
        await scenario.Db.SaveChangesAsync();
        Assert.False(await Decide(lead, purchase.Revision.Id, leadStep.Id, wrongSignature.Id));
    }

    [Fact]
    public async Task Payment_scope_requires_all_lines_and_reports_do_not_export_hidden_projects()
    {
        await using var scenario = await Scenario.Create(fixture);
        var user = await scenario.AddUser();
        var first = await scenario.Purchase(scenario.Project, user.Id);
        var second = await scenario.Purchase(scenario.OtherProject, user.Id);
        var request = new PaymentRequest { Id = Guid.NewGuid() };
        var revision = new PaymentRequestRevision { Id = Guid.NewGuid(), RequestId = request.Id, Revision = 1,
            SupplierSnapshot = "Synthetic", Kind = "thanh-toan" };
        scenario.Db.AddRange(request, revision, new PaymentRequestLine
        {
            Id = Guid.NewGuid(), RevisionId = revision.Id, EvaluationRevisionId = first.Evaluation.Id, Amount = 10
        }, new PaymentRequestLine
        {
            Id = Guid.NewGuid(), RevisionId = revision.Id, EvaluationRevisionId = second.Evaluation.Id, Amount = 20
        });
        await scenario.Db.SaveChangesAsync();
        await scenario.Grant(user, scenario.Project, ProcurementAction.ReportRead, ProcurementAction.ProposalRead);
        using var scope = scenario.Host.Services.CreateScope();
        var payments = scope.ServiceProvider.GetRequiredService<ProcurementResources>();
        Assert.False(await payments.HasPaymentPostingScope(Actor(user.Id), revision.Id, default));
        await scenario.Grant(user, scenario.Project, ProcurementAction.PaymentPost);
        Assert.False(await payments.HasPaymentPostingScope(Actor(user.Id), revision.Id, default));
        await scenario.Grant(user, scenario.OtherProject, ProcurementAction.PaymentPost);
        Assert.True(await payments.HasPaymentPostingScope(Actor(user.Id), revision.Id, default));

        using var client = await scenario.Login(user);
        var paymentUrl = $"/api/procurement/payment-revisions/{revision.Id}";
        await scenario.Grant(user, scenario.Project, ProcurementAction.PaymentRead);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(paymentUrl)).StatusCode);
        await scenario.Grant(user, scenario.OtherProject, ProcurementAction.PaymentRead);
        var summary = await client.GetFromJsonAsync<JsonElement>(paymentUrl);
        Assert.Equal(revision.Id, summary.GetProperty("id").GetGuid());
        Assert.False(summary.TryGetProperty("supplierSnapshot", out _));
        const string export = "/api/procurement/reports/proposal-counts/export";
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(export)).StatusCode);
        await scenario.Grant(user, scenario.Project, ProcurementAction.ReportExport);
        var text = await client.GetStringAsync(export);
        Assert.Contains(scenario.Project.Id.ToString("D") + ",1", text);
        Assert.DoesNotContain(scenario.OtherProject.Id.ToString("D"), text);

        await scenario.Grant(user, scenario.Project, ProcurementAction.NotificationRead);
        var other = await scenario.AddUser();
        await scenario.Grant(other, scenario.OtherProject, ProcurementAction.NotificationRead, ProcurementAction.ProposalRead);
        var access = scope.ServiceProvider.GetRequiredService<ProcurementAccess>();
        Assert.Equal(new[] { user.Id }, await access.NotificationRecipients(first.Proposal.Id, [user.Id, other.Id], default));
    }

    [Theory]
    [InlineData("Host=127.0.0.1;Database=intech_foundation;Username=procurement_test", false)]
    [InlineData("Host=example.invalid;Database=intech_proc_test_11111111111111111111111111111111;Username=procurement_test", false)]
    [InlineData("Host=127.0.0.1;Database=intech_proc_test_11111111111111111111111111111111;Username=other", false)]
    [InlineData("Host=127.0.0.1;Database=intech_proc_test_11111111111111111111111111111111;Username=procurement_test", true)]
    public void Only_procurement_synthetic_connection_shape_can_enable_the_runtime(string connection, bool allowed) =>
        Assert.Equal(allowed, ProcurementSyntheticHost.IsSyntheticTarget(connection));

    [Fact]
    public async Task Revocation_is_immediate_and_procurement_only_does_not_change_sales_for_existing_accounts()
    {
        await using var scenario = await Scenario.Create(fixture, sales: true);
        var procurement = await scenario.AddUser();
        var sales = await scenario.AddUser();
        var admin = await scenario.AddUser(role: "admin");
        await scenario.Enroll(procurement, procurementOnly: true);
        await scenario.Grant(procurement, scenario.Project, ProcurementAction.ProjectRead);
        await scenario.Grant(procurement, scenario.Project, ProcurementAction.ProposalRead, ProcurementReach.Owner);
        using var procurementClient = await scenario.Login(procurement);
        using var salesClient = await scenario.Login(sales);
        using var adminClient = await scenario.Login(admin);

        const string salesPath = "/api/sales/customers";
        var project = $"/api/procurement/projects/{scenario.Project.Id}";
        Assert.Equal(HttpStatusCode.OK, (await salesClient.GetAsync(salesPath)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesClient.GetAsync(project)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await adminClient.GetAsync(project)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await adminClient.GetAsync("/api/core/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await procurementClient.GetAsync(salesPath)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await procurementClient.GetAsync(project)).StatusCode);

        var grant = await scenario.Db.Set<ProcurementProjectGrant>().SingleAsync(row => row.UserId == procurement.Id
            && row.Action == ProcurementAction.ProjectRead);
        grant.Revoke(scenario.OperatorId, DateTimeOffset.UtcNow);
        await scenario.Db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await procurementClient.GetAsync(project)).StatusCode);
        Assert.Equal(scenario.OperatorId, grant.RevokedBy);

        var enrollment = await scenario.Db.Set<ProcurementEnrollment>().SingleAsync(row => row.UserId == procurement.Id);
        enrollment.Revoke(scenario.OperatorId, DateTimeOffset.UtcNow);
        await scenario.Db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await procurementClient.GetAsync(project)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await procurementClient.GetAsync(salesPath)).StatusCode);
        await using var disabled = scenario.Host.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Procurement:AccessEnabled"] = "false"
            })));
        using var disabledClient = await scenario.Login(procurement, disabled);
        Assert.Equal(HttpStatusCode.NotFound, (await disabledClient.GetAsync(project)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await disabledClient.GetAsync(salesPath)).StatusCode);
    }

    [Fact]
    public async Task Database_rejects_duplicate_grants_self_issuance_and_unreviewed_identity_claims()
    {
        await using var scenario = await Scenario.Create(fixture);
        var user = await scenario.AddUser();
        await scenario.Grant(user, scenario.Project, ProcurementAction.ProjectRead);
        var duplicate = NewGrant(user, scenario.Project, ProcurementAction.ProjectRead, scenario.OperatorId);
        scenario.Db.Add(duplicate);
        await Reject(scenario.Db, PostgresErrorCodes.UniqueViolation);

        var escalation = NewGrant(user, scenario.Project, ProcurementAction.ProjectAccessManage, user.Id);
        scenario.Db.Add(escalation);
        await Reject(scenario.Db, PostgresErrorCodes.CheckViolation);

        var source = new SourceRecord { Id = Guid.NewGuid(), SourceSystem = "proc-fixture", SourceDataset = "synthetic",
            Generation = "1", Collection = "actors", ExternalId = "actor-1", SourceVersion = "1", Disposition = "recorded",
            ObservedAt = DateTimeOffset.UtcNow };
        scenario.Db.Add(source);
        await scenario.Db.SaveChangesAsync();
        scenario.Db.Add(new LegacyIdentityLink { Id = Guid.NewGuid(), SourceRecordId = source.Id, SourceSystem = source.SourceSystem,
            SourceSubject = source.ExternalId, Status = LegacyIdentityStatus.Verified, ErpUserId = user.Id });
        await Reject(scenario.Db, PostgresErrorCodes.CheckViolation);
        scenario.Db.Add(new LegacyIdentityLink { Id = Guid.NewGuid(), SourceRecordId = source.Id, SourceSystem = source.SourceSystem,
            SourceSubject = source.ExternalId, Status = LegacyIdentityStatus.HistoricalOnly, HistoricalActorReference = "historical-1" });
        await scenario.Db.SaveChangesAsync();
        Assert.Null((await scenario.Db.Set<LegacyIdentityLink>().SingleAsync()).ErpUserId);
    }

    [Fact]
    public async Task Existing_p02_database_upgrades_without_new_grants_or_overwriting_project_data()
    {
        var target = await fixture.CreateDatabase();
        await using var before = target.Context();
        await before.GetService<IMigrator>().MigrateAsync("20261224035347_ProcurementFoundation");
        var project = new Project { Id = Guid.NewGuid(), CompanyId = Guid.NewGuid(), Name = "P02 synthetic", Code = "P02" };
        await ProcurementTestDatabase.SeedOriginalProject(before, project);
        Assert.Single(await before.Database.GetAppliedMigrationsAsync());

        Assert.Equal(0, await target.Migrate());
        Assert.Equal(0, await target.Migrate());
        await using var after = target.Context();
        Assert.Equal(after.Database.GetMigrations(), await after.Database.GetAppliedMigrationsAsync());
        Assert.Equal(project.Name, await after.Set<Project>().Where(row => row.Id == project.Id).Select(row => row.Name).SingleAsync());
        Assert.Empty(await after.Set<ProcurementEnrollment>().ToArrayAsync());
        Assert.Empty(await after.Set<LegacyIdentityLink>().ToArrayAsync());
    }

    private static async Task Reject(ProcurementDbContext db, string state)
    {
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(state, Assert.IsType<PostgresException>(error.InnerException).SqlState);
        db.ChangeTracker.Clear();
    }

    private static ClaimsPrincipal Actor(Guid id) => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, id.ToString()), new Claim("mustChange", "false")], "synthetic-contract"));

    private static ProcurementProjectGrant NewGrant(CoreUser user, Project project, ProcurementAction action,
        Guid operatorId, ProcurementReach reach = ProcurementReach.Project) => new()
    {
        Id = Guid.NewGuid(), UserId = user.Id, ProjectId = project.Id, CompanyId = project.CompanyId,
        BusinessUnitId = project.BusinessUnitId, Action = action, Reach = reach, GrantedBy = operatorId, GrantedAt = DateTimeOffset.UtcNow
    };

    internal sealed class Scenario(FoundationDbContext core, ProcurementDbContext db,
        WebApplicationFactory<Program> host, string? browserConnectionString) : IAsyncDisposable
    {
        public FoundationDbContext Core { get; } = core;
        public ProcurementDbContext Db { get; } = db;
        public WebApplicationFactory<Program> Host { get; } = host;
        public Guid OperatorId { get; } = Guid.NewGuid();
        internal string Password { get; } = Guid.NewGuid().ToString("N");
        public BusinessUnit Unit { get; private set; } = null!;
        public Project Project { get; private set; } = null!;
        public Project OtherProject { get; private set; } = null!;
        public Project OtherBuProject { get; private set; } = null!;
        public Project OtherCompanyProject { get; private set; } = null!;

        public static async Task<Scenario> Create(ProcurementFixture fixture, bool sales = false, int? browserPort = null,
            IReadOnlyDictionary<string, string?>? settings = null, bool seedProjects = true)
        {
            var target = await fixture.CreateDatabase();
            Assert.Equal(0, await target.Migrate());
            // Match the deployed API's bounded pool. Direct fixture queries still use unpooled connections.
            var browserConnection = browserPort.HasValue
                ? new NpgsqlConnectionStringBuilder(target.ConnectionString) { Pooling = true, MaxPoolSize = 12 }.ConnectionString
                : null;
            var core = new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>()
                .UseNpgsql(target.ConnectionString).Options);
            await core.Database.MigrateAsync();
            if (sales)
            {
                await using var context = new SalesDbContext(new DbContextOptionsBuilder<SalesDbContext>()
                    .UseNpgsql(target.ConnectionString, options => options.MigrationsHistoryTable("__SalesMigrationsHistory", "sales")).Options);
                await context.Database.MigrateAsync();
            }
            if (settings?.GetValueOrDefault("Procurement:NotificationsEnabled") == "true")
            {
                await using var notifications = new Intech.Notifications.NotificationDbContext(new DbContextOptionsBuilder<Intech.Notifications.NotificationDbContext>()
                    .UseNpgsql(target.ConnectionString, opts => opts.MigrationsHistoryTable("__NotificationMigrationsHistory", "notifications")).Options);
                await notifications.Database.MigrateAsync();
            }
            var host = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                if (browserPort is { } port) builder.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, port));
                builder.UseEnvironment("Test").ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:Postgres"] = browserConnection ?? target.ConnectionString,
                        ["Redis:Enabled"] = "false",
                        ["Procurement:AccessEnabled"] = "true"
                    });
                    if (settings is not null) config.AddInMemoryCollection(settings);
                });
            });
            if (browserPort.HasValue) host.UseKestrel(browserPort.Value);
            var scenario = new Scenario(core, target.Context(), host, browserConnection);
            var company = new Company { Code = "P3-A", Name = "Synthetic A" };
            var otherCompany = new Company { Code = "P3-B", Name = "Synthetic B" };
            scenario.Unit = new BusinessUnit { CompanyId = company.Id, Code = "MAIN", Name = "Synthetic unit" };
            var otherUnit = new BusinessUnit { CompanyId = company.Id, Code = "OTHER", Name = "Other unit" };
            core.AddRange(company, otherCompany, scenario.Unit, otherUnit);
            await core.SaveChangesAsync();
            Project CreateProject(Company owner, BusinessUnit? unit, string code) => new()
            { Id = Guid.NewGuid(), CompanyId = owner.Id, BusinessUnitId = unit?.Id, Code = code, Name = code };
            scenario.Project = CreateProject(company, scenario.Unit, "P3-01");
            scenario.OtherProject = CreateProject(company, scenario.Unit, "P3-02");
            scenario.OtherBuProject = CreateProject(company, otherUnit, "P3-03");
            scenario.OtherCompanyProject = CreateProject(otherCompany, null, "P3-04");
            if (seedProjects)
            {
                scenario.Db.AddRange(scenario.Project, scenario.OtherProject, scenario.OtherBuProject, scenario.OtherCompanyProject);
                await scenario.Db.SaveChangesAsync();
            }
            return scenario;
        }

        public async Task<CoreUser> AddUser(string role = "viewer", bool mustChange = false)
        {
            var name = "p3-" + Guid.NewGuid().ToString("N");
            var user = new CoreUser { Username = name, NormalizedUsername = name.ToUpperInvariant(),
                DisplayName = "Synthetic Procurement", Role = role, MustChangePassword = mustChange };
            Core.AddRange(user, new Credential { UserId = user.Id, Hash = Passwords.Hash(user, Password) },
                new Membership { UserId = user.Id, CompanyId = Unit.CompanyId, BusinessUnitId = Unit.Id });
            await Core.SaveChangesAsync();
            return user;
        }

        public async Task<HttpClient> Login(CoreUser user, WebApplicationFactory<Program>? host = null)
        {
            var client = (host ?? Host).CreateClient();
            await CoreFixture.Csrf(client);
            using var response = await client.PostAsJsonAsync("/api/auth/login", new { username = user.Username, password = Password });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return client;
        }

        public async Task Enroll(CoreUser user, bool procurementOnly = false)
        {
            Db.Add(new ProcurementEnrollment { UserId = user.Id, ProcurementOnly = procurementOnly,
                GrantedBy = OperatorId, GrantedAt = DateTimeOffset.UtcNow });
            await Db.SaveChangesAsync();
        }

        public Task Grant(CoreUser user, Project project, params ProcurementAction[] actions) =>
            Grant(user, project, ProcurementReach.Project, actions);

        public Task Grant(CoreUser user, Project project, ProcurementAction action, ProcurementReach reach) =>
            Grant(user, project, reach, action);

        private async Task Grant(CoreUser user, Project project, ProcurementReach reach, params ProcurementAction[] actions)
        {
            if (!await Db.Set<ProcurementEnrollment>().AnyAsync(row => row.UserId == user.Id))
                await Enroll(user);
            Db.AddRange(actions.Select(action => NewGrant(user, project, action, OperatorId, reach)));
            await Db.SaveChangesAsync();
        }

        public async Task<(Proposal Proposal, ProposalRevision Revision, EvaluationRevision Evaluation)> Purchase(Project project, Guid createdBy)
        {
            var proposal = new Proposal { Id = Guid.NewGuid(), ProjectId = project.Id };
            var revision = new ProposalRevision { Id = Guid.NewGuid(), ProposalId = proposal.Id, Revision = 1, RecordedBy = createdBy };
            var evaluation = new Evaluation { Id = Guid.NewGuid(), ProposalId = proposal.Id };
            var priced = new EvaluationRevision { Id = Guid.NewGuid(), EvaluationId = evaluation.Id,
                ProposalRevisionId = revision.Id, ProposalId = proposal.Id, Revision = 1 };
            Db.AddRange(proposal, revision, evaluation, priced, new SupplierQuote { Id = Guid.NewGuid(),
                EvaluationRevisionId = priced.Id, ProposalRevisionId = revision.Id, SupplierSnapshot = "Synthetic", Total = 125 });
            await Db.SaveChangesAsync();
            return (proposal, revision, priced);
        }

        public async Task<StoredFile> File(Guid owner, string resource)
        {
            var file = new StoredFile { OwnerId = owner, CompanyId = Unit.CompanyId, BusinessUnitId = Unit.Id,
                ResourceType = resource, Name = "synthetic.pdf", ContentType = "application/pdf", State = "Ready",
                ObjectKey = "synthetic/" + Guid.NewGuid().ToString("N") };
            Core.Add(file);
            await Core.SaveChangesAsync();
            return file;
        }

        public async ValueTask DisposeAsync()
        {
            await Host.DisposeAsync();
            if (browserConnectionString is not null)
            {
                await using var connection = new NpgsqlConnection(browserConnectionString);
                NpgsqlConnection.ClearPool(connection);
            }
            await Db.DisposeAsync();
            await Core.DisposeAsync();
        }
    }
}
