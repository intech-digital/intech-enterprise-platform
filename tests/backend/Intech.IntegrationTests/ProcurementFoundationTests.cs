using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.DataMigration;
using Intech.Notifications;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Intech.IntegrationTests;

public sealed class ProcurementFixture : IAsyncLifetime
{
    private readonly string password = Guid.NewGuid().ToString("N");
    private PostgreSqlContainer postgres = null!;

    public async Task InitializeAsync()
    {
        postgres = new PostgreSqlBuilder("postgres:17.9-alpine@sha256:c7526c0f6c3f30260a563d7bcf8ad778effac59a44f8ffa86678c35418338609")
            .WithUsername(ProcurementMigrationCli.SyntheticUser).WithPassword(password)
            .WithLabel("com.intech.test", "procurement-foundation")
            .WithCreateParameterModifier(container =>
            {
                foreach (var binding in container.HostConfig!.PortBindings!.Values.SelectMany(bindings => bindings))
                    binding.HostIP = "127.0.0.1";
            }).Build();
        await postgres.StartAsync();
    }

    public Task DisposeAsync() => postgres.DisposeAsync().AsTask();

    public async Task<ProcurementTestDatabase> CreateDatabase(bool mark = true)
    {
        var id = Guid.NewGuid();
        var database = $"intech_proc_test_{id:N}";
        var options = new NpgsqlConnectionStringBuilder(postgres.GetConnectionString()) { Pooling = false };
        Assert.Equal("127.0.0.1", options.Host);
        await using var admin = new NpgsqlConnection(options.ConnectionString);
        await admin.OpenAsync();
        await using var create = new NpgsqlCommand($"CREATE DATABASE {database}", admin);
        await create.ExecuteNonQueryAsync();
        if (mark)
        {
            await using var comment = new NpgsqlCommand(
                $"COMMENT ON DATABASE {database} IS '{ProcurementMigrationCli.CommentPrefix}{id:N}'", admin);
            await comment.ExecuteNonQueryAsync();
        }
        options.Database = database;
        var ticket = JsonSerializer.Serialize(new { host = options.Host, port = options.Port, database, targetId = id, password });
        return new(options.ConnectionString, ticket);
    }
}

public sealed record ProcurementTestDatabase(string ConnectionString, string Ticket)
{
    internal static Task<int> SeedOriginalProject(ProcurementDbContext db, Project project) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO procurement.projects ("Id", "CompanyId", "BusinessUnitId", "Code", "Name", "HasNorm", "Version")
            VALUES ({project.Id}, {project.CompanyId}, {project.BusinessUnitId}, {project.Code}, {project.Name}, {project.HasNorm}, 0)
            """);

    public ProcurementDbContext Context()
    {
        var options = new DbContextOptionsBuilder<ProcurementDbContext>();
        ProcurementDbContext.Configure(options, ConnectionString);
        return new(options.Options);
    }

    public Task<int> Migrate() => ProcurementMigrationCli.Run(new StringReader(Ticket), TextWriter.Null);
}

[Trait("Category", "Docker")]
public sealed class ProcurementFoundationTests(ProcurementFixture fixture) : IClassFixture<ProcurementFixture>
{
    [Fact]
    public void Model_owns_only_procurement_tables_and_all_relationships_are_restricted()
    {
        using var db = new Intech.Api.ProcurementDesignTimeFactory().CreateDbContext([]);
        var types = db.Model.GetEntityTypes().ToArray();
        Assert.NotEmpty(types);
        Assert.All(types, type =>
        {
            Assert.Equal(ProcurementDbContext.Schema, type.GetSchema());
            Assert.All(type.GetForeignKeys(), key => Assert.Equal(DeleteBehavior.Restrict, key.DeleteBehavior));
        });
        var amount = db.Model.FindEntityType(typeof(PaymentEntry))!.FindProperty(nameof(PaymentEntry.Amount))!;
        Assert.Equal(28, amount.GetPrecision());
        Assert.Equal(8, amount.GetScale());
        Assert.True(db.Model.FindEntityType(typeof(Project))!.FindProperty(nameof(Project.Version))!.IsConcurrencyToken);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task Fresh_database_applies_idempotently_with_separate_history()
    {
        var target = await fixture.CreateDatabase();
        Assert.Equal(0, await target.Migrate());
        Assert.Equal(0, await target.Migrate());
        await using var db = target.Context();
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
        Assert.Collection(applied,
            id => Assert.EndsWith("_ProcurementFoundation", id),
            id => Assert.EndsWith("_ProcurementAccessFoundation", id),
            id => Assert.EndsWith("_ProcurementWorkflowBackend", id),
            id => Assert.EndsWith("_ProcurementWorkbookCatalog", id),
            id => Assert.EndsWith("_ProcurementSharedServices", id),
            id => Assert.EndsWith("_ProcurementParityDashboard", id),
            id => Assert.EndsWith("_ProcurementStocktake", id),
            id => Assert.EndsWith("_ProcurementProjectDetails", id),
            id => Assert.EndsWith("_ProcurementProjectInitialAccess", id),
            id => Assert.EndsWith("_ProcurementProposalDeliveryContact", id),
            id => Assert.EndsWith("_ProcurementLegacyNormDetails", id),
            id => Assert.EndsWith("_ProcurementLegacyEvidence", id),
            id => Assert.EndsWith("_ProcurementLegacyMaterialCatalog", id),
            id => Assert.EndsWith("_ProcurementLegacyPaymentEvidence", id),
            id => Assert.EndsWith("_ProcurementComparisonNotes", id),
            id => Assert.EndsWith("_ProcurementLegacyParityRights", id),
            id => Assert.EndsWith("_ProcurementNormStructure", id),
            id => Assert.EndsWith("_ProcurementSupplierOrders", id),
            id => Assert.EndsWith("_ProcurementOrderChecklist", id),
            id => Assert.EndsWith("_ProcurementOrderNotices", id));
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        await using var connection = new NpgsqlConnection(target.ConnectionString);
        await connection.OpenAsync();
        await using var namespaces = new NpgsqlCommand("""
            SELECT count(*) FROM pg_catalog.pg_namespace
            WHERE nspname IN ('identity','sales','organization','notifications')
            """, connection);
        Assert.Equal(0L, await namespaces.ExecuteScalarAsync());
        await using var history = new NpgsqlCommand("""
            SELECT count(*) FROM procurement."__ProcurementMigrationsHistory"
            """, connection);
        Assert.Equal((long)applied.Length, await history.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Cli_rejects_unsafe_host_and_an_unmarked_local_database()
    {
        using var output = new StringWriter();
        var ticket = JsonSerializer.Serialize(new { host = "localhost", port = 5432,
            database = "intech_foundation", targetId = Guid.NewGuid(), password = "synthetic" });
        Assert.Equal(2, await ProcurementMigrationCli.Run(new StringReader(ticket), output));
        Assert.Contains("procurement_target_rejected", output.ToString());

        var target = await fixture.CreateDatabase(mark: false);
        Assert.Equal(2, await target.Migrate());
        await using var connection = new NpgsqlConnection(target.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT to_regnamespace('procurement') IS NULL", connection);
        Assert.Equal(true, await command.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Upgrade_keeps_existing_schema_constraints_indexes_histories_and_rows()
    {
        var target = await fixture.CreateDatabase();
        var options = new DbContextOptionsBuilder<FoundationDbContext>().UseNpgsql(target.ConnectionString).Options;
        await using var core = new FoundationDbContext(options);
        await core.Database.MigrateAsync();
        var company = new Company { Code = "PROC-T", Name = "Synthetic company" };
        core.Companies.Add(company);
        await core.SaveChangesAsync();

        await using var sales = new SalesDbContext(new DbContextOptionsBuilder<SalesDbContext>().UseNpgsql(target.ConnectionString,
            postgres => postgres.MigrationsHistoryTable("__SalesMigrationsHistory", "sales")).Options);
        await sales.Database.MigrateAsync();
        sales.Customers.Add(new Customer { CompanyId = company.Id, Name = "Synthetic Sales",
            NormalizedName = "SYNTHETIC SALES", LegacyId = "synthetic-customer" });
        await sales.SaveChangesAsync();

        await using var notifications = new NotificationDbContext(new DbContextOptionsBuilder<NotificationDbContext>()
            .UseNpgsql(target.ConnectionString, postgres => postgres.MigrationsHistoryTable("__NotificationMigrationsHistory", "notifications")).Options);
        await notifications.Database.MigrateAsync();
        var baseline = await Fingerprint(target.ConnectionString);
        Assert.Equal(0, await target.Migrate());
        Assert.Equal(0, await target.Migrate());
        var after = await Fingerprint(target.ConnectionString);
        Assert.Equal(baseline, after);
        Assert.Equal("Synthetic Sales", await sales.Customers.Select(customer => customer.Name).SingleAsync());
    }

    [Fact]
    public async Task Host_resolves_context_without_startup_ddl_and_requires_password_change()
    {
        var target = await fixture.CreateDatabase();
        var secret = Guid.NewGuid().ToString("N");
        await using var core = new FoundationDbContext(new DbContextOptionsBuilder<FoundationDbContext>()
            .UseNpgsql(target.ConnectionString).Options);
        await core.Database.MigrateAsync();
        await CoreBootstrap.CreateAsync(core, "procurement-editor", secret, "Test");

        await using var host = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseEnvironment("Test").ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Postgres"] = target.ConnectionString,
                    ["Redis:Enabled"] = "false"
                })));
        using var client = host.CreateClient();
        using var scope = host.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ProcurementDbContext>();
        Assert.Empty(await context.Database.GetAppliedMigrationsAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/procurement/projects")).StatusCode);
        await CoreFixture.Csrf(client);
        var response = await client.PostAsJsonAsync("/api/auth/login", new { username = "procurement-editor", password = secret });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var blocked = await client.GetAsync("/api/procurement/projects");
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        var body = await blocked.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("password_change_required", body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Scope_constraints_reject_receipt_line_from_another_revision()
    {
        var target = await fixture.CreateDatabase();
        Assert.Equal(0, await target.Migrate());
        await using var db = target.Context();
        var project = NewProject();
        var proposal = new Proposal { Id = Guid.NewGuid(), ProjectId = project.Id };
        var first = new ProposalRevision { Id = Guid.NewGuid(), ProposalId = proposal.Id, Revision = 1 };
        var second = new ProposalRevision { Id = Guid.NewGuid(), ProposalId = proposal.Id, Revision = 2 };
        var quantity = 123456.12345678m;
        var line = new ProposalLine { Id = Guid.NewGuid(), RevisionId = first.Id, Position = 0,
            Description = "Synthetic material", RequestedQuantity = quantity };
        var receipt = new Receipt { Id = Guid.NewGuid(), ProposalRevisionId = second.Id };
        db.AddRange(project, proposal, first, second, line, receipt);
        await db.SaveChangesAsync();

        Assert.Equal(quantity, await db.Set<ProposalLine>().Select(row => row.RequestedQuantity).SingleAsync());
        db.Add(new ReceiptLine
        {
            ReceiptId = receipt.Id, ProposalRevisionId = second.Id, ProposalLineId = line.Id
        });
        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, Assert.IsType<PostgresException>(failure.InnerException).SqlState);
    }

    [Fact]
    public async Task Lineage_and_receipts_prevent_duplicates_and_history_is_append_only()
    {
        var target = await fixture.CreateDatabase();
        Assert.Equal(0, await target.Migrate());
        await using var db = target.Context();
        SourceRecord Record() => new()
        {
            Id = Guid.NewGuid(), SourceSystem = "legacy", SourceDataset = "fixture", Generation = "1",
            Collection = "proposals", ExternalId = "p-1", SourceVersion = "7", ObservedAt = DateTimeOffset.UtcNow,
            Disposition = "imported"
        };
        var source = Record();
        var link = new SourceLink { SourceRecordId = source.Id, TargetKind = "proposal", TargetId = Guid.NewGuid() };
        db.AddRange(source, link);
        await db.SaveChangesAsync();
        Assert.Single(await db.Set<SourceLink>().Where(row => row.SourceRecordId == source.Id).ToListAsync());
        db.Add(Record());
        var duplicate = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(duplicate.InnerException).SqlState);
        db.ChangeTracker.Clear();
        var mutation = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Set<SourceRecord>().Where(record => record.Id == source.Id)
                .ExecuteUpdateAsync(updates => updates.SetProperty(record => record.Disposition, "rewritten")));
        Assert.Equal(PostgresErrorCodes.CheckViolation, mutation.SqlState);
        Assert.Equal("imported", await db.Set<SourceRecord>().Select(record => record.Disposition).SingleAsync());
    }

    [Fact]
    public async Task Optimistic_concurrency_rejects_stale_project_updates()
    {
        var target = await fixture.CreateDatabase();
        Assert.Equal(0, await target.Migrate());
        await using var first = target.Context();
        await using var second = target.Context();
        var project = NewProject();
        first.Add(project);
        await first.SaveChangesAsync();
        var stale = await second.Set<Project>().SingleAsync();
        project.Name = "Version one";
        await first.SaveChangesAsync();
        Assert.Equal(1, project.Version);
        stale.Name = "Stale";
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
        Assert.Equal("Version one", await first.Set<Project>().AsNoTracking().Select(row => row.Name).SingleAsync());
    }

    [Fact]
    public async Task Duplicate_payment_intent_rolls_back_posting_and_ledger_together()
    {
        var target = await fixture.CreateDatabase();
        Assert.Equal(0, await target.Migrate());
        await using var db = target.Context();
        var project = NewProject();
        var proposal = new Proposal { Id = Guid.NewGuid(), ProjectId = project.Id };
        var proposalRevision = new ProposalRevision { Id = Guid.NewGuid(), ProposalId = proposal.Id, Revision = 1 };
        var evaluation = new Evaluation { Id = Guid.NewGuid(), ProposalId = proposal.Id };
        var evaluationRevision = new EvaluationRevision { Id = Guid.NewGuid(), EvaluationId = evaluation.Id,
            ProposalId = proposal.Id, ProposalRevisionId = proposalRevision.Id, Revision = 1 };
        var request = new PaymentRequest { Id = Guid.NewGuid() };
        var revision = new PaymentRequestRevision { Id = Guid.NewGuid(), RequestId = request.Id, Revision = 1,
            SupplierSnapshot = "Synthetic supplier", Kind = "thanh-toan" };
        var line = new PaymentRequestLine { Id = Guid.NewGuid(), RevisionId = revision.Id,
            EvaluationRevisionId = evaluationRevision.Id, Amount = 123.12345678m };
        db.AddRange(project, proposal, proposalRevision, evaluation, evaluationRevision, request, revision, line);
        await db.SaveChangesAsync();
        var posting = new PaymentPosting { Id = Guid.NewGuid(), RequestId = request.Id, RequestRevisionId = revision.Id,
            RecordedBy = Guid.NewGuid(), RecordedAt = DateTimeOffset.UtcNow };
        PaymentEntry Entry() => new() { Id = Guid.NewGuid(), PostingId = posting.Id, RequestRevisionId = revision.Id,
            RequestLineId = line.Id, EvaluationRevisionId = evaluationRevision.Id, Amount = line.Amount };
        db.AddRange(posting, Entry(), Entry());
        var duplicate = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(duplicate.InnerException).SqlState);
        db.ChangeTracker.Clear();
        Assert.Empty(await db.Set<PaymentPosting>().ToListAsync());
        Assert.Empty(await db.Set<PaymentEntry>().ToListAsync());
        db.AddRange(posting, Entry());
        await db.SaveChangesAsync();
        Assert.Equal(line.Amount, await db.Set<PaymentEntry>().Select(x => x.Amount).SingleAsync());
        Assert.Single(await db.Set<PaymentPosting>().ToListAsync());
    }

    private static Project NewProject() => new()
    {
        Id = Guid.NewGuid(), CompanyId = Guid.NewGuid(), Code = "FIXTURE", Name = "Synthetic project"
    };

    private static async Task<string[]> Fingerprint(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        var tableNames = new List<string>();
        var snapshot = new List<string>();
        await using (var tableQuery = new NpgsqlCommand("""
            SELECT quote_ident(table_schema) || '.' || quote_ident(table_name)
            FROM information_schema.tables
            WHERE table_schema NOT IN ('information_schema', 'pg_catalog', 'procurement')
              AND table_type = 'BASE TABLE'
            ORDER BY table_schema, table_name
            """, connection))
        await using (var results = await tableQuery.ExecuteReaderAsync())
            while (await results.ReadAsync()) tableNames.Add(results.GetString(0));

        foreach (var table in tableNames)
        {
            await using var rows = new NpgsqlCommand(
                $"SELECT COALESCE(jsonb_agg(to_jsonb(t) ORDER BY to_jsonb(t)::text)::text,'[]') FROM {table} AS t", connection);
            snapshot.Add(table + ":" + (string?)await rows.ExecuteScalarAsync());
        }

        await using var structures = new NpgsqlCommand("""
            SELECT format('%s.%s.%s:%s:%s:%s', table_schema, table_name, column_name, data_type, column_default, is_nullable)
            FROM information_schema.columns
            WHERE table_schema NOT IN ('information_schema', 'pg_catalog', 'procurement')
            UNION ALL
            SELECT indexdef FROM pg_indexes
            WHERE schemaname NOT IN ('information_schema', 'pg_catalog', 'procurement')
            UNION ALL
            SELECT format('%s.%s:%s', n.nspname,c.relname,pg_get_constraintdef(k.oid))
            FROM pg_constraint k JOIN pg_class c ON k.conrelid = c.oid JOIN pg_namespace n ON c.relnamespace = n.oid
            WHERE n.nspname NOT IN ('information_schema', 'pg_catalog', 'procurement')
            ORDER BY 1
            """, connection);
        await using var structuralRows = await structures.ExecuteReaderAsync();
        while (await structuralRows.ReadAsync()) snapshot.Add(structuralRows.GetString(0));
        return [.. snapshot];
    }
}
