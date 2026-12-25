using System.Security.Cryptography;
using Intech.Api.Core;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Procurement.Domain;
using Intech.Procurement.Persistence;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Procurement.ProcurementCommandContext;

namespace Intech.Api.Procurement;

internal static partial class ProcurementDocuments
{
    private static void MapAccountSignatures(RouteGroupBuilder group)
    {
        var signatures = group.MapGroup("/my-signatures");
        signatures.MapGet("", ListAccountSignatures);
        signatures.MapPost("", ReserveAccountSignature);
        signatures.MapPut("/{id:guid}/content", UploadAccountSignature);
        signatures.MapGet("/{id:guid}/content", ReadAccountSignature);
        signatures.MapPost("/{id:guid}/abandon", AbandonAccountSignature);
    }

    private static IQueryable<StoredFile> AccountSignatures(FoundationDbContext core, Guid actor) =>
        core.Files.Where(row => row.OwnerId == actor && row.ResourceType == StoredFile.AccountSignatureResource);

    private static async Task<IResult> ListAccountSignatures(HttpContext http, ProcurementAccess access,
        ProcurementDbContext db, FoundationDbContext core, CancellationToken ct)
    {
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        var saved = await AccountSignatures(core, actor).Where(row => row.State == "Ready" || row.State == "Pending")
            .OrderByDescending(row => row.State == "Pending").ThenByDescending(row => row.UpdatedAt).ThenBy(row => row.Id)
            .Take(100).Select(row => new AccountSignatureRow(row.Id, row.Name, row.ContentType,
                row.Bytes, row.State, row.Version, row.UpdatedAt, null)).ToArrayAsync(ct);
        var projects = await access.ProjectIds(http.User, ProcurementAction.SignatureWrite, ct);
        var links = await db.Set<ProcurementDocument>().Where(row => projects.Contains(row.ProjectId)
            && row.TargetId == actor && row.Kind == "signature" && row.ArchivedAt == null)
            .OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id).Take(100).ToDictionaryAsync(row => row.Id, ct);
        var ids = links.Keys.ToArray();
        var previous = await core.Files.Where(row => ids.Contains(row.Id) && row.OwnerId == actor
            && row.ResourceType == ProcurementApprovalAccess.SignatureResource && row.State == "Ready" && ImageTypes.Contains(row.ContentType))
            .OrderByDescending(row => row.UpdatedAt).ThenBy(row => row.Id).ToArrayAsync(ct);
        return Results.Ok(saved.Concat(previous.Select(row => new AccountSignatureRow(row.Id, row.Name, row.ContentType,
            row.Bytes, row.State, row.Version, row.UpdatedAt, links[row.Id].ProjectId))));
    }

    private static Task<IResult> ReserveAccountSignature(CreateDocument input, HttpContext http, ProcurementCommands commands)
    {
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        return commands.Run(http, "signature.account.reserve", actor, input, AuthorizeAccountSignature, async c =>
        {
            var name = Text(input.Name, 128);
            Require(name.IndexOfAny(['/', '\\', ':']) < 0 && !name.Any(char.IsControl), "invalid_document_name");
            Require(ImageTypes.Contains(input.ContentType), "invalid_document_type", 415);
            Require(input.Bytes is > 0 and <= MaxBytes, "invalid_document_size", 413);
            await CheckPolicy(c, null, input.ContentType, input.Bytes);
            Require(await AccountSignatures(c.Core, actor).CountAsync(row => row.State == "Pending", c.Ct) < 20, "document_limit", 409);
            var id = Guid.NewGuid();
            c.Core.Files.Add(new StoredFile { Id = id, OwnerId = actor, ResourceType = StoredFile.AccountSignatureResource,
                ObjectKey = "procurement/account-signatures/" + id.ToString("N"), Name = name, ContentType = input.ContentType, Bytes = input.Bytes });
            return new(id, Version: 1, State: "Pending");
        });
    }

    private static async Task<IResult> UploadAccountSignature(Guid id, HttpContext http, ProcurementCommands commands,
        FoundationDbContext core, CancellationToken ct)
    {
        var actor = ProcurementAccess.Subject(http.User)!.Value;
        if (!await AccountSignatures(core, actor).AnyAsync(row => row.Id == id, ct)) return Results.NotFound();
        if (http.Request.ContentLength > MaxBytes) return Results.StatusCode(413);
        using var upload = new BoundedMemoryStream(MaxBytes);
        try { await http.Request.Body.CopyToAsync(upload, ct); }
        catch (IOException) { return Results.StatusCode(413); }
        var bytes = upload.ToArray();
        var digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
        return await commands.Run(http, "signature.account.upload", id, new { digest },
            async c => { await AuthorizeAccountSignature(c); await OwnAccountSignature(c, id); }, async c =>
            {
                var asset = await LockAccountSignature(c, id);
                Require(asset.State == "Pending", "document_not_pending", 409);
                await StoreContent(c, http, asset, bytes, digest);
                return new(id, Version: asset.Version + 1, State: "Ready");
            });
    }

    private static async Task<IResult> ReadAccountSignature(Guid id, bool? inline, HttpContext http, FoundationDbContext core, CancellationToken ct)
    {
        var asset = await AccountSignatures(core, ProcurementAccess.Subject(http.User)!.Value).AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == id, ct);
        return await Download(http, asset, inline == true, ct);
    }

    private static Task<IResult> AbandonAccountSignature(Guid id, ArchiveDocument input, HttpContext http, ProcurementCommands commands) =>
        commands.Run(http, "signature.account.abandon", id, input,
            async c => { await AuthorizeAccountSignature(c); await OwnAccountSignature(c, id); }, async c =>
            {
                var asset = await LockAccountSignature(c, id);
                Require(input.Confirm && asset.State == "Pending", "document_not_pending", 409);
                Require(asset.Version == input.ExpectedVersion, "stale_version", 412);
                try { await Storage(http).DeleteAsync(asset.ObjectKey, c.Ct); }
                catch (Exception error) when (error is not OperationCanceledException)
                { throw new ProcurementCommandFault(503, "document_cleanup_incomplete"); }
                asset.State = "Archived";
                return new(id, Version: asset.Version + 1, State: "Archived");
            });

    private static async Task AuthorizeAccountSignature(ProcurementCommandContext c) =>
        Require(await c.Access.HasModule(c.Actor, c.Ct), "resource_not_found", 404);

    private static async Task OwnAccountSignature(ProcurementCommandContext c, Guid id) =>
        Require(await AccountSignatures(c.Core, c.UserId).AnyAsync(row => row.Id == id, c.Ct), "resource_not_found", 404);

    private static async Task<StoredFile> LockAccountSignature(ProcurementCommandContext c, Guid id)
    {
        var rows = await c.Core.Files.FromSqlInterpolated(
            $"SELECT * FROM storage.objects WHERE \"Id\" = {id} AND \"OwnerId\" = {c.UserId} AND \"ResourceType\" = {StoredFile.AccountSignatureResource} FOR UPDATE")
            .ToArrayAsync(c.Ct);
        return rows.Single();
    }

    private sealed record AccountSignatureRow(Guid Id, string Name, string ContentType, long Bytes, string State,
        long Version, DateTimeOffset CreatedAt, Guid? LegacyProjectId)
    {
        public bool Own => true;
    }
}
