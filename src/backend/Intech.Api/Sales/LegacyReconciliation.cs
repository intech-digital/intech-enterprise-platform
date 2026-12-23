using System.Data.Common;
using System.Text.Json;
using Intech.Sales.Application;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Sales;

internal static class LegacyReconciliation
{
    internal sealed record Entry(Guid Id, string Category, string Name, string Company, string Owner,
        string Customer, string Stage, string Amount, string[] Reasons, JsonElement Details, bool Imported);

    internal static async Task<IResult> List(HttpContext context, SalesDbContext db, int page = 1, int size = 20)
    {
        var actor = await SalesEndpoints.Actor(context);
        if (actor.User.Role != "director") return Results.Forbid();
        SalesService.Bounds(page, size);

        var cancellation = context.RequestAborted;
        await db.Database.OpenConnectionAsync(cancellation);
        try
        {
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = "SELECT pg_catalog.to_regclass('sales.legacy_reconciliation') IS NOT NULL";
            if (await command.ExecuteScalarAsync(cancellation) is not true)
                return Results.Ok(new Page<Entry>(page, size, 0, []));

            command.CommandText = """
                WITH reconciled AS (
                    SELECT review.*,
                           CASE WHEN review.category = 'customer'
                                THEN EXISTS (SELECT 1 FROM sales.customers WHERE "Id" = review.id AND "LegacyId" IS NOT NULL)
                                WHEN review.category = 'opportunity'
                                THEN EXISTS (SELECT 1 FROM sales.opportunities WHERE "Id" = review.id AND "LegacyId" IS NOT NULL)
                                ELSE FALSE END AS imported
                    FROM sales.legacy_reconciliation AS review
                )
                SELECT id, category, name, company, owner_label, customer_label, stage, amount, reasons, details::text, imported,
                       (SELECT count(*)::int FROM reconciled)
                FROM (SELECT 1) AS tally
                LEFT JOIN LATERAL (
                    SELECT id, category, name, company, owner_label, customer_label, stage, amount, reasons, details, imported
                    FROM reconciled
                    ORDER BY imported, category, name, id
                    LIMIT @size OFFSET @offset
                ) AS entries ON TRUE
                ORDER BY imported, category, name, id
                """;
            AddParameter(command, "size", size);
            AddParameter(command, "offset", ((long)page - 1) * size);

            await using var reader = await command.ExecuteReaderAsync(cancellation);
            var entries = new List<Entry>();
            var total = 0;
            while (await reader.ReadAsync(cancellation))
            {
                total = reader.GetInt32(11);
                if (reader.IsDBNull(0)) break;
                entries.Add(new Entry(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                    reader.GetString(4), reader.GetString(5), reader.GetString(6), reader.GetString(7),
                    reader.GetFieldValue<string[]>(8), JsonSerializer.Deserialize<JsonElement>(reader.GetString(9)), reader.GetBoolean(10)));
            }
            return Results.Ok(new Page<Entry>(page, size, total, entries));
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
