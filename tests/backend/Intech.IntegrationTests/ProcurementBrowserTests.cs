using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Intech.Api.Procurement;
using Intech.BuildingBlocks.Core;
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
        var inboxReviewer = await scenario.AddUser();
        inboxReviewer.DisplayName = "Synthetic Inbox Reviewer";
        var site = await scenario.AddUser();
        var director = await scenario.AddUser();
        var organizationAdmin = await scenario.AddUser(role: "admin");
        var outside = await scenario.AddUser();
        var quoteReader = await scenario.AddUser();
        foreach (var person in new[] { author, controller, inboxReviewer, site, director, organizationAdmin, outside, quoteReader })
            await scenario.Enroll(person, procurementOnly: true);
        await scenario.Grant(quoteReader, project, ProcurementAction.ProposalRead);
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
            ProcurementAction.ProposalRead, ProcurementAction.EvaluationApprove, ProcurementAction.EvaluationRead, ProcurementAction.PriceRead,
            ProcurementAction.ReportRead);
        var inboxProject = scenario.OtherCompanyProject;
        foreach (var person in new[] { controller, inboxReviewer })
            scenario.Core.Add(new Membership { UserId = person.Id, CompanyId = inboxProject.CompanyId });
        await scenario.Core.SaveChangesAsync();
        await scenario.Grant(controller, inboxProject, ProcurementAction.ProposalSignController, ProcurementAction.ProposalRead, ProcurementAction.ReportRead);
        foreach (var row in new[] { project, inboxProject })
            await scenario.Grant(inboxReviewer, row, ProcurementAction.ProposalSignController, ProcurementAction.ProposalRead, ProcurementAction.ReportRead);
        await scenario.Grant(site, project, ProcurementAction.ProposalSignSiteLead, ProcurementAction.ProposalRead,
            ProcurementAction.InspectionApprove, ProcurementAction.SignatureWrite, ProcurementAction.AttachmentRead);
        await scenario.Grant(director, project, ProcurementAction.ProposalSignDirector, ProcurementAction.ProposalRead,
            ProcurementAction.PaymentApprove, ProcurementAction.PaymentRead, ProcurementAction.PriceRead);
        await scenario.Grant(outside, scenario.OtherProject, ProcurementAction.ProjectRead, ProcurementAction.ReportRead);
        await scenario.Db.SaveChangesAsync();
        foreach (var person in new[] { author, controller, site, director }) await scenario.File(person.Id, "procurement-signature");
        await scenario.File(author.Id, "procurement-receipt");
        var document = await scenario.Purchase(project, author.Id);
        var quoteMaterial = new Material { Id = Guid.NewGuid(), Code = "QA-QUOTE-GRID", Name = "Vật tư bảng giá kiểm thử" };
        var quoteSupplier = new Supplier { Id = Guid.NewGuid(), Name = "NCC bảng giá kiểm thử" };
        var quoteProposals = new Dictionary<string, Guid>();
        scenario.Db.AddRange(quoteMaterial, quoteSupplier, new ProjectSupplier { ProjectId = project.Id, SupplierId = quoteSupplier.Id });
        foreach (var viewport in new[] { "desktop", "mobile" })
        {
            var proposal = new Proposal { Id = Guid.NewGuid(), ProjectId = project.Id, BusinessNumber = "QA-QUOTE-" + viewport };
            var revision = new ProposalRevision { Id = Guid.NewGuid(), ProposalId = proposal.Id, Revision = 1, RecordedBy = author.Id, LegacyState = "approved" };
            scenario.Db.AddRange(proposal, revision);
            var firstLine = Guid.NewGuid();
            for (var i = 1; i <= 16; i++)
                scenario.Db.Add(new ProposalLine { Id = i == 1 ? firstLine : Guid.NewGuid(), RevisionId = revision.Id, Position = i, MaterialId = quoteMaterial.Id,
                    Description = $"Vật tư bảng giá {i}", UnitSnapshot = "Cái", RequestedQuantity = 2 });
            var comparison = new Evaluation { Id = Guid.NewGuid(), ProposalId = proposal.Id, BusinessNumber = "Bảng giá gốc" };
            var priceRevision = new EvaluationRevision { Id = Guid.NewGuid(), EvaluationId = comparison.Id, ProposalId = proposal.Id,
                ProposalRevisionId = revision.Id, Revision = 1 };
            var quote = new SupplierQuote { Id = Guid.NewGuid(), EvaluationRevisionId = priceRevision.Id, ProposalRevisionId = revision.Id,
                SupplierId = quoteSupplier.Id, SupplierSnapshot = quoteSupplier.Name, Selected = true, Currency = "VND", Total = 100 };
            scenario.Db.AddRange(comparison, priceRevision, quote,
                new QuoteLine { QuoteId = quote.Id, ProposalRevisionId = revision.Id, ProposalLineId = firstLine, Quantity = 1, UnitPrice = 100 },
                new LegacyEvaluationEvidence { EvaluationRevisionId = priceRevision.Id, SelectedQuoteId = quote.Id, State = "approved", SourceRevision = "synthetic-grid" });
            quoteProposals.Add(viewport, proposal.Id);
        }
        await scenario.Db.SaveChangesAsync();
        var signing = await scenario.Purchase(project, author.Id);
        var otherSigning = await scenario.Purchase(inboxProject, author.Id);
        var firstDecision = await scenario.Purchase(project, author.Id);
        var secondDecision = await scenario.Purchase(inboxProject, author.Id);
        signing.Proposal.BusinessNumber = "QA-INBOX-01";
        otherSigning.Proposal.BusinessNumber = "QA-INBOX-02";
        firstDecision.Proposal.BusinessNumber = "QA-DECISION-01";
        secondDecision.Proposal.BusinessNumber = "QA-DECISION-02";
        var signingRound = AddInboxRound(signing.Revision.Id, controller.Id);
        var otherRound = AddInboxRound(otherSigning.Revision.Id, controller.Id);
        AddInboxRound(firstDecision.Revision.Id, inboxReviewer.Id);
        var rejectRound = AddInboxRound(secondDecision.Revision.Id, inboxReviewer.Id);
        var entryProject = scenario.OtherProject;
        var entryWriter = await scenario.AddUser();
        await scenario.Enroll(entryWriter, procurementOnly: true);
        await scenario.Grant(entryWriter, entryProject, ProcurementAction.NormRead, ProcurementAction.NormWrite,
            ProcurementAction.ProposalRead, ProcurementAction.ProposalWrite);
        var entrySigners = new List<CoreUser>();
        for (var position = 0; position < 3; position++)
        {
            var signer = await scenario.AddUser();
            signer.DisplayName = $"Synthetic Material Reviewer {position + 1}";
            await scenario.Grant(signer, entryProject, ProcurementAction.NormApprove, ProcurementAction.NormPrice);
            entrySigners.Add(signer);
        }
        await scenario.Core.SaveChangesAsync();
        entryProject.HasNorm = true;
        var entryUnit = new MaterialUnit { Id = Guid.NewGuid(), Code = "QA-EA", Name = "QA đơn vị" };
        var entryMaterial = new Material { Id = Guid.NewGuid(), Code = "ENTRY-01", Name = "Vật tư kiểm thử có tên dài để kiểm tra chiều rộng", UnitId = entryUnit.Id };
        var secondMaterial = new Material { Id = Guid.NewGuid(), Code = "ENTRY-02", Name = "Vật tư kiểm thử thứ hai", UnitId = entryUnit.Id };
        var entryNorm = new NormRevision { Id = Guid.NewGuid(), ProjectId = entryProject.Id, Revision = 1, RecordedBy = entryWriter.Id, RecordedAt = DateTimeOffset.UtcNow };
        var entryRound = new ApprovalRound { Id = Guid.NewGuid(), Workflow = ProcurementRounds.Norm, NormRevisionId = entryNorm.Id,
            SubmittedBy = entryWriter.Id, SubmittedAt = DateTimeOffset.UtcNow, ClosedAt = DateTimeOffset.UtcNow };
        var entryStep = new ApprovalStep { Id = Guid.NewGuid(), RoundId = entryRound.Id, Position = 0,
            AssigneeId = entrySigners[0].Id, RoleSnapshot = "Người ký định mức" };
        scenario.Db.AddRange(entryUnit, entryMaterial, secondMaterial,
            new ProjectMaterial { ProjectId = entryProject.Id, MaterialId = entryMaterial.Id },
            new ProjectMaterial { ProjectId = entryProject.Id, MaterialId = secondMaterial.Id },
            entryNorm, new NormLine { Id = Guid.NewGuid(), RevisionId = entryNorm.Id, MaterialId = entryMaterial.Id,
                MaterialCode = entryMaterial.Code, UnitSnapshot = entryUnit.Code, Quantity = 20m },
            entryRound, entryStep, new ApprovalDecision { StepId = entryStep.Id, ActorId = entrySigners[0].Id,
                Outcome = "approved", RecordedAt = DateTimeOffset.UtcNow });
        await scenario.Db.SaveChangesAsync();
        var normProject = new Project { Id = Guid.NewGuid(), Code = "QA-DM", Name = "Dự án định mức kiểm thử", CompanyId = project.CompanyId, BusinessUnitId = project.BusinessUnitId, HasNorm = true };
        scenario.Db.Add(normProject);
        await scenario.Db.SaveChangesAsync();
        var normWriter = await scenario.AddUser();
        var normSigner = await scenario.AddUser();
        normSigner.DisplayName = "Synthetic Norm Signer";
        foreach (var person in new[] { normWriter, normSigner }) await scenario.Enroll(person, procurementOnly: true);
        await scenario.Grant(normWriter, normProject, ProcurementAction.NormRead, ProcurementAction.NormWrite, ProcurementAction.CatalogRead,
            ProcurementAction.ProposalRead, ProcurementAction.ProposalWrite, ProcurementAction.ReportExport);
        await scenario.Grant(normSigner, normProject, ProcurementAction.NormApprove, ProcurementAction.NormRead);
        await scenario.File(normSigner.Id, "procurement-signature");
        var normUnits = new[] { "Bộ", "Cái", "kg", "m" }.ToDictionary(name => name, name => new MaterialUnit { Id = Guid.NewGuid(), Code = "DM-" + name, Name = name });
        scenario.Db.AddRange(normUnits.Values);
        foreach (var (code, unit) in new[] { ("TB-01", "Bộ"), ("VT-01", "Cái"), ("VT-01", "kg"), ("CD-01", "m"), ("CD-02", "Cái"), ("VT-09", "Cái") })
        {
            var material = new Material { Id = Guid.NewGuid(), Code = code, Name = $"Danh mục {code} {unit}", UnitId = normUnits[unit].Id };
            scenario.Db.AddRange(material, new ProjectMaterial { ProjectId = normProject.Id, MaterialId = material.Id });
        }
        await scenario.Core.SaveChangesAsync();
        await scenario.Db.SaveChangesAsync();
        var normSheet = ProcurementWorkbookTests.FillTemplate(ProcurementWorkbookMapping.Template("norm").Bytes,
            (2, [1, "Cơ điện", secondMaterial.Code, secondMaterial.Name, entryUnit.Code, 4m, null]));
        var proposalSheet = ProcurementWorkbookTests.FillTemplate(ProcurementWorkbookMapping.Template("proposal").Bytes,
            (3, [1, secondMaterial.Code, secondMaterial.Name, entryUnit.Code, 3m, "27/12/2026"]));

        Guid AddInboxRound(Guid revision, Guid assignee)
        {
            var round = new ApprovalRound { Id = Guid.NewGuid(), ProposalRevisionId = revision,
                Workflow = "proposal", SubmittedAt = DateTimeOffset.UtcNow.AddHours(-3), SubmittedBy = author.Id };
            scenario.Db.AddRange(round,
                new ApprovalStep { Id = Guid.NewGuid(), RoundId = round.Id, Position = 0, AssigneeId = assignee, RoleSnapshot = "Kiểm soát viên" },
                new ApprovalStep { Id = Guid.NewGuid(), RoundId = round.Id, Position = 1, AssigneeId = site.Id, RoleSnapshot = "Chỉ huy trưởng" },
                new ApprovalStep { Id = Guid.NewGuid(), RoundId = round.Id, Position = 2, AssigneeId = director.Id, RoleSnapshot = "Giám đốc" });
            return round.Id;
        }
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
            quoteProposals, quoteReader = quoteReader.Username,
            signingRound, otherRound, rejectRound, inboxProjectCode = inboxProject.Code, inboxReviewer = inboxReviewer.Username,
            entryProjectId = entryProject.Id, entryWriter = entryWriter.Username,
            normProjectId = normProject.Id, normWriter = normWriter.Username, normSigner = normSigner.Username,
            normListWorkbook = Convert.ToBase64String(ProcurementNormTests.Workbook()),
            entryNormWorkbook = Convert.ToBase64String(normSheet), entryProposalWorkbook = Convert.ToBase64String(proposalSheet),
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
