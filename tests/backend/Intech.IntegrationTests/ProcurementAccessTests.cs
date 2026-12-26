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
    [Theory]
    [InlineData("viewer")]
    [InlineData("director")]
    public async Task Scoped_proposal_author_can_create_draft_without_permission_to_edit_other_proposals(string role)
    {
        await using var scenario = await Scenario.Create(fixture);
        var employee = await scenario.AddUser(role: role);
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
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(proposal)).StatusCode);
        scenario.Db.Add(new ProposalBuyer { ProposalId = purchase.Proposal.Id, BuyerId = user.Id });
        await scenario.Db.SaveChangesAsync();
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
