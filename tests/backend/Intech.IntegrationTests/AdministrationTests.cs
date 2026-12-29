using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Intech.BuildingBlocks.Core;
using Intech.Procurement.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Intech.IntegrationTests;

[Trait("Category", "Docker")]
public sealed class AdministrationTests(ProcurementFixture fixture) : IClassFixture<ProcurementFixture>
{
    [Fact]
    public async Task Group_role_assignment_requires_a_current_preview_and_skips_ineligible_accounts()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var director = await scenario.AddUser(role: "director");
        var employee = await scenario.AddUser();
        var outsider = await scenario.AddUser();
        await scenario.Enroll(employee, procurementOnly: true);
        await scenario.Grant(employee, scenario.OtherProject, ProcurementAction.PriceRead);
        using var admin = await scenario.Login(director);
        using var staff = await scenario.Login(employee);
        await CoreFixture.Csrf(admin);
        await CoreFixture.Csrf(staff);
        var created = await admin.PostAsJsonAsync("/api/core/scoped-roles/procurement",
            new { Code = "qa-group", Name = "QA group", Permissions = new[] { "price.read", "proposal.read" }, Active = true });
        var role = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        object Body(string? token = null) => new { RoleId = role, ProjectIds = new[] { scenario.Project.Id, scenario.OtherProject.Id },
            UserIds = new[] { employee.Id, outsider.Id }, PreviewToken = token };
        async Task<JsonElement> Preview()
        {
            var response = await admin.PostAsJsonAsync("/api/core/project-access/preview", Body());
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await response.Content.ReadFromJsonAsync<JsonElement>();
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsJsonAsync("/api/core/project-access/preview", Body())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/core/project-access")).StatusCode);
        var preview = await Preview();
        Assert.Equal(2, preview.GetProperty("added").GetInt32());
        Assert.Equal(2, preview.GetProperty("blocked").GetInt32());
        var known = Assert.Single(preview.GetProperty("items").EnumerateArray(), row => row.GetProperty("userId").GetGuid() == employee.Id
            && row.GetProperty("projectId").GetGuid() == scenario.OtherProject.Id);
        Assert.Equal(["proposal.read"], known.GetProperty("addedPermissions").EnumerateArray().Select(row => row.GetString()));
        Assert.All(preview.GetProperty("items").EnumerateArray().Where(row => row.GetProperty("userId").GetGuid() == outsider.Id),
            row => Assert.Equal("not_enrolled", row.GetProperty("reason").GetString()));

        Assert.Equal(HttpStatusCode.PreconditionFailed, (await admin.PostAsJsonAsync("/api/core/project-access/assign", Body())).StatusCode);
        var stale = preview.GetProperty("token").GetString();
        await scenario.Grant(employee, scenario.Project, ProcurementAction.PriceRead);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await admin.PostAsJsonAsync("/api/core/project-access/assign", Body(stale))).StatusCode);
        Assert.False(await scenario.Core.ScopedRoleAssignments.AnyAsync());

        var token = (await Preview()).GetProperty("token").GetString();
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/api/core/project-access/assign", Body(token))).StatusCode);
        Assert.Equal(2, await scenario.Core.ScopedRoleAssignments.CountAsync(row => row.UserId == employee.Id));
        Assert.False(await scenario.Core.ScopedRoleAssignments.AnyAsync(row => row.UserId == outsider.Id));
        Assert.Equal(2, await scenario.Core.AuditEvents.CountAsync(row => row.Action == "identity.scoped_role_assigned" && row.ResourceId == employee.Id));
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await admin.PostAsJsonAsync("/api/core/project-access/assign", Body(token))).StatusCode);

        var overview = await admin.GetFromJsonAsync<JsonElement>("/api/core/project-access");
        var project = Assert.Single(overview.GetProperty("projects").EnumerateArray(), row => row.GetProperty("id").GetGuid() == scenario.Project.Id);
        var person = Assert.Single(project.GetProperty("people").EnumerateArray());
        Assert.True(person.GetProperty("effective").GetBoolean());
        Assert.Equal("QA group", Assert.Single(person.GetProperty("roles").EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal(["price.read", "proposal.read"], person.GetProperty("permissions").EnumerateArray().Select(row => row.GetString()));
    }

    [Fact]
    public async Task Audit_search_filters_hides_secrets_and_keeps_company_scope()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var director = await scenario.AddUser(role: "director");
        var manager = await scenario.AddUser(role: "admin");
        var employee = await scenario.AddUser();
        scenario.Core.Memberships.RemoveRange(await scenario.Core.Memberships.Where(row => row.UserId == manager.Id).ToArrayAsync());
        scenario.Core.Memberships.Add(new Membership { UserId = manager.Id, CompanyId = scenario.Project.CompanyId });
        scenario.Core.AuditEvents.AddRange(
            new AuditEvent { Action = "user_updated", ResourceType = "user", ResourceId = employee.Id, ActorId = director.Id, CompanyId = scenario.Project.CompanyId,
                Details = """{"before":{"role":"viewer","apiToken":"synthetic-hidden"},"changedFields":["credential"]}""" },
            new AuditEvent { Action = "project.update", ResourceType = "procurement", ActorId = director.Id, CompanyId = scenario.OtherCompanyProject.CompanyId, Outcome = "denied" });
        await scenario.Core.SaveChangesAsync();
        using var admin = await scenario.Login(director);
        using var scoped = await scenario.Login(manager);
        using var staff = await scenario.Login(employee);
        const string search = "/api/core/audit/search";

        var body = await admin.GetStringAsync($"{search}?module=accounts&action=user_updated&userId={employee.Id}");
        Assert.DoesNotContain("synthetic-hidden", body, StringComparison.Ordinal);
        var item = Assert.Single(JsonDocument.Parse(body).RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(director.DisplayName, item.GetProperty("actor").GetProperty("name").GetString());
        Assert.Equal("credential", item.GetProperty("details").GetProperty("changedFields")[0].GetString());
        var denied = await admin.GetFromJsonAsync<JsonElement>($"{search}?module=procurement&outcome=denied&size=1");
        Assert.Equal(1, denied.GetProperty("total").GetInt32());
        var visible = await scoped.GetFromJsonAsync<JsonElement>(search);
        Assert.All(visible.GetProperty("items").EnumerateArray(), row => Assert.Equal("Synthetic A", row.GetProperty("company").GetString()));
        Assert.Equal(1, visible.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync(search)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync(search + "?module=unknown")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync(search + "?size=500")).StatusCode);

        var summary = await admin.GetFromJsonAsync<JsonElement>("/api/core/administration/summary");
        Assert.Equal(2, summary.GetProperty("companies").GetInt32());
        Assert.Equal(3, summary.GetProperty("activeSessions").GetInt32());
        Assert.Equal(1, (await scoped.GetFromJsonAsync<JsonElement>("/api/core/administration/summary")).GetProperty("companies").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/core/administration/summary")).StatusCode);
    }
}
