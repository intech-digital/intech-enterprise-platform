using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Intech.Api.Procurement;
using Intech.BuildingBlocks.Core;
using Intech.Procurement.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace Intech.IntegrationTests;

[Trait("Category", "Docker")]
public sealed partial class ProcurementWorkflowTests(ProcurementFixture fixture) : IClassFixture<ProcurementFixture>
{
    [Fact]
    public async Task Control_projects_approved_price_and_applies_bulk_tracking_with_scope_and_atomic_versions()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var project = scenario.Project;
        var buyer = await scenario.AddUser();
        var signer = await scenario.AddUser();
        var employee = await scenario.AddUser();
        var outsider = await scenario.AddUser();
        await scenario.Grant(buyer, project, ProcurementAction.ProposalRead, ProcurementAction.EvaluationRead, ProcurementAction.EvaluationWrite,
            ProcurementAction.SupplierWrite, ProcurementAction.PriceRead, ProcurementAction.TrackingWrite);
        await scenario.Grant(signer, project, ProcurementAction.EvaluationApprove);
        await scenario.Grant(employee, project, ProcurementAction.ProposalRead, ProcurementReach.Owner);
        await scenario.Grant(employee, project, ProcurementAction.EvaluationRead, ProcurementReach.Owner);
        await scenario.Grant(outsider, scenario.OtherProject, ProcurementAction.ProposalRead);
        using var write = await Session(scenario, buyer);
        using var review = await Session(scenario, signer);
        using var read = await Session(scenario, employee);
        using var outside = await Session(scenario, outsider);
        var materialUnit = new MaterialUnit { Id = Guid.NewGuid(), Code = "EA", Name = "Synthetic" };
        var material = new Material { Id = Guid.NewGuid(), Code = "QA-CONTROL", Name = "Synthetic material", UnitId = materialUnit.Id };
        scenario.Db.AddRange(materialUnit, material, new ProjectMaterial { ProjectId = project.Id, MaterialId = material.Id });
        await scenario.Db.SaveChangesAsync();
        var proposal = await ApprovedProposal(scenario, project, material, employee, signer);
        var unrelated = await ApprovedProposal(scenario, project, material, buyer, signer);
        var secondLine = new ProposalLine { Id = Guid.NewGuid(), RevisionId = proposal.RevisionId, MaterialId = material.Id,
            Position = 1, Description = "Synthetic second line", UnitSnapshot = "EA", RequestedQuantity = 3 };
        scenario.Db.Add(secondLine);
        await scenario.Db.SaveChangesAsync();
        var supplier = Id(await Execute(write, HttpMethod.Post, $"/projects/{project.Id}/suppliers",
            new { name = "Synthetic supplier", bank = "Synthetic bank", bankAccount = "Synthetic QA" }));
        var signature = await scenario.File(signer.Id, "procurement-signature");
        var root = $"/proposals/{proposal.ProposalId}";
        var details = $"/api/procurement{root}/revisions/{proposal.RevisionId}";
        var displayed = await write.GetFromJsonAsync<JsonElement>(details);
        Assert.Equal("Synthetic", displayed.GetProperty("lines")[0].GetProperty("unitSnapshot").GetString());
        await scenario.Grant(buyer, project, ProcurementAction.CatalogRead);
        var catalog = await write.GetFromJsonAsync<JsonElement>($"/api/procurement/projects/{project.Id}/materials");
        Assert.Equal("Synthetic", catalog.GetProperty("items")[0].GetProperty("unit").GetString());
        Assert.Equal("EA", catalog.GetProperty("items")[0].GetProperty("unitCode").GetString());
        var signList = "/api/procurement/reports/signing-timeline?view=scope&inbox=true";
        var own = await read.GetFromJsonAsync<JsonElement>(signList);
        Assert.Equal(proposal.ProposalId, Assert.Single(own.GetProperty("items").EnumerateArray()).GetProperty("proposalId").GetGuid());
        Assert.Empty((await outside.GetFromJsonAsync<JsonElement>(signList)).GetProperty("items").EnumerateArray());
        var lines = new[] { new { proposalLineId = proposal.LineId, quantity = 1, unitPrice = 75m, quantityChangeReason = "First batch" },
            new { proposalLineId = secondLine.Id, quantity = 3, unitPrice = 90m, quantityChangeReason = "" } };
        var payload = new { proposalRevisionId = proposal.RevisionId, options = new[] { new { supplierId = supplier, lines,
            deliveryTerms = "Synthetic delivery", paymentTerms = "Synthetic payment", warrantyTerms = "Synthetic warranty" } } };
        var created = await Execute(write, HttpMethod.Post, root + "/evaluations", payload);
        var comparison = await Execute(write, HttpMethod.Post, root + "/evaluations", payload);
        Assert.NotEqual(Id(created), Id(comparison));
        var evaluation = root + $"/evaluations/{Id(created)}";
        var revisionId = Related(created);
        var round = Id(await Execute(write, HttpMethod.Post, evaluation + "/submit", new { revisionId, expectedVersion = 0, signers = new[] { signer.Id } }));
        var step = Assert.Single(await Steps(scenario, round));
        var decision = new { revisionId, decision = new { approve = true, expectedVersion = 0, signatureId = signature.Id } };
        await Execute(read, HttpMethod.Post, $"{evaluation}/rounds/{round}/steps/{step.Id}/decision", decision, expected: HttpStatusCode.NotFound);
        Assert.Empty((await read.GetFromJsonAsync<JsonElement>("/api/procurement/approval-inbox")).GetProperty("items").EnumerateArray());
        await Execute(review, HttpMethod.Post, $"{evaluation}/rounds/{round}/steps/{step.Id}/decision", decision);
        var comparisonPath = $"/api/procurement/evaluation-revisions/{revisionId}/comparison";
        Assert.Equal(75m, (await read.GetFromJsonAsync<JsonElement>(comparisonPath)).GetProperty("lines")[0].GetProperty("unitPrice").GetDecimal());
        Assert.Equal(HttpStatusCode.NotFound, (await outside.GetAsync(comparisonPath)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outside.GetAsync($"/api/procurement{root}/evaluations")).StatusCode);
        var priced = (await write.GetFromJsonAsync<JsonElement>(details)).GetProperty("control").EnumerateArray().Single(line =>
            line.GetProperty("id").GetGuid() == proposal.LineId);
        Assert.Equal(75m, priced.GetProperty("unitPrice").GetDecimal());
        Assert.Equal(revisionId, priced.GetProperty("evaluationRevisionId").GetGuid());
        Assert.True(priced.GetProperty("mayQuote").GetBoolean());
        Assert.Equal(1m, priced.GetProperty("remainingToApprove").GetDecimal());
        Assert.Equal(new[] { "approved", "draft" }, priced.GetProperty("comparisons").EnumerateArray()
            .Select(row => row.GetProperty("state").GetString()).Order().ToArray());
        var excess = await Execute(write, HttpMethod.Post, root + $"/evaluations/{Id(comparison)}/submit",
            new { revisionId = Related(comparison), expectedVersion = 0, signers = new[] { signer.Id } }, expected: HttpStatusCode.Conflict);
        Assert.Equal("approved_quote_overlap", excess.GetProperty("code").GetString());
        var batch = await Execute(write, HttpMethod.Post, root + "/evaluations", new
        {
            proposalRevisionId = proposal.RevisionId,
            options = new[] { new { supplierId = supplier, deliveryTerms = "Synthetic delivery", paymentTerms = "Synthetic payment", warrantyTerms = "Synthetic warranty",
                lines = new[] { new { proposalLineId = proposal.LineId, quantity = 1, unitPrice = 85m, quantityChangeReason = "Second batch" } } } },
        });
        var batchPath = root + $"/evaluations/{Id(batch)}";
        var batchRevision = Related(batch);
        var batchRound = Id(await Execute(write, HttpMethod.Post, batchPath + "/submit", new { revisionId = batchRevision, expectedVersion = 0, signers = new[] { signer.Id } }));
        var batchStep = Assert.Single(await Steps(scenario, batchRound));
        await Execute(review, HttpMethod.Post, $"{batchPath}/rounds/{batchRound}/steps/{batchStep.Id}/decision",
            new { revisionId = batchRevision, decision = new { approve = true, expectedVersion = 0, signatureId = signature.Id } });
        var combined = (await write.GetFromJsonAsync<JsonElement>(details)).GetProperty("control").EnumerateArray()
            .Single(line => line.GetProperty("id").GetGuid() == proposal.LineId);
        Assert.Equal(80m, combined.GetProperty("unitPrice").GetDecimal());
        Assert.Equal(2m, combined.GetProperty("quantity").GetDecimal());
        Assert.Equal(0m, combined.GetProperty("remainingToApprove").GetDecimal());
        Assert.Equal(75m, (await scenario.Db.Set<QuoteLine>().SingleAsync(row =>
            row.ProposalLineId == proposal.LineId && scenario.Db.Set<SupplierQuote>().Any(quote => quote.Id == row.QuoteId && quote.EvaluationRevisionId == revisionId))).UnitPrice);
        var unpriced = (await read.GetFromJsonAsync<JsonElement>(details)).GetProperty("control")[0];
        Assert.Equal(JsonValueKind.Null, unpriced.GetProperty("unitPrice").ValueKind);
        var day = new DateOnly(2026, 12, 20);
        var tracking = root + "/lines/bulk-tracking";
        object Patch(Guid id, long expectedVersion) => new { revisionId = proposal.RevisionId, field = "orderedOn", date = day,
            lines = new[] { new { id = proposal.LineId, expectedVersion = 0L }, new { id, expectedVersion } } };
        await Execute(write, HttpMethod.Put, tracking, Patch(unrelated.LineId, 0), expected: HttpStatusCode.NotFound);
        await Execute(read, HttpMethod.Put, tracking, Patch(secondLine.Id, 0), expected: HttpStatusCode.NotFound);
        await Execute(write, HttpMethod.Put, tracking, Patch(secondLine.Id, 2), expected: HttpStatusCode.PreconditionFailed);
        Assert.Empty(await scenario.Db.Set<PurchaseTracking>().ToArrayAsync());
        var intent = Guid.NewGuid();
        await Execute(write, HttpMethod.Put, tracking, Patch(secondLine.Id, 0), intent);
        await Execute(write, HttpMethod.Put, tracking, Patch(secondLine.Id, 0), intent);
        Assert.Equal(2, await scenario.Db.Set<PurchaseTracking>().CountAsync(row => row.OrderedOn == day));
    }

    [Fact]
    public async Task Only_reconciled_legacy_quotation_can_start_an_erp_version_without_rewriting_its_history()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var project = scenario.Project;
        var buyer = await scenario.AddUser();
        var signer = await scenario.AddUser();
        var coordinator = await scenario.AddUser();
        var reader = await scenario.AddUser();
        await scenario.Grant(buyer, project, ProcurementAction.ProposalRead, ProcurementAction.EvaluationRead,
            ProcurementAction.EvaluationWrite, ProcurementAction.SupplierWrite, ProcurementAction.PriceRead, ProcurementAction.TrackingWrite);
        await scenario.Grant(signer, project, ProcurementAction.EvaluationApprove, ProcurementAction.EvaluationRead);
        await scenario.Grant(coordinator, project, ProcurementAction.ProposalRead, ProcurementAction.ProposalAssign);
        await scenario.Grant(reader, project, ProcurementAction.ProposalRead);
        using var write = await Session(scenario, buyer);
        using var review = await Session(scenario, signer);
        using var draftWriter = await Session(scenario, coordinator);
        using var readOnly = await Session(scenario, reader);
        var unit = new MaterialUnit { Id = Guid.NewGuid(), Code = "EA", Name = "Synthetic unit" };
        var material = new Material { Id = Guid.NewGuid(), Code = "QA-LEGACY", Name = "Synthetic material", UnitId = unit.Id };
        scenario.Db.AddRange(unit, material, new ProjectMaterial { ProjectId = project.Id, MaterialId = material.Id });
        await scenario.Db.SaveChangesAsync();
        var supplier = Id(await Execute(write, HttpMethod.Post, $"/projects/{project.Id}/suppliers",
            new { name = "Synthetic supplier", bank = "Synthetic bank", bankAccount = "Synthetic QA" }));
        const string pending = """[{"position":0,"role":null,"name":"Synthetic","outcome":null,"recordedAt":null,"reason":null}]""";
        const string partial = """[{"position":0,"role":null,"name":"Synthetic","outcome":"approved","recordedAt":null,"reason":null}]""";
        async Task<(Guid Proposal, Guid ProposalRevision, Guid Line, Guid Evaluation, Guid EvaluationRevision)> Seed(string steps)
        {
            var proposal = new Proposal { Id = Guid.NewGuid(), ProjectId = project.Id };
            var revision = new ProposalRevision { Id = Guid.NewGuid(), ProposalId = proposal.Id, Revision = 1, LegacyState = "approved" };
            var line = new ProposalLine { Id = Guid.NewGuid(), RevisionId = revision.Id, Position = 1, Description = "Synthetic",
                MaterialId = material.Id, RequestedQuantity = 2, UnitSnapshot = "EA" };
            var root = new Evaluation { Id = Guid.NewGuid(), ProposalId = proposal.Id };
            var evaluation = new EvaluationRevision { Id = Guid.NewGuid(), ProposalRevisionId = revision.Id, ProposalId = proposal.Id,
                EvaluationId = root.Id, Revision = 1 };
            var quote = new SupplierQuote { Id = Guid.NewGuid(), SupplierId = supplier, ProposalRevisionId = revision.Id, EvaluationRevisionId = evaluation.Id,
                Selected = true, SupplierSnapshot = "Synthetic supplier", Total = 210 };
            scenario.Db.AddRange(proposal, revision, line, root, evaluation, quote,
                new QuoteLine { QuoteId = quote.Id, ProposalRevisionId = revision.Id, ProposalLineId = line.Id, Quantity = 2, UnitPrice = 100 },
                new LegacyEvaluationEvidence { EvaluationRevisionId = evaluation.Id, State = "pending", SubmittedById = buyer.Id,
                    SubmittedAt = DateTimeOffset.UtcNow, Steps = steps, SelectedQuoteId = quote.Id, SourceRevision = "synthetic-1" });
            await scenario.Db.SaveChangesAsync();
            return (proposal.Id, revision.Id, line.Id, root.Id, evaluation.Id);
        }
        var eligible = await Seed(pending);
        var blocked = await Seed(partial);
        var unquoted = new ProposalLine { Id = Guid.NewGuid(), RevisionId = eligible.ProposalRevision, Position = 2, Description = "Synthetic awaiting quote",
            MaterialId = material.Id, RequestedQuantity = 2, UnitSnapshot = "EA" };
        var delivered = new ProposalLine { Id = Guid.NewGuid(), RevisionId = eligible.ProposalRevision, Position = 3, Description = "Synthetic delivered",
            MaterialId = material.Id, RequestedQuantity = 2, UnitSnapshot = "EA" };
        scenario.Db.AddRange(unquoted, delivered, new PurchaseTracking { ProposalLineId = delivered.Id, DeliveredOn = new DateOnly(2026, 12, 1) });
        await scenario.Db.SaveChangesAsync();
        var proposalPath = $"/proposals/{eligible.Proposal}";
        var controlPath = $"/api/procurement{proposalPath}/revisions/{eligible.ProposalRevision}";
        var control = (await write.GetFromJsonAsync<JsonElement>(controlPath)).GetProperty("control").EnumerateArray()
            .ToDictionary(row => row.GetProperty("id").GetGuid());
        Assert.True(control[unquoted.Id].GetProperty("mayQuote").GetBoolean());
        Assert.True(control[delivered.Id].GetProperty("mayQuote").GetBoolean());
        Assert.True(control[eligible.Line].GetProperty("mayQuote").GetBoolean());
        Assert.Equal("pending", control[eligible.Line].GetProperty("comparisons")[0].GetProperty("state").GetString());
        object NewQuote(Guid lineId) => new { proposalRevisionId = eligible.ProposalRevision, title = "Synthetic comparison", note = "Synthetic approval note",
            options = new[] { new { supplierId = supplier,
            deliveryTerms = "Synthetic delivery", paymentTerms = "Synthetic payment", warrantyTerms = "Synthetic warranty",
            lines = new[] { new { proposalLineId = lineId, quantity = 2, unitPrice = 85m, note = "Synthetic material note" } } } } };
        var draftInfo = await draftWriter.GetFromJsonAsync<JsonElement>(controlPath);
        Assert.True(draftInfo.GetProperty("mayDraftEvaluation").GetBoolean());
        Assert.False(draftInfo.GetProperty("mayEvaluate").GetBoolean());
        await Execute(readOnly, HttpMethod.Post, proposalPath + "/evaluations", NewQuote(delivered.Id), expected: HttpStatusCode.NotFound);
        var supplierChoices = (await draftWriter.GetFromJsonAsync<JsonElement>($"/api/procurement{proposalPath}/evaluations/suppliers")).GetProperty("items");
        Assert.False(supplierChoices[0].TryGetProperty("bankAccount", out _));
        var retrospectiveDraft = await Execute(draftWriter, HttpMethod.Post, proposalPath + "/evaluations", NewQuote(delivered.Id));
        var draftPath = $"{proposalPath}/evaluations/{Id(retrospectiveDraft)}";
        var ownList = await draftWriter.GetFromJsonAsync<JsonElement>($"/api/procurement{proposalPath}/evaluations");
        var listed = ownList.GetProperty("items").EnumerateArray().ToDictionary(row => row.GetProperty("id").GetGuid());
        Assert.Equal(2, listed.Count);
        Assert.True(listed[Id(retrospectiveDraft)].GetProperty("mayReadComparison").GetBoolean());
        Assert.Equal("pending", listed[eligible.Evaluation].GetProperty("legacyState").GetString());
        Assert.True(listed[eligible.Evaluation].GetProperty("mayReadComparison").GetBoolean());
        Assert.False(listed[eligible.Evaluation].TryGetProperty("quotes", out _));
        var readList = await readOnly.GetFromJsonAsync<JsonElement>($"/api/procurement{proposalPath}/evaluations");
        Assert.Equal(eligible.Evaluation, Assert.Single(readList.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        var historyPath = $"/api/procurement{proposalPath}/evaluations/{eligible.Evaluation}/revisions";
        Assert.Equal(eligible.EvaluationRevision,
            Assert.Single((await readOnly.GetFromJsonAsync<JsonElement>(historyPath)).EnumerateArray()).GetProperty("id").GetGuid());
        var legacyComparisonPath = $"/api/procurement/evaluation-revisions/{eligible.EvaluationRevision}/comparison";
        var legacyComparison = await readOnly.GetFromJsonAsync<JsonElement>(legacyComparisonPath);
        Assert.Equal(100m, legacyComparison.GetProperty("lines")[0].GetProperty("unitPrice").GetDecimal());
        Assert.False(legacyComparison.GetProperty("mayContinue").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await readOnly.GetAsync(legacyComparisonPath + "/export")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await readOnly.GetAsync($"/api/procurement/evaluation-revisions/{Related(retrospectiveDraft)}/comparison")).StatusCode);
        Assert.True((await readOnly.GetFromJsonAsync<JsonElement>(controlPath)).GetProperty("control").EnumerateArray()
            .Single(row => row.GetProperty("id").GetGuid() == eligible.Line).GetProperty("comparisons")[0].GetProperty("mayOpen").GetBoolean());
        var ownDetails = await draftWriter.GetFromJsonAsync<JsonElement>($"/api/procurement/evaluation-revisions/{Related(retrospectiveDraft)}/comparison");
        Assert.Equal("Synthetic comparison", ownDetails.GetProperty("revision").GetProperty("title").GetString());
        Assert.Equal("Synthetic approval note", ownDetails.GetProperty("revision").GetProperty("note").GetString());
        Assert.Equal("Synthetic material note", ownDetails.GetProperty("lines")[0].GetProperty("note").GetString());
        Assert.True(ownDetails.GetProperty("completedLines").GetBoolean());
        Assert.False(ownDetails.GetProperty("quotes")[0].GetProperty("selected").GetBoolean());
        var draftSubmit = new { revisionId = Related(retrospectiveDraft), expectedVersion = 0, signers = new[] { signer.Id } };
        await Execute(draftWriter, HttpMethod.Post, draftPath + "/submit", draftSubmit, expected: HttpStatusCode.NotFound);
        var refusedSubmit = await Execute(write, HttpMethod.Post, draftPath + "/submit", draftSubmit, expected: HttpStatusCode.Conflict);
        Assert.Equal("completed_lines_draft_only", refusedSubmit.GetProperty("code").GetString());
        await Execute(write, HttpMethod.Post, proposalPath + "/evaluations", NewQuote(eligible.Line));
        var created = await Execute(write, HttpMethod.Post, proposalPath + "/evaluations", NewQuote(unquoted.Id));
        var newPath = proposalPath + $"/evaluations/{Id(created)}";
        var newRevision = Related(created);
        var newRound = Id(await Execute(write, HttpMethod.Post, newPath + "/submit",
            new { revisionId = newRevision, expectedVersion = 0, signers = new[] { signer.Id } }));
        var newStep = Assert.Single(await Steps(scenario, newRound));
        var signature = await scenario.File(signer.Id, "procurement-signature");
        await Execute(review, HttpMethod.Post, $"{newPath}/rounds/{newRound}/steps/{newStep.Id}/decision",
            new { revisionId = newRevision, decision = new { approve = true, expectedVersion = 0, signatureId = signature.Id } });
        var approvedControl = (await write.GetFromJsonAsync<JsonElement>(controlPath)).GetProperty("control").EnumerateArray()
            .Single(row => row.GetProperty("id").GetGuid() == unquoted.Id);
        Assert.Equal(85m, approvedControl.GetProperty("unitPrice").GetDecimal());
        var nativeComparison = await readOnly.GetFromJsonAsync<JsonElement>($"/api/procurement/evaluation-revisions/{newRevision}/comparison");
        Assert.Equal("approved", nativeComparison.GetProperty("state").GetString());
        Assert.Equal(85m, nativeComparison.GetProperty("lines")[0].GetProperty("unitPrice").GetDecimal());
        var nativeCounts = await write.GetFromJsonAsync<JsonElement>(
            $"/api/procurement/reports/signing-timeline?view=scope&counts=true&projectId={project.Id}");
        var approvedCount = await write.GetFromJsonAsync<JsonElement>(
            $"/api/procurement/reports/signing-timeline?view=approved&countOnly=true&projectId={project.Id}");
        Assert.True(nativeCounts.GetProperty("approved").GetInt32() > 0);
        Assert.Equal(approvedCount.GetProperty("count").GetInt32(), nativeCounts.GetProperty("approved").GetInt32());
        var legacyCounts = await write.GetFromJsonAsync<JsonElement>(
            $"/api/procurement/reports/signing-timeline/legacy-quotations?view=all&inbox=true&counts=true&projectId={project.Id}");
        Assert.Equal(2, legacyCounts.GetProperty("active").GetInt32());
        Assert.Equal(0, legacyCounts.GetProperty("approved").GetInt32());
        var prices = await write.GetFromJsonAsync<JsonElement>(
            $"/api/procurement/proposals/{blocked.Proposal}/revisions/{blocked.ProposalRevision}/quotation-reference-prices");
        Assert.Equal(85m, Assert.Single(prices.EnumerateArray()).GetProperty("lowest").GetDecimal());
        var restrictedPrices = await draftWriter.GetFromJsonAsync<JsonElement>(
            $"/api/procurement/proposals/{blocked.Proposal}/revisions/{blocked.ProposalRevision}/quotation-reference-prices");
        Assert.Empty(restrictedPrices.EnumerateArray());
        var original = $"/api/procurement/evaluation-revisions/{eligible.EvaluationRevision}/comparison";
        Assert.True((await write.GetFromJsonAsync<JsonElement>(original)).GetProperty("mayContinue").GetBoolean());
        var history = await write.GetFromJsonAsync<JsonElement>(
            $"/api/procurement/reports/signing-timeline/legacy-quotations?view=all&inbox=true&revisionId={eligible.EvaluationRevision}");
        Assert.True(history.GetProperty("items")[0].GetProperty("steps")[0].GetProperty("current").GetBoolean());
        Assert.Equal("Synthetic supplier", history.GetProperty("items")[0].GetProperty("supplierSummary").GetString());
        object Edit((Guid Proposal, Guid ProposalRevision, Guid Line, Guid Evaluation, Guid EvaluationRevision) item) => new
        {
            previousRevisionId = item.EvaluationRevision, expectedVersion = 0,
            quote = new { proposalRevisionId = item.ProposalRevision, options = new[] { new { supplierId = supplier,
                deliveryTerms = "Synthetic delivery", paymentTerms = "Synthetic payment", warrantyTerms = "Synthetic warranty",
                lines = new[] { new { proposalLineId = item.Line, quantity = 2, unitPrice = 95m } } } } }
        };
        var path = $"/proposals/{eligible.Proposal}/evaluations/{eligible.Evaluation}";
        await Execute(write, HttpMethod.Post, path + "/submit",
            new { revisionId = eligible.EvaluationRevision, expectedVersion = 0, signers = new[] { signer.Id } }, expected: HttpStatusCode.Conflict);
        var denied = await Execute(write, HttpMethod.Put, $"/proposals/{blocked.Proposal}/evaluations/{blocked.Evaluation}",
            Edit(blocked), expected: HttpStatusCode.Conflict);
        Assert.Equal("legacy_quotation_reconciliation_required", denied.GetProperty("code").GetString());
        var revisionId = Related(await Execute(write, HttpMethod.Put, path, Edit(eligible)));
        var publicVersion = await readOnly.GetFromJsonAsync<JsonElement>($"/api/procurement{proposalPath}/evaluations?evaluationId={eligible.Evaluation}");
        var listedVersion = Assert.Single(publicVersion.GetProperty("items").EnumerateArray());
        Assert.Equal(eligible.EvaluationRevision, listedVersion.GetProperty("revisionId").GetGuid());
        Assert.False(listedVersion.GetProperty("isLatest").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound,
            (await readOnly.GetAsync($"/api/procurement/evaluation-revisions/{revisionId}/comparison")).StatusCode);
        var round = Id(await Execute(write, HttpMethod.Post, path + "/submit", new { revisionId, expectedVersion = 1, signers = new[] { signer.Id } }));
        await Execute(write, HttpMethod.Post, path + "/withdraw", new { revisionId, roundId = round, expectedVersion = 0, reason = "Synthetic correction" });
        var next = Id(await Execute(write, HttpMethod.Post, path + "/submit", new { revisionId, expectedVersion = 2, signers = new[] { signer.Id } }));
        var step = Assert.Single(await Steps(scenario, next));
        await Execute(review, HttpMethod.Post, $"{path}/rounds/{next}/steps/{step.Id}/decision",
            new { revisionId, decision = new { approve = true, expectedVersion = 0, signatureId = signature.Id } });
        var source = await scenario.Db.Set<LegacyEvaluationEvidence>().SingleAsync(row => row.EvaluationRevisionId == eligible.EvaluationRevision);
        Assert.Equal("pending", source.State);
        Assert.Equal(1, (await scenario.Db.Set<EvaluationRevision>().SingleAsync(row => row.Id == eligible.EvaluationRevision)).Revision);
        Assert.True((await write.GetFromJsonAsync<JsonElement>($"/api/procurement/proposals/{eligible.Proposal}/revisions/{eligible.ProposalRevision}"))
            .GetProperty("control").EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == eligible.Line).GetProperty("mayTrack").GetBoolean());
    }

    [Fact]
    public async Task Stocktake_requires_photo_and_independent_signature_without_changing_stock()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var project = scenario.Project;
        var recorder = await scenario.AddUser();
        var reviewer = await scenario.AddUser();
        var outsider = await scenario.AddUser();
        await scenario.Grant(recorder, project, ProcurementAction.CatalogMaintain, ProcurementAction.InventoryWrite,
            ProcurementAction.InventoryRead, ProcurementAction.InspectionWrite, ProcurementAction.InspectionApprove);
        await scenario.Grant(reviewer, project, ProcurementAction.InspectionApprove);
        await scenario.Grant(outsider, scenario.OtherProject, ProcurementAction.InventoryRead);
        using var edit = await Session(scenario, recorder);
        using var review = await Session(scenario, reviewer);
        using var outside = await Session(scenario, outsider);
        var root = $"/projects/{project.Id}";
        var unit = Id(await Execute(edit, HttpMethod.Post, root + "/material-units", new { code = "EA", name = "Synthetic" }));
        var material = Id(await Execute(edit, HttpMethod.Post, root + "/materials", new { code = "ST-1", name = "Synthetic stock", unitId = unit }));
        await Execute(edit, HttpMethod.Post, root + "/inventory/movements", new { materialId = material, kind = "in", quantity = 10m });
        var sheet = root + "/stocktake";
        using var forbidden = await outside.GetAsync("/api/procurement" + sheet);
        Assert.Equal(HttpStatusCode.NotFound, forbidden.StatusCode);
        var emptyDraft = await edit.GetFromJsonAsync<JsonElement>("/api/procurement" + sheet);
        Assert.Equal(JsonValueKind.Null, emptyDraft.GetProperty("lines")[0].GetProperty("physical").ValueKind);
        await Execute(edit, HttpMethod.Put, sheet + $"/lines/{material}",
            new { expectedVersion = 0, physical = 9m, condition = "tot", treatment = "thu-hoi" });
        var savedDraft = await edit.GetFromJsonAsync<JsonElement>("/api/procurement" + sheet);
        Assert.Equal("draft", savedDraft.GetProperty("state").GetString());
        Assert.Equal(9m, savedDraft.GetProperty("lines")[0].GetProperty("physical").GetDecimal());
        var photoMissing = await Execute(edit, HttpMethod.Post, sheet + "/submit", new { expectedVersion = 1 }, expected: HttpStatusCode.Conflict);
        Assert.Equal("stocktake_photo_required", photoMissing.GetProperty("code").GetString());

        var photo = await scenario.File(recorder.Id, "procurement-stocktake");
        scenario.Db.Add(new ProcurementDocument { Id = photo.Id, ProjectId = project.Id, TargetId = material, Kind = "stocktake",
            CreatedAt = DateTimeOffset.UtcNow });
        await scenario.Db.SaveChangesAsync();
        await Execute(edit, HttpMethod.Post, sheet + "/submit", new { expectedVersion = 1 });
        var signature = await scenario.File(reviewer.Id, "procurement-signature");
        var approval = new { expectedVersion = 2, approve = true, signatureId = signature.Id };
        await Execute(edit, HttpMethod.Post, sheet + "/decision", approval, expected: HttpStatusCode.Forbidden);
        await Execute(review, HttpMethod.Post, sheet + "/decision", new { expectedVersion = 2, approve = true }, expected: HttpStatusCode.Forbidden);
        await Execute(review, HttpMethod.Post, sheet + "/decision", approval);
        var approved = await review.GetFromJsonAsync<JsonElement>("/api/procurement" + sheet);
        Assert.Equal("approved", approved.GetProperty("state").GetString());
        Assert.Equal(9m, approved.GetProperty("lines")[0].GetProperty("physical").GetDecimal());
        Assert.Equal(10m, approved.GetProperty("lines")[0].GetProperty("balance").GetDecimal());
        var inventory = await edit.GetFromJsonAsync<JsonElement>("/api/procurement" + root + $"/inventory/{material}");
        Assert.Equal(10m, inventory.GetProperty("onHand").GetDecimal());
        Assert.Equal(1, await scenario.Db.Set<StockMovement>().CountAsync(row => row.ProjectId == project.Id));

        var reopen = Guid.NewGuid();
        var input = new { expectedVersion = 3, confirm = true };
        await Execute(review, HttpMethod.Post, sheet + "/return", input, reopen);
        var replay = await Execute(review, HttpMethod.Post, sheet + "/return", input, reopen);
        Assert.Equal(4, replay.GetProperty("version").GetInt64());
    }

    [Fact]
    public async Task Catalog_norm_proposal_three_signers_rejection_restore_and_idempotency()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var project = scenario.Project;
        var writer = await scenario.AddUser();
        var controller = await scenario.AddUser();
        var lead = await scenario.AddUser();
        var director = await scenario.AddUser();
        await scenario.Grant(writer, project, ProcurementAction.ProjectConfigure, ProcurementAction.CatalogMaintain,
            ProcurementAction.CatalogRead, ProcurementAction.NormWrite, ProcurementAction.NormRead, ProcurementAction.ProposalWrite,
            ProcurementAction.ProposalRead, ProcurementAction.ProposalArchive, ProcurementAction.BusinessConfigWrite, ProcurementAction.ReportRead,
            ProcurementAction.ProposalSignDirector, ProcurementAction.NormPrice, ProcurementAction.PriceRead);
        await scenario.Grant(controller, project, ProcurementAction.NormApprove, ProcurementAction.ProposalSignController);
        await scenario.Grant(lead, project, ProcurementAction.ProposalSignSiteLead);
        await scenario.Grant(director, project, ProcurementAction.ProposalSignDirector);
        var writerSignature = await scenario.File(writer.Id, "procurement-signature");
        var controllerSignature = await scenario.File(controller.Id, "procurement-signature");
        var leadSignature = await scenario.File(lead.Id, "procurement-signature");
        var directorSignature = await scenario.File(director.Id, "procurement-signature");
        using var browser = await Session(scenario, writer);
        using var controllerBrowser = await Session(scenario, controller);
        using var leadBrowser = await Session(scenario, lead);

        await Execute(browser, HttpMethod.Put, $"/projects/{project.Id}/configuration", new { expectedVersion = 0, project.Name, hasNorm = true });
        var unit = Id(await Execute(browser, HttpMethod.Post, $"/projects/{project.Id}/material-units", new { code = "EA", name = "Cái" }));
        var material = Id(await Execute(browser, HttpMethod.Post, $"/projects/{project.Id}/materials", new { code = "TEST-A", name = "Vật tư A", unitId = unit }));
        var materialPage = await browser.GetFromJsonAsync<JsonElement>($"/api/procurement/projects/{project.Id}/materials?search=TEST");
        Assert.Equal(1, materialPage.GetProperty("count").GetInt32());
        var norm = Id(await Execute(browser, HttpMethod.Post, $"/projects/{project.Id}/norms",
            new { lines = new[] { new { materialId = material, quantity = 10m, referencePrice = 123.45678901m } } }));
        var normRound = Id(await Execute(browser, HttpMethod.Post, $"/projects/{project.Id}/norms/{norm}/submit", new { signers = new[] { controller.Id } }));
        var normStep = (await Steps(scenario, normRound))[0].Id;
        await Execute(controllerBrowser, HttpMethod.Post, $"/projects/{project.Id}/norms/{norm}/rounds/{normRound}/steps/{normStep}/decision",
            new { expectedVersion = 0, approve = true, signatureId = controllerSignature.Id });

        var draft = new { engineerName = "Kỹ sư kiểm thử", engineerPhone = "0912345678", deliveryAddress = "Địa chỉ giao hàng kiểm thử",
            lines = new[] { new { materialId = material, quantity = 12m, varianceReason = "Synthetic reason" } } };
        var reasonsPath = $"/projects/{project.Id}/configuration/reasons";
        await Execute(browser, HttpMethod.Post, reasonsPath, new { expectedRevision = 0, reasons = new[] { "Synthetic reason" },
            classification = new Dictionary<string, bool> { ["Synthetic reason"] = true } });
        var register = await browser.GetFromJsonAsync<JsonElement>($"/api/procurement/norm-register?projectId={project.Id}&state=approved");
        var registeredNorm = Assert.Single(register.GetProperty("items").EnumerateArray());
        Assert.Equal(norm, registeredNorm.GetProperty("id").GetGuid());
        Assert.Equal(1234.5678901m, registeredNorm.GetProperty("amount").GetDecimal());
        var details = await browser.GetFromJsonAsync<JsonElement>($"/api/procurement/projects/{project.Id}/norms/{norm}");
        Assert.Equal(1234.5678901m, Assert.Single(details.GetProperty("lines").EnumerateArray()).GetProperty("amountSnapshot").GetDecimal());
        Assert.Equal(HttpStatusCode.NotFound, (await controllerBrowser.GetAsync($"/api/procurement/norm-register?projectId={project.Id}")).StatusCode);
        var createKey = Guid.NewGuid();
        var missingContact = await Execute(browser, HttpMethod.Post, $"/projects/{project.Id}/proposals",
            new { lines = draft.lines }, expected: HttpStatusCode.BadRequest);
        Assert.Equal("proposal_engineer_name_required", missingContact.GetProperty("code").GetString());
        var badPhone = await Execute(browser, HttpMethod.Post, $"/projects/{project.Id}/proposals",
            new { engineerName = draft.engineerName, engineerPhone = "abc", deliveryAddress = draft.deliveryAddress, lines = draft.lines },
            expected: HttpStatusCode.BadRequest);
        Assert.Equal("proposal_engineer_phone_invalid", badPhone.GetProperty("code").GetString());
        var created = await Execute(browser, HttpMethod.Post, $"/projects/{project.Id}/proposals", draft, createKey);
        var reasons = await browser.GetFromJsonAsync<JsonElement>("/api/procurement" + reasonsPath);
        Assert.Equal(1, reasons.GetProperty("usage")[0].GetProperty("count").GetInt32());
        Assert.True(reasons.GetProperty("classification").GetProperty("Synthetic reason").GetBoolean());
        await Execute(browser, HttpMethod.Post, reasonsPath, new { expectedRevision = 1, reasons = Array.Empty<string>() }, expected: HttpStatusCode.Conflict);
        var id = Id(created);
        Assert.Equal(id, Id(await Execute(browser, HttpMethod.Post, $"/projects/{project.Id}/proposals", draft, createKey)));
        await Execute(browser, HttpMethod.Post, $"/projects/{project.Id}/proposals",
            new { draft.engineerName, draft.engineerPhone, draft.deliveryAddress, lines = draft.lines, note = "Different" }, createKey, HttpStatusCode.Conflict);

        var draftId = Related(created);
        var signers = new[] { controller.Id, lead.Id, director.Id };
        var draftView = await browser.GetFromJsonAsync<JsonElement>($"/api/procurement/proposals/{id}/revisions/{draftId}");
        Assert.Equal("Cái", draftView.GetProperty("lines")[0].GetProperty("unitSnapshot").GetString());
        var directorChoices = await browser.GetFromJsonAsync<JsonElement>($"/api/procurement/projects/{project.Id}/participants?kind=director&proposalId={id}");
        Assert.Equal(director.Id, Assert.Single(directorChoices.EnumerateArray()).GetProperty("id").GetGuid());
        var submittedDto = new { revisionId = draftId, expectedVersion = 0, signers, signatureId = writerSignature.Id, confirmOverNorm = true };
        var selfSign = await Execute(browser, HttpMethod.Post, $"/proposals/{id}/submit",
            new { revisionId = draftId, expectedVersion = 0, signers = new[] { controller.Id, lead.Id, writer.Id },
                signatureId = writerSignature.Id, confirmOverNorm = true }, expected: HttpStatusCode.BadRequest);
        Assert.Equal("proposal_self_sign", selfSign.GetProperty("code").GetString());
        await Execute(browser, HttpMethod.Post, $"/proposals/{id}/submit",
            new { revisionId = draftId, expectedVersion = 0, signers, signatureId = writerSignature.Id, confirmOverNorm = false }, expected: HttpStatusCode.BadRequest);
        var submitted = await Execute(browser, HttpMethod.Post, $"/proposals/{id}/submit", submittedDto);
        var revision = Related(submitted);
        var roundId = Id(submitted);
        var steps = await Steps(scenario, roundId);
        Assert.Equal(3, steps.Length);
        var pending = await controllerBrowser.GetFromJsonAsync<JsonElement>("/api/procurement/approvals/mine");
        Assert.Equal(1, pending.GetProperty("count").GetInt32());
        var inbox = await controllerBrowser.GetFromJsonAsync<JsonElement>($"/api/procurement/approval-inbox?projectId={project.Id}");
        var inboxItem = Assert.Single(inbox.GetProperty("items").EnumerateArray());
        Assert.Equal(draft.engineerName, inboxItem.GetProperty("engineerName").GetString());
        Assert.Equal(draft.engineerPhone, inboxItem.GetProperty("engineerPhone").GetString());
        Assert.Equal(draft.deliveryAddress, inboxItem.GetProperty("deliveryAddress").GetString());
        var monitor = $"/api/procurement/reports/signing-timeline?tracking=true&projectId={project.Id}";
        var tracking = await browser.GetFromJsonAsync<JsonElement>(monitor + "&view=open&search=" + Uri.EscapeDataString("ĐX-001")
            + "&handler=" + Uri.EscapeDataString("Kiểm soát viên"));
        var tracked = Assert.Single(tracking.GetProperty("items").EnumerateArray());
        Assert.Equal(roundId, tracked.GetProperty("id").GetGuid());
        Assert.Equal("ĐX-001", tracked.GetProperty("record").GetProperty("title").GetString());
        Assert.Equal(3, tracked.GetProperty("steps").GetArrayLength());
        var otherHandler = await browser.GetFromJsonAsync<JsonElement>(monitor + "&view=open&handler=" + Uri.EscapeDataString("Chỉ huy trưởng"));
        Assert.Equal(0, otherHandler.GetProperty("count").GetInt32());
        Assert.Equal(1, inboxItem.GetProperty("itemCount").GetInt32());
        var detail = await browser.GetFromJsonAsync<JsonElement>($"/api/procurement/proposals/{id}/revisions/{revision}");
        Assert.Equal(draft.engineerName, detail.GetProperty("revision").GetProperty("engineerName").GetString());
        Assert.Equal(draft.engineerPhone, detail.GetProperty("revision").GetProperty("engineerPhone").GetString());
        Assert.Equal(draft.deliveryAddress, detail.GetProperty("revision").GetProperty("deliveryAddress").GetString());
        await Decide(leadBrowser, id, revision, roundId, steps[1].Id, 0, leadSignature.Id, status: HttpStatusCode.Forbidden);
        await Decide(controllerBrowser, id, revision, roundId, steps[0].Id, 0, leadSignature.Id, status: HttpStatusCode.Forbidden);
        await Decide(controllerBrowser, id, revision, roundId, steps[0].Id, 0, controllerSignature.Id, approve: false);
        var rejectedTimeline = await browser.GetFromJsonAsync<JsonElement>(monitor + $"&view=rejected&roundId={roundId}");
        var rejectedRound = Assert.Single(rejectedTimeline.GetProperty("items").EnumerateArray());
        Assert.Equal("Synthetic rejection", rejectedRound.GetProperty("steps")[0].GetProperty("reason").GetString());
        var edit = await Execute(browser, HttpMethod.Put, $"/proposals/{id}/draft", new { revisionId = revision, expectedVersion = 1, draft });
        submitted = await Execute(browser, HttpMethod.Post, $"/proposals/{id}/submit",
            new { revisionId = Related(edit), expectedVersion = 2, signers, signatureId = writerSignature.Id, confirmOverNorm = true });
        revision = Related(submitted);
        roundId = Id(submitted);
        steps = await Steps(scenario, roundId);

        await Execute(browser, HttpMethod.Post, $"/proposals/{id}/revoke", new { revisionId = revision, expectedVersion = 3, confirm = true, reason = "Synthetic" });
        await Decide(controllerBrowser, id, revision, roundId, steps[0].Id, 0, controllerSignature.Id, status: HttpStatusCode.Forbidden);
        await Execute(browser, HttpMethod.Post, $"/proposals/{id}/restore", new { revisionId = revision, expectedVersion = 4, confirm = true });
        var signIntent = Guid.NewGuid();
        var alternateIntent = Guid.NewGuid();
        var signPath = $"/proposals/{id}/rounds/{roundId}/steps/{steps[0].Id}/decision";
        var signature = new { revisionId = revision, decision = new { expectedVersion = 0, approve = true, signatureId = controllerSignature.Id } };
        var concurrentSignatures = await Task.WhenAll(Send(controllerBrowser, HttpMethod.Post, signPath, signature, signIntent),
            Send(controllerBrowser, HttpMethod.Post, signPath, signature, alternateIntent));
        using var winner = Assert.Single(concurrentSignatures, response => response.StatusCode == HttpStatusCode.OK);
        using var loser = Assert.Single(concurrentSignatures, response => response.StatusCode != HttpStatusCode.OK);
        Assert.Contains(loser.StatusCode, new[] { HttpStatusCode.Forbidden, HttpStatusCode.Conflict, HttpStatusCode.PreconditionFailed });
        await Decide(controllerBrowser, id, revision, roundId, steps[0].Id, 0, controllerSignature.Id,
            intent: concurrentSignatures[0] == winner ? signIntent : alternateIntent);
        await Decide(leadBrowser, id, revision, roundId, steps[1].Id, 0, leadSignature.Id, status: HttpStatusCode.PreconditionFailed);
        await Decide(leadBrowser, id, revision, roundId, steps[1].Id, 1, leadSignature.Id);
        var wipSource = new SourceRecord { Id = Guid.NewGuid(), SourceSystem = "synthetic-legacy-wip", SourceDataset = "p04.1-fixture",
            Generation = "1", Collection = "proposals", ExternalId = "SRC-DX-1", SourceVersion = "1", Disposition = "linked", ObservedAt = DateTimeOffset.UtcNow };
        scenario.Db.AddRange(wipSource, new SourceLink { SourceRecordId = wipSource.Id, TargetKind = "proposal-revision", TargetId = revision });
        await scenario.Db.SaveChangesAsync();
        await using var reopened = scenario.Host.WithWebHostBuilder(_ => { });
        using var directorBrowser = await scenario.Login(director, reopened);
        await CoreFixture.Csrf(directorBrowser);
        var nextStep = await directorBrowser.GetFromJsonAsync<JsonElement>($"/api/procurement/approvals/{roundId}/my-step");
        Assert.Equal(steps[2].Id, nextStep.GetProperty("stepId").GetGuid());
        var timeline = nextStep.GetProperty("timeline").EnumerateArray().ToArray();
        Assert.Equal(3, timeline.Length);
        Assert.Equal("approved", timeline[0].GetProperty("outcome").GetString());
        Assert.Equal("approved", timeline[1].GetProperty("outcome").GetString());
        Assert.True(timeline[2].GetProperty("current").GetBoolean());
        var approved = await Decide(directorBrowser, id, revision, roundId, steps[2].Id, 2, directorSignature.Id);
        Assert.Equal("approved", approved.GetProperty("state").GetString());
        Assert.Equal(5, await scenario.Db.Set<ApprovalDecision>().CountAsync());
        Assert.Equal("ĐX-001", await scenario.Db.Set<Proposal>().Where(row => row.Id == id).Select(row => row.BusinessNumber).SingleAsync());
        Assert.Equal(10m, await scenario.Db.Set<ProposalLine>().Where(row => row.RevisionId == revision).Select(row => row.NormQuantity).SingleAsync());
        Assert.True(await scenario.Db.Set<SourceLink>().AnyAsync(row => row.SourceRecordId == wipSource.Id && row.TargetId == revision));
    }

    [Fact]
    public async Task Quotation_receipt_inventory_and_payment_rollback_use_real_postgresql()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var project = scenario.Project;
        var secondProject = scenario.OtherProject;
        var buyer = await scenario.AddUser();
        var approver = await scenario.AddUser();
        var noRights = await scenario.AddUser();
        await scenario.Grant(buyer, project, ProcurementAction.SupplierWrite, ProcurementAction.EvaluationWrite, ProcurementAction.EvaluationRead,
            ProcurementAction.PriceRead, ProcurementAction.TrackingWrite, ProcurementAction.DeliveryConfirm, ProcurementAction.ReceiptConfirm,
            ProcurementAction.AttachmentWrite, ProcurementAction.InventoryWrite, ProcurementAction.InventoryRead, ProcurementAction.PaymentWrite,
            ProcurementAction.PaymentPost, ProcurementAction.PaymentRead, ProcurementAction.ReportRead, ProcurementAction.ReportExport,
            ProcurementAction.ProposalRead, ProcurementAction.SupplierRead, ProcurementAction.HandoverWrite);
        var colleague = await scenario.AddUser();
        await scenario.Grant(colleague, project, ProcurementAction.ProposalRead, ProcurementAction.TrackingWrite, ProcurementAction.DeliveryConfirm,
            ProcurementAction.ReceiptConfirm, ProcurementAction.AttachmentRead, ProcurementAction.AttachmentWrite);
        using var colleagueBrowser = await Session(scenario, colleague);
        await scenario.Grant(buyer, secondProject, ProcurementAction.SupplierWrite, ProcurementAction.EvaluationWrite,
            ProcurementAction.PaymentWrite, ProcurementAction.PaymentPost, ProcurementAction.PaymentRead, ProcurementAction.PriceRead,
            ProcurementAction.ReportRead, ProcurementAction.ReportExport, ProcurementAction.ProposalRead, ProcurementAction.EvaluationRead,
            ProcurementAction.NotificationRead, ProcurementAction.ProposalAssign);
        await scenario.Grant(approver, project, ProcurementAction.EvaluationApprove, ProcurementAction.PaymentApprove,
            ProcurementAction.PaymentRead, ProcurementAction.ReportRead);
        await scenario.Grant(approver, secondProject, ProcurementAction.EvaluationApprove, ProcurementAction.PaymentApprove);
        await scenario.Grant(buyer, scenario.OtherCompanyProject, ProcurementAction.SupplierWrite);
        await scenario.Grant(buyer, scenario.OtherBuProject, ProcurementAction.SupplierWrite);
        await scenario.Grant(noRights, project, ProcurementAction.PaymentWrite, ProcurementAction.PaymentPost, ProcurementAction.PaymentRead,
            ProcurementAction.PriceRead, ProcurementAction.ReportRead, ProcurementAction.ProposalRead);
        var signature = await scenario.File(approver.Id, "procurement-signature");
        var evidence = await scenario.File(buyer.Id, "procurement-receipt");
        using var browser = await Session(scenario, buyer);
        using var approverBrowser = await Session(scenario, approver);
        using var limitedBrowser = await Session(scenario, noRights);
        var unit = new MaterialUnit { Id = Guid.NewGuid(), Code = "EA", Name = "Cái" };
        var material = new Material { Id = Guid.NewGuid(), Code = "TEST-QUOTE", Name = "Vật tư", UnitId = unit.Id };
        scenario.Db.AddRange(unit, material, new ProjectMaterial { ProjectId = project.Id, MaterialId = material.Id },
            new ProjectMaterial { ProjectId = secondProject.Id, MaterialId = material.Id });
        await scenario.Db.SaveChangesAsync();
        var supplier = Id(await Execute(browser, HttpMethod.Post, $"/projects/{project.Id}/suppliers", new
        {
            name = "Synthetic supplier", fullName = "Synthetic supplier registered", taxCode = "synthetic-tax",
            bank = "Synthetic bank", bankAccount = "synthetic-account"
        }));
        await Execute(browser, HttpMethod.Post, $"/projects/{project.Id}/suppliers", new { name = "Other", taxCode = "SYNTHETIC-TAX" },
            expected: HttpStatusCode.Conflict);
        foreach (var outside in new[] { scenario.OtherCompanyProject, scenario.OtherBuProject })
            await Execute(browser, HttpMethod.Post, $"/projects/{outside.Id}/suppliers/{supplier}/link",
                new { sourceProjectId = project.Id }, expected: HttpStatusCode.NotFound);
        await Execute(browser, HttpMethod.Post, $"/projects/{secondProject.Id}/suppliers/{supplier}/link", new { sourceProjectId = project.Id });
        var first = await ApprovedProposal(scenario, project, material, buyer, approver);
        var previousWeek = DateTimeOffset.UtcNow.AddDays(-7);
        var second = await ApprovedProposal(scenario, secondProject, material, buyer, approver, new DateOnly(2026, 12, 1), previousWeek);
        var firstQuote = await Quote(browser, approverBrowser, scenario, first, supplier, signature.Id);
        var secondQuote = await Quote(browser, approverBrowser, scenario, second, supplier, signature.Id);
        var pricing = await browser.GetFromJsonAsync<JsonElement>($"/api/procurement/evaluation-revisions/{firstQuote}/prices");
        Assert.Equal(2107m, pricing[0].GetProperty("subtotal").GetDecimal());
        Assert.Equal(171m, pricing[0].GetProperty("tax").GetDecimal());
        Assert.Equal(2278m, pricing[0].GetProperty("total").GetDecimal());
        var quoteHistory = await browser.GetFromJsonAsync<JsonElement>(
            "/api/procurement/reports/signing-timeline?view=submitted&inbox=true&workflow=evaluation");
        var historyQuote = Assert.Single(quoteHistory.GetProperty("items").EnumerateArray(), row => row.GetProperty("revisionId").GetGuid() == firstQuote);
        Assert.Equal(first.ProposalId, historyQuote.GetProperty("proposalId").GetGuid());
        Assert.Equal(2278m, historyQuote.GetProperty("totalAmount").GetDecimal());
        var chosen = await scenario.Db.Set<SupplierQuote>().Where(row => row.EvaluationRevisionId == firstQuote && row.Selected).Select(row => row.SupplierSnapshot).SingleAsync();
        Assert.Equal(chosen, historyQuote.GetProperty("supplierSummary").GetString());
        var comparison = await browser.GetFromJsonAsync<JsonElement>($"/api/procurement/evaluation-revisions/{firstQuote}/comparison");
        Assert.Equal(1003m, comparison.GetProperty("lines")[0].GetProperty("unitPrice").GetDecimal());
        using var hiddenComparison = await limitedBrowser.GetAsync($"/api/procurement/evaluation-revisions/{secondQuote}/comparison");
        Assert.Equal(HttpStatusCode.NotFound, hiddenComparison.StatusCode);
        var history = await browser.GetFromJsonAsync<JsonElement>("/api/procurement/reports/price-history?materialCode=TEST-QUOTE");
        Assert.Equal(2, history.GetProperty("count").GetInt32());
        Assert.Equal(1003m, history.GetProperty("summaries")[0].GetProperty("minimum").GetDecimal());
        var materials = await browser.GetFromJsonAsync<JsonElement>($"/api/procurement/reports/price-history/materials?projectId={project.Id}&search=TEST-QUOTE");
        var materialSummary = Assert.Single(materials.GetProperty("items").EnumerateArray());
        Assert.Equal(1, materialSummary.GetProperty("quotes").GetInt32());
        Assert.Equal(1003m, materialSummary.GetProperty("minimum").GetDecimal());
        Assert.Equal(1003m, materialSummary.GetProperty("latestSelected").GetDecimal());
        Assert.Equal(1, materials.GetProperty("summary").GetProperty("selected").GetInt32());
        var pricePath = $"/api/procurement/reports/price-history/materials?projectId={project.Id}";
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.GetAsync(pricePath + "&from=2026-12-25&through=2026-12-24")).StatusCode);
        var future = await browser.GetFromJsonAsync<JsonElement>(pricePath + "&from=2099-01-01");
        Assert.Equal(0, future.GetProperty("count").GetInt32());
        var priceExport = Assert.Single(ProcurementWorkbook.Read(await browser.GetByteArrayAsync(
            $"/api/procurement/reports/price-history/materials/export?projectId={project.Id}&search=TEST-QUOTE")));
        Assert.Equal("Lịch sử giá", priceExport.Name);
        var aboveMinimum = await browser.GetFromJsonAsync<JsonElement>("/api/procurement/reports/price-history/materials?search=TEST-QUOTE&view=above-minimum");
        Assert.Equal(0, aboveMinimum.GetProperty("count").GetInt32());
        var scopedPrices = await limitedBrowser.GetFromJsonAsync<JsonElement>("/api/procurement/reports/price-history/materials?search=TEST-QUOTE&view=selected");
        Assert.Equal(0, scopedPrices.GetProperty("count").GetInt32());
        var supplierProfile = await browser.GetFromJsonAsync<JsonElement>($"/api/procurement/projects/{project.Id}/suppliers/{supplier}/profile");
        Assert.Equal(JsonValueKind.Null, supplierProfile.GetProperty("supplier").GetProperty("bank").ValueKind);
        await scenario.Grant(buyer, project, ProcurementAction.SupplierBankingRead);
        supplierProfile = await browser.GetFromJsonAsync<JsonElement>($"/api/procurement/projects/{project.Id}/suppliers/{supplier}/profile");
        Assert.Equal("Synthetic bank", supplierProfile.GetProperty("supplier").GetProperty("bank").GetString());

        await Execute(browser, HttpMethod.Put, $"/proposals/{first.ProposalId}/lines/{first.LineId}/delivery",
            new { revisionId = first.RevisionId, expectedVersion = 0, deliveredOn = "2026-12-01" });
        var receiptKey = Guid.NewGuid();
        var receipt = new { revisionId = first.RevisionId, lineIds = new[] { first.LineId }, assetIds = new[] { evidence.Id } };
        // Legacy rules kept by decision: only the requester confirms, and the handover record is its own right.
        await Execute(colleagueBrowser, HttpMethod.Post, $"/proposals/{first.ProposalId}/receipts", receipt, expected: HttpStatusCode.Forbidden);
        var handoverPath = $"/proposals/{first.ProposalId}/lines/{first.LineId}/document-status";
        await Execute(colleagueBrowser, HttpMethod.Put, handoverPath,
            new { revisionId = first.RevisionId, expectedVersion = 1, quoteStamped = false, invoiceReceived = false, handover = true }, expected: HttpStatusCode.NotFound);
        var colleagueView = await colleagueBrowser.GetFromJsonAsync<JsonElement>($"/api/procurement/proposals/{first.ProposalId}/revisions/{first.RevisionId}");
        Assert.False(colleagueView.GetProperty("mayReceive").GetBoolean());
        Assert.False(colleagueView.GetProperty("mayHandover").GetBoolean());
        Assert.True(colleagueView.GetProperty("mayTrack").GetBoolean());
        var otherReceiptKey = Guid.NewGuid();
        var receipts = await Task.WhenAll(
            Send(browser, HttpMethod.Post, $"/proposals/{first.ProposalId}/receipts", receipt, receiptKey),
            Send(browser, HttpMethod.Post, $"/proposals/{first.ProposalId}/receipts", receipt, otherReceiptKey));
        using var received = Assert.Single(receipts, response => response.StatusCode == HttpStatusCode.OK);
        using var conflict = Assert.Single(receipts, response => response.StatusCode == HttpStatusCode.Conflict);
        var receiptIntent = receipts[0] == received ? receiptKey : otherReceiptKey;
        var receiptId = Id(await received.Content.ReadFromJsonAsync<JsonElement>());
        Assert.Equal(receiptId, Id(await Execute(browser, HttpMethod.Post, $"/proposals/{first.ProposalId}/receipts", receipt, receiptIntent)));
        await Execute(browser, HttpMethod.Post, $"/proposals/{first.ProposalId}/receipts", receipt, expected: HttpStatusCode.Conflict);
        Assert.Single(await scenario.Db.Set<Receipt>().ToArrayAsync());
        await scenario.Grant(buyer, project, ProcurementAction.AttachmentRead);
        var evidencePath = $"/proposals/{first.ProposalId}/lines/{first.LineId}/document-status";
        await Execute(browser, HttpMethod.Put, evidencePath,
            new { revisionId = first.RevisionId, expectedVersion = 2, quoteStamped = true, invoiceReceived = true, handover = false },
            expected: HttpStatusCode.Conflict);
        await Execute(browser, HttpMethod.Put, evidencePath,
            new { revisionId = first.RevisionId, expectedVersion = 2, quoteStamped = true, invoiceReceived = true, handover = true });
        var evidenceRegister = await browser.GetFromJsonAsync<JsonElement>($"/api/procurement/reports/dashboard?documentControl=true&projectId={project.Id}");
        var evidenceRow = Assert.Single(evidenceRegister.EnumerateArray());
        Assert.Equal(3, evidenceRow.GetProperty("needed").GetInt32());
        Assert.Equal(3, evidenceRow.GetProperty("completed").GetInt32());
        var evidenceOrder = Assert.Single(evidenceRow.GetProperty("orders").EnumerateArray());
        Assert.Equal(supplier, evidenceOrder.GetProperty("supplierId").GetGuid());
        Assert.Empty(evidenceOrder.GetProperty("missing").EnumerateArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await limitedBrowser.GetAsync("/api/procurement/reports/dashboard?documentControl=true")).StatusCode);
        var month = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var bonus = await browser.GetFromJsonAsync<JsonElement>($"/api/procurement/projects/{project.Id}/reports/order-bonus?month={month}");
        Assert.Equal(1, bonus.GetProperty("completed").GetInt32());
        Assert.Equal(200000m, bonus.GetProperty("total").GetDecimal());
        Assert.Equal(0, bonus.GetProperty("unresolved").GetInt32());
        var evaluationId = await scenario.Db.Set<EvaluationRevision>().Where(row => row.Id == firstQuote).Select(row => row.EvaluationId).SingleAsync();
        await Execute(browser, HttpMethod.Post, $"/proposals/{first.ProposalId}/evaluations/{evaluationId}/rating",
            new { revisionId = firstQuote, quality = 4, schedule = 5, note = "Synthetic" });
        Assert.Equal(4, await scenario.Db.Set<SupplierRating>().Where(row => row.EvaluationRevisionId == firstQuote).Select(row => row.Quality).SingleAsync());

        await Execute(browser, HttpMethod.Post, $"/projects/{project.Id}/inventory/movements", new { materialId = material.Id, kind = "in", quantity = 8 });
        await Execute(browser, HttpMethod.Post, $"/projects/{project.Id}/inventory/movements", new { materialId = material.Id, kind = "use", quantity = 3 });
        var count = await Execute(browser, HttpMethod.Post, $"/projects/{project.Id}/inventory/movements", new { materialId = material.Id, kind = "count", quantity = 5.5m });
        var balance = await browser.GetFromJsonAsync<JsonElement>($"/api/procurement/projects/{project.Id}/inventory/{material.Id}");
        Assert.Equal(5.5m, balance.GetProperty("onHand").GetDecimal());
        await Execute(browser, HttpMethod.Post, $"/projects/{project.Id}/inventory/movements/{Id(count)}/reverse", new { confirm = true });
        balance = await browser.GetFromJsonAsync<JsonElement>($"/api/procurement/projects/{project.Id}/inventory/{material.Id}");
        Assert.Equal(7m, balance.GetProperty("onHand").GetDecimal());
        var stockPage = await browser.GetFromJsonAsync<JsonElement>($"/api/procurement/projects/{project.Id}/inventory-register?search=TEST");
        Assert.Equal(7m, stockPage.GetProperty("items")[0].GetProperty("onHand").GetDecimal());
        var stock = Assert.Single(ProcurementWorkbook.Read(await browser.GetByteArrayAsync($"/api/procurement/projects/{project.Id}/inventory-register/export")));
        Assert.Equal(7m, decimal.Parse(stock.At(4, "F")!.Value, CultureInfo.InvariantCulture));

        var requestInput = new
        {
            kind = "thanh-toan", signers = new[] { approver.Id },
            items = new[] { new { evaluationRevisionId = firstQuote, amount = 500m }, new { evaluationRevisionId = secondQuote, amount = 700m } }
        };
        await Execute(limitedBrowser, HttpMethod.Post, "/payment-requests", requestInput, expected: HttpStatusCode.NotFound);
        var request = await Execute(browser, HttpMethod.Post, "/payment-requests", requestInput);
        var payment = Related(request);
        var post = new { expectedVersion = 0, confirm = true };
        await Execute(limitedBrowser, HttpMethod.Post, $"/payment-revisions/{payment}/post", post, expected: HttpStatusCode.NotFound);
        using var hidden = await limitedBrowser.GetAsync($"/api/procurement/payment-revisions/{payment}");
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        var permittedPage = await browser.GetFromJsonAsync<JsonElement>("/api/procurement/payment-requests");
        var limitedPage = await limitedBrowser.GetFromJsonAsync<JsonElement>("/api/procurement/payment-requests");
        Assert.Equal(1, permittedPage.GetProperty("count").GetInt32());
        Assert.Equal(0, limitedPage.GetProperty("count").GetInt32());
        await Execute(browser, HttpMethod.Post, $"/payment-revisions/{payment}/post", post, expected: HttpStatusCode.Conflict);
        var paymentRound = await scenario.Db.Set<ApprovalRound>().Where(x => x.PaymentRequestRevisionId == payment).Select(x => x.Id).SingleAsync();
        var paymentHistoryPath = $"/api/procurement/reports/signing-timeline?view=submitted&inbox=true&roundId={paymentRound}";
        var paymentHistory = await browser.GetFromJsonAsync<JsonElement>(paymentHistoryPath);
        var paymentItem = Assert.Single(paymentHistory.GetProperty("items").EnumerateArray());
        Assert.Equal(1200m, paymentItem.GetProperty("totalAmount").GetDecimal());
        Assert.Equal(chosen, paymentItem.GetProperty("supplierSummary").GetString());
        Assert.Equal(new[] { project.Id, secondProject.Id }.Order(), paymentItem.GetProperty("projectIds").EnumerateArray().Select(row => row.GetGuid()).Order());
        var restrictedHistory = await limitedBrowser.GetFromJsonAsync<JsonElement>(paymentHistoryPath);
        Assert.Equal(0, restrictedHistory.GetProperty("count").GetInt32());
        var paymentStep = (await Steps(scenario, paymentRound))[0].Id;
        await Execute(approverBrowser, HttpMethod.Post, $"/payment-revisions/{payment}/rounds/{paymentRound}/steps/{paymentStep}/decision",
            new { expectedVersion = 0, approve = true, signatureId = signature.Id });
        var processedPath = $"/api/procurement/reports/signing-timeline?view=processed&inbox=true&roundId={paymentRound}";
        var partiallyAuthorized = await approverBrowser.GetFromJsonAsync<JsonElement>(processedPath);
        Assert.Equal(0, partiallyAuthorized.GetProperty("count").GetInt32());
        await scenario.Grant(approver, secondProject, ProcurementAction.PaymentRead);
        var unpricedHistory = await approverBrowser.GetFromJsonAsync<JsonElement>(processedPath);
        Assert.Equal(JsonValueKind.Null, Assert.Single(unpricedHistory.GetProperty("items").EnumerateArray()).GetProperty("totalAmount").ValueKind);
        await Execute(browser, HttpMethod.Post, $"/payment-revisions/{payment}/post",
            new { expectedVersion = 1, confirm = true }, expected: HttpStatusCode.PreconditionFailed);

        // Failure injection on a new disposable database. The second entry cannot commit.
        await scenario.Db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION procurement.test_reject_payment() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN IF NEW."Amount" = 700 THEN RAISE check_violation USING MESSAGE = 'synthetic failure'; END IF; RETURN NEW; END;
            $$;
            CREATE TRIGGER procurement_test_reject BEFORE INSERT ON procurement.payment_entries
                FOR EACH ROW EXECUTE FUNCTION procurement.test_reject_payment();
            """);
        var intent = Guid.NewGuid();
        await Execute(browser, HttpMethod.Post, $"/payment-revisions/{payment}/post", post, intent, HttpStatusCode.BadRequest);
        Assert.Equal(0, await scenario.Db.Set<PaymentPosting>().CountAsync());
        Assert.Equal(0, await scenario.Db.Set<PaymentEntry>().CountAsync());
        await scenario.Db.Database.ExecuteSqlRawAsync("DROP TRIGGER procurement_test_reject ON procurement.payment_entries;");

        var otherIntent = Guid.NewGuid();
        var concurrent = await Task.WhenAll(
            Send(browser, HttpMethod.Post, $"/payment-revisions/{payment}/post", post, intent),
            Send(browser, HttpMethod.Post, $"/payment-revisions/{payment}/post", post, otherIntent));
        Assert.Single(concurrent, response => response.StatusCode == HttpStatusCode.OK);
        var winningIntent = concurrent[0].StatusCode == HttpStatusCode.OK ? intent : otherIntent;
        var winningResult = await concurrent.Single(response => response.StatusCode == HttpStatusCode.OK).Content.ReadFromJsonAsync<JsonElement>();
        var replay = await Execute(browser, HttpMethod.Post, $"/payment-revisions/{payment}/post", post, winningIntent);
        Assert.Equal(Id(winningResult), Id(replay));
        foreach (var response in concurrent) response.Dispose();
        Assert.Equal(1, await scenario.Db.Set<PaymentPosting>().CountAsync());
        Assert.Equal(1200m, await scenario.Db.Set<PaymentEntry>().SumAsync(entry => entry.Amount));
        Assert.Equal(500m, await scenario.Db.Set<PaymentEntry>().Where(entry => entry.EvaluationRevisionId == firstQuote).Select(entry => entry.Amount).SingleAsync());
        Assert.Equal(new decimal?[] { 2278m, 2278m }, await scenario.Db.Set<PaymentRequestLine>().Where(row => row.RevisionId == payment)
            .Select(row => row.TotalSnapshot).ToArrayAsync());
        var ledger = await browser.GetFromJsonAsync<JsonElement>($"/api/procurement/evaluation-revisions/{firstQuote}/ledger");
        Assert.Equal(1778m, ledger.GetProperty("outstanding").GetDecimal());
        await Execute(browser, HttpMethod.Put, $"/evaluation-revisions/{firstQuote}/payment-due",
            new { expectedVersion = 0, dueOn = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-2)) });
        var report = await browser.GetFromJsonAsync<JsonElement>("/api/procurement/reports/payment-control?status=overdue&search=synthetic&limit=1");
        Assert.Equal(1, report.GetProperty("count").GetInt32());
        Assert.Equal(4556m, report.GetProperty("totals").GetProperty("total").GetDecimal());
        Assert.Equal(1200m, report.GetProperty("totals").GetProperty("paid").GetDecimal());
        Assert.Equal(1778m, report.GetProperty("totals").GetProperty("overdueAmount").GetDecimal());
        Assert.Equal(firstQuote, report.GetProperty("items")[0].GetProperty("revisionId").GetGuid());
        var scopedReport = await limitedBrowser.GetFromJsonAsync<JsonElement>("/api/procurement/reports/payment-control");
        Assert.Equal(1, scopedReport.GetProperty("count").GetInt32());
        Assert.Equal(2278m, scopedReport.GetProperty("totals").GetProperty("total").GetDecimal());
        using var deniedReport = await approverBrowser.GetAsync("/api/procurement/reports/payment-control");
        Assert.Equal(HttpStatusCode.Forbidden, deniedReport.StatusCode);

        var workbook = ProcurementWorkbook.Read(await browser.GetByteArrayAsync("/api/procurement/reports/payment-control/export"));
        Assert.Equal(new[] { "Thanh toán NCC", "Chi tiết chi", "Theo NCC" }, workbook.Select(sheet => sheet.Name));
        Assert.Equal(4556m, decimal.Parse(workbook[2].At(4, "C")!.Value, CultureInfo.InvariantCulture));
        Assert.Equal(1200m, decimal.Parse(workbook[2].At(4, "D")!.Value, CultureInfo.InvariantCulture));
        using var deniedExport = await limitedBrowser.GetAsync("/api/procurement/reports/payment-control/export");
        Assert.Equal(HttpStatusCode.Forbidden, deniedExport.StatusCode);

        var dashboard = await browser.GetFromJsonAsync<JsonElement>("/api/procurement/reports/dashboard");
        Assert.Equal(2, dashboard.GetProperty("count").GetInt32());
        var lateOrder = Assert.Single(dashboard.GetProperty("items").EnumerateArray(), item => item.GetProperty("status").GetString() == "late");
        Assert.Equal(1, lateOrder.GetProperty("stale").GetInt32());
        var scopedDashboard = await limitedBrowser.GetFromJsonAsync<JsonElement>("/api/procurement/reports/dashboard");
        var singleOrder = Assert.Single(scopedDashboard.GetProperty("items").EnumerateArray());
        Assert.Equal("done", singleOrder.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, singleOrder.GetProperty("stale").ValueKind);
        Assert.Equal(1, scopedDashboard.GetProperty("count").GetInt32());
        await Execute(browser, HttpMethod.Put, $"/proposals/{second.ProposalId}/buyers",
            new { revisionId = second.RevisionId, expectedVersion = 0, buyers = new[] { buyer.Id } });
        var afterAssignment = await browser.GetFromJsonAsync<JsonElement>($"/api/procurement/reports/dashboard?projectId={secondProject.Id}");
        Assert.Equal(0, afterAssignment.GetProperty("items")[0].GetProperty("stale").GetInt32());
        var proposalBook = Assert.Single(ProcurementWorkbook.Read(await browser.GetByteArrayAsync(
            $"/api/procurement/reports/dashboard/proposals/export?projectId={secondProject.Id}")));
        Assert.Equal(secondProject.Name, proposalBook.At(4, "A")!.Value);
        Assert.Equal("approved", proposalBook.At(4, "D")!.Value);

        var manual = Id(await Execute(browser, HttpMethod.Post, $"/evaluation-revisions/{firstQuote}/payment-entries",
            new { kind = "tam-ung", amount = 25.5m }));
        var reversePath = $"/evaluation-revisions/{firstQuote}/payment-entries/{manual}/reverse";
        var reverse = await Task.WhenAll(Send(browser, HttpMethod.Post, reversePath, new { confirm = true }, Guid.NewGuid()),
            Send(browser, HttpMethod.Post, reversePath, new { confirm = true }, Guid.NewGuid()));
        using var reversed = Assert.Single(reverse, reply => reply.StatusCode == HttpStatusCode.OK);
        using var reverseConflict = Assert.Single(reverse, reply => reply.StatusCode == HttpStatusCode.Conflict);
        Assert.Single(await scenario.Db.Set<PaymentEntry>().Where(row => row.ReversesEntryId == manual).ToArrayAsync());
        Assert.Equal(1200m, await scenario.Db.Set<PaymentEntry>().SumAsync(row => row.Amount));
    }

    [Fact]
    public async Task Pending_quotation_and_payment_resume_at_saved_steps_and_preserve_rejected_history()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var project = scenario.Project;
        var buyer = await scenario.AddUser();
        var reviewer = await scenario.AddUser();
        var director = await scenario.AddUser();
        await scenario.Grant(buyer, project, ProcurementAction.SupplierWrite, ProcurementAction.ProposalRead, ProcurementAction.EvaluationWrite,
            ProcurementAction.PaymentWrite, ProcurementAction.PaymentPost);
        await scenario.Grant(reviewer, project, ProcurementAction.EvaluationApprove, ProcurementAction.PaymentApprove);
        await scenario.Grant(director, project, ProcurementAction.EvaluationApprove, ProcurementAction.PaymentApprove);
        using var writer = await Session(scenario, buyer);
        using var firstSigner = await Session(scenario, reviewer);
        var reviewerFile = await scenario.File(reviewer.Id, "procurement-signature");
        var directorFile = await scenario.File(director.Id, "procurement-signature");
        var unit = new MaterialUnit { Id = Guid.NewGuid(), Code = "EA", Name = "Cái" };
        var material = new Material { Id = Guid.NewGuid(), Code = "WIP-NATIVE", Name = "Synthetic WIP", UnitId = unit.Id };
        scenario.Db.AddRange(unit, material, new ProjectMaterial { ProjectId = project.Id, MaterialId = material.Id });
        await scenario.Db.SaveChangesAsync();
        var proposal = await ApprovedProposal(scenario, project, material, buyer, reviewer);
        var supplier = Id(await Execute(writer, HttpMethod.Post, $"/projects/{project.Id}/suppliers", new
        {
            name = "Fixture NCC", fullName = "Fixture NCC pháp lý", taxCode = "fixture-tax", bankAccount = "fixture-account", bank = "fixture-bank"
        }));
        object Options(decimal price) => new
        {
            proposalRevisionId = proposal.RevisionId,
            options = new[] { new { supplierId = supplier, deliveryTerms = "Delivery", paymentTerms = "Payment", warrantyTerms = "Warranty",
                lines = new[] { new { proposalLineId = proposal.LineId, quantity = 2, unitPrice = price } } } }
        };

        var created = await Execute(writer, HttpMethod.Post, $"/proposals/{proposal.ProposalId}/evaluations", Options(100m));
        var quotePath = $"/proposals/{proposal.ProposalId}/evaluations/{Id(created)}";
        var oldRevision = Related(created);
        var pending = await Execute(writer, HttpMethod.Post, quotePath + "/submit",
            new { revisionId = oldRevision, expectedVersion = 0, signers = new[] { reviewer.Id, director.Id } });
        var oldRound = Id(pending);
        var oldSteps = await Steps(scenario, oldRound);
        await Execute(firstSigner, HttpMethod.Post, $"{quotePath}/rounds/{oldRound}/steps/{oldSteps[0].Id}/decision",
            new { revisionId = oldRevision, decision = new { expectedVersion = 0, approve = true, signatureId = reviewerFile.Id } });
        var observedAt = DateTimeOffset.UtcNow.AddDays(-3);
        var quoteSource = new SourceRecord { Id = Guid.NewGuid(), SourceSystem = "synthetic-legacy-wip", SourceDataset = "quote-payment",
            Generation = "1", Collection = "approvals", ExternalId = "fixture-eval-1", SourceVersion = "1", Disposition = "linked", ObservedAt = observedAt };
        scenario.Db.AddRange(quoteSource, new SourceLink { SourceRecordId = quoteSource.Id, TargetKind = "evaluation-revision", TargetId = oldRevision });
        await scenario.Db.SaveChangesAsync();
        await using var reopened = scenario.Host.WithWebHostBuilder(_ => { });
        using var decisionMaker = await scenario.Login(director, reopened);
        await CoreFixture.Csrf(decisionMaker);
        var current = await decisionMaker.GetFromJsonAsync<JsonElement>($"/api/procurement/approvals/{oldRound}/my-step");
        Assert.Equal(oldSteps[1].Id, current.GetProperty("stepId").GetGuid());
        var rejected = await Execute(decisionMaker, HttpMethod.Post, $"{quotePath}/rounds/{oldRound}/steps/{oldSteps[1].Id}/decision",
            new { revisionId = oldRevision, decision = new { expectedVersion = 1, approve = false, reason = "Synthetic correction" } });
        Assert.Equal("rejected", rejected.GetProperty("state").GetString());

        var revised = await Execute(writer, HttpMethod.Put, quotePath, new { previousRevisionId = oldRevision, expectedVersion = 1, quote = Options(90m) });
        var revision = Related(revised);
        pending = await Execute(writer, HttpMethod.Post, quotePath + "/submit",
            new { revisionId = revision, expectedVersion = 2, signers = new[] { director.Id } });
        var round = Id(pending);
        var step = Assert.Single(await Steps(scenario, round));
        var approved = await Execute(decisionMaker, HttpMethod.Post, $"{quotePath}/rounds/{round}/steps/{step.Id}/decision",
            new { revisionId = revision, decision = new { expectedVersion = 0, approve = true, signatureId = directorFile.Id } });
        Assert.Equal("approved", approved.GetProperty("state").GetString());
        await Execute(writer, HttpMethod.Put, quotePath, new { previousRevisionId = revision, expectedVersion = 3, quote = Options(80m) },
            expected: HttpStatusCode.Conflict);
        Assert.Equal(reviewerFile.Id, await scenario.Db.Set<ApprovalDecision>().Where(row => row.StepId == oldSteps[0].Id)
            .Select(row => row.SignatureAssetId).SingleAsync());
        Assert.Equal(216m, await scenario.Db.Set<SupplierQuote>().Where(row => row.EvaluationRevisionId == oldRevision).Select(row => row.Total).SingleAsync());
        Assert.Equal(194m, await scenario.Db.Set<SupplierQuote>().Where(row => row.EvaluationRevisionId == revision).Select(row => row.Total).SingleAsync());

        var request = new { kind = "tam-ung", signers = new[] { director.Id }, items = new[] { new { evaluationRevisionId = revision, amount = 50m } } };
        var rejectedPayment = Related(await Execute(writer, HttpMethod.Post, "/payment-requests", request));
        var rejectedPaymentRound = await scenario.Db.Set<ApprovalRound>().Where(row => row.PaymentRequestRevisionId == rejectedPayment).Select(row => row.Id).SingleAsync();
        var paymentStep = Assert.Single(await Steps(scenario, rejectedPaymentRound));
        var response = await Execute(decisionMaker, HttpMethod.Post, $"/payment-revisions/{rejectedPayment}/rounds/{rejectedPaymentRound}/steps/{paymentStep.Id}/decision",
            new { expectedVersion = 0, approve = false, reason = "Synthetic deferred payment" });
        Assert.Equal("rejected", response.GetProperty("state").GetString());
        await Execute(writer, HttpMethod.Post, $"/payment-revisions/{rejectedPayment}/post", new { expectedVersion = 0, confirm = true }, expected: HttpStatusCode.Conflict);

        var nextPayment = Related(await Execute(writer, HttpMethod.Post, "/payment-requests", request));
        var nextRound = await scenario.Db.Set<ApprovalRound>().Where(row => row.PaymentRequestRevisionId == nextPayment).Select(row => row.Id).SingleAsync();
        var nextStep = await decisionMaker.GetFromJsonAsync<JsonElement>($"/api/procurement/approvals/{nextRound}/my-step");
        await Execute(decisionMaker, HttpMethod.Post, $"/payment-revisions/{nextPayment}/rounds/{nextRound}/steps/{nextStep.GetProperty("stepId").GetGuid()}/decision",
            new { expectedVersion = 0, approve = true, signatureId = directorFile.Id });
        await Execute(writer, HttpMethod.Post, $"/payment-revisions/{nextPayment}/post", new { expectedVersion = 0, confirm = true });
        Assert.Equal(50m, (await scenario.Db.Set<PaymentEntry>().SingleAsync()).Amount);
        Assert.Equal(nextPayment, (await scenario.Db.Set<PaymentPosting>().SingleAsync()).RequestRevisionId);
        Assert.True(await scenario.Db.Set<SourceLink>().AnyAsync(row => row.SourceRecordId == quoteSource.Id && row.TargetId == oldRevision));
    }

    [Fact]
    public async Task Configured_creation_issues_only_the_approved_actions_for_the_new_project()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var creator = await scenario.AddUser(role: "manager");
        var other = await scenario.AddUser();
        await scenario.Enroll(creator);
        await scenario.Grant(other, scenario.Project, ProcurementAction.ProjectRead, ProcurementAction.NormRead);
        var template = scenario.Project;
        string[] actions = ["project.read", "project.configure", "project.access.manage", "price.read", "contract.read", "norm.read", "norm.write",
            "inventory.read", "proposal.read", "proposal.write", "attachment.read", "supplier.read", "payment.read", "report.read"];
        scenario.Db.Add(new ProjectCreationGrant
        {
            Id = Guid.NewGuid(), UserId = creator.Id, CompanyId = template.CompanyId, BusinessUnitId = template.BusinessUnitId,
            GrantedBy = scenario.OperatorId, GrantedAt = DateTimeOffset.UtcNow, InitialProjectActions = actions,
        });
        await scenario.Db.SaveChangesAsync();
        using var client = await Session(scenario, creator);
        using var outsider = await Session(scenario, other);
        var input = new { template.CompanyId, template.BusinessUnitId, code = "NEW-ACCESS", name = "Synthetic project", hasNorm = true,
            projectType = "xay-lap", contractAfterVat = 128_000_000m, taxCode = "0000000001" };
        await Execute(client, HttpMethod.Post, "/projects", new
        {
            input.CompanyId, input.BusinessUnitId, input.code, input.name, input.hasNorm, input.projectType, input.contractAfterVat,
            input.taxCode, initialProjectActions = new[] { "payment.post" },
        }, expected: HttpStatusCode.BadRequest);
        var intent = Guid.NewGuid();
        var id = Id(await Execute(client, HttpMethod.Post, "/projects", input, intent));
        Assert.Equal(id, Id(await Execute(client, HttpMethod.Post, "/projects", input, intent)));
        var project = $"/projects/{id}";
        var grants = await scenario.Db.Set<ProcurementProjectGrant>().Where(row => row.ProjectId == id).ToArrayAsync();
        Assert.Equal(actions.Length, grants.Length);
        Assert.All(grants, grant =>
        {
            Assert.Equal(creator.Id, grant.UserId);
            Assert.Equal(scenario.OperatorId, grant.GrantedBy);
            Assert.Equal(template.CompanyId, grant.CompanyId);
            Assert.Equal(template.BusinessUnitId, grant.BusinessUnitId);
        });
        var workspace = await client.GetFromJsonAsync<JsonElement>("/api/procurement/workspace");
        var visible = Assert.Single(workspace.GetProperty("projects").EnumerateArray(), row => Id(row) == id);
        Assert.Equal(actions.Order(), visible.GetProperty("grants").EnumerateArray().Select(row => row.GetProperty("key").GetString()).Order());
        var detail = await client.GetFromJsonAsync<JsonElement>("/api/procurement" + project);
        Assert.Equal(128_000_000m, detail.GetProperty("contractAfterVat").GetDecimal());
        foreach (var path in new[] { project + "/norms", project + "/warehouses", project + "/stocktake", project + "/access",
            project + "/inventory-register", project + "/suppliers", "/proposals?projectId=" + id, "/payment-requests?projectId=" + id,
            "/documents/order-register?projectId=" + id, "/reports/dashboard?projectId=" + id })
        {
            using var response = await client.GetAsync("/api/procurement" + path);
            Assert.True(response.IsSuccessStatusCode, $"{path}: {(int)response.StatusCode}");
        }
        await Execute(client, HttpMethod.Post, project + "/warehouses", new { code = "KHO-NEW", name = "Kho kiểm thử" });
        using var oldProject = await client.GetAsync($"/api/procurement/projects/{template.Id}/norms");
        Assert.Equal(HttpStatusCode.NotFound, oldProject.StatusCode);
        using var outsideNorms = await outsider.GetAsync("/api/procurement" + project + "/norms");
        Assert.Equal(HttpStatusCode.NotFound, outsideNorms.StatusCode);
        await Execute(client, HttpMethod.Post, "/projects", input with { BusinessUnitId = scenario.OtherBuProject.BusinessUnitId, code = "OUTSIDE" },
            expected: HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Project_creation_and_catalog_approval_require_explicit_scopes()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var project = scenario.Project;
        var user = await scenario.AddUser();
        var signer = await scenario.AddUser();
        await scenario.Grant(user, project, ProcurementAction.ProjectConfigure, ProcurementAction.CatalogRequest, ProcurementAction.CatalogMaintain);
        await scenario.Grant(signer, project, ProcurementAction.CatalogApprove);
        using var client = await Session(scenario, user);
        using var reviewer = await Session(scenario, signer);
        var projectInput = new { project.CompanyId, project.BusinessUnitId, code = "VERIFY", name = "Synthetic new project",
            hasNorm = false, projectType = "bao-tri", contractAfterVat = "1250000000", taxCode = "0000000001-002", address = " Synthetic address " };
        await Execute(client, HttpMethod.Post, "/projects", projectInput, expected: HttpStatusCode.Forbidden);
        var creation = new ProjectCreationGrant { Id = Guid.NewGuid(), UserId = user.Id, CompanyId = project.CompanyId,
            BusinessUnitId = project.BusinessUnitId, GrantedBy = scenario.OperatorId, GrantedAt = DateTimeOffset.UtcNow };
        var beforeFix = new Project { Id = Guid.NewGuid(), CompanyId = project.CompanyId, BusinessUnitId = project.BusinessUnitId,
            Code = "BEFORE-FIX", Name = "Synthetic project created before visibility fix" };
        scenario.Db.AddRange(creation, beforeFix, new CommandReceipt { ActorId = user.Id, Action = ProjectCreationGrant.CreateAction,
            TargetId = project.CompanyId, IntentId = Guid.NewGuid(), ResultId = beforeFix.Id, Fingerprint = "test", RecordedAt = DateTimeOffset.UtcNow });
        await scenario.Db.SaveChangesAsync();
        await Execute(client, HttpMethod.Post, "/projects", new { project.CompanyId, project.BusinessUnitId, projectInput.code,
            projectInput.name, projectInput.hasNorm }, expected: HttpStatusCode.BadRequest);
        await Execute(client, HttpMethod.Post, "/projects", projectInput with { taxCode = "invalid" }, expected: HttpStatusCode.BadRequest);
        await Execute(client, HttpMethod.Post, "/projects", projectInput with { contractAfterVat = "0" }, expected: HttpStatusCode.BadRequest);
        await Execute(client, HttpMethod.Post, "/projects", projectInput with { projectType = "invalid" }, expected: HttpStatusCode.BadRequest);
        await Execute(client, HttpMethod.Post, "/projects", projectInput with { code = "VERIFY." }, expected: HttpStatusCode.BadRequest);
        var intent = Guid.NewGuid();
        var newProject = Id(await Execute(client, HttpMethod.Post, "/projects", projectInput, intent));
        Assert.Equal(newProject, Id(await Execute(client, HttpMethod.Post, "/projects", projectInput, intent)));
        await Execute(client, HttpMethod.Post, "/projects", projectInput with { code = "verify" }, expected: HttpStatusCode.Conflict);
        Assert.False(await scenario.Db.Set<ProcurementProjectGrant>().AnyAsync(row => row.ProjectId == newProject));
        var stored = await scenario.Db.Set<Project>().SingleAsync(row => row.Id == newProject);
        Assert.Equal(1_250_000_000m, stored.ContractAfterVat);
        var workspace = await client.GetFromJsonAsync<JsonElement>("/api/procurement/workspace");
        var visibleProjects = workspace.GetProperty("projects").EnumerateArray().ToArray();
        Assert.Contains(visibleProjects, row => Id(row) == beforeFix.Id && row.GetProperty("createdByMe").GetBoolean());
        var visible = Assert.Single(visibleProjects, row => Id(row) == newProject);
        Assert.True(visible.GetProperty("createdByMe").GetBoolean());
        Assert.Empty(visible.GetProperty("grants").EnumerateArray());
        var list = await client.GetFromJsonAsync<JsonElement>("/api/procurement/projects");
        Assert.Contains(list.GetProperty("items").EnumerateArray(), row => Id(row) == newProject);
        var detailPath = $"/api/procurement/projects/{newProject}";
        var detail = await client.GetFromJsonAsync<JsonElement>(detailPath);
        Assert.Equal("bao-tri", detail.GetProperty("projectType").GetString());
        Assert.Equal("0000000001-002", detail.GetProperty("taxCode").GetString());
        Assert.Equal("Synthetic address", detail.GetProperty("address").GetString());
        Assert.False(detail.GetProperty("hasNorm").GetBoolean());
        Assert.Equal(JsonValueKind.Null, detail.GetProperty("contractAfterVat").ValueKind);
        using var outsideDetail = await reviewer.GetAsync(detailPath);
        Assert.Equal(HttpStatusCode.NotFound, outsideDetail.StatusCode);
        await Execute(client, HttpMethod.Put, $"/projects/{newProject}/configuration",
            new { expectedVersion = 0, projectInput.name, projectInput.hasNorm }, expected: HttpStatusCode.NotFound);
        creation.RevokedAt = DateTimeOffset.UtcNow;
        await scenario.Db.SaveChangesAsync();
        using var revokedDetail = await client.GetAsync(detailPath);
        Assert.Equal(HttpStatusCode.NotFound, revokedDetail.StatusCode);
        workspace = await client.GetFromJsonAsync<JsonElement>("/api/procurement/workspace");
        Assert.DoesNotContain(workspace.GetProperty("projects").EnumerateArray(), row => Id(row) == newProject || Id(row) == beforeFix.Id);

        var unit = Id(await Execute(client, HttpMethod.Post, $"/projects/{project.Id}/material-units", new { code = "EA", name = "Cái" }));
        var request = await Execute(client, HttpMethod.Post, $"/projects/{project.Id}/code-requests",
            new { code = "PROC-001", description = "Mã tổng hợp", unitId = unit, signers = new[] { signer.Id } });
        var round = Id(request);
        var revision = Related(request);
        var step = (await Steps(scenario, round))[0].Id;
        var asset = await scenario.File(signer.Id, "procurement-signature");
        var result = await Execute(reviewer, HttpMethod.Post, $"/projects/{project.Id}/code-requests/{revision}/rounds/{round}/steps/{step}/decision",
            new { expectedVersion = 0, approve = true, signatureId = asset.Id });
        Assert.Equal("approved", result.GetProperty("state").GetString());
        Assert.True(await scenario.Db.Set<ProjectMaterial>().AnyAsync(row => row.ProjectId == project.Id && row.MaterialId == Related(result)));
    }

    [Fact]
    public async Task Norm_supplement_and_price_rounds_do_not_block_proposals_against_approved_quantities()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var project = scenario.Project;
        var writer = await scenario.AddUser();
        var a = await scenario.AddUser();
        var b = await scenario.AddUser();
        var d = await scenario.AddUser();
        await scenario.Grant(writer, project, ProcurementAction.ProjectConfigure, ProcurementAction.CatalogMaintain,
            ProcurementAction.NormWrite, ProcurementAction.NormPrice, ProcurementAction.NormRead, ProcurementAction.ProposalWrite);
        await scenario.Grant(a, project, ProcurementAction.NormApprove, ProcurementAction.ProposalSignController);
        await scenario.Grant(b, project, ProcurementAction.NormApprove, ProcurementAction.ProposalSignSiteLead);
        await scenario.Grant(d, project, ProcurementAction.NormApprove, ProcurementAction.ProposalSignDirector);
        using var applicant = await Session(scenario, writer);
        using var reviewerA = await Session(scenario, a);
        using var reviewerB = await Session(scenario, b);
        using var reviewerD = await Session(scenario, d);
        var writerAsset = await scenario.File(writer.Id, "procurement-signature");
        var assetA = await scenario.File(a.Id, "procurement-signature");
        var assetB = await scenario.File(b.Id, "procurement-signature");
        var assetD = await scenario.File(d.Id, "procurement-signature");
        var signers = new[] { a.Id, b.Id, d.Id };
        await Execute(applicant, HttpMethod.Put, $"/projects/{project.Id}/configuration", new { expectedVersion = 0, project.Name, hasNorm = true });
        var unit = Id(await Execute(applicant, HttpMethod.Post, $"/projects/{project.Id}/material-units", new { code = "EA", name = "Cái" }));
        var material = Id(await Execute(applicant, HttpMethod.Post, $"/projects/{project.Id}/materials", new { code = "M01", name = "Cấu kiện", unitId = unit }));
        var norm = Id(await Execute(applicant, HttpMethod.Post, $"/projects/{project.Id}/norms", new { lines = new[] { new { materialId = material, quantity = 5m } } }));
        var round = Id(await Execute(applicant, HttpMethod.Post, $"/projects/{project.Id}/norms/{norm}/submit", new { signers = new[] { a.Id } }));
        var step = (await Steps(scenario, round))[0].Id;
        await Execute(reviewerA, HttpMethod.Post, $"/projects/{project.Id}/norms/{norm}/rounds/{round}/steps/{step}/decision",
            new { expectedVersion = 0, approve = true, signatureId = assetA.Id });
        var supplement = await Execute(applicant, HttpMethod.Post, $"/projects/{project.Id}/norms/supplements",
            new { previousRevisionId = norm, pricerId = writer.Id, signers, lines = new[] { new { materialId = material, quantity = 4m } } });
        round = Id(supplement);
        norm = Related(supplement);
        var steps = await Steps(scenario, round);
        var reviewers = new[] { reviewerA, reviewerB, reviewerD };
        var assets = new[] { assetA.Id, assetB.Id, assetD.Id };
        for (var i = 0; i < reviewers.Length; i++)
        {
            await Execute(reviewers[i], HttpMethod.Post, $"/projects/{project.Id}/norms/supplements/{norm}/rounds/{round}/steps/{steps[i].Id}/decision",
                new { expectedVersion = i, approve = true, signatureId = assets[i] });
        }
        var added = await scenario.Db.Set<NormLine>().Where(row => row.RevisionId == norm && row.PricingActorId.HasValue)
            .Select(row => row.Id).SingleAsync();
        var pricing = await Execute(applicant, HttpMethod.Post, $"/projects/{project.Id}/norms/pricing",
            new { previousRevisionId = norm, signers, values = new[] { new { lineId = added, unitPrice = 300m } } });

        // The supplement added a second line of the same material, so the proposal names the lines it is charged to.
        var keys = await scenario.Db.Set<NormLine>().Where(row => row.RevisionId == norm).OrderBy(row => row.Position).Select(row => row.LineKey).ToArrayAsync();
        var draft = await Execute(applicant, HttpMethod.Post, $"/projects/{project.Id}/proposals",
            new { engineerName = "Kỹ sư tổng hợp", engineerPhone = "0987654321", deliveryAddress = "Công trình tổng hợp",
                lines = new[] { new { materialId = material, quantity = 8m, allocations = keys.Select((key, index) => new { lineKey = key, quantity = index == 0 ? 5m : 3m }) } } });
        var submitted = await Execute(applicant, HttpMethod.Post, $"/proposals/{Id(draft)}/submit",
            new { expectedVersion = 0, revisionId = Related(draft), signers, signatureId = writerAsset.Id, confirmOverNorm = false });
        var submittedRevision = Related(submitted);
        Assert.Equal(9m, await scenario.Db.Set<ProposalLine>().Where(row => row.RevisionId == submittedRevision)
            .Select(row => row.NormQuantity).SingleAsync());
        var rejectedRevision = Related(pricing);
        var rejectedRound = Id(pricing);
        var rejectedStep = (await Steps(scenario, rejectedRound))[0].Id;
        var pricingPath = $"/projects/{project.Id}/norms/pricing";
        var rejection = await Execute(reviewerA, HttpMethod.Post, $"{pricingPath}/{rejectedRevision}/rounds/{rejectedRound}/steps/{rejectedStep}/decision",
            new { expectedVersion = 0, approve = false, reason = "Review price" });
        Assert.Equal("rejected", rejection.GetProperty("state").GetString());
        var rejectedLine = await scenario.Db.Set<NormLine>().Where(row => row.RevisionId == rejectedRevision && row.PricingActorId == writer.Id)
            .Select(row => row.Id).SingleAsync();
        var resubmitted = await Execute(applicant, HttpMethod.Post, pricingPath,
            new { previousRevisionId = rejectedRevision, signers, values = new[] { new { lineId = rejectedLine, unitPrice = 320m } } });
        round = Id(resubmitted);
        var approvedRevision = Related(resubmitted);
        steps = await Steps(scenario, round);
        for (var i = 0; i < reviewers.Length; i++)
        {
            var signed = await Execute(reviewers[i], HttpMethod.Post, $"{pricingPath}/{approvedRevision}/rounds/{round}/steps/{steps[i].Id}/decision",
                new { expectedVersion = i, approve = true, signatureId = assets[i] });
            Assert.Equal(i == 2 ? "approved" : "pending", signed.GetProperty("state").GetString());
        }
        Assert.Equal(300m, await scenario.Db.Set<NormLine>().Where(row => row.RevisionId == rejectedRevision && row.PricingActorId == writer.Id)
            .Select(row => row.ReferencePrice).SingleAsync());
        Assert.Equal(320m, await scenario.Db.Set<NormLine>().Where(row => row.RevisionId == approvedRevision && row.PricingActorId == writer.Id)
            .Select(row => row.ReferencePrice).SingleAsync());
    }

    [Fact]
    public async Task Existing_p03_schema_upgrades_and_keeps_enrollment_and_project()
    {
        var target = await fixture.CreateDatabase();
        await using var before = target.Context();
        await before.GetService<IMigrator>().MigrateAsync("20261224041930_ProcurementAccessFoundation");
        var project = new Project { Id = Guid.NewGuid(), CompanyId = Guid.NewGuid(), Code = "P03-EXISTING", Name = "Synthetic P03" };
        var enrollment = new ProcurementEnrollment { UserId = Guid.NewGuid(), GrantedBy = Guid.NewGuid(), GrantedAt = DateTimeOffset.UtcNow };
        await ProcurementTestDatabase.SeedOriginalProject(before, project);
        before.Add(enrollment);
        await before.SaveChangesAsync();
        Assert.Equal(2, (await before.Database.GetAppliedMigrationsAsync()).Count());
        Assert.Equal(0, await target.Migrate());
        Assert.Equal(0, await target.Migrate());

        await using var after = target.Context();
        Assert.Equal(after.Database.GetMigrations(), await after.Database.GetAppliedMigrationsAsync());
        Assert.Equal(project.Name, await after.Set<Project>().Where(row => row.Id == project.Id).Select(row => row.Name).SingleAsync());
        Assert.Equal(enrollment.UserId, await after.Set<ProcurementEnrollment>().Select(row => row.UserId).SingleAsync());
        Assert.Empty(await after.Set<CommandReceipt>().ToArrayAsync());
    }

    [Fact]
    public async Task Pricing_first_norm_requires_assigned_pricer_and_preserves_rejected_round_on_resubmission()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var project = scenario.Project;
        var author = await scenario.AddUser();
        var pricer = await scenario.AddUser();
        var approver = await scenario.AddUser();
        await scenario.Grant(author, project, ProcurementAction.ProjectConfigure, ProcurementAction.NormWrite, ProcurementAction.NormPrice);
        await scenario.Grant(pricer, project, ProcurementAction.NormPrice, ProcurementAction.NormRead, ProcurementAction.PriceRead, ProcurementAction.ReportExport);
        await scenario.Grant(approver, project, ProcurementAction.NormApprove);
        using var writer = await Session(scenario, author);
        using var pricing = await Session(scenario, pricer);
        using var reviewer = await Session(scenario, approver);
        var asset = await scenario.File(approver.Id, "procurement-signature");
        var unit = new MaterialUnit { Id = Guid.NewGuid(), Code = "EA", Name = "Cái" };
        var material = new Material { Id = Guid.NewGuid(), UnitId = unit.Id, Code = "PRICE-FIRST", Name = "Synthetic material" };
        scenario.Db.AddRange(unit, material, new ProjectMaterial { ProjectId = project.Id, MaterialId = material.Id });
        await scenario.Db.SaveChangesAsync();
        await Execute(writer, HttpMethod.Put, $"/projects/{project.Id}/configuration", new { expectedVersion = 0, project.Name, hasNorm = true });
        var path = $"/projects/{project.Id}/norms/pricing-first";
        var draft = Id(await Execute(writer, HttpMethod.Post, path, new { pricerId = pricer.Id, lines = new[] { new { materialId = material.Id, quantity = 3m } } }));
        await Execute(writer, HttpMethod.Post, $"/projects/{project.Id}/norms",
            new { previousRevisionId = draft, lines = new[] { new { materialId = material.Id, quantity = 4m } } }, expected: HttpStatusCode.Conflict);
        var line = await scenario.Db.Set<NormLine>().Where(row => row.RevisionId == draft).Select(row => row.Id).SingleAsync();
        var pricingPath = "/api/procurement" + path + "/lines";
        var assignedDraft = await pricing.GetFromJsonAsync<JsonElement>(pricingPath);
        Assert.Equal(draft, assignedDraft.GetProperty("revisionId").GetGuid());
        Assert.Equal(line, Assert.Single(assignedDraft.GetProperty("lines").EnumerateArray()).GetProperty("id").GetGuid());
        var writerDraft = await writer.GetFromJsonAsync<JsonElement>(pricingPath);
        Assert.Empty(writerDraft.GetProperty("lines").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await reviewer.GetAsync(pricingPath)).StatusCode);
        var awaitingPricing = await pricing.GetFromJsonAsync<JsonElement>($"/api/procurement/norm-register?projectId={project.Id}&state=pricing");
        Assert.Equal(draft, Assert.Single(awaitingPricing.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        var data = new { previousRevisionId = draft, values = new[] { new { lineId = line, unitPrice = 1000m } }, signers = new[] { approver.Id } };
        await Execute(writer, HttpMethod.Post, path + "/submit", data, expected: HttpStatusCode.Forbidden);
        var pending = await Execute(pricing, HttpMethod.Post, path + "/submit", data);
        var round = Id(pending);
        var revision = Related(pending);
        var step = Assert.Single(await Steps(scenario, round)).Id;
        var rejected = await Execute(reviewer, HttpMethod.Post, $"{path}/{revision}/rounds/{round}/steps/{step}/decision",
            new { expectedVersion = 0, approve = false, reason = "Review valuation" });
        Assert.Equal("rejected", rejected.GetProperty("state").GetString());

        var rejectedDraft = await pricing.GetFromJsonAsync<JsonElement>(pricingPath);
        Assert.Equal(revision, rejectedDraft.GetProperty("revisionId").GetGuid());
        Assert.Equal(line, Assert.Single(rejectedDraft.GetProperty("lines").EnumerateArray()).GetProperty("id").GetGuid());
        var next = await Execute(pricing, HttpMethod.Post, path + "/submit",
            new { previousRevisionId = revision, data.signers, values = new[] { new { lineId = line, unitPrice = 999.5m } } });
        var nextRound = Id(next);
        var nextRevision = Related(next);
        var nextStep = Assert.Single(await Steps(scenario, nextRound)).Id;
        var approved = await Execute(reviewer, HttpMethod.Post, $"{path}/{nextRevision}/rounds/{nextRound}/steps/{nextStep}/decision",
            new { expectedVersion = 0, approve = true, signatureId = asset.Id });
        Assert.Equal("approved", approved.GetProperty("state").GetString());
        Assert.Equal(1000m, await scenario.Db.Set<NormLine>().Where(row => row.RevisionId == revision).Select(row => row.ReferencePrice).SingleAsync());
        Assert.Equal(999.5m, await scenario.Db.Set<NormLine>().Where(row => row.RevisionId == nextRevision).Select(row => row.ReferencePrice).SingleAsync());
        var exported = Assert.Single(ProcurementWorkbook.Read(await pricing.GetByteArrayAsync($"/api/procurement/projects/{project.Id}/norms/{nextRevision}/export")));
        Assert.Equal(999.5m, decimal.Parse(exported.At(4, "E")!.Value, CultureInfo.InvariantCulture));
        Assert.Equal(2, await scenario.Db.Set<ApprovalDecision>().CountAsync());
    }

    [Fact]
    public async Task Revocation_winning_the_grant_lock_prevents_command_and_existing_receipt_replay()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var project = scenario.Project;
        var actor = await scenario.AddUser();
        await scenario.Grant(actor, project, ProcurementAction.ProjectConfigure);
        using var client = await Session(scenario, actor);
        var path = $"/projects/{project.Id}/warehouses";
        var original = new { code = "WH1", name = "Warehouse 1" };
        var originalKey = Guid.NewGuid();
        await Execute(client, HttpMethod.Post, path, original, originalKey);

        await using var revoke = await scenario.Db.Database.BeginTransactionAsync();
        await scenario.Db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE procurement.project_action_grants SET "RevokedAt" = now(), "RevokedBy" = {scenario.OperatorId}
            WHERE "UserId" = {actor.Id} AND "ProjectId" = {project.Id} AND "Action" = 'ProjectConfigure'
            """);
        var pending = Send(client, HttpMethod.Post, path, new { code = "WH2", name = "Warehouse 2" }, Guid.NewGuid());
        await using var monitor = new Npgsql.NpgsqlConnection(scenario.Db.Database.GetConnectionString());
        await monitor.OpenAsync();
        await using var waiting = new Npgsql.NpgsqlCommand("""
            SELECT EXISTS(SELECT 1 FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'
            AND query LIKE '%project_action_grants%' AND pid <> pg_backend_pid())
            """, monitor);
        var reached = false;
        for (var i = 0; i < 80 && !pending.IsCompleted; i++)
        {
            if (await waiting.ExecuteScalarAsync() is true) { reached = true; break; }
            await Task.Delay(50);
        }
        await revoke.CommitAsync();
        using var denied = await pending;
        Assert.True(reached);
        Assert.Contains(denied.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.Conflict });
        await Execute(client, HttpMethod.Post, path, original, originalKey, HttpStatusCode.NotFound);
        Assert.Equal(1, await scenario.Db.Set<Warehouse>().CountAsync(row => row.ProjectId == project.Id));
    }

    [Fact]
    public async Task Quotation_workbook_validates_every_sheet_and_preserves_draft_provenance_and_export_scope()
    {
        await using var scenario = await ProcurementAccessTests.Scenario.Create(fixture);
        var project = scenario.Project;
        var writer = await scenario.AddUser();
        var reviewer = await scenario.AddUser();
        await scenario.Grant(writer, project, ProcurementAction.SupplierWrite, ProcurementAction.ProposalRead, ProcurementAction.EvaluationWrite,
            ProcurementAction.EvaluationRead, ProcurementAction.PriceRead);
        await scenario.Grant(reviewer, project, ProcurementAction.ProposalRead, ProcurementAction.EvaluationWrite, ProcurementAction.EvaluationApprove);
        using var client = await Session(scenario, writer);
        using var other = await Session(scenario, reviewer);
        var signature = await scenario.File(reviewer.Id, "procurement-signature");
        var unit = new MaterialUnit { Id = Guid.NewGuid(), Code = "EA", Name = "Cái" };
        var material = new Material { Id = Guid.NewGuid(), Code = "P-01", Name = "Vật tư test", UnitId = unit.Id };
        scenario.Db.AddRange(unit, material, new ProjectMaterial { ProjectId = project.Id, MaterialId = material.Id });
        await scenario.Db.SaveChangesAsync();
        var proposal = await ApprovedProposal(scenario, project, material, writer, reviewer);
        scenario.Db.Add(new ProposalLine { Id = Guid.NewGuid(), RevisionId = proposal.RevisionId, MaterialId = material.Id,
            Position = 1, RequestedQuantity = 3, Description = material.Name, UnitSnapshot = "EA" });
        await scenario.Db.SaveChangesAsync();
        var supplier = Id(await Execute(client, HttpMethod.Post, $"/projects/{project.Id}/suppliers",
            new { name = "NCC test", bankAccount = "fixture-account", bank = "fixture-bank" }));
        var path = $"/api/procurement/proposals/{proposal.ProposalId}/revisions/{proposal.RevisionId}/workbooks/quotation";
        static ProcurementWorkbook.ExportSheet Sheet(string name, string code) => new(name,
            [["Mã hàng", "Nội dung", "Đơn vị", null, "NCC test"], [null, null, null, "Lần này", "Đơn giá"],
                [code, "Vật tư test", "EA", 2, 123m], ["P-01", "Vật tư test", "EA", 3, 125m],
                [null, "Phí vận chuyển", "Lần", 2, 20m], ["Tổng cộng"], ["Thời gian giao hàng", null, null, null, "5 ngày"],
                ["Thanh toán", null, null, null, "30 ngày"], ["Thời gian bảo hành", null, null, null, "12 tháng"]]);
        var valid = ProcurementWorkbook.Write([Sheet("Giá A", "P-01"), Sheet("Giá B", "P-01")]);
        async Task<HttpResponseMessage> Upload(HttpClient account, string action, byte[] bytes, Guid? intent = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path + "/" + action + "?fileName=gia.xlsx")
                { Content = new ByteArrayContent(bytes) };
            request.Content.Headers.ContentType = new(ProcurementWorkbook.ContentType);
            if (intent.HasValue) request.Headers.Add("Idempotency-Key", intent.Value.ToString("D"));
            return await account.SendAsync(request);
        }
        using var denied = await Upload(other, "preview", valid);
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        using var preview = await Upload(client, "preview", valid);
        preview.EnsureSuccessStatusCode();
        var sheets = (await preview.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sheets");
        Assert.Equal(2, sheets.GetArrayLength());
        Assert.Equal(123m, sheets[0].GetProperty("items")[0].GetProperty("prices")[0].GetDecimal());
        Assert.Equal(0, sheets[0].GetProperty("selected").GetInt32());
        var invalid = ProcurementWorkbook.Write([Sheet("Giá A", "P-01"), Sheet("Giá B", "UNKNOWN")]);
        using var rejected = await Upload(client, "import", invalid, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Empty(await scenario.Db.Set<Evaluation>().ToArrayAsync());
        var intent = Guid.NewGuid();
        using var imported = await Upload(client, "import", valid, intent);
        imported.EnsureSuccessStatusCode();
        var revision = Related(await imported.Content.ReadFromJsonAsync<JsonElement>());
        using var replay = await Upload(client, "import", valid, intent);
        replay.EnsureSuccessStatusCode();
        using var duplicate = await Upload(client, "import", valid, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(2, await scenario.Db.Set<Evaluation>().CountAsync());
        Assert.Equal(2, await scenario.Db.Set<SourceLink>().CountAsync());
        Assert.Empty(await scenario.Db.Set<ApprovalRound>().Where(row => row.Workflow == "evaluation").ToArrayAsync());
        var export = $"/api/procurement/evaluation-revisions/{revision}/comparison/export";
        using var hidden = await client.GetAsync(export);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        await scenario.Grant(writer, project, ProcurementAction.ReportExport);
        var result = ProcurementWorkbook.Read(await client.GetByteArrayAsync(export));
        Assert.Equal(["So sánh giá", "Nhà cung cấp", "Chi tiết vật tư", "Chi phí đi kèm"], result.Select(sheet => sheet.Name));
        // The first sheet has every supplier and total beside each other and prints on one page.
        Assert.Equal(123m, decimal.Parse(result[0].At(5, "G")!.Value, CultureInfo.InvariantCulture));
        Assert.Equal(714m, decimal.Parse(result[0].Rows.Single(row => row.Value.GetValueOrDefault("A")?.Value == "TỔNG SAU THUẾ").Value["G"].Value, CultureInfo.InvariantCulture));
        using (var archive = new System.IO.Compression.ZipArchive(new MemoryStream(await client.GetByteArrayAsync(export))))
        using (var page = new StreamReader(archive.GetEntry("xl/worksheets/sheet1.xml")!.Open()))
        {
            var sheet = await page.ReadToEndAsync();
            Assert.Contains("fitToPage=\"1\"", sheet);
            Assert.Contains("orientation=\"landscape\" fitToWidth=\"1\" fitToHeight=\"1\"", sheet);
        }
        Assert.Equal(123m, decimal.Parse(result[2].At(2, "E")!.Value, CultureInfo.InvariantCulture));
        Assert.Equal(125m, decimal.Parse(result[2].At(3, "E")!.Value, CultureInfo.InvariantCulture));
        Assert.Equal(20m, decimal.Parse(result[3].At(2, "E")!.Value, CultureInfo.InvariantCulture));
        var values = await scenario.Db.Set<SupplierQuote>().SingleAsync(row => row.EvaluationRevisionId == revision);
        Assert.Equal(661m, values.Subtotal);
        Assert.Equal(714m, values.Total);
        Assert.Equal("5 ngày | 30 ngày | 12 tháng", values.TermsSnapshot);

        var pending = new List<(string Path, Guid Revision, Guid Round, Guid Step)>();
        foreach (var draft in await scenario.Db.Set<EvaluationRevision>().ToArrayAsync())
        {
            var evaluation = $"/proposals/{proposal.ProposalId}/evaluations/{draft.EvaluationId}";
            var revised = await Execute(client, HttpMethod.Put, evaluation, new
            {
                previousRevisionId = draft.Id, expectedVersion = 0,
                quote = new
                {
                    proposalRevisionId = proposal.RevisionId,
                    options = new[] { new { supplierId = supplier, deliveryTerms = "Giao hàng", paymentTerms = "Thanh toán",
                        warrantyTerms = "Bảo hành", lines = new[] { new { proposalLineId = proposal.LineId, quantity = 2, unitPrice = 123m } } } }
                }
            });
            var updated = Related(revised);
            var round = Id(await Execute(client, HttpMethod.Post, evaluation + "/submit",
                new { revisionId = updated, expectedVersion = 1, signers = new[] { reviewer.Id } }));
            pending.Add((evaluation, updated, round, Assert.Single(await Steps(scenario, round)).Id));
        }
        async Task<JsonElement> Decide((string Path, Guid Revision, Guid Round, Guid Step) item, HttpStatusCode expected) =>
            await Execute(other, HttpMethod.Post, $"{item.Path}/rounds/{item.Round}/steps/{item.Step}/decision",
                new { revisionId = item.Revision, decision = new { approve = true, expectedVersion = 0, signatureId = signature.Id } },
                expected: expected);
        await Decide(pending[0], HttpStatusCode.OK);
        var overlap = await Decide(pending[1], HttpStatusCode.Conflict);
        Assert.Equal("approved_quote_overlap", overlap.GetProperty("code").GetString());
        using var deniedTemplate = await other.GetAsync(path + "/template");
        Assert.Equal(HttpStatusCode.NotFound, deniedTemplate.StatusCode);
        var template = await client.GetByteArrayAsync(path + "/template");
        var filled = ProcurementWorkbookTests.FillTemplate(template, (1, [null, null, null, null, null, null, "NCC test"]),
            (3, [1, "P-01", "Vật tư test", "EA", 2m, 8m, 123m]), (4, [2, "P-01", "Vật tư test", "EA", 3m, 8m, 125m]));
        using var templatePreview = await Upload(client, "preview", filled);
        templatePreview.EnsureSuccessStatusCode();
        var templateSheet = Assert.Single((await templatePreview.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sheets").EnumerateArray());
        Assert.Empty(templateSheet.GetProperty("errors").EnumerateArray());
        using var templateImport = await Upload(client, "import", filled, Guid.NewGuid());
        templateImport.EnsureSuccessStatusCode();
    }

    private static async Task<(Guid ProposalId, Guid RevisionId, Guid LineId)> ApprovedProposal(
        ProcurementAccessTests.Scenario scenario, Project project, Material material, CoreUser buyer, CoreUser signer, DateOnly? requiredOn = null,
        DateTimeOffset? approvedAt = null)
    {
        var approvedTime = approvedAt ?? DateTimeOffset.UtcNow;
        var proposal = new Proposal { Id = Guid.NewGuid(), ProjectId = project.Id };
        var revision = new ProposalRevision { Id = Guid.NewGuid(), ProposalId = proposal.Id, Revision = 1, RecordedBy = buyer.Id };
        var line = new ProposalLine { Id = Guid.NewGuid(), RevisionId = revision.Id, MaterialId = material.Id, Description = material.Name,
            UnitSnapshot = "EA", RequestedQuantity = 2, RequiredOn = requiredOn };
        var round = new ApprovalRound { Id = Guid.NewGuid(), ProposalRevisionId = revision.Id, Workflow = "proposal",
            SubmittedBy = buyer.Id, SubmittedAt = approvedTime, ClosedAt = approvedTime };
        scenario.Db.AddRange(proposal, revision, line, round);
        var labels = new[] { "Kiểm soát viên", "Chỉ huy trưởng", "Giám đốc" };
        var actors = new[] { signer.Id, Guid.NewGuid(), Guid.NewGuid() };
        for (var i = 0; i < labels.Length; i++)
        {
            var step = new ApprovalStep { Id = Guid.NewGuid(), RoundId = round.Id, AssigneeId = actors[i], Position = i, RoleSnapshot = labels[i] };
            scenario.Db.AddRange(step, new ApprovalDecision
            { StepId = step.Id, ActorId = actors[i], Outcome = "approved", RecordedAt = approvedTime });
        }
        await scenario.Db.SaveChangesAsync();
        return (proposal.Id, revision.Id, line.Id);
    }

    private static async Task<Guid> Quote(HttpClient buyer, HttpClient approver, ProcurementAccessTests.Scenario scenario,
        (Guid ProposalId, Guid RevisionId, Guid LineId) proposal, Guid supplier, Guid signature)
    {
        var created = await Execute(buyer, HttpMethod.Post, $"/proposals/{proposal.ProposalId}/evaluations", new
        {
            proposalRevisionId = proposal.RevisionId,
            options = new[] { new { supplierId = supplier, shipping = 101, shippingVat = 10, deliveryTerms = "Synthetic delivery",
                paymentTerms = "Synthetic payment", warrantyTerms = "Synthetic warranty",
                lines = new[] { new { proposalLineId = proposal.LineId, quantity = 2, unitPrice = 1003, vat = 8 } } } }
        });
        var evaluation = Id(created);
        var revisionId = Related(created);
        var approverId = await scenario.Core.Files.Where(row => row.Id == signature).Select(row => row.OwnerId).SingleAsync();
        var submitted = await Execute(buyer, HttpMethod.Post, $"/proposals/{proposal.ProposalId}/evaluations/{evaluation}/submit",
            new { revisionId, expectedVersion = 0, signers = new[] { approverId } });
        var round = Id(submitted);
        var assigned = await approver.GetFromJsonAsync<JsonElement>($"/api/procurement/approvals/{round}/my-step");
        var step = assigned.GetProperty("stepId").GetGuid();
        await Execute(approver, HttpMethod.Post, $"/proposals/{proposal.ProposalId}/evaluations/{evaluation}/rounds/{round}/steps/{step}/decision",
            new { revisionId, decision = new { expectedVersion = 0, approve = true, signatureId = signature } });
        Assert.Equal(2006m, await scenario.Db.Set<ApprovalRound>().Where(row => row.Id == round).Select(row => row.ApprovedBasisSnapshot).SingleAsync());
        return revisionId;
    }

    private static async Task<HttpClient> Session(ProcurementAccessTests.Scenario scenario, CoreUser user)
    {
        var client = await scenario.Login(user);
        await CoreFixture.Csrf(client);
        return client;
    }

    private static Task<ApprovalStep[]> Steps(ProcurementAccessTests.Scenario scenario, Guid round) =>
        scenario.Db.Set<ApprovalStep>().Where(row => row.RoundId == round).OrderBy(row => row.Position).ToArrayAsync();

    private static Task<JsonElement> Decide(HttpClient client, Guid proposal, Guid revisionId, Guid round, Guid step, long expectedVersion, Guid signatureId,
        bool approve = true, Guid? intent = null, HttpStatusCode status = HttpStatusCode.OK) =>
        Execute(client, HttpMethod.Post, $"/proposals/{proposal}/rounds/{round}/steps/{step}/decision",
            new { revisionId, decision = new { expectedVersion, signatureId, approve, reason = approve ? null : "Synthetic rejection" } }, intent, status);

    private static async Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string path, object body, Guid intent)
    {
        using var request = new HttpRequestMessage(method, "/api/procurement" + path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", intent.ToString());
        return await client.SendAsync(request);
    }

    private static async Task<JsonElement> Execute(HttpClient client, HttpMethod method, string path, object input, Guid? intent = null,
        HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var response = await Send(client, method, path, input, intent ?? Guid.NewGuid());
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var code = body.TryGetProperty("code", out var value) ? value.GetString() : null;
        Assert.True(response.StatusCode == expected, $"{method} {path}: expected {(int)expected}, received {(int)response.StatusCode}, code {code}");
        return body;
    }

    private static Guid Id(JsonElement body) => body.GetProperty("id").GetGuid();
    private static Guid Related(JsonElement body) => body.GetProperty("relatedId").GetGuid();
}
