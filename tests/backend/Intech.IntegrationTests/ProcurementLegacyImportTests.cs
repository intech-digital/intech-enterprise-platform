using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Globalization;
using Intech.Api.Procurement;
using Intech.BuildingBlocks.Core;
using Intech.DataMigration;
using Intech.Procurement.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Intech.IntegrationTests;

[Trait("Category", "Docker")]
public sealed class ProcurementLegacyImportTests(ProcurementFixture fixture) : IClassFixture<ProcurementFixture>
{
    private const string Source = """
        {"app":"kiem-soat-mua-hang","version":1,"exportedAt":"2026-12-24T08:00:00Z","docs":{
          "auth/demo":{"hash":"synthetic-marker-not-a-verifier"},
          "projects/p1":{"code":"ISV.DEMO","name":"Synthetic project","co":"ISV","ptype":"xay-lap","hasDM":true,"contractVat":2500,"mst":"1234567890-123","address":"Synthetic project address",
             "items":[{"code":"M1","desc":"Synthetic item","unit":"m","qty":10,"price":60,"amount":600}]},
          "proposals/r1":{"projectId":"p1","number":"DX-DEMO-1","date":"2025-03-01","priority":"Cao","sign":{"status":"approved",
             "submittedAt":"2025-03-01T08:00:00Z","steps":[{"key":"synthetic-actor","status":"approved","at":"2025-03-01T09:00:00Z","label":"Giám sát"}]},
             "items":[{"idx":0,"tt":"1","code":"M1","desc":"Synthetic item","unit":"m","qty":2,"qtyDM":10,"qtyPrior":9,"reqDate":"2025-03-02","reason":"demo-wastage"}]},
          "track/r1~0":{"poDate":"2025-03-01","reqDate":"2025-03-02","quoteStamped":false},
          "evals/q1":{"proposalKey":"r1","projectId":"p1","pdgCode":"PG-DEMO","source":"web","suppliers":["Synthetic supplier"],"chosen":0,
             "items":[{"idx":0,"tt":"1","code":"M1","unit":"m","qty":2,"prices":[75],"vat":10}],"totals":[{"sub":150,"vat":15,"total":165}],
             "ship":[0],"shipVat":10,"terms":["Synthetic terms"]},
          "suppliers/ncc":{"name":"Synthetic supplier","taxCode":"9876543210123","address":"Synthetic supplier address"},
          "stock/p1":{"pid":"p1","items":{"C:M1":{"avail":true,"orderBy":"2025-03-02"}}},
          "cfg/org":{"reasons":[{"id":"demo-wastage","name":"Synthetic wastage","loss":true}]},
          "files/f1":{"data":"data:application/pdf;base64,JVBERi0xLjQK"},
          "payments/q1":{"entries":[]}
        }}
        """;

    [Fact]
    public async Task Import_reconciles_replay_preserves_history_and_enforces_dashboard_scope()
    {
        var bytes = Encoding.UTF8.GetBytes(Source);
        var preview = ProcurementLegacyImport.Preview(bytes);
        Assert.True(preview.Preview);
        Assert.Contains(preview.Records, row => row.Collection == "files" && row.Bytes == 9 && row.FileSha256?.Length == 64);
        Assert.Contains(preview.Records, row => row.Collection == "payments" && row.Status == "mapping_required");
        Assert.Contains(preview.Records, row => row.Collection == "auth" && row.Status == "excluded_credential");
        var brokenQuote = Source.Replace("\"idx\":0,\"tt\":\"1\",\"code\":\"M1\",\"unit\":\"m\"",
            "\"idx\":1,\"tt\":\"1\",\"code\":\"M1\",\"unit\":\"m\"", StringComparison.Ordinal);
        Assert.Contains(ProcurementLegacyImport.Preview(Encoding.UTF8.GetBytes(brokenQuote)).Records,
            row => row.Collection == "evals" && row.Status == "ambiguous_quotation_lines");

        await using var first = await ProcurementAccessTests.Scenario.Create(fixture, seedProjects: false);
        var company = await AddCompany(first);
        var connection = first.Db.Database.GetConnectionString()!;
        var imported = await ProcurementLegacyImport.Apply(bytes, preview.SourceSha256, connection);
        var replay = await ProcurementLegacyImport.Apply(bytes, preview.SourceSha256, connection);
        Assert.False(imported.Replay);
        Assert.True(replay.Replay);
        Assert.Equal(imported.Records, replay.Records);
        Assert.Equal(9, await first.Db.Set<SourceRecord>().CountAsync());
        Assert.True((await first.Db.Set<ProjectMaterial>().SingleAsync()).IsAvailableFromStock);
        Assert.Empty(await first.Core.Users.ToArrayAsync());
        Assert.Equal("approved", (await first.Db.Set<ProposalRevision>().SingleAsync()).LegacyState);
        Assert.Null((await first.Db.Set<ApprovalDecision>().SingleAsync()).ActorId);

        var changed = Encoding.UTF8.GetBytes(Source + "\n");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ProcurementLegacyImport.Apply(changed, ProcurementLegacyImport.Preview(changed).SourceSha256, connection));

        var reviewer = await first.AddUser(role: "manager");
        first.Core.Memberships.Add(new Membership { UserId = reviewer.Id, CompanyId = company });
        await first.Core.SaveChangesAsync();
        var project = await first.Db.Set<Project>().SingleAsync();
        Assert.Equal("1234567890-123", project.TaxCode);
        Assert.Equal("Synthetic project address", project.Address);
        var supplier = await first.Db.Set<Supplier>().SingleAsync();
        Assert.Equal("9876543210-123", supplier.TaxCode);
        Assert.Equal("Synthetic supplier address", supplier.Address);
        var quote = await first.Db.Set<SupplierQuote>().SingleAsync();
        Assert.Equal("Synthetic terms", quote.TermsSnapshot);
        Assert.Equal(0m, quote.Shipping);
        Assert.Equal(10m, quote.ShippingTaxRate);
        Assert.Equal(10m, (await first.Db.Set<QuoteLine>().SingleAsync()).TaxRate);
        await first.Grant(reviewer, project, ProcurementAction.ReportRead, ProcurementAction.ProposalRead, ProcurementAction.ProposalWrite,
            ProcurementAction.EvaluationRead, ProcurementAction.PriceRead, ProcurementAction.AttachmentRead);
        using var client = await first.Login(reviewer);
        using var response = await client.GetAsync($"/api/procurement/reports/dashboard?month=2025-03-01&companyId={company}&projectType=xay-lap");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var summary = body.GetProperty("summary");
        var metrics = summary.GetProperty("totals");
        Assert.Equal(JsonValueKind.Null, metrics.GetProperty("contract").ValueKind);
        Assert.Equal(600, metrics.GetProperty("budget").GetDecimal());
        Assert.Equal(150, metrics.GetProperty("committed").GetDecimal());
        Assert.Equal(150, metrics.GetProperty("forecast").GetDecimal());
        Assert.Equal(30, metrics.GetProperty("overPrice").GetDecimal());
        Assert.Equal(75, metrics.GetProperty("loss").GetDecimal());
        Assert.Equal(1, metrics.GetProperty("overQuantity").GetInt32());
        Assert.Equal(1, metrics.GetProperty("overdue").GetInt32());
        Assert.Equal(1, metrics.GetProperty("missingDocuments").GetInt32());
        Assert.Equal(1, summary.GetProperty("distribution").GetProperty("urgent").GetInt32());
        Assert.Equal(1, summary.GetProperty("daily")[0].GetProperty("late").GetInt32());

        await first.Grant(reviewer, project, ProcurementAction.ContractValueRead);
        var withContract = await client.GetFromJsonAsync<JsonElement>($"/api/procurement/reports/dashboard?month=2025-03-01&companyId={company}&projectType=xay-lap");
        Assert.Equal(2500, withContract.GetProperty("summary").GetProperty("totals").GetProperty("contract").GetDecimal());

        var exportPath = $"/api/procurement/reports/construction/export?projectId={project.Id}&fromDate=2025-03-01&toDate=2025-03-31";
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(exportPath)).StatusCode);
        await first.Grant(reviewer, project, ProcurementAction.ReportExport);
        var constructionResponse = await client.GetFromJsonAsync<JsonElement>(
            $"/api/procurement/reports/dashboard?construction=true&projectId={project.Id}&fromDate=2025-03-01&toDate=2025-03-31");
        var construction = constructionResponse.GetProperty("summary").GetProperty("construction");
        var workbook = ProcurementWorkbook.Read(await client.GetByteArrayAsync(exportPath));
        Assert.Equal(new[] { "Tổng hợp", "Người đề xuất", "Đơn gấp", "Theo tháng" }, workbook.Select(sheet => sheet.Name).ToArray());
        Assert.Equal(construction.GetProperty("count").GetInt32().ToString(CultureInfo.InvariantCulture), workbook[0].At(5, "A")?.Value);
        Assert.Equal(75m, decimal.Parse(workbook[0].At(5, "D")!.Value, CultureInfo.InvariantCulture));
        Assert.Equal("DX-DEMO-1", workbook[2].At(2, "A")?.Value);
        Assert.Equal("1", workbook[3].At(2, "C")?.Value);
        var filteredExport = ProcurementWorkbook.Read(await client.GetByteArrayAsync(exportPath + $"&urgentAuthorId={reviewer.Id}"));
        Assert.Null(filteredExport[2].At(2, "A"));
        Assert.Equal(workbook[0].At(5, "A"), filteredExport[0].At(5, "A"));

        var proposal = await first.Db.Set<Proposal>().SingleAsync();
        var revision = await first.Db.Set<ProposalRevision>().SingleAsync();
        var timeline = await client.GetFromJsonAsync<JsonElement>("/api/procurement/reports/dashboard?timelineOnly=true&timelineStatus=Late&search=DX-DEMO-1");
        var late = Assert.Single(timeline.GetProperty("items").EnumerateArray());
        Assert.Equal(proposal.Id, late.GetProperty("id").GetGuid());
        Assert.Equal("AwaitDelivery", late.GetProperty("stage").GetString());
        Assert.False(timeline.TryGetProperty("summary", out _));
        using var update = new HttpRequestMessage(HttpMethod.Put, $"/api/procurement/proposals/{proposal.Id}/draft")
        {
            Content = JsonContent.Create(new { revisionId = revision.Id, expectedVersion = 0, draft = new { lines = Array.Empty<object>() } })
        };
        update.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        await CoreFixture.Csrf(client);
        using var write = await client.SendAsync(update);
        Assert.Equal(HttpStatusCode.Conflict, write.StatusCode);

        var reader = await first.AddUser();
        first.Core.Memberships.Add(new Membership { UserId = reader.Id, CompanyId = company });
        await first.Core.SaveChangesAsync();
        await first.Grant(reader, project, ProcurementAction.ReportRead, ProcurementAction.ProposalRead);
        using var readerClient = await first.Login(reader);
        using var readerResponse = await readerClient.GetAsync("/api/procurement/reports/dashboard");
        var readerData = await readerResponse.Content.ReadFromJsonAsync<JsonElement>();
        var publicMetrics = readerData.GetProperty("summary").GetProperty("totals");
        Assert.Equal(JsonValueKind.Null, publicMetrics.GetProperty("contract").ValueKind);
        Assert.Equal(JsonValueKind.Null, publicMetrics.GetProperty("committed").ValueKind);
        Assert.Equal(JsonValueKind.Null, publicMetrics.GetProperty("missingDocuments").ValueKind);
        await first.Grant(reader, project, ProcurementAction.ReportExport);
        var readerWorkbook = ProcurementWorkbook.Read(await readerClient.GetByteArrayAsync(exportPath));
        Assert.True(string.IsNullOrEmpty(readerWorkbook[0].At(5, "D")?.Value));
        using var denied = await readerClient.GetAsync($"/api/procurement/reports/dashboard?projectId={Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);

        await first.Grant(reviewer, project, ProcurementAction.SupplierRead, ProcurementAction.PaymentRead);
        first.Db.Add(new LegacyProposalAttribution { ProposalRevisionId = revision.Id,
            RequestedByName = "Synthetic requester", CreatedById = reviewer.Id, SourceRevision = "fixture" });
        first.Db.Add(new LegacyEvaluationEvidence { EvaluationRevisionId = quote.EvaluationRevisionId,
            State = "approved", ApprovedAt = new DateTimeOffset(2025, 3, 1, 9, 0, 0, TimeSpan.Zero),
            SelectedQuoteId = quote.Id, DocumentedTotal = 165, DocumentedPaid = 20, LedgerEntryCount = 1, SourceRevision = "fixture" });
        await first.Db.SaveChangesAsync();
        var suppliers = await client.GetFromJsonAsync<JsonElement>("/api/procurement/suppliers");
        Assert.Equal(supplier.Id, Assert.Single(suppliers.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        var worklist = await client.GetFromJsonAsync<JsonElement>("/api/procurement/proposals/worklist?related=true&search=Synthetic%20requester");
        Assert.Equal("Synthetic requester", Assert.Single(worklist.GetProperty("items").EnumerateArray()).GetProperty("author").GetString());
        var ledger = await client.GetFromJsonAsync<JsonElement>("/api/procurement/reports/payment-control");
        var balance = Assert.Single(ledger.GetProperty("items").EnumerateArray());
        Assert.True(balance.GetProperty("legacy").GetBoolean());
        Assert.Equal(145, balance.GetProperty("remaining").GetDecimal());
        Assert.Equal(HttpStatusCode.Forbidden, (await readerClient.GetAsync("/api/procurement/reports/payment-control")).StatusCode);
    }

    [Fact]
    public async Task Norm_snapshot_preserves_missing_unit_exact_numbers_and_price_visibility()
    {
        const string snapshot = """
            {"app":"kiem-soat-mua-hang","version":1,"exportedAt":"2026-12-24T08:00:00Z","docs":{
              "projects/p1":{"code":"ISV.NORM","name":"Synthetic norm","co":"ISV","hasDM":true,
                "items":[{"code":"M1","desc":"Original material name","unit":"","qty":1.23456789123456,"price":15,"amount":18.5185183685184},
                         {"code":"M2","desc":"Linked material","unit":"m","qty":2,"price":15,"amount":30},
                         {"code":"","desc":"Legacy line without code","unit":"m","qty":1}]},
              "projects/p2":{"code":"ISV.PENDING","name":"Synthetic pending norm","co":"ISV","hasDM":true,"dmSign":{"status":"pending"},
                "items":[{"code":"M3","unit":"m","qty":1}]},
              "projects/p3":{"code":"ISV.INVALID","name":"Synthetic invalid norm","co":"ISV","hasDM":true,
                "items":[{"code":"M4","unit":"m","qty":1,"amount":"invalid"}]}
            }}
            """;
        var bytes = Encoding.UTF8.GetBytes(snapshot);
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture, seedProjects: false);
        await AddCompany(scenario);
        var imported = await ProcurementLegacyImport.Apply(bytes, ProcurementLegacyImport.Preview(bytes).SourceSha256,
            scenario.Db.Database.GetConnectionString()!);
        Assert.Single(imported.Records, row => row.Status == "project_norm_snapshot");
        Assert.Single(imported.Records, row => row.Status == "project_norm_history_unresolved");
        Assert.Single(imported.Records, row => row.Status == "project_norm_requires_review");
        var project = await scenario.Db.Set<Project>().SingleAsync(row => row.Code == "ISV.NORM");
        var revision = await scenario.Db.Set<NormRevision>().SingleAsync(row => row.ProjectId == project.Id);
        var path = $"/api/procurement/projects/{project.Id}/norms/{revision.Id}";
        var reader = await scenario.AddUser();
        scenario.Core.Memberships.Add(new Membership { UserId = reader.Id, CompanyId = project.CompanyId });
        await scenario.Core.SaveChangesAsync();
        await scenario.Grant(reader, project, ProcurementAction.NormRead);
        using var client = await scenario.Login(reader);
        var readOnly = await client.GetFromJsonAsync<JsonElement>(path);
        var firstLine = readOnly.GetProperty("lines")[0];
        Assert.Equal("Original material name", firstLine.GetProperty("descriptionSnapshot").GetString());
        Assert.Equal(1.23456789123456m, firstLine.GetProperty("quantity").GetDecimal());
        Assert.Equal(JsonValueKind.Null, firstLine.GetProperty("unitSnapshot").ValueKind);
        Assert.Equal(JsonValueKind.Null, firstLine.GetProperty("materialId").ValueKind);
        Assert.Equal(JsonValueKind.Null, firstLine.GetProperty("referencePrice").ValueKind);
        Assert.Equal(JsonValueKind.Null, firstLine.GetProperty("amountSnapshot").ValueKind);
        Assert.Equal(JsonValueKind.String, readOnly.GetProperty("lines")[1].GetProperty("materialId").ValueKind);
        Assert.Equal("", readOnly.GetProperty("lines")[2].GetProperty("materialCode").GetString());
        Assert.Equal(JsonValueKind.Null, readOnly.GetProperty("lines")[2].GetProperty("materialId").ValueKind);
        await scenario.Grant(reader, project, ProcurementAction.PriceRead);
        var withPrice = (await client.GetFromJsonAsync<JsonElement>(path)).GetProperty("lines")[0];
        Assert.Equal(15m, withPrice.GetProperty("referencePrice").GetDecimal());
        Assert.Equal(18.5185183685184m, withPrice.GetProperty("amountSnapshot").GetDecimal());
    }

    [Fact]
    public async Task Legacy_password_signs_in_through_core_and_is_upgraded_without_granting_access()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var user = await scenario.AddUser();
        var salt = RandomNumberGenerator.GetBytes(16);
        var verifier = JsonSerializer.SerializeToElement(new
        {
            salt = Convert.ToBase64String(salt),
            hash = Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(scenario.Password, salt, 150000, HashAlgorithmName.SHA256, 32)),
            iter = 150000,
            mustChange = false
        });
        var converted = Assert.IsType<ProcurementLegacyCredential.CredentialHash>(ProcurementLegacyCredential.ConvertVerifier(verifier));
        var credential = await scenario.Core.Credentials.SingleAsync(row => row.UserId == user.Id);
        credential.Hash = converted.Hash;
        await scenario.Core.SaveChangesAsync();

        using var login = await scenario.Login(user);
        Assert.Equal(HttpStatusCode.OK, (await login.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await login.GetAsync($"/api/procurement/projects/{scenario.Project.Id}")).StatusCode);
        var upgraded = await scenario.Core.Credentials.AsNoTracking().SingleAsync(row => row.UserId == user.Id);
        Assert.NotEqual(converted.Hash, upgraded.Hash);
        Assert.True(Passwords.Verify(user, scenario.Password, upgraded.Hash, out var rehash));
        Assert.False(rehash);
    }

    [Fact]
    public async Task Restore_verifies_encrypted_source_without_credentials_into_another_database()
    {
        var bytes = Encoding.UTF8.GetBytes(Source);
        var vault = new ProtectedWorkspace(Path.Combine(Path.GetTempPath(), "intech-procurement-test-vault", Guid.NewGuid().ToString("N")));
        try
        {
            var receipt = ProcurementLegacyBackup.Create(vault, bytes);
            Assert.Equal(1, receipt.ExcludedCredentials);
            Assert.Throws<InvalidDataException>(() => ProcurementLegacyBackup.Read(vault, receipt.SnapshotId, receipt.OriginalSha256));
            var restored = ProcurementLegacyBackup.Read(vault, receipt.SnapshotId, receipt.RestoreSha256);
            Assert.DoesNotContain("synthetic-marker-not-a-verifier", Encoding.UTF8.GetString(restored));
            await using var target = await ProcurementAccessTests.Scenario.Create(fixture, seedProjects: false);
            await AddCompany(target);
            var result = await ProcurementLegacyImport.Apply(restored, receipt.RestoreSha256, target.Db.Database.GetConnectionString()!);
            Assert.Equal(9, result.Records.Length);
            Assert.Equal(2500, (await target.Db.Set<Project>().SingleAsync()).ContractAfterVat);
            Assert.Equal(75, (await target.Db.Set<QuoteLine>().SingleAsync()).UnitPrice);
        }
        finally
        {
            Directory.Delete(vault.Root, recursive: true);
        }
    }

    private static async Task<Guid> AddCompany(ProcurementAccessTests.Scenario scenario)
    {
        var id = CoreBootstrap.CompanyId("ISV");
        scenario.Core.Companies.Add(new Company { Id = id, Code = "ISV", Name = "Synthetic ISV" });
        await scenario.Core.SaveChangesAsync();
        return id;
    }

}
