using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Intech.BuildingBlocks.Core;
using Intech.Procurement;
using Intech.Procurement.Domain;
using Intech.Sales.Application;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Intech.IntegrationTests;

/// <summary>Access rules confirmed by the business on 29/12/2026.</summary>
[Trait("Category", "Docker")]
public sealed class OfficialProcurementRuleTests(ProcurementFixture fixture) : IClassFixture<ProcurementFixture>
{
    [Fact]
    public async Task Board_member_role_covers_projects_of_every_company_without_signing_or_administration()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var director = await scenario.AddUser(role: "director");
        var board = await scenario.AddUser();
        var titleOnly = await scenario.AddUser();
        titleOnly.DisplayName = "Ban Giám đốc";
        await scenario.Enroll(board);
        await scenario.Enroll(titleOnly);
        using var admin = await scenario.Login(director);
        using var member = await scenario.Login(board);
        using var titled = await scenario.Login(titleOnly);
        await CoreFixture.Csrf(admin);
        var created = await admin.PostAsJsonAsync("/api/core/scoped-roles/procurement",
            new { Code = "board", Name = "Ban Giám đốc", Permissions = new[] { "project.read", "proposal.read", "contract.read" }, Active = true });
        var role = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        object Body(string? token = null) => new { RoleId = role, ProjectIds = Array.Empty<Guid>(), UserIds = new[] { board.Id, director.Id }, PreviewToken = token, AllProjects = true };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/core/project-access/preview",
            new { RoleId = role, ProjectIds = new[] { scenario.Project.Id }, UserIds = new[] { board.Id }, AllProjects = true })).StatusCode);
        var preview = await (await admin.PostAsJsonAsync("/api/core/project-access/preview", Body())).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, preview.GetProperty("added").GetInt32());
        Assert.Equal(1, preview.GetProperty("blocked").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await member.GetAsync($"/api/procurement/projects/{scenario.OtherCompanyProject.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/api/core/project-access/assign", Body(preview.GetProperty("token").GetString()))).StatusCode);

        foreach (var project in new[] { scenario.Project, scenario.OtherProject, scenario.OtherBuProject, scenario.OtherCompanyProject })
        {
            Assert.Equal(HttpStatusCode.OK, (await member.GetAsync($"/api/procurement/projects/{project.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await titled.GetAsync($"/api/procurement/projects/{project.Id}")).StatusCode);
        }
        var access = new ProcurementAccess(scenario.Db, scenario.Core, TimeProvider.System);
        Assert.Equal(["ContractValueRead", "ProjectRead", "ProposalRead"], (await access.WorkspaceActions(board.Id, default))
            .Select(row => row.Action.ToString()).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/core/account-directory")).StatusCode);

        var overview = await admin.GetFromJsonAsync<JsonElement>("/api/core/project-access");
        var everywhere = Assert.Single(overview.GetProperty("everywhere").EnumerateArray());
        Assert.True(everywhere.GetProperty("effective").GetBoolean());
        var roles = await admin.GetFromJsonAsync<JsonElement>($"/api/core/users/{board.Id}/procurement-roles");
        Assert.True(Assert.Single(roles.GetProperty("items").EnumerateArray()).GetProperty("allProjects").GetBoolean());
        using var revoke = new HttpRequestMessage(HttpMethod.Delete, $"/api/core/users/{board.Id}/procurement-roles/{everywhere.GetProperty("id").GetGuid()}");
        revoke.Headers.TryAddWithoutValidation("If-Match", "\"" + roles.GetProperty("version").GetInt64() + "\"");
        Assert.Equal(HttpStatusCode.NoContent, (await admin.SendAsync(revoke)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await member.GetAsync($"/api/procurement/projects/{scenario.OtherCompanyProject.Id}")).StatusCode);
    }

    [Fact]
    public async Task Purchasing_staff_reach_every_record_of_granted_projects_only()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var buyer = await scenario.AddUser();
        var writer = await scenario.AddUser();
        var granted = await scenario.Purchase(scenario.Project, writer.Id);
        var outside = await scenario.Purchase(scenario.OtherProject, writer.Id);
        await scenario.Grant(buyer, scenario.Project, ProcurementAction.ProposalRead, ProcurementReach.Assigned);
        await scenario.Grant(buyer, scenario.Project, ProcurementAction.EvaluationWrite, ProcurementReach.Assigned);
        await scenario.Grant(buyer, scenario.Project, ProcurementAction.EvaluationApprove, ProcurementReach.Assigned);
        using var client = await scenario.Login(buyer);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/procurement/proposals/{granted.Proposal.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/procurement/proposals/{outside.Proposal.Id}")).StatusCode);
        var access = new ProcurementAccess(scenario.Db, scenario.Core, TimeProvider.System);
        Assert.False(await access.CanAssignSigner(buyer.Id, scenario.Project.Id, ProcurementAction.EvaluationApprove, default));
        Assert.True(await access.CanAssignBuyer(buyer.Id, scenario.Project.Id, default));
    }

    [Fact]
    public async Task Contract_value_needs_its_own_right_and_prices_stay_independent()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var project = await scenario.Db.Set<Project>().SingleAsync(row => row.Id == scenario.Project.Id);
        project.ContractAfterVat = 1000m;
        await scenario.Db.SaveChangesAsync();
        var priced = await scenario.AddUser();
        await scenario.Grant(priced, scenario.Project, ProcurementAction.ProjectRead, ProcurementAction.PriceRead);
        using var client = await scenario.Login(priced);
        var path = $"/api/procurement/projects/{scenario.Project.Id}";
        Assert.Equal(JsonValueKind.Null, (await client.GetFromJsonAsync<JsonElement>(path)).GetProperty("contractAfterVat").ValueKind);
        await scenario.Grant(priced, scenario.Project, ProcurementAction.ContractValueRead);
        Assert.Equal(1000m, (await client.GetFromJsonAsync<JsonElement>(path)).GetProperty("contractAfterVat").GetDecimal());
    }

    [Fact]
    public async Task Receipt_belongs_to_the_requester_the_project_administrator_or_anyone_when_the_requester_left()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var requester = await scenario.AddUser();
        var holder = await scenario.AddUser();
        var manager = await scenario.AddUser();
        var purchase = await scenario.Purchase(scenario.Project, requester.Id);
        await scenario.Grant(requester, scenario.Project, ProcurementAction.ProposalRead, ProcurementReach.Owner);
        await scenario.Grant(holder, scenario.Project, ProcurementAction.ProposalRead, ProcurementAction.ReceiptConfirm);
        await scenario.Grant(manager, scenario.Project, ProcurementAction.ProposalRead, ProcurementAction.ReceiptConfirm, ProcurementAction.ProjectAccessManage);
        var access = new ProcurementAccess(scenario.Db, scenario.Core, TimeProvider.System);
        Task<bool> Can(CoreUser user) => access.CanConfirmReceipt(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.Id.ToString())], "test")), purchase.Proposal.Id, default);
        Assert.True(await Can(requester));
        Assert.False(await Can(holder));
        Assert.True(await Can(manager));
        (await scenario.Core.Users.AsTracking().SingleAsync(row => row.Id == requester.Id)).Active = false;
        await scenario.Core.SaveChangesAsync();
        Assert.True(await Can(holder));
        Assert.False(await Can(requester));
    }
}

[Trait("Category", "Docker")]
public sealed class OfficialSalesRuleTests(CoreFixture f) : IClassFixture<CoreFixture>, IAsyncLifetime
{
    public async Task InitializeAsync()
    {
        await using var db = new SalesDbContext(new DbContextOptionsBuilder<SalesDbContext>()
            .UseNpgsql(f.Pg.GetConnectionString(), options => options.MigrationsHistoryTable("__SalesMigrationsHistory", "sales")).Options);
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Sales_staff_take_an_unassigned_opportunity_once_and_cannot_touch_one_held_by_a_colleague()
    {
        var owner = await f.User();
        var taker = await f.User();
        var viewer = await f.User("viewer");
        using var own = await f.Client(owner.Username, f.Initial);
        using var client = await f.Client(taker.Username, f.Initial);
        using var readOnly = await f.Client(viewer.Username, f.Initial);
        var customer = (await (await own.PostAsJsonAsync("/api/sales/customers", SalesPlatformTests.CustomerInput(taker.Id) with { TaxCode = "0000000981" }))
            .Content.ReadFromJsonAsync<Customer>())!;
        Assert.Equal(taker.Id, customer.OwnerId);
        var opportunity = (await (await own.PostAsJsonAsync("/api/sales/opportunities", SalesPlatformTests.OpportunityInput(customer, owner.Id)))
            .Content.ReadFromJsonAsync<Opportunity>())!;
        var path = "/api/sales/opportunities/" + opportunity.Id;
        async Task<HttpResponseMessage> Take(HttpClient who, Guid to, long version) =>
            await SalesPlatformTests.Command(who, HttpMethod.Post, path + "/reassign", new ReassignInput(to, ""), version);
        Assert.Equal(HttpStatusCode.Forbidden, (await Take(client, taker.Id, opportunity.Version)).StatusCode);

        await using (var core = f.Db())
            await core.Database.ExecuteSqlInterpolatedAsync($"UPDATE sales.opportunities SET \"OwnerId\" = NULL, \"LegacyId\" = 'synthetic-unassigned' WHERE \"Id\" = {opportunity.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, (await Take(readOnly, viewer.Id, opportunity.Version)).StatusCode);
        var capabilities = await client.GetFromJsonAsync<JsonElement>("/api/sales/capabilities?opportunityId=" + opportunity.Id);
        Assert.True(capabilities.GetProperty("canReassign").GetBoolean());
        var taken = await Take(client, taker.Id, opportunity.Version);
        Assert.Equal(HttpStatusCode.OK, taken.StatusCode);
        var version = (await taken.Content.ReadFromJsonAsync<Opportunity>())!.Version;
        Assert.Equal(HttpStatusCode.Forbidden, (await Take(own, owner.Id, version)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Take(client, owner.Id, version)).StatusCode);
    }

    [Fact]
    public async Task Sales_administrator_manages_every_company_in_sales_and_nothing_else()
    {
        var other = CoreBootstrap.CompanyId("INSTI");
        var local = await f.User();
        var remote = await f.User(company: other);
        await using (var db = f.Db())
        {
            db.SalesAccess.Add(new SalesModuleAccess { UserId = local.Id, Enabled = true, Role = "admin" });
            await db.SaveChangesAsync();
            var seats = await SalesIdentity.Seats(db).Where(row => row.UserId == local.Id).ToArrayAsync();
            Assert.Equal(await db.Companies.CountAsync(row => row.Active), seats.Length);
            Assert.All(seats, row => Assert.True(row.Role == "admin" && row.BusinessUnitId == null));
        }
        using var client = await f.Client(local.Username, f.Initial);
        var input = SalesPlatformTests.CustomerInput(remote.Id, other) with { TaxCode = "0000000982" };
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/sales/customers", input)).StatusCode);
        var lookups = await client.GetFromJsonAsync<JsonElement>("/api/sales/lookups");
        Assert.Contains(lookups.GetProperty("companies").EnumerateArray(), row => row.GetProperty("id").GetGuid() == other);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/core/account-directory")).StatusCode);
        var session = await client.GetFromJsonAsync<JsonElement>("/api/auth/me");
        Assert.True(session.GetProperty("moduleAccess").GetProperty("sales").GetBoolean());
        Assert.False(session.GetProperty("moduleAccess").GetProperty("procurement").GetBoolean());
    }
}
