using Intech.BuildingBlocks;
using Intech.Procurement.Domain;
using static Intech.Procurement.Domain.ProcurementAction;

namespace Intech.DataMigration;

internal sealed partial class ProcurementDemoSetup
{
    private static readonly TimeSpan LocalOffset = TimeSpan.FromHours(7);
    private static readonly string[] ProposalRoles = ["Kiểm soát viên", "Chỉ huy trưởng", "Giám đốc"];
    private static readonly string[] NormRoles = ["Kiểm soát viên", "Trưởng phòng Dự án", "Giám đốc"];
    private static readonly ProcurementAction[] ProposalSigning = [ProposalSignController, ProposalSignSiteLead, ProposalSignDirector];

    private void BuildOperationalScenarios(Project[] projects, DemoMaterial[] materials, Supplier[] suppliers, Guid director)
    {
        for (var index = 0; index < projects.Length; index++)
        {
            var project = projects[index];
            var team = new Team(Person("project"), Person("controller"), index % 3 == 1 ? Person("site-insti") : Person("site"),
                Person(index % 3 == 0 ? "buyer-isv" : index % 3 == 1 ? "buyer-insti" : "buyer-lab"), Person("manager"),
                director, Person("warehouse"), Person("finance"));
            var key = "scenario/" + index;
            var catalog = materials.Skip(index * 20).Take(20).ToArray();
            var availableSuppliers = suppliers.Where((_, position) => position % 3 == index % 3).ToArray();
            db.AddRange(availableSuppliers.Select(row => new ProjectSupplier { ProjectId = project.Id, SupplierId = row.Id }));
            db.AddRange(catalog.Select((row, position) => new ProjectMaterial
            {
                ProjectId = project.Id, MaterialId = row.Material.Id, IsAvailableFromStock = position < 4,
                LowStockThreshold = position < 4 ? 10 : null
            }));
            var signatures = new[] { team.Author, team.Controller, team.Site, team.Buyer, team.Manager, team.Director }
                .ToDictionary(user => user, user => assets.Add(core, db, project, Id(key + "/signature/" + user.ToString("N")),
                    user, user, "signature", Local(today.AddDays(-115), 10)));
            SeedNorm(project, key, catalog, team, signatures);
            SeedStock(project, key, catalog, team);
            SeedCodeRequest(project, key, catalog, team, signatures, index);
            for (var wave = 0; wave < 7; wave++)
                SeedProposal(project, key + "/proposal/" + wave, catalog, availableSuppliers, team, signatures, index, wave);
        }
    }

    private void SeedNorm(Project project, string key, DemoMaterial[] materials, Team team, Dictionary<Guid, Guid> signatures)
    {
        var baselineAt = Local(today.AddDays(-105), 8);
        var originalId = Id(key + "/norm/1");
        var pricesId = Id(key + "/norm/2");
        var supplementId = Id(key + "/norm/3");
        db.AddRange(new NormRevision { Id = originalId, ProjectId = project.Id, Revision = 1, RecordedBy = team.Author, RecordedAt = baselineAt },
            new NormRevision { Id = pricesId, ProjectId = project.Id, Revision = 2, PreviousRevisionId = originalId,
                RecordedBy = team.Manager, RecordedAt = baselineAt.AddDays(2) },
            new NormRevision { Id = supplementId, ProjectId = project.Id, Revision = 3, PreviousRevisionId = pricesId,
                RecordedBy = team.Author, RecordedAt = now.AddHours(-18) });
        var signers = new[] { team.Controller, team.Site, team.Director };
        AddRound(project, "norm", originalId, team.Author, baselineAt, signers, 3, NormApprove, NormWrite, signatures);
        AddRound(project, "norm.price", pricesId, team.Manager, baselineAt.AddDays(2), signers, 3, NormApprove, NormPrice,
            signatures, roles: NormRoles);
        AddRound(project, "norm.supplement", supplementId, team.Author, now.AddHours(-18), signers, 1, NormApprove, NormWrite,
            signatures, roles: NormRoles);
        for (var position = 0; position < 10; position++)
        {
            var material = materials[position];
            AddLine(originalId, material, position, false, null);
            AddLine(pricesId, material, position, true, position == 0 ? team.Manager : null);
            AddLine(supplementId, material, position, true, position == 0 ? team.Manager : null);
        }
        AddLine(supplementId, materials[10], 10, false, team.Manager);

        void AddLine(Guid revision, DemoMaterial material, int position, bool priced, Guid? pricer) =>
            db.Add(new NormLine { Id = Id(revision.ToString("N") + "/line/" + position), RevisionId = revision,
                LineKey = Id(originalId.ToString("N") + "/key/" + position), MaterialId = material.Material.Id, MaterialCode = material.Material.Code, UnitSnapshot = material.Unit.Code,
                Position = position, Quantity = position < 10 ? NormQuantity(position) : 15m,
                ReferencePrice = priced ? material.Price : null, PricingActorId = pricer });
    }

    private void SeedStock(Project project, string key, DemoMaterial[] materials, Team team)
    {
        var warehouse = new Warehouse { Id = Id(key + "/warehouse"), ProjectId = project.Id, Code = "KHO-DEMO", Name = "Kho công trình · Demo" };
        db.Add(warehouse);
        for (var index = 0; index < 4; index++)
        {
            var onHand = 30 + index * 10;
            var used = index % 2 == 0 ? onHand - 4 : 8;
            var counted = onHand - used - index % 2;
            AddMovement("in", onHand, today.AddDays(-12), null);
            AddMovement("use", -used, today.AddDays(-6), null);
            if (index < 2) AddMovement("count", counted - (onHand - used), today.AddDays(-2), counted);

            void AddMovement(string kind, decimal quantity, DateOnly day, decimal? physical) =>
                db.Add(new StockMovement { Id = Id(key + "/stock/" + index + "/" + kind), ProjectId = project.Id, WarehouseId = warehouse.Id,
                    MaterialId = materials[index].Material.Id, UnitSnapshot = materials[index].Unit.Code, Kind = kind,
                    Quantity = quantity, StocktakeQuantity = physical, BusinessDate = day, RecordedAt = Local(day, 9), RecordedBy = team.Warehouse });
        }
    }

    private void SeedCodeRequest(Project project, string key, DemoMaterial[] materials, Team team, Dictionary<Guid, Guid> signatures, int index)
    {
        var submitted = now.AddHours(-19);
        var scenario = key + "/catalog-request";
        var revision = new CodeRequestRevision { Id = Id(scenario + "/revision"), RequestId = Id(scenario),
            ProjectId = project.Id, Revision = 1, UnitId = materials[1].Unit.Id, ProposedCode = "DEMO-MOI-" + Number(index + 1),
            Description = "Đề nghị mã vật tư cho bảo dưỡng hệ thống · Demo", RecordedBy = team.Author, RecordedAt = submitted };
        db.Add(revision);
        AddRound(project, "catalog", revision.Id, team.Author, submitted, [team.Director], 0, CatalogApprove, CatalogRequest, signatures);
    }

    private void SeedProposal(Project project, string key, DemoMaterial[] materials, Supplier[] suppliers, Team team,
        Dictionary<Guid, Guid> signatures, int index, int wave)
    {
        var state = wave == 0 ? index % 8 : 7;
        var draft = state == 0;
        var rejected = state == 4;
        var revoked = state == 5;
        var approved = state >= 5;
        var day = today.AddDays(wave is 0 or 6 ? -(2 + index % 5) : -(13 * wave + index % 8));
        var created = Local(day, 8);
        var needed = day.AddDays(7 + index % 6);
        // Each material appears at most once in a project’s proposals. This keeps the stated prior norm consumption at zero.
        var position = wave == 6 && index % 3 == 0 ? 12 : wave;
        var material = materials[position];
        var quantity = index % 6 == 4 && position < 10 ? NormQuantity(position) + 5 : 12 + index * 2 + wave;
        var norm = position < 10 ? NormQuantity(position) : 0m;
        var proposal = new Proposal { Id = Id(key), ProjectId = project.Id,
            BusinessNumber = draft ? null : "ĐX-DEMO-" + Number(index * 7 + wave + 1),
            RevokedAt = revoked ? created.AddHours(9) : null, Version = revoked ? 3 : draft ? 0 : 1 };
        var original = AddRevision(1, false, created);
        var revision = draft ? original : AddRevision(2, true, created.AddHours(1));
        db.Add(proposal);
        if (draft) return;

        var lineId = Id(key + "/line/2");
        var signed = approved ? 3 : rejected ? 0 : state - 1;
        AddRound(project, "proposal", revision.Id, team.Author, revision.RecordedAt!.Value, [team.Controller, team.Site, team.Director],
            signed, ProposalSignController, ProposalWrite, signatures, rejected, ProposalRoles, ProposalSigning);
        if (!approved || revoked || wave == 0 && index % 3 == 0) return;
        db.Add(new ProposalBuyer { ProposalId = proposal.Id, BuyerId = team.Buyer, Position = 0 });
        var assigned = created.AddHours(6);
        db.Add(new CommandReceipt { ActorId = team.Controller, Action = "proposal.assign", TargetId = proposal.Id,
            IntentId = Id(key + "/assign"), Fingerprint = "synthetic-demo", ResultId = proposal.Id, RecordedAt = assigned });
        SeedEvaluation(project, key, proposal, revision, lineId, material, quantity, team, signatures, suppliers, index, wave, assigned, needed);

        ProposalRevision AddRevision(int number, bool submitted, DateTimeOffset recorded)
        {
            var row = new ProposalRevision { Id = Id(key + "/revision/" + number), ProposalId = proposal.Id, Revision = number,
                BusinessDate = day, Urgent = index % 4 == 0, Note = "Nhu cầu vật tư thi công và bảo dưỡng · Demo",
                RecordedBy = team.Author, RecordedAt = recorded };
            db.AddRange(row, new ProposalLine { Id = Id(key + "/line/" + number), RevisionId = row.Id, MaterialId = material.Material.Id,
                Position = 0, Description = material.Material.Name, UnitSnapshot = material.Unit.Code, RequiredOn = needed,
                RequestedQuantity = quantity, NormQuantity = submitted ? norm : null, PriorQuantity = submitted ? 0m : null,
                VarianceReason = submitted && quantity > norm ? "Phát sinh hạng mục khảo sát · Demo" : null });
            return row;
        }
    }

    private static decimal NormQuantity(int position) => 70 + position * 4;
    private static DateTimeOffset Local(DateOnly day, int hour) => new DateTimeOffset(day, new TimeOnly(hour, 0), LocalOffset).ToUniversalTime();
    private static decimal Vnd(decimal amount) => Math.Round(amount, 0, MidpointRounding.AwayFromZero);
    private sealed record Team(Guid Author, Guid Controller, Guid Site, Guid Buyer, Guid Manager, Guid Director, Guid Warehouse, Guid Finance);
}
