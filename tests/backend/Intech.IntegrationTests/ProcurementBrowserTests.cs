using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Intech.Procurement.Domain;
using Xunit;

namespace Intech.IntegrationTests;

public sealed class ProcurementBrowserFactAttribute : FactAttribute
{
    public ProcurementBrowserFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("INTECH_PROCUREMENT_BROWSER") != "1")
            Skip = "The browser suite requires isolated local ports 5196 and 5197.";
    }
}

[Trait("Category", "Browser")]
public sealed class ProcurementBrowserTests(ProcurementFixture fixture) : IClassFixture<ProcurementFixture>
{
    [ProcurementBrowserFact]
    public async Task Desktop_and_mobile_use_the_real_procurement_api()
    {
        AssertPortAvailable(5196);
        AssertPortAvailable(5197);
        await using var storage = new ProcurementStorageFixture();
        await storage.Start();
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture, browserPort: 5196, settings: storage.Settings);
        var project = scenario.Project;
        var author = await scenario.AddUser();
        var controller = await scenario.AddUser();
        var site = await scenario.AddUser();
        var director = await scenario.AddUser();
        var organizationAdmin = await scenario.AddUser(role: "admin");
        var outside = await scenario.AddUser();
        foreach (var person in new[] { author, controller, site, director, organizationAdmin, outside })
            await scenario.Enroll(person, procurementOnly: true);
        var actions = ProcurementPermissions.Catalog.Select(row => row.Action).Except([
            ProcurementAction.ProposalSignController, ProcurementAction.ProposalSignSiteLead, ProcurementAction.ProposalSignDirector,
            ProcurementAction.NormApprove, ProcurementAction.CatalogApprove, ProcurementAction.EvaluationApprove, ProcurementAction.PaymentApprove
        ]).ToArray();
        await scenario.Grant(author, project, actions);
        scenario.Db.Add(new ProjectCreationGrant { Id = Guid.NewGuid(), UserId = author.Id, CompanyId = project.CompanyId,
            BusinessUnitId = project.BusinessUnitId, GrantedBy = scenario.OperatorId, GrantedAt = DateTimeOffset.UtcNow,
            InitialProjectActions = ProcurementPermissions.Catalog.Where(permission => actions.Contains(permission.Action))
                .Select(permission => permission.Key).ToArray() });
        await scenario.Grant(controller, project, ProcurementAction.ProposalSignController, ProcurementAction.NormApprove,
            ProcurementAction.ProposalRead, ProcurementAction.EvaluationApprove, ProcurementAction.EvaluationRead, ProcurementAction.PriceRead);
        await scenario.Grant(site, project, ProcurementAction.ProposalSignSiteLead, ProcurementAction.ProposalRead,
            ProcurementAction.InspectionApprove, ProcurementAction.SignatureWrite, ProcurementAction.AttachmentRead);
        await scenario.Grant(director, project, ProcurementAction.ProposalSignDirector, ProcurementAction.ProposalRead,
            ProcurementAction.PaymentApprove, ProcurementAction.PaymentRead, ProcurementAction.PriceRead);
        await scenario.Grant(outside, scenario.OtherProject, ProcurementAction.ProjectRead, ProcurementAction.ReportRead);
        await scenario.Db.SaveChangesAsync();
        foreach (var person in new[] { author, controller, site, director }) await scenario.File(person.Id, "procurement-signature");
        await scenario.File(author.Id, "procurement-receipt");
        var document = await scenario.Purchase(project, author.Id);
        var signing = await scenario.Purchase(project, author.Id);
        var signingRound = new ApprovalRound { Id = Guid.NewGuid(), ProposalRevisionId = signing.Revision.Id,
            Workflow = "proposal", SubmittedAt = DateTimeOffset.UtcNow, SubmittedBy = author.Id };
        scenario.Db.AddRange(signingRound, new ApprovalStep { Id = Guid.NewGuid(), RoundId = signingRound.Id,
            Position = 0, AssigneeId = controller.Id, RoleSnapshot = "Kiểm soát viên" });
        await scenario.Db.SaveChangesAsync();
        using var host = scenario.Host.CreateClient(new() { BaseAddress = new Uri("http://127.0.0.1:5196") });
        Assert.Equal(5196, host.BaseAddress!.Port);
        using var health = await host.GetAsync("/health/live");
        health.EnsureSuccessStatusCode();
        var workdir = FindFrontend();
        var start = new ProcessStartInfo("node")
        {
            WorkingDirectory = workdir, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
        };
        foreach (var arg in new[] { "node_modules/@playwright/test/cli.js", "test", "--config", "playwright.procurement.config.ts" })
            start.ArgumentList.Add(arg);
        start.Environment["INTECH_PROC_TEST_STATE"] = JsonSerializer.Serialize(new
        {
            projectId = project.Id, projectCode = project.Code, outsideProjectId = scenario.OtherProject.Id,
            documentProposal = document.Proposal.Id, documentRevision = document.Revision.Id,
            signingRound = signingRound.Id,
            author = author.Username, controller = controller.Username, site = site.Username, director = director.Username, outside = outside.Username,
            organizationAdmin = organizationAdmin.Username, password = scenario.Password
        });
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start Playwright.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(7));
        try { await process.WaitForExitAsync(timeout.Token); }
        finally { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        Assert.True(process.ExitCode == 0, (await output + await error).Replace(scenario.Password, "[redacted]", StringComparison.Ordinal));
    }

    private static void AssertPortAvailable(int port)
    {
        using var listener = new TcpListener(IPAddress.Loopback, port);
        listener.ExclusiveAddressUse = true;
        listener.Start();
        listener.Stop();
    }

    private static string FindFrontend()
    {
        var configured = Environment.GetEnvironmentVariable("INTECH_PROCUREMENT_FRONTEND");
        if (configured is not null && File.Exists(Path.Combine(configured, "playwright.procurement.config.ts")))
            return configured;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var front = Path.Combine(dir.FullName, "src", "frontend", "enterprise-web");
            if (File.Exists(Path.Combine(front, "playwright.procurement.config.ts"))) return front;
        }
        throw new InvalidOperationException("Procurement browser test directory is missing.");
    }
}
