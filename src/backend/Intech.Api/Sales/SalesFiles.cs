using System.Security.Cryptography;
using Intech.Api.Core;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Intech.Sales.Application;
using Intech.Sales.Domain;
using Intech.Sales.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Intech.Api.Sales;

public static class SalesFiles
{
    public static void MapSalesFiles(this WebApplication app)
    {
        var g = app.MapGroup("/api/sales/opportunities/{id:guid}/quotes/{quoteId:guid}/files").RequireAuthorization().WithTags("Sales files");
        g.MapGet("", async (Guid id, Guid quoteId, SalesService s, SalesDbContext db, HttpContext c) => { await Parent(id, quoteId, s, db, c, false); return Results.Ok(await (from r in db.QuoteFiles join f in db.Set<StoredFile>() on r.FileId equals f.Id where r.OpportunityId == id && r.QuoteId == quoteId select new { f.Id, f.Name, f.ContentType, f.Bytes, f.State, f.Version }).ToArrayAsync()); });
        g.MapPost("", Upload);
        g.MapGet("/{fileId:guid}/content", async (Guid id, Guid quoteId, Guid fileId, bool? inline, SalesService s, SalesDbContext db, HttpContext c) => {
            await Parent(id, quoteId, s, db, c, false); var f = await File(db, id, quoteId, fileId);
            if (f.State != "Ready") throw new SalesFault(409, "file_not_ready", "File chưa sẵn sàng");
            using var stream = new BoundedMemoryStream(f.Bytes); try { await Storage(c).CopyToAsync(f.ObjectKey, stream, c.RequestAborted); } catch { throw new SalesFault(503, "storage_unavailable", "Không đọc được kho file"); }
            var bytes = stream.ToArray(); if (bytes.Length != f.Bytes || Hash(bytes) != f.Sha256) throw new SalesFault(409, "file_checksum", "File cần đối soát");
            return CoreStorageEndpoints.AttachmentContent(c, f, bytes, inline == true);
        });
        g.MapDelete("/{fileId:guid}", async (Guid id, Guid quoteId, Guid fileId, SalesService s, SalesDbContext db, HttpContext c) => {
            var d = await Parent(id, quoteId, s, db, c, true); SalesService.Match(SalesEndpoints.Version(c), d.Version); var f = await File(db, id, quoteId, fileId);
            var storage = Storage(c); f.State = "DeletePending"; await s.Save(d, await SalesEndpoints.Actor(c), "quote_file_archive_requested", fileId.ToString());
            try { await storage.DeleteAsync(f.ObjectKey, c.RequestAborted); } catch { throw new SalesFault(503, "storage_unavailable", "Đang chờ xóa file; cần đối soát"); }
            f.State = "Archived"; Audit(db, c, d, f, "quote_file_archived"); await db.SaveChangesAsync(); return SalesEndpoints.View(c, d);
        });
        g.MapPost("/{fileId:guid}/reconcile", async (Guid id, Guid quoteId, Guid fileId, SalesService s, SalesDbContext db, HttpContext c) => {
            // Recovery remains possible for a soft-deleted quote; still check the opportunity and exact quote relationship.
            var d = await Parent(id, quoteId, s, db, c, true, true); SalesService.Match(SalesEndpoints.Version(c), d.Version); var f = await File(db, id, quoteId, fileId);
            if (f.State == "Ready") throw new SalesFault(409, "file_in_use", "File đang được sử dụng");
            try { await Storage(c).DeleteAsync(f.ObjectKey, c.RequestAborted); } catch { throw new SalesFault(503, "storage_unavailable", "Không đối soát được kho file"); }
            f.State = "Archived"; await s.Save(d, await SalesEndpoints.Actor(c), "quote_file_reconciled", fileId.ToString()); return SalesEndpoints.View(c, d);
        });
    }
    private static async Task<Opportunity> Parent(Guid id, Guid quote, SalesService s, SalesDbContext db, HttpContext c, bool write, bool deleted = false)
    {
        var d = await s.Opportunity(id, await SalesEndpoints.Actor(c), write);
        if (!await db.Quotes.AnyAsync(q => q.Id == quote && q.OpportunityId == id && (deleted || !q.Deleted))) throw new SalesFault(404, "quote_not_found", "Không tìm thấy báo giá"); return d;
    }
    private static async Task<StoredFile> File(SalesDbContext db, Guid id, Guid quote, Guid file) => await (from r in db.QuoteFiles join f in db.Set<StoredFile>() on r.FileId equals f.Id where r.OpportunityId == id && r.QuoteId == quote && r.FileId == file && f.ResourceType == "sales-quote" select f).SingleOrDefaultAsync() ?? throw new SalesFault(404, "file_not_found", "Không tìm thấy file");
    internal static IObjectStorage Storage(HttpContext c) { try { return c.RequestServices.GetRequiredService<IObjectStorage>(); } catch { throw new SalesFault(503, "storage_unavailable", "Kho tệp chưa sẵn sàng"); } }
    internal static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void Audit(SalesDbContext db, HttpContext c, Opportunity d, StoredFile f, string action) => db.Set<AuditEvent>().Add(new AuditEvent { ActorId = d.UpdatedBy, Action = action, ResourceType = "sales_file", ResourceId = f.Id, CompanyId = d.CompanyId, CorrelationId = c.TraceIdentifier });
    private static async Task<IResult> Upload(Guid id, Guid quoteId, SalesService s, SalesDbContext db, FoundationDbContext core, HttpContext c)
    {
        var d = await Parent(id, quoteId, s, db, c, true); SalesService.Match(SalesEndpoints.Version(c), d.Version);
        var (name, type, bytes) = await ReadUpload(core, d.CompanyId, c);
        using var memory = new MemoryStream(bytes, writable: false);
        var storage = Storage(c);
        var a = await SalesEndpoints.Actor(c); var f = new StoredFile { ResourceType = "sales-quote", OwnerId = a.User.Id, CompanyId = d.CompanyId, BusinessUnitId = d.BusinessUnitId, ObjectKey = "sales-quote/" + Guid.NewGuid().ToString("N"), Name = name, ContentType = type, Bytes = bytes.Length, Sha256 = Hash(bytes) };
        db.Set<StoredFile>().Add(f); db.QuoteFiles.Add(new QuoteFile { FileId = f.Id, OpportunityId = id, QuoteId = quoteId }); await s.Save(d, a, "quote_file_upload_started", f.Id.ToString());
        try
        {
            memory.Position = 0; await storage.PutAsync(f.ObjectKey, memory, type, c.RequestAborted); using var check = new BoundedMemoryStream(f.Bytes); await storage.CopyToAsync(f.ObjectKey, check, c.RequestAborted);
            if (check.Length != f.Bytes || Hash(check.ToArray()) != f.Sha256) throw new IOException();
            f.State = "Ready"; Audit(db, c, d, f, "quote_file_uploaded"); await db.SaveChangesAsync(); c.Response.Headers.ETag = "\"" + d.Version + "\""; return Results.Ok(new { f.Id, f.Name, f.ContentType, f.Bytes, f.State, opportunityVersion = d.Version });
        }
        catch
        {
            var cleaned = true; try { using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5)); await storage.DeleteAsync(f.ObjectKey, timeout.Token); } catch { cleaned = false; }
            db.ChangeTracker.Clear(); try { var pending = await db.Set<StoredFile>().FindAsync(f.Id); if (pending != null) { pending.State = cleaned ? "Failed" : "Orphaned"; Audit(db, c, d, pending, "quote_file_upload_failed"); await db.SaveChangesAsync(); } } catch { }
            throw new SalesFault(503, "storage_unavailable", "Không lưu được file; đã ghi nhận để đối soát");
        }
    }

    internal static async Task<(int MaxBytes, string[] Types)> Policy(FoundationDbContext core, Guid company, CancellationToken ct)
    {
        var policies = await core.FilePolicies.AsNoTracking().Where(p => p.CompanyId == null || p.CompanyId == company).ToArrayAsync(ct);
        return (policies.Select(p => p.MaxUploadBytes).Append(3 * 1024 * 1024).Min(),
            CoreStorageEndpoints.Types.Where(type => policies.All(policy => policy.AllowedTypes.Contains(type))).ToArray());
    }

    internal static async Task<(string Name, string Type, byte[] Bytes)> ReadUpload(FoundationDbContext core, Guid company, HttpContext c)
    {
        var policy = await Policy(core, company, c.RequestAborted);
        var type = c.Request.ContentType?.Split(';')[0] ?? "";
        if (!policy.Types.Contains(type) || c.Request.ContentLength > policy.MaxBytes)
            throw new SalesFault(413, "file_policy", "Loại tệp hoặc dung lượng vượt giới hạn được phép.");
        var name = Path.GetFileName(Uri.UnescapeDataString(c.Request.Headers["X-File-Name"].ToString()).Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(name) || name.Length > 128 || name.Any(char.IsControl))
            throw new SalesFault(400, "invalid_file_name", "Tên tệp không hợp lệ.");
        using var memory = new BoundedMemoryStream(policy.MaxBytes);
        try { await c.Request.Body.CopyToAsync(memory, c.RequestAborted); }
        catch (IOException) { throw new SalesFault(413, "file_too_large", "Tệp vượt dung lượng được phép."); }
        var bytes = memory.ToArray();
        if (!CoreStorageEndpoints.ValidMagic(bytes, type)) throw new SalesFault(400, "file_magic", "Nội dung không khớp định dạng tệp.");
        return (name, type, bytes);
    }
}
