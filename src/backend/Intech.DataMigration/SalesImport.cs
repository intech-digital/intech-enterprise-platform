using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Intech.DataMigration;

public sealed record SalesImportReport(bool Valid, bool AlreadyImported, int Customers, int Opportunities, int Users, int Quotes, int Cares, int History, int Targets, decimal WonValue, string Sha256, IReadOnlyList<string> Issues);
public sealed class SalesImportBatch
{
    public List<CoreUser> Users { get; } = [];
    public List<Company> Companies { get; } = [];
    public List<Membership> Memberships { get; } = [];
    public List<Customer> Customers { get; } = [];
    public List<Opportunity> Opportunities { get; } = [];
    public List<Intake> Intakes { get; } = [];
    public List<QuoteRound> Quotes { get; } = [];
    public List<CareActivity> Cares { get; } = [];
    public List<SalesHistory> History { get; } = [];
    public List<SalesTarget> Targets { get; } = [];
    public List<string> Issues { get; } = [];
    public string Sha256 { get; set; } = "";
    public SalesImportReport Report(bool already = false) => new(Issues.Count == 0, already, Customers.Count, Opportunities.Count, Users.Count, Quotes.Count, Cares.Count, History.Count, Targets.Count, Opportunities.Where(d => d.Stage == "trung").Sum(SalesRules.WonValue), Sha256, Issues);
}
public static class SalesImport
{
    public const string Source = "reviewed-sales-synthetic-v3";
    private static Guid Id(string key) => SnapshotValidator.StableId(key);
    private static string S(JsonElement e, string key) => e.TryGetProperty(key, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString()! : "";
    private static decimal M(JsonElement e, string key) => e.TryGetProperty(key, out var p) && p.ValueKind != JsonValueKind.Null ? SalesRules.Money(p.GetDecimal()) : 0;
    private static bool B(JsonElement e, string key) => e.TryGetProperty(key, out var p) && p.ValueKind == JsonValueKind.True;
    private static DateOnly? D(JsonElement e, string key) => string.IsNullOrWhiteSpace(S(e, key)) ? null : DateOnly.ParseExact(S(e, key), "yyyy-MM-dd");
    private static DateTimeOffset T(JsonElement e, string key) => DateTimeOffset.Parse(S(e, key), System.Globalization.CultureInfo.InvariantCulture).ToUniversalTime();
    private static IEnumerable<JsonElement> Array(JsonElement e, string key) => e.TryGetProperty(key, out var p) ? p.EnumerateArray() : [];
    private static void Keys(JsonElement e, string allowed)
    { var set = allowed.Split(' ').ToHashSet(); if (e.EnumerateObject().Any(p => !set.Contains(p.Name))) throw new ArgumentException("unknown_field"); }
    public static SalesImportBatch Map(byte[] bytes)
    {
        var b = new SalesImportBatch { Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)) };
        try
        {
            if (bytes.Length > 20 * 1024 * 1024) throw new ArgumentException();
            using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 64 }); var root = json.RootElement;
            Keys(root, "synthetic schemaVersion asOf docs"); if (!B(root, "synthetic") || root.GetProperty("schemaVersion").GetInt32() != 3) throw new ArgumentException();
            var docs = root.GetProperty("docs"); var staff = docs.GetProperty("cfg/staff").GetProperty("members").EnumerateArray().ToArray();
            foreach (var code in new[] { "ISV", "INSTI" }) b.Companies.Add(new Company { Id = CoreBootstrap.CompanyId(code), Code = code, Name = "Synthetic " + code });
            foreach (var m in staff)
            {
                Keys(m, "key username name role co bu active pv mustChange email");
                if (!CorePolicy.Roles.Contains(S(m, "role")) || S(m, "bu") != "" || !Regex.IsMatch(S(m, "username"), "^[a-zA-Z0-9_.-]{3,80}$")) throw new ArgumentException();
                var co = S(m, "co"); if (co is not ("ISV" or "INSTI" or "BGD")) throw new ArgumentException();
                // Explicit conservative fixture decision: BGD admin has no approved company grant and is inactive.
                var u = new CoreUser { Id = Id("users/" + S(m, "key")), Username = S(m, "username"), NormalizedUsername = S(m, "username").ToUpperInvariant(), DisplayName = S(m, "name"), Role = S(m, "role"), Active = B(m, "active") && (co != "BGD" || S(m, "role") == "director"), LegacyKey = S(m, "key"), MustChangePassword = true };
                b.Users.Add(u); if (co != "BGD") b.Memberships.Add(new Membership { Id = Id("membership/" + S(m, "key")), UserId = u.Id, CompanyId = CoreBootstrap.CompanyId(co) });
            }
            if (b.Users.Select(u => u.LegacyKey).Distinct().Count() != b.Users.Count || b.Users.Select(u => u.DisplayName).Distinct().Count() != b.Users.Count) throw new ArgumentException();
            Guid Owner(string name) => b.Users.Single(u => u.DisplayName == name).Id;
            void History(JsonElement e, string key, Guid parent, bool customer)
            {
                var ordinal = 0; foreach (var l in Array(e, "log"))
                {
                    Keys(l, "at ts type txt by"); var actor = S(l, "by"); var date = D(l, "at") ?? throw new ArgumentException();
                    b.History.Add(new SalesHistory { Id = Id(key + "/log/" + ordinal), LegacyId = key + "/log/" + ordinal++, CustomerId = customer ? parent : null, OpportunityId = customer ? null : parent, ActorId = actor.Length == 0 ? null : Owner(actor), ActorLabel = actor, At = S(l, "ts").Length > 0 ? T(l, "ts") : new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime(), BusinessDate = date, Action = S(l, "type"), Text = S(l, "txt"), NewStage = !customer && S(l, "type") == "Chuyển giai đoạn" ? S(e, "stage") : "" });
                }
            }
            foreach (var p in docs.EnumerateObject().Where(p => p.Name.StartsWith("customers/", StringComparison.Ordinal)))
            {
                var e = p.Value; Keys(e, "name unit bu sale industry region taxCode phone address contact position contactPhone email src srcDetail website note createdAt updatedAt log"); if (S(e, "bu") != "") throw new ArgumentException();
                var c = new Customer { Id = Id(p.Name), LegacyId = p.Name, CompanyId = CoreBootstrap.CompanyId(S(e, "unit")), OwnerId = Owner(S(e, "sale")), Name = SalesRules.Required(S(e, "name"), "name"), TaxCode = SalesRules.Tax(S(e, "taxCode")), Phone = SalesRules.Phone(S(e, "phone")), Address = S(e, "address"), Industry = S(e, "industry"), Region = S(e, "region"), Source = S(e, "src"), SourceDetail = S(e, "srcDetail"), Website = S(e, "website"), ContactName = S(e, "contact"), ContactPosition = S(e, "position"), ContactPhone = SalesRules.Phone(S(e, "contactPhone")), Email = SalesRules.Email(S(e, "email"), true), Note = S(e, "note"), CreatedAt = T(e, "createdAt"), UpdatedAt = T(e, "updatedAt") };
                c.NormalizedName = c.Name.ToLowerInvariant(); b.Customers.Add(c); History(e, p.Name, c.Id, true);
            }
            foreach (var p in docs.EnumerateObject().Where(p => p.Name.StartsWith("deals/", StringComparison.Ordinal)))
            {
                var e = p.Value; Keys(e, "name cid unit bu sale team svc stage stageAt value close contactName contactPos contactPhone contactEmail src srcDetail request note receivedAt receivedBy createdAt updatedAt updatedBy next nextDate log quotes cares intake eval evalAt evalBy evalReason surveyDate decider quoteNo quoteDate quoteValue nego contractNo contractValue wonDate lostReason lostTo crmId"); if (S(e, "bu") != "") throw new ArgumentException();
                var d = new Opportunity { Id = Id(p.Name), LegacyId = p.Name, CustomerId = Id("customers/" + S(e, "cid")), CompanyId = CoreBootstrap.CompanyId(S(e, "unit")), OwnerId = Owner(S(e, "sale")), Name = S(e, "name"), Team = S(e, "team"), Service = S(e, "svc"), Stage = S(e, "stage"), StageDate = D(e, "stageAt"), Value = M(e, "value"), CloseDate = D(e, "close"), ContactName = S(e, "contactName"), ContactPosition = S(e, "contactPos"), ContactPhone = S(e, "contactPhone"), ContactEmail = S(e, "contactEmail"), Source = S(e, "src"), SourceDetail = S(e, "srcDetail"), Request = S(e, "request"), Note = S(e, "note"), ReceivedDate = D(e, "receivedAt"), ReceivedBy = Owner(S(e, "receivedBy")), CreatedAt = T(e, "createdAt"), UpdatedAt = T(e, "updatedAt"), UpdatedBy = Owner(S(e, "updatedBy")), NextAction = S(e, "next"), NextDate = D(e, "nextDate"), Evaluation = S(e, "eval"), EvaluatedDate = D(e, "evalAt"), EvaluatedBy = S(e, "evalBy").Length == 0 ? null : Owner(S(e, "evalBy")), EvaluationReason = S(e, "evalReason"), SurveyDate = D(e, "surveyDate"), DecisionMaker = S(e, "decider"), QuoteNo = S(e, "quoteNo"), QuoteDate = D(e, "quoteDate"), QuoteValue = M(e, "quoteValue"), ContractNo = S(e, "contractNo"), ContractValue = M(e, "contractValue"), WonDate = D(e, "wonDate"), LostReason = S(e, "lostReason"), LostTo = S(e, "lostTo"), CrmId = S(e, "crmId") };
                if (!SalesRules.Stages.Contains(d.Stage) || !b.Customers.Any(c => c.Id == d.CustomerId && c.CompanyId == d.CompanyId) || !b.Memberships.Any(m => m.UserId == d.OwnerId && m.CompanyId == d.CompanyId)) throw new ArgumentException();
                var intake = e.GetProperty("intake"); Keys(intake, "customer contactName contactPos contactPhone contactEmail source svc value request note");
                b.Intakes.Add(new Intake { OpportunityId = d.Id, CustomerName = S(intake, "customer"), ContactName = S(intake, "contactName"), ContactPosition = S(intake, "contactPos"), ContactPhone = S(intake, "contactPhone"), ContactEmail = S(intake, "contactEmail"), Source = S(intake, "source"), Service = S(intake, "svc"), Value = M(intake, "value"), Request = S(intake, "request"), Note = S(intake, "note") });
                var qi = 0; foreach (var q in Array(e, "quotes")) { Keys(q, "no date value link files notes"); if (Array(q, "files").Any()) throw new ArgumentException(); b.Quotes.Add(new QuoteRound { Id = Id(p.Name + "/quotes/" + qi), OpportunityId = d.Id, Ordinal = ++qi, Number = S(q, "no"), Date = D(q, "date"), Amount = M(q, "value"), ExternalLink = Intech.Sales.Application.SalesService.Link(S(q, "link")), Notes = S(q, "notes") }); }
                // Legacy normQ single-round fallback, preserving the original array-order rule.
                if (qi == 0 && (d.QuoteNo.Length > 0 || d.QuoteValue > 0)) b.Quotes.Add(new QuoteRound { Id = Id(p.Name + "/quotes/0"), OpportunityId = d.Id, Ordinal = 1, Number = d.QuoteNo, Date = d.QuoteDate, Amount = d.QuoteValue });
                var ci = 0; foreach (var c in Array(e, "cares")) { Keys(c, "date type by content next nextDate done"); b.Cares.Add(new CareActivity { Id = Id(p.Name + "/cares/" + ci), OpportunityId = d.Id, Ordinal = ++ci, Date = D(c, "date") ?? throw new ArgumentException(), Type = S(c, "type"), ResponsibleId = Owner(S(c, "by")), Content = S(c, "content"), NextAction = S(c, "next"), NextDate = D(c, "nextDate"), Completed = B(c, "done") }); }
                if (e.TryGetProperty("nego", out var n)) { Keys(n, "priceAsk priceOffer priceNote payAsk payOffer warAsk warOffer other"); d.PriceAsked = M(n, "priceAsk"); d.PriceOffered = M(n, "priceOffer"); d.PriceNote = S(n, "priceNote"); d.PaymentAsked = S(n, "payAsk"); d.PaymentOffered = S(n, "payOffer"); d.WarrantyAsked = S(n, "warAsk"); d.WarrantyOffered = S(n, "warOffer"); d.NegotiationOther = S(n, "other"); }
                b.Opportunities.Add(d); History(e, p.Name, d.Id, false);
                var last = b.History.Where(h => h.OpportunityId == d.Id && !h.Text.StartsWith("Chuyển từ CRM", StringComparison.Ordinal)).Select(h => h.At).ToList();
                if (d.StageDate != null) last.Add(new DateTimeOffset(d.StageDate.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime());
                if (d.CrmId.Length == 0) last.Add(d.CreatedAt); d.LastActivityAt = last.Count == 0 ? null : last.Max();
            }
            foreach (var year in docs.GetProperty("cfg/targets").EnumerateObject()) foreach (var person in year.Value.EnumerateObject())
            { var owner = Owner(person.Name); var membership = b.Memberships.Single(m => m.UserId == owner); var amounts = person.Value.EnumerateArray().ToArray(); if (amounts.Length != 12) throw new ArgumentException(); for (var month = 1; month <= 12; month++) b.Targets.Add(new SalesTarget { Id = Id("targets/" + year.Name + "/" + owner + "/" + month), CompanyId = membership.CompanyId, OwnerId = owner, Year = int.Parse(year.Name, System.Globalization.CultureInfo.InvariantCulture), Month = month, Amount = SalesRules.Money(amounts[month - 1].GetDecimal()) }); }
            foreach (var p in docs.EnumerateObject()) if (!p.Name.StartsWith("customers/", StringComparison.Ordinal) && !p.Name.StartsWith("deals/", StringComparison.Ordinal) && p.Name is not ("cfg/staff" or "cfg/units" or "cfg/app" or "cfg/targets" or "cfg/mail")) throw new ArgumentException();
            if (b.Customers.Count != 24 || b.Opportunities.Count != 45 || b.Users.Count != 12 || b.Opportunities.Select(d => d.Stage).Distinct().Count() != 9 || b.Customers.Any(c => !b.Memberships.Any(m => m.UserId == c.OwnerId && m.CompanyId == c.CompanyId))) throw new ArgumentException();
        }
        catch { b.Issues.Add("synthetic_mapping_invalid_unknown_or_orphan; no source values emitted"); }
        return b;
    }
    public static Task<SalesImportReport> Import(byte[] bytes, string connectionString) => ImportOwned(bytes, connectionString, null);
    public static Task<SalesImportReport> ImportDemo(byte[] bytes, string connectionString, string ownedDatabase) => ImportOwned(bytes, connectionString, ownedDatabase);
    public static Task<SalesImportReport> ImportPackaging(byte[] bytes, Microsoft.Extensions.Configuration.IConfiguration config)
    {
        PackagingSafety.Validate(config);
        return ImportOwned(bytes, config["ConnectionStrings:Postgres"]!, null, "intech_package_" + config["Packaging:Instance"]);
    }
    public static Task<SalesImportReport> ImportStagingSynthetic(byte[] bytes, Microsoft.Extensions.Configuration.IConfiguration config)
    {
        if (!DeploymentSafety.IsSynthetic(config, "Staging")) throw new InvalidOperationException("Owned synthetic Staging required.");
        return ImportOwned(bytes, config["ConnectionStrings:Postgres"]!, null, ownedStaging: "intech_staging_" + config["Deployment:Instance"]);
    }
    private static async Task<SalesImportReport> ImportOwned(byte[] bytes, string connectionString, string? ownedDemo, string? ownedPackage = null, string? ownedStaging = null)
    {
        var mapped = Map(bytes); if (mapped.Issues.Count > 0) return mapped.Report();
        var target = new NpgsqlConnectionStringBuilder(connectionString);
        var test = Regex.IsMatch(target.Database ?? "", "^intech_test_[a-f0-9]{32}$");
        var demo = ownedDemo != null && target.Database == ownedDemo && Regex.IsMatch(ownedDemo, "^intech_demo_[a-f0-9]{32}$");
        var package = ownedPackage != null && target.Host == "intech-postgres" && target.Database == ownedPackage && Regex.IsMatch(ownedPackage, "^intech_package_[a-f0-9]{32}$");
        var staging = ownedStaging != null && target.Host == "intech-postgres" && target.SslMode == SslMode.VerifyFull && target.Database == ownedStaging && Regex.IsMatch(ownedStaging, "^intech_staging_[a-f0-9]{32}$");
        if (!(LocalSafety.IsLoopback(target.Host) && (test || demo)) && !package && !staging) throw new InvalidOperationException("Only owned synthetic databases are allowed.");
        await using var connection = new NpgsqlConnection(connectionString); await connection.OpenAsync();
        if (staging)
        {
            await using var receipt = new NpgsqlCommand("SELECT shobj_description(oid, 'pg_database') FROM pg_database WHERE datname = current_database()", connection);
            if (await receipt.ExecuteScalarAsync() as string != "intech-deployment:" + ownedStaging!["intech_staging_".Length..]) throw new InvalidOperationException("Staging ownership receipt mismatch.");
        }
        await using var core = new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(connection).Options);
        await using var db = new SalesDbContext(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(connection, n => n.MigrationsHistoryTable("__SalesMigrationsHistory", "sales")).Options);
        await core.Database.MigrateAsync(); await db.Database.MigrateAsync();
        await using var transaction = await core.Database.BeginTransactionAsync(); await db.Database.UseTransactionAsync(transaction.GetDbTransaction());
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(903031)");
        var previous = await db.Imports.FindAsync(Source);
        if (previous != null) { if (previous.Sha256 != mapped.Sha256) throw new InvalidOperationException("Changed source requires reviewed reconciliation."); return mapped.Report(true); }
        if (await db.Customers.AnyAsync() || await db.Opportunities.AnyAsync() || await core.Users.AnyAsync() || await core.Companies.AnyAsync()) throw new InvalidOperationException("Import requires an empty dedicated fixture database; no merge is allowed.");
        core.Companies.AddRange(mapped.Companies); core.Users.AddRange(mapped.Users); core.Memberships.AddRange(mapped.Memberships); await core.SaveChangesAsync();
        db.Customers.AddRange(mapped.Customers); db.Opportunities.AddRange(mapped.Opportunities); db.Intakes.AddRange(mapped.Intakes); db.Quotes.AddRange(mapped.Quotes); db.Cares.AddRange(mapped.Cares); db.History.AddRange(mapped.History); db.Targets.AddRange(mapped.Targets); db.Imports.Add(new ImportRun { Source = Source, Sha256 = mapped.Sha256 });
        db.Set<AuditEvent>().Add(new AuditEvent { Action = "sales_synthetic_import", ResourceType = "sales_import", CorrelationId = "synthetic-offline" });
        await db.SaveChangesAsync(); await transaction.CommitAsync(); return mapped.Report();
    }
}
