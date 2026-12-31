using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Intech.Api.Procurement;
using Intech.Notifications;
using Intech.Procurement.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Intech.IntegrationTests;

public sealed partial class ProcurementWorkflowTests
{
    [Fact]
    public async Task Supplier_orders_track_papers_handover_and_partial_receipts()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture, sales: true, settings: new Dictionary<string, string?>
        {
            ["Procurement:NotificationsEnabled"] = "true", ["Notifications:WorkerEnabled"] = "true", ["Notifications:Transport"] = "Disabled"
        });
        var project = scenario.Project;
        var manager = await scenario.AddUser("director");
        var buyer = await scenario.AddUser();
        var approver = await scenario.AddUser();
        var accountant = await scenario.AddUser();
        var office = await scenario.AddUser();
        var outsider = await scenario.AddUser();
        await scenario.Grant(buyer, project, ProcurementAction.ProjectRead, ProcurementAction.ProposalRead, ProcurementAction.SupplierRead, ProcurementAction.SupplierWrite,
            ProcurementAction.EvaluationRead, ProcurementAction.EvaluationWrite, ProcurementAction.PriceRead, ProcurementAction.PaymentRead, ProcurementAction.TrackingWrite,
            ProcurementAction.DeliveryConfirm, ProcurementAction.ReceiptConfirm, ProcurementAction.AttachmentRead, ProcurementAction.AttachmentWrite,
            ProcurementAction.InventoryRead, ProcurementAction.ReportRead, ProcurementAction.ReportExport, ProcurementAction.ProjectConfigure,
            ProcurementAction.NotificationRead);
        await scenario.Grant(approver, project, ProcurementAction.EvaluationApprove);
        await scenario.Grant(accountant, project, ProcurementAction.ProposalRead, ProcurementAction.SupplierRead, ProcurementAction.AttachmentRead, ProcurementAction.PriceRead,
            ProcurementAction.PaymentRead, ProcurementAction.OrderPapersReceive);
        await scenario.Grant(office, project, ProcurementAction.ProposalRead, ProcurementAction.SupplierRead, ProcurementAction.AttachmentRead, ProcurementAction.QualityPapersReceive,
            ProcurementAction.NotificationRead);
        await scenario.Grant(outsider, scenario.OtherProject, ProcurementAction.ProposalRead, ProcurementAction.SupplierRead, ProcurementAction.AttachmentRead,
            ProcurementAction.OrderPapersReceive, ProcurementAction.TrackingWrite, ProcurementAction.AttachmentWrite, ProcurementAction.NotificationRead);
        using var buy = await Session(scenario, buyer);
        using var approve = await Session(scenario, approver);
        using var accounts = await Session(scenario, accountant);
        using var admin = await Session(scenario, office);
        using var outside = await Session(scenario, outsider);
        var unit = new MaterialUnit { Id = Guid.NewGuid(), Code = "EA", Name = "Cái" };
        var material = new Material { Id = Guid.NewGuid(), Code = "QA-ORDER", Name = "Vật tư đơn hàng", UnitId = unit.Id };
        scenario.Db.AddRange(unit, material, new ProjectMaterial { ProjectId = project.Id, MaterialId = material.Id });
        await scenario.Db.SaveChangesAsync();
        var supplier = Id(await Execute(buy, HttpMethod.Post, $"/projects/{project.Id}/suppliers", new { name = "Đơn vị mẫu", bank = "Synthetic bank", bankAccount = "synthetic" }));
        var proposal = await ApprovedProposal(scenario, project, material, buyer, approver);
        var signature = await scenario.File(approver.Id, "procurement-signature");
        var quote = await Quote(buy, approve, scenario, proposal, supplier, signature.Id);
        var evaluation = await scenario.Db.Set<EvaluationRevision>().Where(row => row.Id == quote).Select(row => row.EvaluationId).SingleAsync();
        Task<JsonElement> Rate(HttpStatusCode expected) => Execute(buy, HttpMethod.Post, $"/proposals/{proposal.ProposalId}/evaluations/{evaluation}/rating",
            new { revisionId = quote, quality = 4, schedule = 4 }, expected: expected);
        var path = $"/supplier-orders/{proposal.ProposalId}/{supplier}";
        var list = $"/api/procurement/supplier-orders?projectId={project.Id}";
        async Task<JsonElement> Order(HttpClient client) => (await client.GetFromJsonAsync<JsonElement>("/api/procurement" + path)).GetProperty("order");

        // Without the number and the short name the order is listed, only the code is missing.
        var order = Assert.Single((await buy.GetFromJsonAsync<JsonElement>(list)).GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, order.GetProperty("code").ValueKind);
        Assert.Equal("quotation", Assert.Single(order.GetProperty("missing").EnumerateArray()).GetString());
        Assert.Equal(2278m, order.GetProperty("total").GetDecimal());
        await Execute(buy, HttpMethod.Put, $"/proposals/{proposal.ProposalId}/order-number", new { expectedVersion = 0, orderNumber = "09" });
        var configuration = await buy.GetFromJsonAsync<JsonElement>($"/api/procurement/projects/{project.Id}");
        await Execute(buy, HttpMethod.Put, $"/projects/{project.Id}/configuration", new { expectedVersion = configuration.GetProperty("version").GetInt64(),
            name = project.Name, hasNorm = false, projectType = "", shortName = "Dự án_mẫu" });
        var company = await scenario.Core.Companies.Where(row => row.Id == project.CompanyId).Select(row => row.Code).SingleAsync();
        var code = ProcurementSupplierOrders.Code("09", company, "Dự án_mẫu", "Đơn vị mẫu");
        Assert.EndsWith("_DUANMAU_DONVIMAU", code, StringComparison.Ordinal);
        Assert.Equal(code, (await Order(buy)).GetProperty("code").GetString());
        Assert.Equal(1, (await buy.GetFromJsonAsync<JsonElement>(list + "&search=duanmau_don")).GetProperty("count").GetInt32());

        // Scope and money visibility.
        Assert.Equal(HttpStatusCode.NotFound, (await outside.GetAsync("/api/procurement" + path)).StatusCode);
        Assert.Equal(0, (await outside.GetFromJsonAsync<JsonElement>(list)).GetProperty("count").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await approve.GetAsync(list)).StatusCode);
        Assert.Equal(JsonValueKind.Null, (await Order(admin)).GetProperty("total").ValueKind);
        await Execute(accounts, HttpMethod.Put, path, new { expectedVersion = 0, note = "x" }, expected: HttpStatusCode.NotFound);
        await Execute(accounts, HttpMethod.Put, path + "/needs", new { expectedVersion = 0, kind = "contract", needed = true }, expected: HttpStatusCode.NotFound);
        await Execute(buy, HttpMethod.Put, $"/supplier-orders/{proposal.ProposalId}/{Guid.NewGuid()}", new { expectedVersion = 0 }, expected: HttpStatusCode.NotFound);

        // The checklist: ticks say what is needed, and only then can a paper be missing.
        async Task<string?> Check(string kind) => (await Order(buy)).GetProperty("checklist").EnumerateArray().Single(row => row.GetProperty("kind").GetString() == kind).GetProperty("status").GetString();
        Task<JsonElement> Need(int version, string kind, bool needed, HttpStatusCode expected = HttpStatusCode.OK) =>
            Execute(buy, HttpMethod.Put, path + "/needs", new { expectedVersion = version, kind, needed }, expected: expected);
        Assert.Equal("optional", await Check("contract"));
        Assert.Equal("later", await Check("invoice"));
        Assert.Equal("optional", await Check("settlement"));
        // Contract and CO/CQ are optional until somebody asks for them.
        async Task<int> InView(string view) => (await buy.GetFromJsonAsync<JsonElement>(list + "&view=" + view)).GetProperty("count").GetInt32();
        Assert.Equal((0, 1, 1, 1, 0, 0), (await InView("nofile"), await InView("papers"), await InView("payment"), await InView("delivery"), await InView("closing"), await InView("finished")));
        Task<JsonElement> NeedMany(HttpClient client, int version, HttpStatusCode expected) => Execute(client, HttpMethod.Put, "/supplier-orders/needs",
            new { kind = "acceptance", needed = false, orders = new[] { new { proposalId = proposal.ProposalId, supplierId = supplier, expectedVersion = version } } }, expected: expected);
        await NeedMany(outside, 0, HttpStatusCode.NotFound);
        await NeedMany(accounts, 0, HttpStatusCode.NotFound);
        await NeedMany(buy, 3, HttpStatusCode.PreconditionFailed);
        await Execute(buy, HttpMethod.Put, "/supplier-orders/needs", new { kind = "contract", needed = false, orders = Array.Empty<object>() }, expected: HttpStatusCode.BadRequest);
        await Need(0, "contract", false);
        Assert.Equal("none", await Check("contract"));
        await Need(0, "contract", true, HttpStatusCode.PreconditionFailed);
        await Need(1, "unknown", true, HttpStatusCode.BadRequest);
        await Need(1, "contract", true);
        Assert.Equal("missing", await Check("contract"));
        await Need(2, "quality", true);
        Assert.Equal("later", await Check("quality"));
        await Execute(buy, HttpMethod.Put, path, new { expectedVersion = 3, note = "Giao hai đợt" });
        Assert.Equal(1, (await buy.GetFromJsonAsync<JsonElement>(list + "&missing=contract")).GetProperty("count").GetInt32());
        Assert.Equal(0, (await buy.GetFromJsonAsync<JsonElement>(list + "&missing=invoice")).GetProperty("count").GetInt32());
        // A tick alone records the paper. Its details can follow, and a wrong tick can be taken back.
        var mistake = Id(await Execute(buy, HttpMethod.Post, path + "/documents", new { kind = "framework_contract" }));
        Assert.Equal("have", await Check("contract"));
        await Execute(buy, HttpMethod.Put, path + $"/documents/{mistake}/remove", new { expectedVersion = 1 });
        Assert.Equal("missing", await Check("contract"));
        async Task<Guid> Paper(string kind) => Id(await Execute(buy, HttpMethod.Post, path + "/documents", new { kind, number = "QA-" + kind, issuedOn = "2026-12-20", amount = "2278" }));
        var contract = await Paper("contract");
        var invoice = await Paper("invoice");
        var quality = await Paper("quality");
        await Execute(buy, HttpMethod.Put, path + $"/documents/{invoice}", new { expectedVersion = 1, number = "HD-02", issuedOn = "2026-12-20", amount = "2000" });
        await Execute(outside, HttpMethod.Put, path + $"/documents/{invoice}", new { expectedVersion = 2, number = "HD-03" }, expected: HttpStatusCode.NotFound);
        await Execute(buy, HttpMethod.Post, path + "/documents", new { kind = "unknown" }, expected: HttpStatusCode.BadRequest);
        Assert.Equal(JsonValueKind.Null, (await Order(admin)).GetProperty("documents")[0].GetProperty("amount").ValueKind);

        // The list tells the buyer, and only the buyer, when nobody can take the papers of a project.
        async Task<string[]> Receiving(HttpClient client) => (await client.GetFromJsonAsync<JsonElement>(list)).GetProperty("receivers").EnumerateArray()
            .Select(row => row.GetProperty("party").GetString() + ":" + row.GetProperty("names").GetArrayLength()).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(["accounting:0", "records:1"], await Receiving(buy));
        Assert.Empty(await Receiving(accounts));
        await scenario.Grant(accountant, project, ProcurementAction.NotificationRead);
        Assert.Equal(["accounting:1", "records:1"], await Receiving(buy));

        // Papers go to two parties. Each party decides only its own papers.
        await Execute(outside, HttpMethod.Post, "/supplier-orders/handover", new { documentIds = new[] { invoice } }, expected: HttpStatusCode.NotFound);
        await Execute(accounts, HttpMethod.Post, "/supplier-orders/decision", new { party = "accounting", documentIds = new[] { invoice }, approve = true }, expected: HttpStatusCode.Conflict);
        await Execute(buy, HttpMethod.Post, "/supplier-orders/handover", new { documentIds = new[] { contract, invoice, quality } });

        // Everybody who can confirm gets one message for all papers, and only for their own kind.
        async Task<int> Waiting(HttpClient client) => (await client.GetFromJsonAsync<JsonElement>("/api/procurement/supplier-orders/waiting")).GetProperty("count").GetInt32();
        Assert.Equal((0, 2, 1, 0), (await Waiting(buy), await Waiting(accounts), await Waiting(admin), await Waiting(outside)));
        Assert.Equal(1, (await accounts.GetFromJsonAsync<JsonElement>(list + "&view=mine")).GetProperty("count").GetInt32());
        Assert.Equal(0, (await buy.GetFromJsonAsync<JsonElement>(list + "&view=mine")).GetProperty("count").GetInt32());
        var receivers = (await buy.GetFromJsonAsync<JsonElement>("/api/procurement" + path)).GetProperty("receivers");
        Assert.Equal((1, 1), (receivers.GetProperty("accounting").GetArrayLength(), receivers.GetProperty("records").GetArrayLength()));
        Assert.Equal(JsonValueKind.Null, (await accounts.GetFromJsonAsync<JsonElement>("/api/procurement" + path)).GetProperty("receivers").ValueKind);
        using var services = scenario.Host.Services.CreateScope();
        var notifications = services.ServiceProvider.GetRequiredService<NotificationDbContext>();
        var policy = new NotificationPolicy { CompanyId = project.CompanyId, BusinessUnitId = project.BusinessUnitId, CreatorId = manager.Id,
            Categories = ["procurement"], Enabled = true, InitializedAt = DateTimeOffset.UtcNow };
        notifications.Policies.Add(policy);
        await notifications.SaveChangesAsync();
        var worker = services.ServiceProvider.GetRequiredService<NotificationCoordinator>();
        async Task Deliver(int expected)
        {
            var before = (await scenario.Db.Set<ProcurementNotice>().AsNoTracking().Where(row => row.OrderId != null).CountAsync());
            Assert.Equal(expected, before);
            await worker.ScanDue(policy.Id, manager.Id);
            while (await worker.ProcessEvent()) { }
        }
        async Task<JsonElement[]> Inbox(HttpClient client) => (await client.GetFromJsonAsync<JsonElement>("/api/notifications?page=1&size=50")).GetProperty("items").EnumerateArray()
            .Where(row => row.GetProperty("code").GetString()!.StartsWith("proc_order", StringComparison.Ordinal)).ToArray();
        await Deliver(2);
        var message = Assert.Single(await Inbox(accounts));
        Assert.Equal("proc_order_papers", message.GetProperty("code").GetString());
        Assert.Equal($"2 chứng từ · 09 · {project.Name}", message.GetProperty("subject").GetString());
        Assert.Empty(await Inbox(buy));
        Assert.Empty(await Inbox(outside));
        async Task<JsonElement> Message(HttpClient client, JsonElement row) => await client.GetFromJsonAsync<JsonElement>("/api/notifications/" + row.GetProperty("id").GetGuid());
        var opened = await Message(accounts, message);
        Assert.True(opened.GetProperty("conditionActive").GetBoolean());
        Assert.EndsWith($"&documentsTab=orders&order={proposal.ProposalId}:{supplier}", opened.GetProperty("resource").GetProperty("url").GetString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/notifications/" + message.GetProperty("id").GetGuid())).StatusCode);
        await Execute(buy, HttpMethod.Post, "/supplier-orders/handover", new { documentIds = new[] { invoice } }, expected: HttpStatusCode.Conflict);
        await Execute(buy, HttpMethod.Put, path + $"/documents/{invoice}/remove", new { expectedVersion = 2 }, expected: HttpStatusCode.Conflict);
        await Execute(buy, HttpMethod.Put, path + $"/documents/{invoice}", new { expectedVersion = 2, number = "HD-03" }, expected: HttpStatusCode.Conflict);
        await Execute(admin, HttpMethod.Post, "/supplier-orders/decision", new { party = "accounting", documentIds = new[] { invoice }, approve = true }, expected: HttpStatusCode.NotFound);
        await Execute(accounts, HttpMethod.Post, "/supplier-orders/decision", new { party = "accounting", documentIds = new[] { quality }, approve = true }, expected: HttpStatusCode.BadRequest);
        await Execute(accounts, HttpMethod.Post, "/supplier-orders/decision", new { party = "accounting", documentIds = new[] { invoice }, approve = false }, expected: HttpStatusCode.BadRequest);
        await Execute(accounts, HttpMethod.Post, "/supplier-orders/decision", new { party = "accounting", documentIds = new[] { invoice }, approve = false, reason = "Sai mã số thuế" });
        await Execute(accounts, HttpMethod.Post, "/supplier-orders/decision", new { party = "accounting", documentIds = new[] { contract }, approve = true });
        await Execute(admin, HttpMethod.Post, "/supplier-orders/decision", new { party = "records", documentIds = new[] { quality }, approve = true });
        // The sender hears about a returned paper until it is sent again. The first message is settled.
        await Deliver(3);
        var returned = Assert.Single(await Inbox(buy));
        Assert.Equal("proc_order_returned", returned.GetProperty("code").GetString());
        Assert.True((await Message(buy, returned)).GetProperty("conditionActive").GetBoolean());
        Assert.False((await Message(accounts, message)).GetProperty("conditionActive").GetBoolean());
        Assert.Equal((0, 0), (await Waiting(accounts), await Waiting(admin)));
        order = await Order(buy);
        Assert.Equal("returned", order.GetProperty("accounting").GetString());
        Assert.Equal("received", order.GetProperty("records").GetString());
        await Execute(buy, HttpMethod.Post, "/supplier-orders/handover", new { documentIds = new[] { invoice } });
        Assert.False((await Message(buy, returned)).GetProperty("conditionActive").GetBoolean());
        await Execute(accounts, HttpMethod.Post, "/supplier-orders/decision", new { party = "accounting", documentIds = new[] { invoice }, approve = true });
        Assert.Equal(3 + 1, await scenario.Db.Set<OrderHandover>().CountAsync());
        Assert.All(await scenario.Db.Set<OrderHandover>().ToArrayAsync(), row => Assert.Equal(code, row.OrderCode));

        // The history keeps every step, also of the paper that was taken back. It never shows an amount.
        var history = (await admin.GetFromJsonAsync<JsonElement>("/api/procurement" + path)).GetProperty("history").EnumerateArray().ToArray();
        int Count(string action) => history.Count(row => row.GetProperty("action").GetString() == action);
        Assert.Equal((2, 1, 1, 4, 1, 1), (Count("needed"), Count("skipped"), Count("note"), Count("added"), Count("removed"), Count("edited")));
        Assert.Equal((4, 3, 1), (Count("sent"), Count("received"), Count("returned")));
        var edit = history.Single(row => row.GetProperty("action").GetString() == "edited").GetProperty("detail").GetString();
        Assert.Contains("QA-invoice → HD-02", edit, StringComparison.Ordinal);
        Assert.DoesNotContain("2000", edit, StringComparison.Ordinal);
        Assert.All(history, row => Assert.False(string.IsNullOrEmpty(row.GetProperty("actor").GetString())));

        // Two partial receipts finish the line. Stock follows what really arrived.
        await Execute(buy, HttpMethod.Put, $"/proposals/{proposal.ProposalId}/lines/{proposal.LineId}/delivery",
            new { revisionId = proposal.RevisionId, expectedVersion = 0, deliveredOn = "2026-12-01" });
        var evidence = await scenario.File(buyer.Id, "procurement-receipt");
        Task<JsonElement> Receive(decimal? quantity, HttpStatusCode expected = HttpStatusCode.OK) => Execute(buy, HttpMethod.Post, $"/proposals/{proposal.ProposalId}/receipts", new
        {
            revisionId = proposal.RevisionId, lineIds = new[] { proposal.LineId }, assetIds = new[] { evidence.Id },
            quantities = quantity is { } part ? new Dictionary<Guid, decimal> { [proposal.LineId] = part } : null
        }, expected: expected);
        async Task<decimal> OnHand() => (await buy.GetFromJsonAsync<JsonElement>($"/api/procurement/projects/{project.Id}/inventory/{material.Id}")).GetProperty("onHand").GetDecimal();
        async Task<JsonElement> Stock() => Assert.Single((await buy.GetFromJsonAsync<JsonElement>($"/api/procurement/projects/{project.Id}/inventory-register")).GetProperty("items").EnumerateArray());
        Assert.Equal(2m, await OnHand());
        await Receive(3, HttpStatusCode.Conflict);
        await Receive(0, HttpStatusCode.BadRequest);
        await Receive(0.5m);
        // The file the engineer sent is shown on the order. Only files that can be opened there are listed.
        async Task<JsonElement> Proof() => Assert.Single((await admin.GetFromJsonAsync<JsonElement>("/api/procurement" + path)).GetProperty("receipts").EnumerateArray()).GetProperty("evidence");
        Assert.Empty((await Proof()).EnumerateArray());
        scenario.Db.Add(new ProcurementDocument { Id = evidence.Id, ProjectId = project.Id, Kind = "receipt", TargetId = proposal.RevisionId, Version = 1 });
        await scenario.Db.SaveChangesAsync();
        var sent = Assert.Single((await Proof()).EnumerateArray());
        Assert.Equal((evidence.Id, proposal.RevisionId), (sent.GetProperty("id").GetGuid(), sent.GetProperty("targetId").GetGuid()));
        Assert.Equal(0.5m, await OnHand());
        var stock = await Stock();
        Assert.Equal(0.5m, stock.GetProperty("onHand").GetDecimal());
        Assert.Equal(1.5m, stock.GetProperty("incoming").GetDecimal());
        order = await Order(buy);
        Assert.Equal(1, order.GetProperty("partial").GetInt32());
        Assert.Equal(0, order.GetProperty("received").GetInt32());
        Assert.Equal("quotation,delivery_note", string.Join(',', order.GetProperty("missing").EnumerateArray().Select(row => row.GetString())));
        Assert.Equal(1, (await buy.GetFromJsonAsync<JsonElement>(list + "&view=receiving")).GetProperty("count").GetInt32());
        await Receive(1.6m, HttpStatusCode.Conflict);
        await Rate(HttpStatusCode.Conflict);
        await Receive(null);
        await Rate(HttpStatusCode.OK);
        await Receive(null, HttpStatusCode.Conflict);
        Assert.Equal(2m, await OnHand());
        Assert.Equal(0m, (await Stock()).GetProperty("incoming").GetDecimal());
        Assert.Equal([0.5m, 1.5m], await scenario.Db.Set<ReceiptLine>().OrderBy(row => row.Quantity).Select(row => row.Quantity!.Value).ToArrayAsync());

        // Every report uses the checklist of the order; ticks stay possible after the receipt.
        async Task<JsonElement> Coverage(HttpClient client) => Assert.Single((await client.GetFromJsonAsync<JsonElement>($"/api/procurement/reports/dashboard?documentControl=true&projectId={project.Id}")).EnumerateArray());
        static (int Needed, int Completed) Kind(JsonElement row, string key)
        {
            var kind = row.GetProperty("kinds").EnumerateArray().Single(item => item.GetProperty("key").GetString() == key);
            return (kind.GetProperty("needed").GetInt32(), kind.GetProperty("completed").GetInt32());
        }
        async Task<int> Warnings() => (await buy.GetFromJsonAsync<JsonElement>($"/api/procurement/reports/dashboard?projectId={project.Id}")).GetProperty("summary").GetProperty("warnings")
            .EnumerateArray().Single(row => row.GetProperty("key").GetString() == "documents").GetProperty("count").GetInt32();
        var before = await Coverage(buy);
        Assert.Equal(((1, 1), (1, 0), (1, 1), (1, 1)), (Kind(before, "invoice"), Kind(before, "quotation"), Kind(before, "contract"), Kind(before, "quality")));
        var listed = Assert.Single(before.GetProperty("orders").EnumerateArray());
        Assert.Equal((code, supplier), (listed.GetProperty("code").GetString(), listed.GetProperty("supplierId").GetGuid()));
        Assert.Equal("quotation", string.Join(',', listed.GetProperty("missing").EnumerateArray().Select(row => row.GetString())));
        Assert.Equal(1, await Warnings());
        // Somebody without the right to read suppliers sees the gap, but not who the supplier is.
        var clerk = await scenario.AddUser();
        await scenario.Grant(clerk, project, ProcurementAction.ProposalRead, ProcurementAction.AttachmentRead, ProcurementAction.ReportRead);
        using var clerkSession = await Session(scenario, clerk);
        listed = Assert.Single((await Coverage(clerkSession)).GetProperty("orders").EnumerateArray());
        Assert.All(["code", "supplier", "supplierId"], name => Assert.Equal(JsonValueKind.Null, listed.GetProperty(name).ValueKind));
        Assert.Equal(1, (await buy.GetFromJsonAsync<JsonElement>($"/api/procurement/supplier-orders?proposalId={proposal.ProposalId}")).GetProperty("count").GetInt32());
        Assert.Equal(0, (await buy.GetFromJsonAsync<JsonElement>($"/api/procurement/supplier-orders?proposalId={Guid.NewGuid()}")).GetProperty("count").GetInt32());
        // Not applicable means not missing, on every screen. A needed kind outside the three line ticks counts as well.
        async Task<int> Version() => (await Order(buy)).GetProperty("version").GetInt32();
        await Need(await Version(), "quotation", false);
        Assert.Equal((0, 0), Kind(await Coverage(buy), "quotation"));
        Assert.Equal(0, await Warnings());
        await Need(await Version(), "settlement", true);
        Assert.Equal((1, 0), Kind(await Coverage(buy), "settlement"));
        Assert.Equal(1, await Warnings());
        await Need(await Version(), "settlement", false);
        await Need(await Version(), "quotation", true);
        var view = await buy.GetFromJsonAsync<JsonElement>($"/api/procurement/proposals/{proposal.ProposalId}/revisions/{proposal.RevisionId}");
        Assert.Equal(proposal.LineId, Assert.Single(view.GetProperty("orderPapers").GetProperty("invoice").EnumerateArray()).GetGuid());
        Assert.Equal(2m, view.GetProperty("lines")[0].GetProperty("receivedQuantity").GetDecimal());
        async Task TickLine()
        {
            var version = (await buy.GetFromJsonAsync<JsonElement>($"/api/procurement/proposals/{proposal.ProposalId}/revisions/{proposal.RevisionId}")).GetProperty("lines")[0].GetProperty("trackingVersion").GetInt64();
            await Execute(buy, HttpMethod.Put, $"/proposals/{proposal.ProposalId}/lines/bulk-tracking", new { revisionId = proposal.RevisionId, field = "quoteStamped", flag = true,
                lines = new[] { new { id = proposal.LineId, expectedVersion = version } } });
        }
        await TickLine();
        // A tick made on the lines can be taken back on the order.
        Assert.Equal("have", await Check("quotation"));
        await Execute(accounts, HttpMethod.Put, path + "/unmark", new { expectedVersion = await Version(), kind = "quotation" }, expected: HttpStatusCode.NotFound);
        await Execute(buy, HttpMethod.Put, path + "/unmark", new { expectedVersion = await Version(), kind = "delivery_note" }, expected: HttpStatusCode.BadRequest);
        await Execute(buy, HttpMethod.Put, path + "/unmark", new { expectedVersion = await Version(), kind = "quotation" });
        Assert.Equal("missing", await Check("quotation"));
        await TickLine();
        order = await Order(buy);
        Assert.Empty(order.GetProperty("missing").EnumerateArray());
        Assert.True(order.GetProperty("done").GetBoolean());
        Assert.Equal("open", order.GetProperty("payment").GetString());
        // Unpaid is not finished, however complete the papers are.
        Assert.False(order.GetProperty("finished").GetBoolean());
        Assert.Equal((1, 1, 0), (await InView("payment"), await InView("nofile"), await InView("finished")));
        var decided = await Version();
        await NeedMany(buy, decided, HttpStatusCode.OK);
        Assert.Equal((decided + 1, "none"), (await Version(), await Check("acceptance")));

        var sheets = ProcurementWorkbook.Read(await buy.GetByteArrayAsync($"/api/procurement/supplier-orders/export?projectId={project.Id}"));
        Assert.Equal(["Tổng hợp đơn hàng", "Bảng kiểm chứng từ", "Sổ bàn giao"], sheets.Select(sheet => sheet.Name));
        Assert.Equal(1 + 4, sheets[2].Rows.Count);
        Assert.Contains(sheets[1].Rows[2].Values, cell => cell.Value == "Đã có");
        Assert.Equal(HttpStatusCode.Forbidden, (await accounts.GetAsync("/api/procurement/supplier-orders/export")).StatusCode);
    }

    [Theory]
    [InlineData("540", "QAC", "540QAC_DUAN_NCC")]
    [InlineData("540 qac", "QAC", "540QAC_DUAN_NCC")]
    [InlineData(null, "QAC", null)]
    public void Order_code_follows_the_excel_rule(string? number, string company, string? expected) =>
        Assert.Equal(expected, ProcurementSupplierOrders.Code(number, company, "dự_án", " ncc "));
}
