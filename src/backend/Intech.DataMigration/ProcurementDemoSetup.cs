using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Notifications;
using Intech.Procurement;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using static Intech.Procurement.Domain.ProcurementAction;

namespace Intech.DataMigration;

internal sealed partial class ProcurementDemoSetup(FoundationDbContext core, ProcurementDbContext db,
    ProcurementDemoAssets assets, DateTimeOffset now)
{
    private const string Dataset = "operational-demo";
    private static readonly Guid Marker = Id("receipt/v1");
    private static readonly ProcurementAction[] Read = [ProjectRead, CatalogRead, NormRead, ProposalRead, SupplierRead, ReportRead];
    private static readonly ProcurementAction[] Director = [.. Read, ProjectConfigure, ProjectAccessManage, CatalogRequest, CatalogApprove,
        NormWrite, NormApprove, NormPrice, ProposalWrite, ProposalAssign, ProposalArchive, ProposalSignDirector,
        SupplierWrite, SupplierBankingRead, EvaluationRead, PriceRead, ContractValueRead, HandoverWrite, EvaluationApprove, InventoryRead, InspectionApprove,
        PaymentRead, PaymentApprove, ReportExport, AttachmentRead, SignatureRead, SignatureWrite, NotificationRead, BusinessConfigWrite];
    private static readonly string[] DirectorCreationActions = ProcurementPermissions.Catalog.Where(permission => Director.Contains(permission.Action))
        .Select(permission => permission.Key).ToArray();
    private static readonly ProcurementAction[] Buyer = [.. Read, EvaluationRead, EvaluationWrite, PriceRead, TrackingWrite, HandoverWrite, DeliveryConfirm,
        AttachmentRead, AttachmentWrite, SignatureRead, SignatureWrite, NotificationRead];
    private static readonly Persona[] Personas =
    [
        new("manager", "Trưởng nhóm Mua hàng Demo", -1, [.. Buyer, CatalogMaintain, NormPrice, ProposalAssign, EvaluationApprove, SupplierWrite]),
        new("controller", "Kiểm soát viên Demo", -1, [.. Read, ProjectConfigure, NormApprove, ProposalAssign,
            ProposalSignController, EvaluationRead, PriceRead, AttachmentRead, SignatureRead, SignatureWrite, NotificationRead]),
        new("buyer-isv", "Nguyễn Quỳnh Demo · Mua hàng ISV", 0, Buyer),
        new("buyer-insti", "Trần Lâm Demo · Mua hàng INSTI", 1, Buyer),
        new("buyer-lab", "Phạm Hà Demo · Mua hàng LAB", 2, Buyer),
        new("site", "Chỉ huy trưởng Demo · ISV và LAB", -1, [.. Read, ProposalSignSiteLead, NormApprove,
            InventoryRead, InspectionApprove, AttachmentRead, SignatureRead, SignatureWrite, NotificationRead]),
        new("warehouse", "Nhân viên Kho Demo", -1, [.. Read, InventoryRead, InventoryWrite, InspectionWrite, AttachmentRead, AttachmentWrite]),
        new("finance", "Nhân viên Tài chính Demo", -1, [.. Read, SupplierBankingRead, EvaluationRead, PriceRead,
            PaymentRead, PaymentWrite, PaymentPost, ReportExport, AttachmentRead, AttachmentWrite, NotificationRead]),
        new("project", "Nhân viên Công trường Demo", -1, [.. Read, CatalogRequest, NormWrite, ProposalWrite,
            ReceiptConfirm, InventoryRead, AttachmentRead, AttachmentWrite, SignatureRead, SignatureWrite, NotificationRead]),
        new("viewer", "Khách xem Demo · INSTI", 1, Read, 1),
        new("isv-viewer", "Khách xem Demo · ISV", 0, Read, 0),
        new("lab-viewer", "Khách xem Demo · LAB", 2, Read, 2),
        new("site-insti", "Chỉ huy trưởng Demo · INSTI", 1, [.. Read, ProposalSignSiteLead, NormApprove,
            InventoryRead, AttachmentRead, SignatureRead, SignatureWrite, NotificationRead])
    ];

    private sealed record Persona(string Key, string Name, int Company, ProcurementAction[] Actions, int? SingleProject = null)
    {
        internal string Username => "proc-" + Key + "-demo";
        internal Guid Id => ProcurementDemoSetup.Id("person/" + Key);
    }

    private static readonly Guid[] companies = [CoreBootstrap.CompanyId("ISV"), CoreBootstrap.CompanyId("INSTI"), Id("company/LAB")];
    private static readonly Guid[] units = [Id("unit/ISV"), Id("unit/INSTI"), Id("unit/LAB")];
    private readonly DateOnly today = DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(7)).DateTime);
    private static readonly Guid Operator = Id("offline-seed");
    private static Guid Person(string key) => Id("person/" + key);

    internal static async Task Prepare(DemoManifest manifest)
    {
        if (!await ProcurementSyntheticTarget.HasDemoReceipt(manifest.ConnectionString))
            throw new InvalidOperationException("Unverified Procurement Demo target.");
        var credentials = manifest.ProcurementAccounts ?? [];
        if (credentials.Length != Personas.Length || !credentials.Select(account => account.Username).Order(StringComparer.Ordinal)
            .SequenceEqual(Personas.Select(person => person.Username).Order(StringComparer.Ordinal))
            || credentials.Any(account => !Passwords.ValidNew(account.Password)))
            throw new InvalidOperationException("Incomplete synthetic Procurement account manifest.");

        await using var connection = new NpgsqlConnection(manifest.ConnectionString);
        await connection.OpenAsync();
        await using var core = new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(connection).Options);
        await using var db = new ProcurementDbContext(new DbContextOptionsBuilder<ProcurementDbContext>()
            .UseNpgsql(connection, options => options.MigrationsHistoryTable(ProcurementDbContext.HistoryTable, ProcurementDbContext.Schema)).Options);
        await db.Database.MigrateAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(904042)");
        var prepared = await db.Set<SourceRecord>().AnyAsync(row => row.Id == Marker && row.SourceDataset == Dataset);
        using var assets = await ProcurementDemoAssets.Open(manifest.Database, allowCreate: !prepared);
        await core.Database.UseTransactionAsync(tx.GetDbTransaction());
        if (prepared)
        {
            var at = DateTimeOffset.UtcNow;
            await InitializeExistingDirectorProjects(core, db, at);
            await AddCatalogPolicies(db, at);
            await core.SaveChangesAsync();
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            Console.WriteLine("PASS: persistent Procurement Demo fixture already exists.");
            return;
        }

        await using var notifications = new NotificationDbContext(new DbContextOptionsBuilder<NotificationDbContext>()
            .UseNpgsql(connection, options => options.MigrationsHistoryTable("__NotificationMigrationsHistory", "notifications")).Options);
        await notifications.Database.UseTransactionAsync(tx.GetDbTransaction());
        var now = DateTimeOffset.UtcNow;
        var fixture = new ProcurementDemoSetup(core, db, assets, now);
        await fixture.Seed(credentials, notifications);
        AddCatalogPolicies(db, db.ChangeTracker.Entries<Project>().Select(entry => entry.Entity.Id), now);
        await assets.Flush();
        await core.SaveChangesAsync();
        await db.SaveChangesAsync();
        await notifications.SaveChangesAsync();
        await tx.CommitAsync();
        Console.WriteLine("PASS: persistent Procurement Demo fixture created.");
    }

    private static async Task InitializeExistingDirectorProjects(FoundationDbContext core, ProcurementDbContext db, DateTimeOffset at)
    {
        var director = await core.Users.Where(user => user.Username == "director-demo" && user.LegacyKey == "director-demo"
            && user.Role == "director" && user.Active && !user.MustChangePassword).Select(user => (Guid?)user.Id).SingleOrDefaultAsync();
        if (director is not Guid actor || !await db.Set<ProcurementEnrollment>().AnyAsync(row =>
            row.UserId == actor && row.GrantedAt <= at && row.RevokedAt == null)) return;

        var fixtureGrantIds = Enumerable.Range(0, companies.Length).Select(index => Id("creation/" + index)).ToArray();
        var originalGrants = await db.Set<ProjectCreationGrant>().Where(row => row.UserId == actor && row.GrantedBy == Operator
            && row.RevokedAt == null && row.GrantedAt <= at && fixtureGrantIds.Contains(row.Id) && row.InitialProjectActions == null).ToArrayAsync();
        if (originalGrants.Length == 0) return;
        var access = new ProcurementAccess(db, core, TimeProvider.System);
        var eligible = (await access.CreationScopes(actor, CancellationToken.None))
            .Select(row => (row.CompanyId, row.BusinessUnitId)).ToHashSet();
        var canConfigure = (await access.WorkspaceActions(actor, CancellationToken.None))
            .Where(action => action.Action == ProjectConfigure && action.Reach == ProcurementReach.Project).Select(action => action.ProjectId).ToArray();
        foreach (var grant in originalGrants.Where(row => eligible.Contains((row.CompanyId, row.BusinessUnitId))))
        {
            grant.InitialProjectActions = DirectorCreationActions;
            var companyIndex = Array.IndexOf(fixtureGrantIds, grant.Id);
            if (grant.BusinessUnitId == null && grant.CompanyId == companies[companyIndex])
            {
                var unit = units[companyIndex];
                if (await db.Set<Project>().AnyAsync(row => canConfigure.Contains(row.Id)
                        && row.CompanyId == grant.CompanyId && row.BusinessUnitId == unit)
                    && !await db.Set<ProjectCreationGrant>().AnyAsync(row => row.UserId == actor && row.CompanyId == grant.CompanyId
                        && row.BusinessUnitId == unit))
                    db.Add(UnitCreationGrant(actor, companyIndex, at));
            }
            var projects = await db.Set<Project>().Where(project => project.CompanyId == grant.CompanyId
                && project.BusinessUnitId == grant.BusinessUnitId && project.ArchivedAt == null
                && db.Set<CommandReceipt>().Any(receipt => receipt.ActorId == actor && receipt.Action == ProjectCreationGrant.CreateAction
                    && receipt.TargetId == project.CompanyId && receipt.ResultId == project.Id && receipt.RecordedAt >= grant.GrantedAt)
                && !db.Set<ProcurementProjectGrant>().Any(existing => existing.ProjectId == project.Id && existing.UserId == actor))
                .ToArrayAsync();
            foreach (var project in projects)
            {
                var actions = grant.InitializeProjectAccess(project, at);
                db.AddRange(actions);
                core.AuditEvents.Add(new AuditEvent
                {
                    Action = "project.initialize_access", ResourceType = "procurement",
                    ResourceId = project.Id, CompanyId = project.CompanyId, At = at, CorrelationId = "synthetic-offline",
                    Details = JsonSerializer.Serialize(new { userId = actor, grantedBy = Operator, creationGrantId = grant.Id, count = actions.Length }),
                });
            }
        }
    }

    private static ProjectCreationGrant UnitCreationGrant(Guid director, int index, DateTimeOffset at) => new()
    {
        Id = Id("creation-unit/" + index), UserId = director, CompanyId = companies[index], BusinessUnitId = units[index],
        GrantedBy = Operator, GrantedAt = at, InitialProjectActions = DirectorCreationActions,
    };

    private static async Task AddCatalogPolicies(ProcurementDbContext db, DateTimeOffset at)
    {
        var fixtureIds = Enumerable.Range(0, 15).Select(index => Id("project/" + index)).ToArray();
        var projects = await db.Set<Project>().Where(row => fixtureIds.Contains(row.Id) && row.ArchivedAt == null &&
            !db.Set<BusinessPolicy>().Any(policy => policy.ProjectId == row.Id && policy.Key == "catalog.code-conventions"))
            .Select(row => row.Id).ToArrayAsync();
        AddCatalogPolicies(db, projects, at);
    }

    private static void AddCatalogPolicies(ProcurementDbContext db, IEnumerable<Guid> projects, DateTimeOffset at)
    {
        var pairs = new[] { new { Category = "OG", Type = "V" }, new { Category = "OG", Type = "T" },
            new { Category = "DIEN", Type = "CB" }, new { Category = "LOC", Type = "HEPA" } };
        var settings = JsonSerializer.Serialize(new { Pairs = pairs, Brands = new[] { "DEMO" }, Origins = new[] { "VN", "JP" } });
        db.AddRange(projects.Select(project => new BusinessPolicy
        {
            Id = Id("catalog-policy/" + project.ToString("N")), ProjectId = project,
            Key = "catalog.code-conventions", Revision = 1, Settings = settings, RecordedAt = at
        }));
    }

    private async Task Seed(ProcurementDemoAccount[] accounts, NotificationDbContext notifications)
    {
        var sharedUsers = await core.Users.Where(user =>
            (user.Username == "director-demo" && user.LegacyKey == "director-demo" && user.Role == "director")
            || (user.Username == "admin-demo" && user.LegacyKey == "admin-demo" && user.Role == "admin"))
            .Where(user => user.Active).ToDictionaryAsync(user => user.Username);
        var director = sharedUsers["director-demo"].Id;
        var admin = sharedUsers["admin-demo"].Id;
        if (await core.Companies.CountAsync(row => (row.Id == companies[0] || row.Id == companies[1]) && row.Active) != 2)
            throw new InvalidOperationException("Procurement Demo companies are unavailable.");
        core.Companies.Add(new Company { Id = companies[2], Code = "LAB-DEMO", Name = "Kỹ thuật LAB · Demo", UpdatedAt = now });
        for (var index = 0; index < companies.Length; index++)
            core.BusinessUnits.Add(new BusinessUnit { Id = units[index], CompanyId = companies[index], Code = "MH-DEMO",
                Name = "Công trình và vật tư Demo", Line = "Mua hàng", Location = "Demo", UpdatedAt = now });

        foreach (var person in Personas)
        {
            var user = new CoreUser { Id = person.Id, Username = person.Username, NormalizedUsername = person.Username.ToUpperInvariant(),
                DisplayName = person.Name, Role = "viewer", MustChangePassword = false, UpdatedAt = now };
            core.Users.Add(user);
            core.Credentials.Add(new Credential { UserId = user.Id,
                Hash = Passwords.Hash(user, accounts.Single(account => account.Username == user.Username).Password) });
            db.Add(new ProcurementEnrollment { UserId = user.Id, ProcurementOnly = true, GrantedBy = Operator, GrantedAt = now });
            foreach (var company in Enumerable.Range(0, companies.Length).Where(index => person.Company == -1 || person.Company == index))
                core.Memberships.Add(new Membership { UserId = user.Id, CompanyId = companies[company], BusinessUnitId = units[company] });
        }

        foreach (var id in new[] { director, admin })
            if (!await db.Set<ProcurementEnrollment>().AnyAsync(row => row.UserId == id))
                db.Add(new ProcurementEnrollment { UserId = id, GrantedBy = Operator, GrantedAt = now });

        var directorMemberships = await core.Memberships.Where(row => row.UserId == director && row.BusinessUnitId == null)
            .Select(row => row.CompanyId).ToArrayAsync();
        for (var index = 0; index < companies.Length; index++)
        {
            if (!directorMemberships.Contains(companies[index]))
                core.Memberships.Add(new Membership { UserId = director, CompanyId = companies[index] });
            db.Add(new ProjectCreationGrant { Id = Id("creation/" + index), UserId = director,
                CompanyId = companies[index], GrantedBy = Operator, GrantedAt = now, InitialProjectActions = DirectorCreationActions });
            db.Add(UnitCreationGrant(director, index, now));
            notifications.Policies.Add(new NotificationPolicy { Id = Id("notification-policy/" + index), CompanyId = companies[index],
                BusinessUnitId = units[index], CreatorId = director, Categories = ["procurement"], Enabled = true, PushEnabled = false,
                InitializedAt = now, NextScanAt = now, UpdatedAt = now });
        }

        var projects = CreateProjects(director, admin);
        var materials = CreateMaterials();
        var suppliers = CreateSuppliers();
        BuildOperationalScenarios(projects, materials, suppliers, director);
        db.Add(new SourceRecord { Id = Marker, SourceSystem = "erp.synthetic", SourceDataset = Dataset, Generation = "1",
            Collection = "fixture", ExternalId = "procurement-v1", SourceVersion = "1", Disposition = "applied", ObservedAt = now });
        core.AuditEvents.Add(new AuditEvent { Action = "procurement_demo_synthetic_seed", ResourceType = "procurement_demo",
            ResourceId = Marker, CorrelationId = "synthetic-offline", At = now });
    }

    private Project[] CreateProjects(Guid director, Guid admin)
    {
        string[] names = ["Nhà máy phòng sạch Bắc Ninh", "Cải tạo hệ thống AHU Hải Phòng", "Tủ điện nhà máy thực phẩm",
            "Kho lạnh dược phẩm Hà Nam", "Đường ống khí nén Long An", "Cơ điện xưởng lắp ráp Bắc Giang",
            "Bảo trì HVAC Hoà Lạc", "Phòng sạch khu đóng gói", "Cụm bơm nước lạnh Bình Dương",
            "Tủ điều khiển BMS Tân Thuận", "Phòng kiểm nghiệm Đà Nẵng", "Cải tạo cấp gió Cần Thơ",
            "Thông gió xưởng sơn Đồng Nai", "Bảo trì chiller Hà Nội", "Nghiệm thu điện và cơ khí"];
        var projects = new Project[names.Length];
        for (var index = 0; index < projects.Length; index++)
        {
            var company = index % companies.Length;
            var project = new Project { Id = Id("project/" + index), CompanyId = companies[company], BusinessUnitId = units[company],
                Code = "MH-DEMO-" + Number(index + 1), Name = names[index] + " · Demo",
                ProjectType = index % 4 == 1 ? "bao-tri" : "xay-lap", HasNorm = true,
                ContractAfterVat = 180_000_000m + index * 74_500_000m };
            projects[index] = project;
            db.Add(project);
            Grant(director, project, Director);
            if (company == 0) Grant(admin, project, [.. Read, ProjectConfigure, ProjectAccessManage, ProposalAssign, AttachmentRead]);
            foreach (var person in Personas.Where(person => (person.Company == -1 || person.Company == company)
                && (!person.SingleProject.HasValue || person.SingleProject == index)))
                Grant(person.Id, project, person.Actions);
        }
        return projects;
    }

    private void Grant(Guid user, Project project, ProcurementAction[] actions) =>
        db.AddRange(actions.Distinct().Select(action => new ProcurementProjectGrant
        {
            Id = Id(FormattableString.Invariant($"grant/{user:N}/{project.Id:N}/{action}")), UserId = user,
            ProjectId = project.Id, CompanyId = project.CompanyId, BusinessUnitId = project.BusinessUnitId,
            Action = action, Reach = ProcurementReach.Project, GrantedBy = Operator, GrantedAt = now
        }));

    private DemoMaterial[] CreateMaterials()
    {
        var units = new[] { ("MET", "Mét"), ("CAI", "Cái"), ("BO", "Bộ") }.Select(row =>
            new MaterialUnit { Id = Id("material-unit/" + row.Item1), Code = "DEMO-" + row.Item1, Name = row.Item2 }).ToArray();
        db.AddRange(units);
        string[] types = ["Ống gió tôn", "Tấm cách nhiệt", "Lọc HEPA", "Van gió", "CB bảo vệ", "Đầu nối điện",
            "Gioăng cao su", "Cảm biến áp suất", "Van cân bằng", "Ống đồng", "Kẹp treo ống", "Bộ điều khiển AHU"];
        var materials = Enumerable.Range(0, 300).Select(index =>
        {
            var unit = units[index % units.Length];
            var material = new Material { Id = Id("material/" + index), UnitId = unit.Id,
                Code = "DEMO-VT-" + Number(index + 1), Name = types[index % types.Length] + " quy cách " + (index / types.Length + 1) + " · Demo" };
            return new DemoMaterial(material, unit, 54_000m + (index % 31) * 8_500m);
        }).ToArray();
        db.AddRange(materials.Select(row => row.Material));
        return materials;
    }

    private Supplier[] CreateSuppliers()
    {
        string[] trades = ["Thiết bị sạch", "Cơ điện", "Thông gió", "Vật tư xây lắp", "Điện công nghiệp", "Điều khiển"];
        var suppliers = Enumerable.Range(0, 30).Select(index => new Supplier
        {
            Id = Id("supplier/" + index), Name = "NCC Demo " + Number(index + 1) + " · " + trades[index % trades.Length],
            FullName = "Công ty minh họa " + trades[index % trades.Length] + " " + Number(index + 1),
            TaxCode = "9900000" + Number(index + 1), BankAccount = "DEMO-" + Number(index + 1), Bank = "Ngân hàng minh họa Demo"
        }).ToArray();
        db.AddRange(suppliers);
        return suppliers;
    }

    private sealed record DemoMaterial(Material Material, MaterialUnit Unit, decimal Price);
    private static string Number(int index) => index.ToString("D3", CultureInfo.InvariantCulture);
    private static Guid Id(string key) => new(SHA256.HashData(Encoding.UTF8.GetBytes("intech/procurement/operational-demo/v1/" + key)).AsSpan(0, 16));
}
