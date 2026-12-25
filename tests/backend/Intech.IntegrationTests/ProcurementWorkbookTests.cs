using System.IO.Compression;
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
        var bytes = Library(duplicate: false);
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
    public void Workbook_formula_text_is_safe_and_external_relationship_is_rejected()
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
        Assert.Throws<InvalidDataException>(() => ProcurementWorkbook.Read(stream.ToArray()));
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
