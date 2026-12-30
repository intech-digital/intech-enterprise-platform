using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Intech.Api.Procurement;
using Intech.BuildingBlocks.Core;
using Intech.Procurement.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace Intech.IntegrationTests;

[Trait("Category", "Docker")]
public sealed class ProcurementNormTests(ProcurementFixture fixture) : IClassFixture<ProcurementFixture>
{
    private const string FileName = "Danh muc phe duyet vat tu.xlsx";

    // Synthetic list with the same shape as the company form: Roman work items, letter and dotted subgroups, an unnumbered group,
    // names in either text column, repeated codes, text quantities and quantities that carry a unit.
    private static readonly object?[][] ListRows =
    [
        ["I", "Thiết bị"],
        ["A", "Thiết bị chính"],
        [1, "TB-01", "Quạt cấp", "Q1", "TB", "HANG-A", "VN", "Bộ", 2m, 3m],
        [2, "VT-01", "Thanh treo", "M8", "TP", null, "VN", "Cái", 10m, 12m],
        [3, "VT-01", "Thanh treo", "M8", "TP", null, "VN", "Cái", null, 5m],
        ["B", null, "Giá đỡ"],
        [1, "VT-01", "Thanh treo", "M8", "TP", null, "VN", "Cái", "Lot", 7m, null, null, "Theo bản vẽ"],
        ["II", "Hệ thống điện", "Chủ đầu tư cấp nguồn"],
        ["II.1", "Cáp điện"],
        [1, "CD-01", "Cáp nguồn", "3x4", "DN", "HANG-B", "VN", "m", "80m", 85.5m],
        [null, "Vật tư phụ"],
        [1, "VT-01", "Thanh treo", "M8", "TP", null, "VN", "kg", "Lot phụ kiện", 0m],
        [2, "CD-02", "Đầu cốt", null, "DN", null, null, "Cái", 4m, null],
        ["III", "Thông gió"],
        ["C", "Van gió"],
        [1, "TB-01", "Quạt cấp", "Q1", "TB", "HANG-A", "VN", "Bộ", "5m2", 1m],
        ["C.I", "Van phụ"],
        [1, "VT-09", "Van chưa có mã", "D100", "OG", null, "VN", "Cái", 1m, 1m]
    ];

    internal static byte[] Workbook(object?[][]? rows = null) => ProcurementWorkbook.Write([new("DMVT", [["DANH MỤC PHÊ DUYỆT HẠN MỨC VẬT TƯ"], ["Dự án: Tổng hợp"], [], [],
        ["TT", "Mã Hàng", "Nội dung chi tiết vật tư", "Quy cách", "Hạng\r\nmục", "Hãng sản xuất", "Xuất xứ", "Đơn vị", "KL theo HĐ", "KL BVTC\r\nđược duyệt", "Đơn giá", "Thành tiền", "Ghi Chú"],
        .. rows ?? ListRows])]);

    private sealed class Setup(ProcurementAccessTests.Scenario scenario) : IAsyncDisposable
    {
        public ProcurementAccessTests.Scenario Scenario { get; } = scenario;
        public string Root => $"/projects/{Scenario.Project.Id}";
        public required HttpClient Writer { get; init; }
        public required HttpClient Approver { get; init; }
        public required HttpClient Reader { get; init; }
        public required CoreUser Signer { get; init; }
        public required CoreUser Author { get; init; }
        public required StoredFile Signature { get; init; }
        public required StoredFile AuthorSignature { get; init; }
        public Dictionary<string, Guid> Materials { get; } = [];

        public async ValueTask DisposeAsync()
        {
            Writer.Dispose(); Approver.Dispose(); Reader.Dispose();
            await Scenario.DisposeAsync();
        }
    }

    private async Task<Setup> Start(bool prices = true)
    {
        var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var project = scenario.Project;
        var author = await scenario.AddUser();
        var signer = await scenario.AddUser();
        var reader = await scenario.AddUser();
        ProcurementAction[] actions = [ProcurementAction.ProjectConfigure, ProcurementAction.NormWrite, ProcurementAction.NormRead, ProcurementAction.CatalogRead,
            ProcurementAction.CatalogRequest, ProcurementAction.ProposalWrite, ProcurementAction.ProposalRead, ProcurementAction.ReportExport, ProcurementAction.ProposalArchive];
        await scenario.Grant(author, project, prices ? [.. actions, ProcurementAction.NormPrice, ProcurementAction.PriceRead] : actions);
        await scenario.Grant(signer, project, ProcurementAction.NormApprove, ProcurementAction.CatalogApprove, ProcurementAction.ProposalSignController);
        await scenario.Grant(reader, project, ProcurementAction.NormRead, ProcurementAction.ProposalRead);
        var setup = new Setup(scenario) { Writer = await Session(scenario, author), Approver = await Session(scenario, signer), Reader = await Session(scenario, reader),
            Signer = signer, Author = author, Signature = await scenario.File(signer.Id, "procurement-signature"), AuthorSignature = await scenario.File(author.Id, "procurement-signature") };
        var units = new[] { ("CAI", "Cái"), ("BO", "Bộ"), ("M", "m"), ("KG", "kg") }.ToDictionary(row => row.Item1, row => new MaterialUnit { Id = Guid.NewGuid(), Code = row.Item1, Name = row.Item2 });
        scenario.Db.AddRange(units.Values);
        foreach (var (key, code, unit) in new[] { ("TB-01", "TB-01", "BO"), ("VT-01", "VT-01", "CAI"), ("VT-01/KG", "VT-01", "KG"), ("CD-01", "CD-01", "M"), ("CD-02", "CD-02", "CAI"), ("VT-02", "VT-02", "CAI") })
        {
            var material = new Material { Id = Guid.NewGuid(), Code = code, Name = "Danh mục " + key, UnitId = units[unit].Id };
            setup.Materials[key] = material.Id;
            scenario.Db.AddRange(material, new ProjectMaterial { ProjectId = project.Id, MaterialId = material.Id });
        }
        await scenario.Db.SaveChangesAsync();
        await Execute(setup.Writer, HttpMethod.Put, setup.Root + "/configuration", new { expectedVersion = 0, project.Name, hasNorm = true });
        return setup;
    }

    [Fact]
    public void Material_list_reader_keeps_groups_order_repeated_codes_and_original_quantities()
    {
        var parsed = ProcurementNormWorkbook.Parse(ProcurementWorkbook.Read(Workbook()), FileName);
        var paths = ProcurementNormStructure.Paths(parsed.Content.Groups);
        var lines = parsed.Content.Lines;
        Assert.Equal(["I. Thiết bị", "I. Thiết bị / A. Thiết bị chính", "I. Thiết bị / B. Giá đỡ", "II. Hệ thống điện", "II. Hệ thống điện / II.1. Cáp điện",
            "II. Hệ thống điện / II.1. Cáp điện / Vật tư phụ", "III. Thông gió", "III. Thông gió / C. Van gió", "III. Thông gió / C. Van gió / C.I. Van phụ"],
            parsed.Content.Groups.Select(row => paths[row.Key]));
        Assert.Equal("Chủ đầu tư cấp nguồn", parsed.Content.Groups[3].Note);
        Assert.Equal(9, lines.Length);
        Assert.Equal(lines.Length, lines.Select(row => row.Key).Distinct().Count());
        Assert.Equal(4, lines.Count(row => row.Code == "VT-01"));
        Assert.Equal([8, 9, 10, 12, 15, 17, 18, 21, 23], lines.Select(row => row.SourceRow!.Value));
        Assert.Equal((2m, 3m), (lines[0].ContractQuantity, lines[0].Quantity));
        Assert.Equal((null, null), (lines[2].ContractQuantity, lines[2].ContractText));
        Assert.Equal((null, "Lot"), (lines[3].ContractQuantity, lines[3].ContractText));
        Assert.Equal("Theo bản vẽ", lines[3].Note);
        Assert.Equal((80m, "80m"), (lines[4].ContractQuantity, lines[4].ContractText));
        Assert.Equal((null, "Lot phụ kiện", 0m), (lines[5].ContractQuantity, lines[5].ContractText, lines[5].Quantity));
        Assert.Null(lines[6].Quantity);
        Assert.Equal((null, "5m2"), (lines[7].ContractQuantity, lines[7].ContractText));
        Assert.Contains(parsed.Issues, row => row.Code == "contract_quantity_unit_mismatch" && row.Row == 21 && row.Severity == "warning");

        // Exported rows can be read back without losing order, groups, repeated codes or text quantities.
        var again = ProcurementNormWorkbook.Parse(ProcurementWorkbook.Read(ProcurementNormWorkbook.Build(parsed.Content, null, "Dự án", "Phiên bản")), FileName);
        Assert.Equal(paths.Values, ProcurementNormStructure.Paths(again.Content.Groups).Values);
        Assert.Equal(lines.Select(Facts), again.Content.Lines.Select(Facts));
        var rematched = ProcurementNormWorkbook.Match(parsed.Content, again.Content, append: false);
        Assert.Equal((9, 0, 0), (rematched.Kept, rematched.Added, rematched.Removed));
        Assert.Equal(lines.Select(row => row.Key), rematched.Content.Lines.Select(row => row.Key));

        static object Facts(ProcurementNormStructure.Line row) => (row.Number, row.Code, row.Description, row.Specification, row.Category, row.Brand, row.Origin, row.Unit,
            row.ContractQuantity, row.ContractText, row.Quantity, row.QuantityText, row.Note);
    }

    [Fact]
    public async Task Imported_list_is_previewed_linked_requested_submitted_and_exported()
    {
        await using var s = await Start();
        var file = Workbook();
        var preview = await Upload(s, "preview", file);
        Assert.Equal(9, preview.GetProperty("summary").GetProperty("lines").GetInt32());
        Assert.Equal(3, preview.GetProperty("summary").GetProperty("sections").GetInt32());
        Assert.Equal(8, preview.GetProperty("summary").GetProperty("linked").GetInt32());
        Assert.Contains(preview.GetProperty("issues").EnumerateArray(), row => row.GetProperty("code").GetString() == "code_unit_conflict");
        Assert.Contains(preview.GetProperty("issues").EnumerateArray(), row => row.GetProperty("code").GetString() == "unknown_material" && row.GetProperty("row").GetInt32() == 23);
        Assert.Empty(await s.Scenario.Db.Set<NormDraft>().ToArrayAsync());

        await Upload(s, "import", file);
        var draft = await Draft(s);
        Assert.Equal(9, draft["lines"]!.AsArray().Count);
        var keys = Keys(draft);
        Assert.Equal("workbook_already_imported", (await Upload(s, "import", file, "&expectedVersion=0", HttpStatusCode.Conflict)).GetProperty("code").GetString());
        await Upload(s, "import", file, "&expectedVersion=0&repeat=true");
        draft = await Draft(s);
        Assert.Equal(keys, Keys(draft));

        // A failing import leaves the draft as it was.
        await Upload(s, "import", Workbook([["I", "Chỉ có hạng mục"]]), "&expectedVersion=1", HttpStatusCode.BadRequest);
        await Upload(s, "import", Workbook([[1, "VT-02", "Mới", null, "TP", null, null, "Cái", 1m, 1m]]), "&expectedVersion=0", HttpStatusCode.PreconditionFailed);
        Assert.Equal(1, (await Draft(s))["version"]!.GetValue<long>());

        var blocked = await Execute(s.Writer, HttpMethod.Post, s.Root + "/norm-draft/submit", new { expectedVersion = 1, signers = new[] { s.Signer.Id } }, HttpStatusCode.Conflict);
        Assert.Equal("norm_draft_has_errors", blocked.GetProperty("code").GetString());
        // One of the new codes waits for approval in the older request flow. It is told apart, and can be created all the same.
        var open = draft["lines"]!.AsArray().First(row => row!["materialId"] is null)!;
        var unit = await s.Scenario.Db.Set<MaterialUnit>().FirstAsync(row => s.Scenario.Db.Set<Material>().Any(item => item.Id == s.Materials["VT-01"] && item.UnitId == row.Id));
        var requested = await Execute(s.Writer, HttpMethod.Post, s.Root + "/code-requests",
            new { code = open["code"]!.GetValue<string>(), description = "Vật tư đề nghị trước", unitId = unit.Id, signers = new[] { s.Signer.Id } });
        Assert.Contains((await Draft(s))["issues"]!.AsArray(), row => row!["code"]!.GetValue<string>() == "code_pending");
        var known = await s.Scenario.Db.Set<ProjectMaterial>().CountAsync(row => row.ProjectId == s.Scenario.Project.Id);
        await Execute(s.Reader, HttpMethod.Post, s.Root + "/norm-draft/codes", new { expectedVersion = 1 }, HttpStatusCode.NotFound);
        // Whoever writes the norm creates the missing codes without an approval.
        await Execute(s.Writer, HttpMethod.Post, s.Root + "/norm-draft/codes", new { expectedVersion = 1 });
        draft = await Draft(s);
        Assert.All(draft["lines"]!.AsArray(), row => Assert.NotNull(row!["materialId"]));
        Assert.DoesNotContain(draft["issues"]!.AsArray(), row => row!["severity"]!.GetValue<string>() == "error");
        var created = await s.Scenario.Db.Set<ProjectMaterial>().CountAsync(row => row.ProjectId == s.Scenario.Project.Id);
        Assert.True(created > known);
        Assert.Equal("norm_no_codes_to_create", (await Execute(s.Writer, HttpMethod.Post, s.Root + "/norm-draft/codes", new { expectedVersion = 2 }, HttpStatusCode.Conflict)).GetProperty("code").GetString());
        // The older request can still be approved. It uses the code that exists by now.
        var step = await Step(s, Id(requested));
        await Execute(s.Approver, HttpMethod.Post, $"{s.Root}/code-requests/{Related(requested)}/rounds/{Id(requested)}/steps/{step}/decision",
            new { expectedVersion = 0, approve = true, signatureId = s.Signature.Id });
        Assert.Equal(created, await s.Scenario.Db.Set<ProjectMaterial>().CountAsync(row => row.ProjectId == s.Scenario.Project.Id));

        var revision = await SubmitDraft(s, 2);
        var stored = await s.Reader.GetFromJsonAsync<JsonElement>($"/api/procurement{s.Root}/norms/{revision}");
        Assert.All(stored.GetProperty("lines").EnumerateArray(), row => Assert.Equal(JsonValueKind.String, row.GetProperty("materialId").ValueKind));
        Assert.Equal(keys, stored.GetProperty("lines").EnumerateArray().Select(row => row.GetProperty("lineKey").GetGuid()));
        Assert.Equal(9, stored.GetProperty("groups").GetArrayLength());
        Assert.Equal("approved", stored.GetProperty("revision").GetProperty("state").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await s.Reader.GetAsync($"/api/procurement{s.Root}/norms/{revision}/workbook")).StatusCode);
        var sheets = ProcurementWorkbook.Read(await s.Writer.GetByteArrayAsync($"/api/procurement{s.Root}/norms/{revision}/workbook"));
        Assert.Equal(["DMVT", "Tổng hợp theo mã"], sheets.Select(row => row.Name));
        var total = sheets[1].Rows.Single(row => row.Value.GetValueOrDefault("B")?.Value == "VT-01" && row.Value["D"].Value == "Cái").Value;
        Assert.Equal((3m, 10m, 24m, "Lot"), (Number("E"), Number("F"), Number("G"), total["H"].Value));
        decimal Number(string column) => decimal.Parse(total[column].Value, System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task Draft_keeps_order_and_identity_and_a_new_version_leaves_the_approved_norm_in_force()
    {
        await using var s = await Start();
        await Upload(s, "import", Workbook(ListRows[..^2]));
        var first = await SubmitDraft(s, 0);
        await Execute(s.Writer, HttpMethod.Post, s.Root + "/norm-draft", new { });
        var draft = await Draft(s);
        var keys = Keys(draft);
        var lines = draft["lines"]!.AsArray();
        // Move the first line to the end and into another group, change a quantity, drop one line and add a duplicate of an existing code.
        var moved = lines[0]!; lines.RemoveAt(0); moved["group"] = draft["groups"]!.AsArray()[7]!["key"]!.DeepClone(); lines.Add(moved);
        lines[0]!["quantity"] = 20m;
        lines.RemoveAt(5);
        var added = Guid.NewGuid();
        lines.Add(new JsonObject { ["key"] = added, ["group"] = null, ["materialId"] = s.Materials["VT-01"], ["code"] = "VT-01", ["unit"] = "Cái", ["quantity"] = 1 });
        draft["groups"]!.AsArray()[2]!["name"] = "Giá đỡ thiết bị";
        await Save(s, draft, 0);
        var saved = await Draft(s);
        Assert.Equal(lines.Select(row => row!["key"]!.GetValue<Guid>()), Keys(saved));

        var diff = await s.Writer.GetFromJsonAsync<JsonElement>($"/api/procurement{s.Root}/norms/compare?from={first}");
        var summary = diff.GetProperty("summary");
        Assert.Equal((1, 1, 1, 1), (summary.GetProperty("added").GetInt32(), summary.GetProperty("removed").GetInt32(), summary.GetProperty("group").GetInt32(), summary.GetProperty("quantity").GetInt32()));
        Assert.Equal("renamed", Assert.Single(diff.GetProperty("groups").EnumerateArray()).GetProperty("kind").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await s.Reader.GetAsync($"/api/procurement{s.Root}/norms/compare?from={first}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Reader.GetAsync($"/api/procurement{s.Root}/norm-draft")).StatusCode);
        await Execute(s.Writer, HttpMethod.Put, s.Root + "/norm-draft", Input(saved, 0), HttpStatusCode.PreconditionFailed);

        var submit = new { expectedVersion = 1, signers = new[] { s.Signer.Id } };
        Assert.Equal("norm_change_reason_required", (await Execute(s.Writer, HttpMethod.Post, s.Root + "/norm-draft/submit", submit, HttpStatusCode.BadRequest)).GetProperty("code").GetString());
        saved["changeReason"] = "Cập nhật theo bản vẽ";
        await Save(s, saved, 1);
        var pending = await Execute(s.Writer, HttpMethod.Post, s.Root + "/norm-draft/submit", submit with { expectedVersion = 2 });
        var second = Related(pending);
        Assert.Equal(first, (await s.Writer.GetFromJsonAsync<JsonElement>($"/api/procurement{s.Root}/norm-lines")).GetProperty("revisionId").GetGuid());
        // The submitted version can be corrected while it waits. Its signer keeps the submitted content until the correction is submitted.
        await Execute(s.Writer, HttpMethod.Post, s.Root + "/norm-draft", new { });
        var corrected = await Draft(s);
        Assert.Equal(2, corrected["pending"]!.GetValue<int>());
        Assert.Equal(s.Signer.Id, corrected["signers"]!.AsArray().Single()!.GetValue<Guid>());
        Assert.Equal(Keys(saved), Keys(corrected));
        corrected["lines"]!.AsArray()[0]!["quantity"] = 21m;
        corrected["changeReason"] = "Sửa trong lúc chờ duyệt";
        await Save(s, corrected, 0);
        Assert.Equal(20m, (await s.Scenario.Db.Set<NormLine>().AsNoTracking().SingleAsync(row => row.RevisionId == second && row.Position == 0)).Quantity);
        var replaced = await Execute(s.Writer, HttpMethod.Post, s.Root + "/norm-draft/submit", submit with { expectedVersion = 1 });
        var corrections = Related(replaced);
        var outdated = await Step(s, Id(pending));
        await Execute(s.Approver, HttpMethod.Post, $"{s.Root}/norms/{second}/rounds/{Id(pending)}/steps/{outdated}/decision",
            new { expectedVersion = 1, approve = true, signatureId = s.Signature.Id }, HttpStatusCode.Conflict);
        Assert.Equal(first, (await s.Writer.GetFromJsonAsync<JsonElement>($"/api/procurement{s.Root}/norm-lines")).GetProperty("revisionId").GetGuid());
        await Execute(s.Writer, HttpMethod.Post, $"{s.Root}/norms/{corrections}/withdraw", new { revisionId = corrections, roundId = Id(replaced), expectedVersion = 0, reason = "Sửa lại" });
        await Execute(s.Writer, HttpMethod.Post, s.Root + "/norm-draft", new { });
        var reopened = await Draft(s);
        Assert.Null(reopened["pending"]);
        Assert.Equal(Keys(saved), Keys(reopened));
        reopened["changeReason"] = "Trình lại";
        await Save(s, reopened, 0);
        var third = await SubmitDraft(s, 1);
        Assert.Equal(third, (await s.Writer.GetFromJsonAsync<JsonElement>($"/api/procurement{s.Root}/norm-lines")).GetProperty("revisionId").GetGuid());
        Assert.Equal(keys.Length, await s.Scenario.Db.Set<NormLine>().CountAsync(row => row.RevisionId == first));
        await Assert.ThrowsAnyAsync<Exception>(() => s.Scenario.Db.Set<NormGroup>().ExecuteDeleteAsync());
    }

    [Fact]
    public async Task Company_library_codes_are_suggested_and_join_the_project_catalog_when_used()
    {
        await using var s = await Start();
        (string Code, string? Unit, string Name)[] library = [("QA_ONG_D100", "m", "Ống mềm mẫu không có lớp bọc D100"), ("QA_ONG_D200", "Cuộn", "Ống mềm mẫu không lớp bọc: D200"),
            ("QA_MAY_01", null, "Máy mẫu kiểm thử"), ("VT-01", "Cái", "Thanh treo trong thư viện"), ("QA_BANG_D300", "Cuộn", "Băng dán D300")];
        // Fixtures share one database, so this revision is newer than any other library a test writes.
        for (var i = 0; i < library.Length; i++)
            s.Scenario.Db.Add(new LegacyMaterialCatalogRow { SourceRevision = 9001, Ordinal = i, Code = library[i].Code, NormalizedCode = library[i].Code, Name = library[i].Name, Unit = library[i].Unit,
                SourceRow = JsonSerializer.Serialize(new[] { library[i].Code, "QA", "M", "", "HX", "XX", library[i].Unit ?? "", library[i].Name }) });
        await s.Scenario.Db.SaveChangesAsync();
        async Task<JsonElement> Options(string search) => await s.Writer.GetFromJsonAsync<JsonElement>($"/api/procurement{s.Root}/material-options?search={Uri.EscapeDataString(search)}");
        static string[] Codes(JsonElement page) => page.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("code").GetString()!).ToArray();

        // Words may come without accents and in any order; the closest entries are offered when no entry has all words.
        Assert.Equal(["QA_ONG_D200", "QA_ONG_D100"], Codes(await Options("mem khong ong mau")));
        Assert.Equal(["QA_ONG_D100"], Codes(await Options("ong mau d100")));
        var near = await Options("ống mềm mẫu loại chịu nhiệt");
        Assert.True(near.GetProperty("approximate").GetBoolean());
        Assert.Contains("QA_ONG_D100", Codes(near));
        // A code of the project itself is offered once, linked.
        var own = (await Options("VT-01")).GetProperty("items").EnumerateArray().Where(row => row.GetProperty("unit").GetString() == "Cái").ToArray();
        Assert.Equal(s.Materials["VT-01"], Assert.Single(own).GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.NotFound, (await s.Reader.GetAsync($"/api/procurement{s.Root}/material-options")).StatusCode);

        await Execute(s.Writer, HttpMethod.Post, s.Root + "/norm-draft", new { });
        var draft = await Draft(s);
        JsonObject Row(string code, string? unit) => new() { ["key"] = Guid.NewGuid(), ["group"] = null, ["code"] = code, ["unit"] = unit, ["quantity"] = 1 };
        var lines = draft["lines"]!.AsArray();
        foreach (var row in new[] { Row("qa_ong_d100", null), Row("QA_ONG_D100", "m"), Row("QA_ONG_D200", "cuộn"), Row("QA_MAY_01", "Bộ"), Row("QA_BANG_D300", "m") }) lines.Add(row);
        await Save(s, draft, 0);
        var saved = await Draft(s);
        var stored = saved["lines"]!.AsArray();
        Assert.All(stored.Take(4), row => Assert.NotNull(row!["materialId"]));
        Assert.Equal(("QA_ONG_D100", "m", "Ống mềm mẫu không có lớp bọc D100"), (stored[0]!["code"]!.GetValue<string>(), stored[0]!["unit"]!.GetValue<string>(), stored[0]!["description"]!.GetValue<string>()));
        Assert.Equal(stored[0]!["materialId"]!.GetValue<Guid>(), stored[1]!["materialId"]!.GetValue<Guid>());
        // The same code in another unit is not taken over silently.
        var issue = Assert.Single(saved["issues"]!.AsArray(), row => row!["severity"]!.GetValue<string>() == "error");
        Assert.Equal(("library_unit_mismatch", "Cuộn"), (issue!["code"]!.GetValue<string>(), issue["value"]!.GetValue<string>()));
        Assert.Equal(3, await s.Scenario.Db.Set<ProjectMaterial>().CountAsync(row => row.ProjectId == s.Scenario.Project.Id && !s.Materials.Values.Contains(row.MaterialId)));

        // A code can be changed to a library entry, and nothing is added twice.
        await Execute(s.Writer, HttpMethod.Post, $"{s.Root}/norm-draft/lines/{stored[4]!["key"]!.GetValue<Guid>()}/replace", new { expectedVersion = 1, reason = "Chọn lại mã", code = "QA_BANG_D300", unit = "Cuộn" });
        saved = await Draft(s);
        Assert.DoesNotContain(saved["issues"]!.AsArray(), row => row!["severity"]!.GetValue<string>() == "error");
        Assert.Equal(4, await s.Scenario.Db.Set<ProjectMaterial>().CountAsync(row => row.ProjectId == s.Scenario.Project.Id && !s.Materials.Values.Contains(row.MaterialId)));
        // A code entered as new is created by the save together with its unit, also where the library knows it in another unit. Others are only reported.
        saved["lines"]!.AsArray().Add(Row("QA_MOI_01", "Thùng mẫu"));
        saved["lines"]!.AsArray().Add(Row("QA_BANG_D300", "m"));
        saved["lines"]!.AsArray().Add(Row("QA_MOI_02", "Thùng mẫu"));
        var entered = saved["lines"]!.AsArray().TakeLast(3).Select(row => row!["key"]!.GetValue<Guid>()).ToArray();
        var input = JsonSerializer.SerializeToNode(Input(saved, 2), new JsonSerializerOptions(JsonSerializerDefaults.Web))!.AsObject();
        input["newCodes"] = new JsonArray(entered[0], entered[1]);
        await Execute(s.Writer, HttpMethod.Put, s.Root + "/norm-draft", input);
        saved = await Draft(s);
        Assert.Equal([true, true, false], entered.Select(key => Line(saved, key)["materialId"] is not null));
        Assert.Equal("unknown_material", Assert.Single(saved["issues"]!.AsArray(), row => row!["severity"]!.GetValue<string>() == "error")!["code"]!.GetValue<string>());
        Assert.Equal(1, await s.Scenario.Db.Set<MaterialUnit>().CountAsync(row => row.Code == "Thùng mẫu"));
        await Execute(s.Writer, HttpMethod.Post, s.Root + "/norm-draft/codes", new { expectedVersion = 3, keys = new[] { entered[2] } });
        // A draft stored before the library was available is linked by submission.
        var untouched = await s.Scenario.Db.Set<NormDraft>().AsNoTracking().SingleAsync(row => row.ProjectId == s.Scenario.Project.Id);
        Assert.Equal(4, untouched.Version);
        var revision = await SubmitDraft(s, 4);
        Assert.Equal(8, await s.Scenario.Db.Set<NormLine>().CountAsync(row => row.RevisionId == revision && row.MaterialId != null));
    }

    [Fact]
    public async Task Purchase_is_charged_to_selected_lines_and_protects_them_when_the_norm_changes()
    {
        await using var s = await Start();
        await Upload(s, "import", Workbook(ListRows[..^2]));
        await SubmitDraft(s, 0);
        var material = s.Materials["VT-01"];
        var options = await s.Writer.GetFromJsonAsync<JsonElement>($"/api/procurement{s.Root}/norm-lines?materialId={material}");
        var keys = options.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("key").GetGuid()).ToArray();
        Assert.Equal(3, keys.Length);
        Assert.Equal("norm_allocation_required", (await Purchase(s, new { materialId = material, quantity = 6m }, HttpStatusCode.Conflict)).GetProperty("code").GetString());
        await CreateProposal(s, new { materialId = material, quantity = 6m, allocations = new[] { new { lineKey = keys[0], quantity = 5m } } }, HttpStatusCode.BadRequest);
        await CreateProposal(s, new { materialId = s.Materials["CD-01"], quantity = 5m, allocations = new[] { new { lineKey = keys[0], quantity = 5m } } }, HttpStatusCode.Conflict);
        // 8 of 5 exceeds the second line although the material total of 24 would allow it.
        Assert.Equal("proposal_variance_reason_required", (await Purchase(s, new { materialId = material, quantity = 8m, allocations = new[] { new { lineKey = keys[1], quantity = 8m } } },
            HttpStatusCode.BadRequest)).GetProperty("code").GetString());
        var bought = await Purchase(s, new { materialId = material, quantity = 9m, allocations = new[] { new { lineKey = keys[0], quantity = 4m }, new { lineKey = keys[1], quantity = 5m } } });
        await Purchase(s, new { materialId = s.Materials["TB-01"], quantity = 1m, allocations = new[] { new { lineKey = await Key(s, "TB-01"), quantity = 1m } } });
        await Purchase(s, new { materialId = s.Materials["CD-01"], quantity = 5m });
        Assert.Equal(4, await s.Scenario.Db.Set<ProposalLineAllocation>().CountAsync(row => row.NormQuantity != null || row.PriorQuantity != null));
        options = await s.Writer.GetFromJsonAsync<JsonElement>($"/api/procurement{s.Root}/norm-lines?materialId={material}");
        Assert.Equal([8m, 0m, 7m], options.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("remaining").GetDecimal()));
        var detail = await s.Writer.GetFromJsonAsync<JsonElement>($"/api/procurement/proposals/{bought.GetProperty("proposal").GetGuid()}/revisions/{bought.GetProperty("revision").GetGuid()}");
        Assert.Equal(2, detail.GetProperty("lines")[0].GetProperty("allocations").GetArrayLength());

        await Execute(s.Writer, HttpMethod.Post, s.Root + "/norm-draft", new { });
        var draft = await Draft(s);
        // The code of a line with purchases changes only through the controlled replacement. Any other approved line is edited directly.
        var edited = draft.DeepClone().AsObject();
        Line(edited, keys[0])["materialId"] = s.Materials["VT-02"];
        Assert.Equal("norm_replace_required", (await Execute(s.Writer, HttpMethod.Put, s.Root + "/norm-draft", Input(edited, 0), HttpStatusCode.Conflict)).GetProperty("code").GetString());
        Assert.Contains(keys[0], draft["used"]!.AsArray().Select(row => row!.GetValue<Guid>()));
        Assert.DoesNotContain(keys[2], draft["used"]!.AsArray().Select(row => row!.GetValue<Guid>()));
        var other = new { materialId = s.Materials["VT-02"], reason = "Đổi chủng loại theo CĐT" };
        Line(draft, keys[2])["materialId"] = other.materialId;
        await Save(s, draft.AsObject(), 0);
        var direct = await s.Reader.GetFromJsonAsync<JsonElement>($"/api/procurement{s.Root}/norm-lines/{keys[2]}/changes");
        Assert.Equal(("VT-01", "VT-02"), (direct[0].GetProperty("oldCode").GetString(), direct[0].GetProperty("newCode").GetString()));
        Assert.Equal("norm_replace_requires_split", (await Execute(s.Writer, HttpMethod.Post, $"{s.Root}/norm-draft/lines/{keys[0]}/replace",
            new { expectedVersion = 1, other.materialId, other.reason }, HttpStatusCode.Conflict)).GetProperty("code").GetString());
        var impact = await s.Writer.GetFromJsonAsync<JsonElement>($"/api/procurement{s.Root}/norm-lines/{keys[0]}/impact");
        Assert.Equal(4m, impact.GetProperty("usage").GetProperty("requested").GetDecimal());
        var split = Id(await Execute(s.Writer, HttpMethod.Post, $"{s.Root}/norm-draft/lines/{keys[0]}/replace", new { expectedVersion = 1, other.materialId, other.reason, split = true }));
        draft = await Draft(s);
        Assert.Equal((4m, 8m), (Line(draft, keys[0])["quantity"]!.GetValue<decimal>(), Line(draft, split)["quantity"]!.GetValue<decimal>()));
        Assert.Equal("VT-01", Line(draft, keys[1])["code"]!.GetValue<string>());
        var history = await s.Reader.GetFromJsonAsync<JsonElement>($"/api/procurement{s.Root}/norm-lines/{keys[0]}/changes");
        Assert.Equal(("VT-01", "VT-02", other.reason), (history[0].GetProperty("oldCode").GetString(), history[0].GetProperty("newCode").GetString(), history[0].GetProperty("reason").GetString()));

        // Removing a line that has been bought for is refused at submission.
        var removed = draft.DeepClone().AsObject();
        removed["lines"]!.AsArray().Remove(Line(removed, keys[1]));
        removed["changeReason"] = "Điều chỉnh sau khi đã mua";
        await Save(s, removed, 2);
        Assert.Equal("norm_line_in_use", (await Execute(s.Writer, HttpMethod.Post, s.Root + "/norm-draft/submit",
            new { expectedVersion = 3, signers = new[] { s.Signer.Id } }, HttpStatusCode.Conflict)).GetProperty("code").GetString());
        draft["changeReason"] = "Điều chỉnh sau khi đã mua";
        await Save(s, draft, 3);
        var revision = await SubmitDraft(s, 4);
        var usage = await s.Reader.GetFromJsonAsync<JsonElement>($"/api/procurement{s.Root}/norms/{revision}/usage");
        Assert.Equal(4m, usage.GetProperty("lines").GetProperty(keys[0].ToString()).GetProperty("requested").GetDecimal());
        // 9 of VT-01 on two lines, 1 of TB-01 and 5 of CD-01: every purchase is charged once.
        Assert.Equal(15m, usage.GetProperty("lines").EnumerateObject().Sum(row => row.Value.GetProperty("requested").GetDecimal()));
        var signed = (await s.Reader.GetFromJsonAsync<JsonElement>($"/api/procurement{s.Root}/norms/{revision}")).GetProperty("rounds");
        Assert.Equal("approved", signed[0].GetProperty("steps")[0].GetProperty("outcome").GetString());
    }

    [Fact]
    public async Task Prices_stay_hidden_and_unchanged_without_price_rights()
    {
        await using var s = await Start(prices: false);
        var norm = new NormRevision { Id = Guid.NewGuid(), ProjectId = s.Scenario.Project.Id, Revision = 1 };
        var line = new NormLine { Id = Guid.NewGuid(), RevisionId = norm.Id, MaterialId = s.Materials["VT-01"], MaterialCode = "VT-01", UnitSnapshot = "CAI", Quantity = 5, ReferencePrice = 77m };
        s.Scenario.Db.AddRange(norm, line);
        await s.Scenario.Db.SaveChangesAsync();
        await Execute(s.Writer, HttpMethod.Post, s.Root + "/norm-draft", new { });
        var draft = await Draft(s);
        Assert.Null(draft["lines"]![0]!["price"]);
        draft["lines"]![0]!["quantity"] = 6;
        draft["lines"]![0]!["price"] = 1;
        await Save(s, draft, 0);
        var stored = ProcurementNormDrafts.Read(await s.Scenario.Db.Set<NormDraft>().AsNoTracking().SingleAsync());
        Assert.Equal((77m, 6m), (stored.Lines[0].Price, stored.Lines[0].Quantity));
        var priced = Workbook([[1, "VT-01", "Thanh treo", null, "TP", null, null, "Cái", 1m, 1m, 500m]]);
        await Upload(s, "import", priced, "&expectedVersion=1", HttpStatusCode.Forbidden);
        await Execute(s.Reader, HttpMethod.Post, s.Root + "/norm-draft", new { }, HttpStatusCode.NotFound);
        await Execute(s.Approver, HttpMethod.Put, s.Root + "/norm-draft", Input(draft, 1), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Existing_norms_upgrade_with_stable_lines_and_without_guessed_groups()
    {
        var target = await fixture.CreateDatabase();
        await using var before = target.Context();
        await before.GetService<IMigrator>().MigrateAsync("20261229044217_ProcurementLegacyParityRights");
        var project = new Project { Id = Guid.NewGuid(), CompanyId = Guid.NewGuid(), Code = "NORM-OLD", Name = "Synthetic" };
        await ProcurementTestDatabase.SeedOriginalProject(before, project);
        var (r1, r2) = (Guid.NewGuid(), Guid.NewGuid());
        var (a1, b1, a2, b2, a3) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var (unit, ma, mb) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await before.Database.ExecuteSqlAsync($"""
            INSERT INTO procurement.material_units ("Id","Code","Name") VALUES ({unit},'EA','EA');
            INSERT INTO procurement.materials ("Id","Code","Name","UnitId","Version") VALUES ({ma},'A','A',{unit},0),({mb},'B','B',{unit},0);
            INSERT INTO procurement.norm_revisions ("Id","ProjectId","Revision") VALUES ({r1},{project.Id},1);
            INSERT INTO procurement.norm_revisions ("Id","ProjectId","Revision","PreviousRevisionId") VALUES ({r2},{project.Id},2,{r1});
            INSERT INTO procurement.norm_lines ("Id","RevisionId","MaterialId","Position","MaterialCode","Quantity") VALUES
                ({a1},{r1},{ma},0,'A',1),({b1},{r1},{mb},1,'B',2),({a2},{r2},{ma},0,'A',1),({b2},{r2},{mb},5,'B',2),({a3},{r2},{ma},6,'A',3);
            """);
        Assert.Equal(0, await target.Migrate());
        await using var after = target.Context();
        var keys = await after.Set<NormLine>().ToDictionaryAsync(row => row.Id, row => (row.LineKey, row.GroupKey, row.Quantity));
        Assert.Equal((a1, null, 1m), keys[a1]);
        Assert.Equal((a1, null, 1m), keys[a2]);
        Assert.Equal((b1, null, 2m), keys[b2]);
        Assert.Equal((a3, null, 3m), keys[a3]);
        await Assert.ThrowsAnyAsync<Exception>(() => after.Set<NormLine>().ExecuteDeleteAsync());
    }

    private static async Task<Guid> Key(Setup s, string code) =>
        (await s.Writer.GetFromJsonAsync<JsonElement>($"/api/procurement{s.Root}/norm-lines?materialId={s.Materials[code]}")).GetProperty("items")[0].GetProperty("key").GetGuid();

    private static async Task<JsonElement> CreateProposal(Setup s, object line, HttpStatusCode expected = HttpStatusCode.OK) =>
        await Execute(s.Writer, HttpMethod.Post, s.Root + "/proposals", new { engineerName = "Kỹ sư tổng hợp", engineerPhone = "0987654321", deliveryAddress = "Công trình tổng hợp", lines = new[] { line } }, expected);

    private static async Task<JsonElement> Purchase(Setup s, object line, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var created = await CreateProposal(s, line);
        var lead = await s.Scenario.AddUser();
        var director = await s.Scenario.AddUser();
        await s.Scenario.Grant(lead, s.Scenario.Project, ProcurementAction.ProposalSignSiteLead);
        await s.Scenario.Grant(director, s.Scenario.Project, ProcurementAction.ProposalSignDirector);
        var submitted = await Execute(s.Writer, HttpMethod.Post, $"/proposals/{Id(created)}/submit", new { expectedVersion = 0, revisionId = Related(created),
            signers = new[] { s.Signer.Id, lead.Id, director.Id }, signatureId = s.AuthorSignature.Id, confirmOverNorm = false }, expected);
        return expected == HttpStatusCode.OK ? JsonSerializer.SerializeToElement(new { proposal = Id(created), revision = Related(submitted) }) : submitted;
    }

    private static async Task<JsonObject> Draft(Setup s) =>
        (await s.Writer.GetFromJsonAsync<JsonObject>($"/api/procurement{s.Root}/norm-draft"))!["draft"]!.AsObject();

    private static Guid[] Keys(JsonObject draft) => draft["lines"]!.AsArray().Select(row => row!["key"]!.GetValue<Guid>()).ToArray();
    private static JsonNode Line(JsonObject draft, Guid key) => draft["lines"]!.AsArray().Single(row => row!["key"]!.GetValue<Guid>() == key)!;
    private static object Input(JsonObject draft, long version) => new { expectedVersion = version, sourceNumber = draft["sourceNumber"], changeReason = draft["changeReason"], groups = draft["groups"], lines = draft["lines"] };
    private static Task<JsonElement> Save(Setup s, JsonObject draft, long version) => Execute(s.Writer, HttpMethod.Put, s.Root + "/norm-draft", Input(draft, version));

    private static async Task<Guid> SubmitDraft(Setup s, long version)
    {
        var submitted = await Execute(s.Writer, HttpMethod.Post, s.Root + "/norm-draft/submit", new { expectedVersion = version, signers = new[] { s.Signer.Id } });
        await Execute(s.Approver, HttpMethod.Post, $"{s.Root}/norms/{Related(submitted)}/rounds/{Id(submitted)}/steps/{await Step(s, Id(submitted))}/decision",
            new { expectedVersion = 0, approve = true, signatureId = s.Signature.Id });
        return Related(submitted);
    }

    private static Task<Guid> Step(Setup s, Guid round) => s.Scenario.Db.Set<ApprovalStep>().Where(row => row.RoundId == round).Select(row => row.Id).SingleAsync();

    private static async Task<JsonElement> Upload(Setup s, string step, byte[] bytes, string query = "", HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/procurement{s.Root}/norm-draft/workbook/{step}?fileName={Uri.EscapeDataString(FileName)}{query}") { Content = new ByteArrayContent(bytes) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(ProcurementWorkbook.ContentType);
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var response = await s.Writer.SendAsync(request);
        Assert.True(response.StatusCode == expected, $"{step}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<HttpClient> Session(ProcurementAccessTests.Scenario scenario, CoreUser user)
    {
        var client = await scenario.Login(user);
        await CoreFixture.Csrf(client);
        return client;
    }

    private static async Task<JsonElement> Execute(HttpClient client, HttpMethod method, string path, object input, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var request = new HttpRequestMessage(method, "/api/procurement" + path) { Content = JsonContent.Create(input) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var response = await client.SendAsync(request);
        Assert.True(response.StatusCode == expected, $"{method} {path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static Guid Id(JsonElement body) => body.GetProperty("id").GetGuid();
    private static Guid Related(JsonElement body) => body.GetProperty("relatedId").GetGuid();
}
