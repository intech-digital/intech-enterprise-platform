using System.IO.Compression;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using Intech.Api.Procurement;
using Intech.Procurement.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace Intech.IntegrationTests;

[Trait("Category", "Docker")]
public sealed class ProcurementWorkbookTests(ProcurementFixture fixture) : IClassFixture<ProcurementFixture>
{
    [Fact]
    public async Task Legacy_norm_and_proposal_workbooks_preview_validate_import_and_keep_provenance()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var project = scenario.Project;
        var writer = await scenario.AddUser();
        var viewer = await scenario.AddUser();
        await scenario.Grant(writer, project, ProcurementAction.NormWrite, ProcurementAction.ProposalWrite, ProcurementAction.NormPrice);
        await scenario.Grant(viewer, project, ProcurementAction.NormWrite);
        using var client = await scenario.Login(writer);
        using var restricted = await scenario.Login(viewer);
        await CoreFixture.Csrf(client);
        await CoreFixture.Csrf(restricted);
        var unit = new MaterialUnit { Id = Guid.NewGuid(), Code = "EA", Name = "Cái" };
        var material = new Material { Id = Guid.NewGuid(), UnitId = unit.Id, Code = "M01", Name = "Vật tư tiếng Việt" };
        scenario.Db.AddRange(unit, material, new ProjectMaterial { ProjectId = project.Id, MaterialId = material.Id },
            new MaterialAlias { MaterialId = material.Id, Code = "M-OLD" });
        await scenario.Db.SaveChangesAsync();

        var norm = ProcurementWorkbook.Write([
            new("TH_ISO_ÁP GIÁ VT", [[1, "Hạng mục", "Cơ điện", 15000]]),
            new("ISO.BM01_ÁP GIÁ", [["Dự án: Tổng hợp"], ["TT", "Mã Hàng", "Nội dung", "Hạng mục", "Đơn vị", "KL duyệt mua", "Đơn giá"],
                [1, "M01", "Vật tư tiếng Việt", "Cơ điện", "Cái", "1.250,5", 1003m], [], [null, "Tổng cộng"]])]);
        var normName = project.Code + "_Tổng hợp_TH. Phê duyệt định mức.xlsx";
        using var priceDenied = await Send(restricted, project.Id, "norm/preview", normName, norm);
        Assert.Equal(HttpStatusCode.NotFound, priceDenied.StatusCode);
        using var preview = await Send(client, project.Id, "norm/preview", normName, norm);
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var previewBody = await preview.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Empty(previewBody.GetProperty("errors").EnumerateArray());
        Assert.Equal(1250.5m, previewBody.GetProperty("items")[0].GetProperty("quantity").GetDecimal());
        Assert.Equal(0, await scenario.Db.Set<NormRevision>().CountAsync());
        Assert.Empty(await scenario.Db.Set<SourceRecord>().ToArrayAsync());

        var key = Guid.NewGuid();
        using var first = await Send(client, project.Id, "norm/import", normName, norm, key);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var firstId = (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var replay = await Send(client, project.Id, "norm/import", normName, norm, key);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(firstId, (await replay.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
        using var duplicate = await Send(client, project.Id, "norm/import", normName, norm, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        using var changed = await Send(client, project.Id, "norm/import", project.Code + "_Tên khác.xlsx", norm, key);
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
        Assert.Equal(1003m, await scenario.Db.Set<NormLine>().Select(row => row.ReferencePrice).SingleAsync());

        var proposal = Proposal(project.Code, "M-OLD");
        var proposalName = project.Code + "_Tổng hợp_ĐX-12.xlsx";
        using var invalid = await Send(client, project.Id, "proposal/import", proposalName, Proposal(project.Code, "UNKNOWN"), Guid.NewGuid());
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(0, await scenario.Db.Set<Proposal>().CountAsync());
        using var otherProject = await Send(client, scenario.OtherProject.Id, "proposal/import", proposalName, proposal, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.NotFound, otherProject.StatusCode);
        var competing = await Task.WhenAll(
            Send(client, project.Id, "proposal/import", proposalName, proposal, Guid.NewGuid()),
            Send(client, project.Id, "proposal/import", proposalName, proposal, Guid.NewGuid()));
        using var imported = Assert.Single(competing, response => response.StatusCode == HttpStatusCode.OK);
        using var conflicted = Assert.Single(competing, response => response.StatusCode == HttpStatusCode.Conflict);
        var proposalRevision = await scenario.Db.Set<ProposalRevision>().SingleAsync();
        var proposalLine = await scenario.Db.Set<ProposalLine>().SingleAsync();
        Assert.Equal(writer.Id, proposalRevision.RecordedBy);
        Assert.Equal("ĐX-12", proposalRevision.SourceNumber);
        Assert.Equal(new DateOnly(2026, 12, 1), proposalRevision.BusinessDate);
        Assert.Equal(new DateOnly(2026, 12, 9), proposalLine.RequiredOn);
        Assert.Equal(material.Id, proposalLine.MaterialId);
        Assert.Equal(2, await scenario.Db.Set<SourceRecord>().CountAsync());
        Assert.True(await scenario.Db.Set<SourceLink>().AnyAsync(row => row.TargetId == proposalRevision.Id));
        Assert.Empty(await scenario.Db.Set<ApprovalRound>().ToArrayAsync());
        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", scenario.Db.Database.ProviderName);

        scenario.Db.Add(new MaterialAlias { MaterialId = material.Id, Code = "000123" });
        await scenario.Db.SaveChangesAsync();
        var templatePath = $"/api/procurement/projects/{project.Id}/workbooks";
        using var forbiddenTemplate = await restricted.GetAsync(templatePath + "/proposal/template");
        Assert.Equal(HttpStatusCode.NotFound, forbiddenTemplate.StatusCode);
        var normTemplate = await client.GetByteArrayAsync(templatePath + "/norm/template");
        Assert.Equal(new[] { "BM01_ÁP GIÁ", "TH_ÁP GIÁ", "Hướng dẫn" }, ProcurementWorkbook.Read(normTemplate).Select(sheet => sheet.Name));
        var completedNorm = FillTemplate(normTemplate, (2, ["1", "Cơ điện", "000123", "Vật tư", "EA", 2.25m, null]));
        Assert.False(ProcurementWorkbook.Read(completedNorm)[0].At(2, "C")!.Numeric);
        using var normPreview = await Send(client, project.Id, "norm/preview", "Mau dinh muc.xlsx", completedNorm);
        normPreview.EnsureSuccessStatusCode();
        Assert.Empty((await normPreview.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").EnumerateArray());
        using var templateNormImport = await Send(client, project.Id, "norm/import", "Mau dinh muc.xlsx", completedNorm,
            Guid.NewGuid(), $"&previousRevisionId={firstId}");
        templateNormImport.EnsureSuccessStatusCode();
        var proposalTemplate = await client.GetByteArrayAsync(templatePath + "/proposal/template");
        var invalidTemplate = FillTemplate(proposalTemplate, (3, [1, "000123", "Vật tư", "EA", "không hợp lệ"]));
        using var invalidTemplatePreview = await Send(client, project.Id, "proposal/preview", "Mau de xuat.xlsx", invalidTemplate);
        invalidTemplatePreview.EnsureSuccessStatusCode();
        var issue = Assert.Single((await invalidTemplatePreview.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").EnumerateArray());
        Assert.Equal(3, issue.GetProperty("row").GetInt32());
        Assert.Equal("E", issue.GetProperty("column").GetString());
        var completedProposal = FillTemplate(proposalTemplate, (3, [1, "000123", "Vật tư", "EA", 2m, "09/12/2026"]));
        using var templateProposal = await Send(client, project.Id, "proposal/import", "Mau de xuat.xlsx", completedProposal, Guid.NewGuid());
        templateProposal.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Control_export_and_legacy_catalog_use_real_project_scope_and_recognize_revoked_rounds()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var project = scenario.Project;
        var user = await scenario.AddUser();
        await scenario.Grant(user, project, ProcurementAction.ProposalRead, ProcurementAction.ReportExport,
            ProcurementAction.CatalogRead, ProcurementAction.CatalogRequest);
        using var client = await scenario.Login(user);
        await CoreFixture.Csrf(client);
        var proposal = new Proposal { Id = Guid.NewGuid(), ProjectId = project.Id, BusinessNumber = "QA-01" };
        var approved = new ProposalRevision { Id = Guid.NewGuid(), ProposalId = proposal.Id, Revision = 1, LegacyState = "approved" };
        var revoked = new Proposal { Id = Guid.NewGuid(), ProjectId = project.Id, BusinessNumber = "QA-02" };
        var revision = new ProposalRevision { Id = Guid.NewGuid(), ProposalId = revoked.Id, Revision = 1, LegacyState = "revoked" };
        var round = new ApprovalRound { Id = Guid.NewGuid(), ProposalRevisionId = revision.Id, Workflow = "legacy_proposal", SubmittedAt = DateTimeOffset.UtcNow };
        scenario.Db.AddRange(proposal, approved, revoked, revision, round,
            new ProposalLine { Id = Guid.NewGuid(), RevisionId = approved.Id, Description = "Cáp", RequestedQuantity = 2, UnitSnapshot = "m" });
        for (var i = 1; i <= 2; i++)
        {
            var code = $"DIEN_CAP_{i}_VN";
            scenario.Db.Add(new LegacyMaterialCatalogRow { SourceRevision = 1, Ordinal = i, Code = code, NormalizedCode = code,
                Name = $"Cáp điện {i}", Unit = "m", SourceRow = JsonSerializer.Serialize(new[] { code, "DIEN", "CAP", i.ToString(), "", "VN", "m", $"Cáp điện {i}" }) });
        }
        await scenario.Db.SaveChangesAsync();
        const string control = "/api/procurement/proposals?view=control&export=true&selectedId=";
        var sheet = Assert.Single(ProcurementWorkbook.Read(await client.GetByteArrayAsync(control + proposal.Id)));
        Assert.Equal("QA-01", sheet.Rows[2]["B"].Value);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(control + revoked.Id)).StatusCode);
        const string history = "/api/procurement/reports/signing-timeline?view=scope";
        var counts = await client.GetFromJsonAsync<JsonElement>(history + "&counts=true");
        Assert.Equal(0, counts.GetProperty("active").GetInt32());
        var inbox = await client.GetFromJsonAsync<JsonElement>(history + "&inbox=true&roundId=" + round.Id);
        Assert.Equal("revoked", inbox.GetProperty("items")[0].GetProperty("status").GetString());
        var policy = await client.GetFromJsonAsync<JsonElement>("/api/procurement/catalog/code-conventions");
        Assert.Equal("DIEN", policy.GetProperty("settings").GetProperty("pairs")[0].GetProperty("category").GetString());
        using var suggestion = await Command(client, $"/api/procurement/projects/{project.Id}/code-requests/suggest", new[] { "Cáp điện 4" });
        suggestion.EnsureSuccessStatusCode();
        Assert.Equal("CAP", (await suggestion.Content.ReadFromJsonAsync<JsonElement>())[0].GetProperty("type").GetString());
    }

    [Fact]
    public async Task Library_workbook_creates_a_reviewable_batch_and_last_signature_applies_all_codes()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var project = scenario.Project;
        var author = await scenario.AddUser();
        var approver = await scenario.AddUser();
        await scenario.Grant(author, project, ProcurementAction.BusinessConfigWrite, ProcurementAction.CatalogRequest,
            ProcurementAction.CatalogRead, ProcurementAction.ProjectConfigure);
        await scenario.Grant(approver, project, ProcurementAction.CatalogApprove);
        using var writer = await scenario.Login(author);
        using var signer = await scenario.Login(approver);
        await CoreFixture.Csrf(writer);
        await CoreFixture.Csrf(signer);
        scenario.Db.Add(new MaterialUnit { Id = Guid.NewGuid(), Code = "Cái", Name = "Cái" });
        await scenario.Db.SaveChangesAsync();
        var policy = new { expectedRevision = 0, settings = new { pairs = new[] { new { category = "DM", type = "T1" } },
            brands = new[] { "H1" }, origins = new[] { "VN", "JP" } } };
        using var configured = await Command(writer, $"/api/procurement/projects/{project.Id}/configuration/code-conventions", policy);
        Assert.Equal(HttpStatusCode.OK, configured.StatusCode);
        using var codePreview = await Command(writer, $"/api/procurement/projects/{project.Id}/code-requests/preview",
            new { policyRevision = 1, lines = new[] { new { category = "DM", type = "T1", specification = "Ø16x0,58", brand = "H1",
                origin = "VN", unit = "Cái", name = "Vật tư mẫu" } } });
        codePreview.EnsureSuccessStatusCode();
        var candidate = (await codePreview.Content.ReadFromJsonAsync<JsonElement>())[0];
        Assert.Equal("DM_T1_D16x0c58_H1_VN", candidate.GetProperty("code").GetString());
        Assert.Equal(JsonValueKind.Null, candidate.GetProperty("error").ValueKind);
        using var stale = await Command(writer, $"/api/procurement/projects/{project.Id}/configuration/code-conventions", policy);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);

        var name = "Mau thu vien.xlsx";
        var template = await writer.GetByteArrayAsync($"/api/procurement/projects/{project.Id}/workbooks/catalog/template");
        var bytes = FillTemplate(template, (2, ["DM", "T1", "Ø16 × 0,58", "H1", "VN", "Cái", "Ống mẫu"]),
            (3, ["DM", "T1", "20 × 1.5", "H1", "JP", "Cái", "Thanh mẫu"]));
        using var preview = await Send(writer, project.Id, "catalog/preview", name, bytes);
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var rows = (await preview.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items");
        Assert.Equal("DM_T1_D16x0c58_H1_VN", rows[0].GetProperty("code").GetString());
        Assert.Equal(JsonValueKind.Null, rows[1].GetProperty("error").ValueKind);
        using var duplicates = await Send(writer, project.Id, "catalog/preview", name, Library(duplicate: true));
        var invalid = (await duplicates.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items")[1];
        Assert.Equal("duplicate_material_structure", invalid.GetProperty("error").GetString());
        Assert.Empty(await scenario.Db.Set<CodeRequestRevision>().ToArrayAsync());

        var importQuery = $"&policyRevision=1&signer={approver.Id}";
        using var submitted = await Send(writer, project.Id, "catalog/import", name, bytes, Guid.NewGuid(), importQuery);
        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
        var result = await submitted.Content.ReadFromJsonAsync<JsonElement>();
        var round = result.GetProperty("id").GetGuid();
        var anchor = result.GetProperty("relatedId").GetGuid();
        Assert.Equal(2, await scenario.Db.Set<CodeRequestRevision>().CountAsync(row => row.Id == anchor || row.BatchAnchorRevisionId == anchor));
        Assert.Empty(await scenario.Db.Set<Material>().ToArrayAsync());
        var step = await scenario.Db.Set<ApprovalStep>().Where(row => row.RoundId == round).Select(row => row.Id).SingleAsync();
        var asset = await scenario.File(approver.Id, "procurement-signature");
        using var decided = await Command(signer,
            $"/api/procurement/projects/{project.Id}/code-requests/{anchor}/rounds/{round}/steps/{step}/decision",
            new { expectedVersion = 0, approve = true, signatureId = asset.Id });
        Assert.Equal(HttpStatusCode.OK, decided.StatusCode);
        Assert.Equal("approved", (await decided.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("state").GetString());
        Assert.Equal(2, await scenario.Db.Set<ProjectMaterial>().CountAsync(row => row.ProjectId == project.Id));
        var library = await writer.GetFromJsonAsync<JsonElement>("/api/procurement/code-requests?approved=true");
        Assert.Equal(2, library.GetProperty("count").GetInt32());
        Assert.Equal("approved", library.GetProperty("items")[0].GetProperty("state").GetString());
        Assert.Equal(1, await scenario.Db.Set<ApprovalDecision>().CountAsync());
        Assert.Equal(1, await scenario.Db.Set<SourceLink>().CountAsync(row => row.TargetId == anchor));
        var dependencies = await writer.GetFromJsonAsync<JsonElement>($"/api/procurement/projects/{project.Id}/archive-dependencies");
        Assert.Equal(2, dependencies.GetProperty("requests").GetInt32());
        Assert.Equal(2, dependencies.GetProperty("materials").GetInt32());
    }

    [Fact]
    public async Task P04_upgrade_and_replay_preserve_unbatched_pending_code_request()
    {
        var target = await fixture.CreateDatabase();
        await using var before = target.Context();
        await before.GetService<IMigrator>().MigrateAsync("20261224044956_ProcurementWorkflowBackend");
        var projectId = Guid.NewGuid();
        var request = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        var round = Guid.NewGuid();
        var actor = Guid.NewGuid();
        await ProcurementTestDatabase.SeedOriginalProject(before,
            new Project { Id = projectId, CompanyId = Guid.NewGuid(), Code = "P04-ONLY", Name = "P04 synthetic" });
        await before.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO procurement.code_request_revisions ("Id", "ProjectId", "RequestId", "Revision", "ProposedCode", "Description", "RecordedBy")
            VALUES ({request}, {projectId}, {requestId}, 1, 'EQ', 'Synthetic old request', {actor})
            """);
        before.Add(new ApprovalRound { Id = round, Workflow = "catalog", CodeRequestRevisionId = request, SubmittedBy = actor,
            SubmittedAt = DateTimeOffset.UtcNow });
        await before.SaveChangesAsync();
        Assert.Equal(0, await target.Migrate());
        Assert.Equal(0, await target.Migrate());
        await using var after = target.Context();
        Assert.Empty(await after.Database.GetPendingMigrationsAsync());
        var revision = await after.Set<CodeRequestRevision>().SingleAsync(row => row.Id == request);
        Assert.Null(revision.BatchAnchorRevisionId);
        Assert.Equal(actor, revision.RecordedBy);
        Assert.Equal(round, await after.Set<ApprovalRound>().Where(row => row.CodeRequestRevisionId == request).Select(row => row.Id).SingleAsync());
    }

    [Fact]
    public void Workbook_formula_text_is_safe_and_external_relationship_is_ignored()
    {
        var bytes = ProcurementWorkbook.Write([new("Thử nghiệm", [["=1+1", "@SUM(A1)", "+1", "-1", "Tiếng Việt", 42m]])]);
        var sheet = Assert.Single(ProcurementWorkbook.Read(bytes));
        Assert.Equal("=1+1", sheet.At(1, "A")!.Value);
        Assert.False(sheet.At(1, "A")!.Numeric);
        Assert.True(sheet.At(1, "F")!.Numeric);
        using var stream = new MemoryStream();
        stream.Write(bytes);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            var xmlns = XNamespace.Get("http://schemas.openxmlformats.org/package/2006/relationships");
            using var part = zip.CreateEntry("xl/worksheets/_rels/sheet1.xml.rels").Open();
            new XElement(xmlns + "Relationships", new XElement(xmlns + "Relationship", new XAttribute("Id", "rId1"),
                new XAttribute("Target", "https://example.invalid/workbook"), new XAttribute("TargetMode", "External"))).Save(part);
        }
        // The address is never opened. Only the values that Excel saved are read.
        Assert.Equal("=1+1", Assert.Single(ProcurementWorkbook.Read(stream.ToArray())).At(1, "A")!.Value);
    }

    private static byte[] Proposal(string code, string material) => ProcurementWorkbook.Write([
        new("Lệnh đề xuất", [["LỆNH ĐỀ XUẤT VẬT TƯ"], [$"Mã dự án: {code}"], ["Số đề xuất: 12 ngày đề xuất: 01/12/2026"],
            ["TT", "Mã Hàng", "Nội dung", "Đơn vị", "Số lượng đề xuất", "Ngày giao"], [null, null, null, null, "Lần này"],
            [1, material, "Vật tư", "EA", 2m, new DateOnly(2026, 12, 9).DayNumber - new DateOnly(1899, 12, 30).DayNumber],
            [null, "Tổng lỗi"]])]);

    private static byte[] Library(bool duplicate) => ProcurementWorkbook.Write([
        new("Thư viện", [["TT", "Mã hạng mục", "Loại vật tư", "Quy cách", "Hãng sản xuất", "Xuất xứ", "Đơn vị tính", "Tên hạng mục"],
            [1, "DM", "T1", "Ø16 × 0,58", "H1", "VN", "Cái", "Ống mẫu"],
            [2, "DM", "T1", duplicate ? "Phi 16 x 0.58" : "20 × 1.5", "H1", "JP", "Cái", "Thanh mẫu"]])]);

    internal static byte[] FillTemplate(byte[] template, params (int Row, object?[] Values)[] edits)
    {
        const string path = "xl/worksheets/sheet1.xml";
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        using var stream = new MemoryStream();
        stream.Write(template);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.GetEntry(path)!;
            XDocument sheet;
            using (var input = entry.Open()) sheet = XDocument.Load(input);
            var data = sheet.Root!.Element(ns + "sheetData")!;
            foreach (var edit in edits)
            {
                var row = data.Elements(ns + "row").SingleOrDefault(item => (int?)item.Attribute("r") == edit.Row);
                if (row is null)
                {
                    row = new XElement(ns + "row", new XAttribute("r", edit.Row));
                    data.Add(row);
                }
                for (var column = 0; column < edit.Values.Length; column++)
                {
                    var value = edit.Values[column];
                    if (value is null) continue;
                    var name = $"{(char)('A' + column)}{edit.Row}";
                    var cell = row.Elements(ns + "c").SingleOrDefault(item => (string?)item.Attribute("r") == name);
                    if (cell is null)
                    {
                        cell = new XElement(ns + "c", new XAttribute("r", name));
                        row.Add(cell);
                    }
                    cell.SetAttributeValue("t", value is string ? "inlineStr" : null);
                    cell.ReplaceNodes(value is string text ? new XElement(ns + "is", new XElement(ns + "t", text))
                        : new XElement(ns + "v", Convert.ToString(value, CultureInfo.InvariantCulture)));
                }
            }
            entry.Delete();
            using var output = zip.CreateEntry(path).Open();
            sheet.Save(output);
        }
        return stream.ToArray();
    }

    private static async Task<HttpResponseMessage> Command(HttpClient client, string path, object data)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(data) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, Guid project, string path, string name, byte[] data, Guid? key = null, string? query = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"/api/procurement/projects/{project}/workbooks/{path}?fileName={Uri.EscapeDataString(name)}{query}");
        if (key.HasValue) request.Headers.Add("Idempotency-Key", key.Value.ToString("D"));
        request.Content = new ByteArrayContent(data);
        request.Content.Headers.ContentType = new(ProcurementWorkbook.ContentType);
        return await client.SendAsync(request);
    }
}
