using System.Net;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using Intech.BuildingBlocks.Core;
using Intech.Notifications;
using Intech.Procurement.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Intech.IntegrationTests;

[Trait("Category", "Docker")]
public sealed class ProcurementSharedServicesTests(ProcurementFixture fixture) : IClassFixture<ProcurementFixture>
{
    internal static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO0l8m0AAAAASUVORK5CYII=");

    [Fact]
    public async Task Private_document_and_signature_bytes_survive_history_and_are_checked_against_the_exact_parent()
    {
        await using var storage = new ProcurementStorageFixture();
        await storage.Start();
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture, settings: storage.Settings);
        var project = scenario.Project;
        var author = await scenario.AddUser();
        var denied = await scenario.AddUser();
        await scenario.Grant(author, project, ProcurementAction.ProposalRead, ProcurementAction.ProposalWrite,
            ProcurementAction.AttachmentRead, ProcurementAction.AttachmentWrite, ProcurementAction.SignatureWrite, ProcurementAction.SignatureRead);
        await scenario.Grant(denied, scenario.OtherProject, ProcurementAction.ProposalRead, ProcurementAction.AttachmentRead, ProcurementAction.SignatureRead);
        var parent = await scenario.Purchase(project, author.Id);
        var other = await scenario.Purchase(scenario.OtherProject, denied.Id);
        using var client = await scenario.Login(author);
        using var outside = await scenario.Login(denied);
        await CoreFixture.Csrf(client);
        await CoreFixture.Csrf(outside);
        var route = $"/api/procurement/projects/{project.Id}/documents/proposal/{parent.Revision.Id}";
        var bytes = "%PDF-1.4\nProcurement synthetic document\n%%EOF"u8.ToArray();
        var document = await Reserve(client, route, bytes, "application/pdf", "test.pdf");
        using var bad = await Upload(client, route, document, new byte[bytes.Length], "application/pdf");
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var intent = Guid.NewGuid();
        using var uploaded = await Upload(client, route, document, bytes, "application/pdf", intent);
        uploaded.EnsureSuccessStatusCode();
        using var replay = await Upload(client, route, document, bytes, "application/pdf", intent);
        replay.EnsureSuccessStatusCode();
        var content = route + "/" + document + "/content";
        Assert.Equal(bytes, await client.GetByteArrayAsync(content));
        Assert.Equal(HttpStatusCode.NotFound, (await outside.GetAsync(content)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outside.GetAsync($"/api/procurement/projects/{scenario.OtherProject.Id}/documents/proposal/{other.Revision.Id}/{document}/content")).StatusCode);
        using var anonymous = new HttpClient();
        using var privateObject = await anonymous.GetAsync(storage.Endpoint + "/" + storage.Bucket + "/procurement/" + document.ToString("N"));
        Assert.Contains(privateObject.StatusCode, new[] { HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized });
        using var archive = await Send(client, HttpMethod.Put, route + "/" + document + "/archive", new { expectedVersion = 1, confirm = true });
        archive.EnsureSuccessStatusCode();
        Assert.Equal(bytes, await client.GetByteArrayAsync(content));
        var draft = await Reserve(client, route, bytes, "application/pdf", "pending.pdf");
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(route + "/" + draft + "/content")).StatusCode);
        using var abandoned = await Send(client, HttpMethod.Post, route + "/" + draft + "/abandon", new { expectedVersion = 0, confirm = true });
        abandoned.EnsureSuccessStatusCode();

        var signatures = $"/api/procurement/projects/{project.Id}/documents/signature/{author.Id}";
        var first = await Reserve(client, signatures, Png, "image/png", "signature.png");
        using var stored = await Upload(client, signatures, first, Png, "image/png");
        stored.EnsureSuccessStatusCode();
        var round = new ApprovalRound { Id = Guid.NewGuid(), ProposalRevisionId = parent.Revision.Id, Workflow = "proposal",
            SubmittedAt = DateTimeOffset.UtcNow, SubmittedBy = author.Id, SubmitterSignatureAssetId = first };
        scenario.Db.Add(round);
        await scenario.Db.SaveChangesAsync();
        var alternative = Png.ToArray();
        alternative[^1] ^= 1;
        var replacement = await Reserve(client, signatures, alternative, "image/png", "signature-new.png");
        using var newer = await Upload(client, signatures, replacement, alternative, "image/png");
        newer.EnsureSuccessStatusCode();
        var rendered = $"/api/procurement/projects/{project.Id}/approval-rounds/{round.Id}/signatures";
        Assert.Equal(Png, await client.GetByteArrayAsync(rendered + "/" + first));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(rendered + "/" + replacement)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outside.GetAsync(rendered + "/" + first)).StatusCode);
        Assert.Equal(1, await scenario.Core.AuditEvents.CountAsync(row => row.Action == "document.upload" && row.ResourceId == document));
        Assert.True(await scenario.Core.AuditEvents.AnyAsync(row => row.Action == "document.archive" && row.ResourceId == document
            && row.ActorId == author.Id && row.CompanyId == project.CompanyId && row.CorrelationId != ""));
    }

    [Fact]
    public async Task Account_signature_is_private_reusable_across_companies_and_keeps_signed_bytes()
    {
        await using var storage = new ProcurementStorageFixture();
        await storage.Start();
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture, settings: storage.Settings);
        var signer = await scenario.AddUser();
        var peer = await scenario.AddUser();
        await scenario.Enroll(signer);
        await scenario.Enroll(peer);
        using var owner = await scenario.Login(signer);
        using var other = await scenario.Login(peer);
        await CoreFixture.Csrf(owner);
        await CoreFixture.Csrf(other);
        const string path = "/api/procurement/my-signatures";
        var first = await Reserve(owner, path, Png, "image/png", "account-signature.png");
        using var forbidden = await Upload(other, path, first, Png, "image/png");
        Assert.Equal(HttpStatusCode.NotFound, forbidden.StatusCode);
        using var stored = await Upload(owner, path, first, Png, "image/png");
        stored.EnsureSuccessStatusCode();
        Assert.Equal(Png, await owner.GetByteArrayAsync($"{path}/{first}/content"));
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"{path}/{first}/content")).StatusCode);
        Assert.Equal(0, (await other.GetFromJsonAsync<JsonElement>(path)).GetArrayLength());
        Assert.Null((await scenario.Core.Files.SingleAsync(row => row.Id == first)).CompanyId);

        var secondCompany = scenario.OtherCompanyProject;
        scenario.Core.Add(new Membership { UserId = signer.Id, CompanyId = secondCompany.CompanyId });
        await scenario.Core.SaveChangesAsync();
        var signatures = new List<string>();
        foreach (var project in new[] { scenario.Project, secondCompany })
        {
            await scenario.Grant(signer, project, ProcurementAction.ProposalSignController,
                ProcurementAction.ProposalRead, ProcurementAction.SignatureRead);
            await scenario.Grant(peer, project, ProcurementAction.ProposalSignController);
            var purchase = await scenario.Purchase(project, peer.Id);
            var round = new ApprovalRound { Id = Guid.NewGuid(), ProposalRevisionId = purchase.Revision.Id, Workflow = "proposal",
                SubmittedAt = DateTimeOffset.UtcNow, SubmittedBy = peer.Id };
            var step = new ApprovalStep { Id = Guid.NewGuid(), RoundId = round.Id, Position = 0,
                AssigneeId = signer.Id, RoleSnapshot = "Kiểm soát viên" };
            scenario.Db.AddRange(round, step, new ApprovalStep { RoundId = round.Id, Position = 1,
                AssigneeId = Guid.NewGuid(), RoleSnapshot = "Chỉ huy trưởng" },
                new ApprovalStep { RoundId = round.Id, Position = 2, AssigneeId = Guid.NewGuid(), RoleSnapshot = "Giám đốc" });
            await scenario.Db.SaveChangesAsync();
            var evidence = await owner.GetFromJsonAsync<JsonElement>($"/api/procurement/projects/{project.Id}/my-evidence?kind=signature");
            Assert.Equal(first, Assert.Single(evidence.EnumerateArray()).GetProperty("id").GetGuid());
            Assert.Equal("image/png", evidence[0].GetProperty("contentType").GetString());
            var preview = $"/api/procurement/projects/{project.Id}/my-evidence/{first}/image?kind=signature";
            using var inline = await owner.GetAsync(preview);
            Assert.Equal(HttpStatusCode.OK, inline.StatusCode);
            Assert.Equal("image/png", inline.Content.Headers.ContentType?.MediaType);
            Assert.Null(inline.Content.Headers.ContentDisposition);
            Assert.True(inline.Headers.CacheControl?.NoStore);
            Assert.Equal(Png, await inline.Content.ReadAsByteArrayAsync());
            using var deniedPreview = await other.GetAsync(preview);
            Assert.Equal(HttpStatusCode.NotFound, deniedPreview.StatusCode);
            var decision = $"/api/procurement/proposals/{purchase.Proposal.Id}/rounds/{round.Id}/steps/{step.Id}/decision";
            using var signed = await Send(owner, HttpMethod.Post, decision,
                new { revisionId = purchase.Revision.Id, decision = new { expectedVersion = round.Version, approve = true, signatureId = first } });
            signed.EnsureSuccessStatusCode();
            signatures.Add($"/api/procurement/projects/{project.Id}/approval-rounds/{round.Id}/signatures");
        }

        var replacement = Png.ToArray();
        replacement[^1] ^= 1;
        var latest = await Reserve(owner, path, replacement, "image/png", "replacement.png");
        using var replaced = await Upload(owner, path, latest, replacement, "image/png");
        replaced.EnsureSuccessStatusCode();
        var choices = await owner.GetFromJsonAsync<JsonElement>($"/api/procurement/projects/{secondCompany.Id}/my-evidence?kind=signature");
        Assert.Equal(latest, Assert.Single(choices.EnumerateArray()).GetProperty("id").GetGuid());
        foreach (var dossier in signatures)
        {
            Assert.Equal(first, Assert.Single((await owner.GetFromJsonAsync<JsonElement>(dossier)).EnumerateArray()).GetProperty("id").GetGuid());
            Assert.Equal(Png, await owner.GetByteArrayAsync(dossier + "/" + first));
            Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(dossier + "/" + latest)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(dossier + "/" + first)).StatusCode);
        }
    }

    [Fact]
    public async Task Approval_period_counts_elapsed_time_from_the_previous_decision_and_filters_the_project()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var author = await scenario.AddUser();
        var controller = await scenario.AddUser();
        var site = await scenario.AddUser();
        var outsider = await scenario.AddUser();
        var project = scenario.Project;
        await scenario.Grant(author, project, ProcurementAction.ReportRead, ProcurementAction.ProposalRead);
        await scenario.Grant(outsider, scenario.OtherProject, ProcurementAction.ReportRead, ProcurementAction.ProposalRead);
        var parent = await scenario.Purchase(project, author.Id);
        var start = DateTimeOffset.Parse("2026-03-30T00:00:00+07:00", System.Globalization.CultureInfo.InvariantCulture).ToUniversalTime();
        var round = new ApprovalRound { Id = Guid.NewGuid(), ProposalRevisionId = parent.Revision.Id, Workflow = "proposal", SubmittedAt = start,
            SubmittedBy = author.Id };
        var step = new ApprovalStep { Id = Guid.NewGuid(), RoundId = round.Id, Position = 0, AssigneeId = controller.Id };
        scenario.Db.AddRange(round, step, new ApprovalStep { Id = Guid.NewGuid(), RoundId = round.Id, Position = 1, AssigneeId = site.Id },
            new ApprovalDecision { StepId = step.Id, ActorId = controller.Id, Outcome = "approved", RecordedAt = start.AddHours(25) });
        await scenario.Db.SaveChangesAsync();
        using var reader = await scenario.Login(author);
        using var denied = await scenario.Login(outsider);
        var path = $"/api/procurement/projects/{project.Id}/reports/approval-period?month=2026-03";
        var rows = (await reader.GetFromJsonAsync<JsonElement>(path)).GetProperty("items");
        var first = rows.EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == controller.Id);
        var waiting = rows.EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == site.Id);
        Assert.Equal(25, first.GetProperty("average").GetDouble());
        Assert.Equal(1, first.GetProperty("late").GetInt32());
        Assert.Equal(1, waiting.GetProperty("lateWaiting").GetInt32());
        Assert.Equal(0, (await reader.GetFromJsonAsync<JsonElement>(path + "&mine=true")).GetProperty("items").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await denied.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task Access_management_requires_explicit_rights_and_project_archive_preserves_dependencies()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var project = scenario.Project;
        var operatorUser = await scenario.AddUser("director");
        var other = await scenario.AddUser();
        var limited = await scenario.AddUser("admin");
        await scenario.Grant(operatorUser, project, ProcurementAction.ProjectAccessManage, ProcurementAction.ProjectRead, ProcurementAction.ProjectConfigure);
        await scenario.Grant(limited, project, ProcurementAction.ProjectRead, ProcurementAction.ProjectAccessManage);
        await scenario.Grant(operatorUser, scenario.OtherProject, ProcurementAction.ProjectConfigure);
        using var client = await scenario.Login(operatorUser);
        using var stranger = await scenario.Login(limited);
        using var member = await scenario.Login(other);
        await CoreFixture.Csrf(client);
        await CoreFixture.Csrf(stranger);
        var path = $"/api/procurement/projects/{project.Id}/access/accounts/{other.Id}";
        using var blocked = await Send(stranger, HttpMethod.Post, path + "/enroll", new { });
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        using var enrolled = await Send(client, HttpMethod.Post, path + "/enroll", new { });
        enrolled.EnsureSuccessStatusCode();
        using var cannotEscalate = await Send(stranger, HttpMethod.Post, path + "/grants", new { action = "payment.post" });
        Assert.Equal(HttpStatusCode.NotFound, cannotEscalate.StatusCode);
        using var cannotSelfAssign = await Send(client, HttpMethod.Post,
            $"/api/procurement/projects/{project.Id}/access/accounts/{operatorUser.Id}/grants", new { action = "project.read" });
        Assert.Equal(HttpStatusCode.Forbidden, cannotSelfAssign.StatusCode);
        using var granted = await Send(client, HttpMethod.Post, path + "/grants", new { action = "project.read" });
        granted.EnsureSuccessStatusCode();
        var grant = (await granted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var target = $"/api/procurement/projects/{project.Id}";
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync(target)).StatusCode);
        using var revoked = await Send(client, HttpMethod.Put, target + $"/access/grants/{grant}/revoke", new { expectedVersion = 0, confirm = true });
        revoked.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await member.GetAsync(target)).StatusCode);
        var batch = target + "/access/grants/batch";
        using var mixed = await Send(client, HttpMethod.Post, batch, new { action = "project.read", confirm = true,
            targets = new[] { new { userId = other.Id }, new { userId = Guid.NewGuid() } } });
        Assert.Equal(HttpStatusCode.NotFound, mixed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await member.GetAsync(target)).StatusCode);
        using var batchGrant = await Send(client, HttpMethod.Post, batch, new { action = "project.read", confirm = true,
            targets = new[] { new { userId = other.Id } } });
        batchGrant.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync(target)).StatusCode);
        var access = await client.GetFromJsonAsync<JsonElement>(target + "/access");
        var account = access.GetProperty("items").EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == other.Id);
        var activeGrant = account.GetProperty("grants").EnumerateArray().Single(row => row.GetProperty("action").GetString() == "project.read");
        using var batchRevoke = await Send(client, HttpMethod.Post, batch, new { action = "project.read", confirm = true, revoke = true,
            targets = new[] { new { userId = other.Id, grantId = activeGrant.GetProperty("id").GetGuid(), version = 0 } } });
        batchRevoke.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await member.GetAsync(target)).StatusCode);

        await scenario.Purchase(project, operatorUser.Id);
        using var dependencies = await Send(client, HttpMethod.Put, target + "/archive", new { expectedVersion = 0, confirm = true });
        Assert.Equal(HttpStatusCode.Conflict, dependencies.StatusCode);
        using var archived = await Send(client, HttpMethod.Put, $"/api/procurement/projects/{scenario.OtherProject.Id}/archive",
            new { expectedVersion = 0, confirm = true });
        archived.EnsureSuccessStatusCode();
        Assert.NotNull(await scenario.Db.Set<Project>().Where(row => row.Id == scenario.OtherProject.Id).Select(row => row.ArchivedAt).SingleAsync());
        Assert.Equal(1, await scenario.Core.AuditEvents.CountAsync(row => row.Action == "access.grant_revoke" && row.ResourceId == grant));
    }

    [Fact]
    public async Task Shared_inbox_delivers_only_current_authorized_assignees_and_rechecks_revocation()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture, sales: true, settings: new Dictionary<string, string?>
        {
            ["Procurement:NotificationsEnabled"] = "true", ["Notifications:WorkerEnabled"] = "true", ["Notifications:Transport"] = "Disabled"
        });
        var manager = await scenario.AddUser("director");
        var author = await scenario.AddUser();
        var signer = await scenario.AddUser();
        var outside = await scenario.AddUser();
        var project = scenario.Project;
        await scenario.Enroll(signer, procurementOnly: true);
        await scenario.Grant(author, project, ProcurementAction.NormWrite);
        await scenario.Grant(signer, project, ProcurementAction.NormApprove, ProcurementAction.NotificationRead);
        await scenario.Grant(outside, scenario.OtherProject, ProcurementAction.NormApprove, ProcurementAction.NotificationRead);
        using var writer = await scenario.Login(author);
        using var reader = await scenario.Login(signer);
        using var denied = await scenario.Login(outside);
        await CoreFixture.Csrf(writer);
        var revision = new NormRevision { Id = Guid.NewGuid(), ProjectId = project.Id, Revision = 1 };
        scenario.Db.Add(revision);
        await scenario.Db.SaveChangesAsync();
        var route = $"/api/procurement/projects/{project.Id}/norms/{revision.Id}/submit";
        using var submitted = await Send(writer, HttpMethod.Post, route, new { signers = new[] { signer.Id } });
        submitted.EnsureSuccessStatusCode();
        var round = (await submitted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var scope = scenario.Host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NotificationDbContext>();
        var time = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        var policy = new NotificationPolicy { CompanyId = project.CompanyId, BusinessUnitId = project.BusinessUnitId, CreatorId = manager.Id,
            Categories = ["procurement"], Enabled = true, InitializedAt = time.GetUtcNow() };
        db.Policies.Add(policy);
        await db.SaveChangesAsync();
        var worker = scope.ServiceProvider.GetRequiredService<NotificationCoordinator>();
        Assert.Equal(1, await worker.ScanDue(policy.Id, manager.Id));
        manager.Active = false;
        await scenario.Core.SaveChangesAsync();
        Assert.True(await worker.ProcessEvent());
        Assert.False(await worker.ProcessEvent());
        var waiting = await db.Events.AsNoTracking().SingleAsync();
        Assert.Equal(1, waiting.Attempts);
        Assert.NotNull(waiting.LeaseUntil);
        Assert.Empty(await db.Inbox.AsNoTracking().ToArrayAsync());
        manager.Active = true;
        await scenario.Core.SaveChangesAsync();
        await db.Events.Where(row => row.Id == waiting.Id).ExecuteUpdateAsync(field =>
            field.SetProperty(row => row.LeaseUntil, time.GetUtcNow().AddSeconds(-1)));
        await DeliverInPlatformWorker(scope.ServiceProvider.GetRequiredService<IConfiguration>().GetConnectionString("Postgres")!, db);
        Assert.Equal(0, await worker.ScanDue(policy.Id, manager.Id));
        Assert.Equal(1, (await reader.GetFromJsonAsync<JsonElement>("/api/notifications/unread-count")).GetProperty("count").GetInt32());
        Assert.Equal(0, (await denied.GetFromJsonAsync<JsonElement>("/api/notifications/unread-count")).GetProperty("count").GetInt32());
        var inbox = await db.Inbox.AsNoTracking().SingleAsync();
        Assert.Empty(await db.Deliveries.AsNoTracking().ToArrayAsync());
        var detailUrl = "/api/notifications/" + inbox.Id;
        var detail = await reader.GetFromJsonAsync<JsonElement>(detailUrl);
        Assert.Equal("proc_norm_approval", detail.GetProperty("code").GetString());
        Assert.Contains("round=" + round, detail.GetProperty("resource").GetProperty("url").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await denied.GetAsync(detailUrl)).StatusCode);
        var grant = await scenario.Db.Set<ProcurementProjectGrant>().SingleAsync(row => row.UserId == signer.Id && row.Action == ProcurementAction.NormApprove);
        grant.Revoke(scenario.OperatorId, DateTimeOffset.UtcNow);
        await scenario.Db.SaveChangesAsync();
        Assert.Equal(0, (await reader.GetFromJsonAsync<JsonElement>("/api/notifications/unread-count")).GetProperty("count").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await reader.GetAsync(detailUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/sales/list")).StatusCode);
    }

    private static async Task DeliverInPlatformWorker(string connection, NotificationDbContext db)
    {
        var output = new DirectoryInfo(AppContext.BaseDirectory);
        var configuration = output.Parent?.Name ?? "Debug";
        var root = output;
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Intech.slnx"))) root = root.Parent;
        if (root is null) throw new InvalidOperationException("Procurement Worker test must run from the built local worktree");
        var dll = Path.Combine(root.FullName, "src", "backend", "Intech.Worker", "bin", configuration, "net10.0", "Intech.Worker.dll");
        Assert.True(File.Exists(dll), "Build the solution before verifying the isolated PlatformWorker");
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = Path.GetDirectoryName(dll)!, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var key in start.Environment.Keys.Where(key => key.Contains("__", StringComparison.Ordinal)).ToArray())
            start.Environment.Remove(key);
        start.ArgumentList.Add(dll);
        start.ArgumentList.Add("--once");
        start.Environment["DOTNET_ENVIRONMENT"] = "Test";
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Test";
        start.Environment["ConnectionStrings__Postgres"] = connection;
        start.Environment["Procurement__NotificationsEnabled"] = "true";
        start.Environment["Notifications__WorkerEnabled"] = "true";
        start.Environment["Notifications__Transport"] = "Disabled";
        start.Environment["Reporting__WorkerEnabled"] = "false";
        start.Environment["Redis__Enabled"] = "false";
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start the isolated Worker");
        var report = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        try
        {
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            while (!await db.Inbox.AsNoTracking().AnyAsync(stop.Token))
            {
                Assert.False(process.HasExited, "Isolated Worker exited before committing the inbox");
                await Task.Delay(250, stop.Token);
            }
            Assert.Equal(2, await db.Events.AsNoTracking().Select(row => row.Attempts).SingleAsync(stop.Token));
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            await Task.WhenAll(report, errors);
        }
    }

    private static async Task<Guid> Reserve(HttpClient client, string path, byte[] bytes, string type, string name)
    {
        using var response = await Send(client, HttpMethod.Post, path, new { name, contentType = type, bytes = bytes.Length });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<HttpResponseMessage> Upload(HttpClient client, string path, Guid id, byte[] bytes, string type, Guid? intent = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, path + "/" + id + "/content") { Content = new ByteArrayContent(bytes) };
        request.Headers.Add("Idempotency-Key", (intent ?? Guid.NewGuid()).ToString("D"));
        request.Content.Headers.ContentType = new(type);
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, HttpMethod verb, string path, object body)
    {
        using var request = new HttpRequestMessage(verb, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        return await client.SendAsync(request);
    }
}
