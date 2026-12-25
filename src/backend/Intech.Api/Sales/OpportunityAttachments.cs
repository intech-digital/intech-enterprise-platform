using Intech.Api.Core;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Application;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Sales;

public static class OpportunityAttachments
{
    private const string Resource = "sales-opportunity-attachment";
    private static readonly string[] Stages = ["moi", "khao_sat", "bao_gia", "cham_soc", "thuong_thao", "ket_thuc"];
    private sealed record Target(Guid? CompanyId, Guid? UnitId, long Version);
    private sealed record AttachmentView(Guid Id, string Stage, string Name, string ContentType, long Bytes, string State, long Version);

    public static void MapOpportunityAttachments(this WebApplication app)
    {
        foreach (var draft in new[] { false, true })
        {
            var routes = app.MapGroup(draft ? "/api/sales/drafts/{id:guid}/attachments" : "/api/sales/opportunities/{id:guid}/attachments")
                .RequireAuthorization().WithTags("Opportunity attachments");
            routes.MapGet("", async (Guid id, string? stage, SalesService sales, OpportunityDrafts drafts,
                SalesDbContext db, FoundationDbContext core, HttpContext c) =>
            {
                var target = await Authorize(id, draft, sales, drafts, await SalesEndpoints.Actor(c), false);
                if (stage != null) ValidateStage(stage, draft);
                var files = Records(db, id, draft).Where(row => stage == null || row.Stage == stage);
                var items = await (from row in files
                                   join f in db.Set<StoredFile>() on row.FileId equals f.Id
                                   where f.ResourceType == Resource && f.State != "Archived" && f.State != "Failed"
                                   orderby f.UpdatedAt descending, f.Id
                                   select new AttachmentView(f.Id, row.Stage, f.Name, f.ContentType, f.Bytes, f.State, f.Version))
                    .ToArrayAsync(c.RequestAborted);
                if (target.CompanyId is not Guid company) return Results.Ok(new { items, maxBytes = 0, allowedTypes = Array.Empty<string>() });
                var policy = await SalesFiles.Policy(core, company, c.RequestAborted);
                return Results.Ok(new { items, maxBytes = policy.MaxBytes, allowedTypes = policy.Types });
            });
            routes.MapPost("", (Guid id, string? stage, SalesService sales, OpportunityDrafts drafts,
                SalesDbContext db, FoundationDbContext core, HttpContext c) => Upload(id, draft, stage ?? "moi", sales, drafts, db, core, c));
            routes.MapGet("/{fileId:guid}/content", async (Guid id, Guid fileId, bool? inline, SalesService sales, OpportunityDrafts drafts,
                SalesDbContext db, HttpContext c) =>
            {
                await Authorize(id, draft, sales, drafts, await SalesEndpoints.Actor(c), false);
                var file = await Find(db, id, draft, fileId, c.RequestAborted);
                if (file.State != "Ready") throw new SalesFault(409, "file_not_ready", "Tệp chưa sẵn sàng để tải xuống.");
                var storage = SalesFiles.Storage(c);
                using var bytes = new BoundedMemoryStream(file.Bytes);
                using var deadline = Deadline(c);
                try { await storage.CopyToAsync(file.ObjectKey, bytes, deadline.Token); }
                catch { throw Unavailable(); }
                var result = bytes.ToArray();
                if (result.Length != file.Bytes || SalesFiles.Hash(result) != file.Sha256)
                    throw new SalesFault(409, "file_checksum", "Tệp không còn khớp với bản đã tải lên.");
                return CoreStorageEndpoints.AttachmentContent(c, file, result, inline == true);
            });
            routes.MapDelete("/{fileId:guid}", (Guid id, Guid fileId, SalesService sales, OpportunityDrafts drafts,
                SalesDbContext db, HttpContext c) => Remove(id, draft, fileId, sales, drafts, db, c));
        }
    }

    private static async Task<IResult> Upload(Guid id, bool draft, string stage, SalesService sales, OpportunityDrafts drafts,
        SalesDbContext db, FoundationDbContext core, HttpContext c)
    {
        ValidateStage(stage, draft);
        var actor = await SalesEndpoints.Actor(c);
        var target = await Authorize(id, draft, sales, drafts, actor, true);
        if (target.CompanyId is not Guid company) throw new SalesFault(409, "file_company", "Chọn công ty trước khi đính kèm tệp.");
        var storage = SalesFiles.Storage(c);
        var (name, type, bytes) = await SalesFiles.ReadUpload(core, company, c);
        var extension = Path.GetExtension(name).ToLowerInvariant();
        if ((type, extension) is not (("application/pdf", ".pdf") or ("image/png", ".png") or ("image/jpeg", ".jpeg" or ".jpg")))
            throw new SalesFault(400, "file_extension", "Phần mở rộng phải khớp với định dạng ảnh JPG, PNG hoặc PDF.");
        var file = new StoredFile
        {
            ResourceType = Resource, OwnerId = actor.User.Id, CompanyId = company, BusinessUnitId = target.UnitId,
            ObjectKey = Resource + "/" + Guid.NewGuid().ToString("N"), Name = name, ContentType = type,
            Bytes = bytes.Length, Sha256 = SalesFiles.Hash(bytes),
        };
        var ct = c.RequestAborted;
        db.ChangeTracker.Clear();
        await using (var reserve = await db.Database.BeginTransactionAsync(ct))
        {
            if (draft) await OpportunityDrafts.Lock(db, id, ct);
            else await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({id.ToString()}, 905004))", ct);
            var current = await Authorize(id, draft, sales, drafts, actor, true);
            if (draft) SalesService.Match(SalesEndpoints.Version(c), current.Version);
            if (current.CompanyId != target.CompanyId || current.UnitId != target.UnitId)
                throw new SalesFault(412, "file_scope_changed", "Công ty hoặc đơn vị đã thay đổi. Hãy chọn lại tệp.");
            var count = await (from row in Records(db, id, draft)
                               join stored in db.Set<StoredFile>() on row.FileId equals stored.Id
                               where stored.State != "Archived" && stored.State != "Failed"
                               select row).CountAsync(ct);
            if (count >= 50) throw new SalesFault(409, "file_count", "Hồ sơ đã có 50 tệp. Gỡ tệp không cần dùng trước khi tải thêm.");
            db.Add(file);
            db.Attachments.Add(new OpportunityAttachment { FileId = file.Id, DraftId = draft ? id : null, OpportunityId = draft ? null : id, Stage = stage });
            Audit(db, actor, file, "opportunity_attachment_started");
            await db.SaveChangesAsync(ct);
            await reserve.CommitAsync(ct);
        }
        await using var write = await db.Database.BeginTransactionAsync(ct);
        await LockFile(db, file.Id, ct);
        await db.Entry(file).ReloadAsync(ct);
        if (file.State != "Pending") throw new SalesFault(409, "file_not_pending", "Tệp đã được gỡ khỏi hồ sơ.");
        using var deadline = Deadline(c);
        try
        {
            using var content = new MemoryStream(bytes, writable: false);
            await storage.PutAsync(file.ObjectKey, content, type, deadline.Token);
            using var verified = new BoundedMemoryStream(file.Bytes);
            await storage.CopyToAsync(file.ObjectKey, verified, deadline.Token);
            if (verified.Length != file.Bytes || SalesFiles.Hash(verified.ToArray()) != file.Sha256) throw new IOException();
        }
        catch
        {
            // Preserve the tracked row for explicit cleanup even if object storage or the client is unavailable.
            file.State = "Orphaned";
            Audit(db, actor, file, "opportunity_attachment_failed");
            await db.SaveChangesAsync(CancellationToken.None);
            await write.CommitAsync(CancellationToken.None);
            throw Unavailable();
        }
        file.State = "Ready";
        Audit(db, actor, file, "opportunity_attachment_uploaded");
        await db.SaveChangesAsync(CancellationToken.None);
        await write.CommitAsync(CancellationToken.None);
        return Results.Ok(new AttachmentView(file.Id, stage, file.Name, file.ContentType, file.Bytes, file.State, file.Version));
    }

    private static async Task<IResult> Remove(Guid id, bool draft, Guid fileId, SalesService sales, OpportunityDrafts drafts,
        SalesDbContext db, HttpContext c)
    {
        var actor = await SalesEndpoints.Actor(c);
        var ct = c.RequestAborted;
        StoredFile file;
        IObjectStorage storage;
        await using (var reserve = await db.Database.BeginTransactionAsync(ct))
        {
            if (draft) await OpportunityDrafts.Lock(db, id, ct);
            await Authorize(id, draft, sales, drafts, actor, true);
            await LockFile(db, fileId, ct);
            file = await Find(db, id, draft, fileId, ct);
            if (file.State == "Archived") return Results.NoContent();
            SalesService.Match(SalesEndpoints.Version(c), file.Version);
            storage = SalesFiles.Storage(c);
            file.State = "DeletePending";
            Audit(db, actor, file, "opportunity_attachment_remove_requested");
            await db.SaveChangesAsync(ct);
            await reserve.CommitAsync(ct);
        }
        await using var delete = await db.Database.BeginTransactionAsync(ct);
        await LockFile(db, fileId, ct);
        await db.Entry(file).ReloadAsync(ct);
        if (file.State == "Archived") return Results.NoContent();
        using var deadline = Deadline(c);
        try { await storage.DeleteAsync(file.ObjectKey, deadline.Token); }
        catch { throw Unavailable(); }
        file.State = "Archived";
        Audit(db, actor, file, "opportunity_attachment_removed");
        await db.SaveChangesAsync(CancellationToken.None);
        await delete.CommitAsync(CancellationToken.None);
        return Results.NoContent();
    }

    private static async Task<Target> Authorize(Guid id, bool draft, SalesService sales, OpportunityDrafts drafts, SalesActor actor, bool write)
    {
        if (!draft)
        {
            var deal = await sales.Opportunity(id, actor, write);
            return new(deal.CompanyId, deal.BusinessUnitId, deal.Version);
        }
        var row = await drafts.Get(id, actor);
        if (row.Discarded || row.PromotedOpportunityId != null) throw new SalesFault(404, "draft_closed", "Bản nháp đã kết thúc.");
        return new(row.CompanyId, row.BusinessUnitId, row.Version);
    }

    private static IQueryable<OpportunityAttachment> Records(SalesDbContext db, Guid id, bool draft) =>
        draft ? db.Attachments.Where(row => row.DraftId == id) : db.Attachments.Where(row => row.OpportunityId == id);

    private static async Task<StoredFile> Find(SalesDbContext db, Guid id, bool draft, Guid fileId, CancellationToken ct) =>
        await (from item in Records(db, id, draft)
               join file in db.Set<StoredFile>() on item.FileId equals file.Id
               where item.FileId == fileId && file.ResourceType == Resource
               select file).SingleOrDefaultAsync(ct) ?? throw new SalesFault(404, "file_not_found", "Không tìm thấy tệp trong hồ sơ.");

    private static void ValidateStage(string stage, bool draft)
    {
        if (!Stages.Contains(stage) || (draft && stage != "moi")) throw new SalesFault(400, "file_stage", "Giai đoạn đính kèm không hợp lệ.");
    }
    private static Task LockFile(SalesDbContext db, Guid id, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({id.ToString()}, 905003))", ct);
    private static CancellationTokenSource Deadline(HttpContext c)
    {
        var timeout = CancellationTokenSource.CreateLinkedTokenSource(c.RequestAborted);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        return timeout;
    }
    private static SalesFault Unavailable() => new(503, "attachment_storage", "Kho tệp tạm thời không phản hồi. Hãy làm mới danh sách và thử lại.");
    private static void Audit(SalesDbContext db, SalesActor actor, StoredFile file, string action) =>
        db.Add(new AuditEvent { ActorId = actor.User.Id, Action = action, ResourceType = "sales_file",
            ResourceId = file.Id, CompanyId = file.CompanyId, CorrelationId = actor.CorrelationId });
}
