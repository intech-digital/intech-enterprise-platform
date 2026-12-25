using System.Security.Cryptography;
using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Core.CoreAuthEndpoints;
using static Intech.Api.Core.CoreAdminEndpoints;

namespace Intech.Api.Core;

public sealed record FilePolicyInput(int MaxUploadBytes, string[] AllowedTypes);
public static class CoreStorageEndpoints
{
    public static readonly string[] Types = ["application/pdf", "image/png", "image/jpeg"];
    public static void MapCoreStorage(this WebApplication app)
    {
        var core = app.MapGroup("/api/core").RequireAuthorization("Admin");
        core.MapGet("/settings/file-policy", async (Guid? companyId, FoundationDbContext db, HttpContext ctx) => {
            await SettingScope(db, ctx, companyId); var s = await db.FilePolicies.SingleOrDefaultAsync(s => s.CompanyId == companyId);
            return Results.Ok(new { companyId, maxUploadBytes = s?.MaxUploadBytes ?? 3 * 1024 * 1024, allowedTypes = s?.AllowedTypes ?? Types, version = s?.Version ?? 0 });
        });
        core.MapPut("/settings/file-policy", async (Guid? companyId, FilePolicyInput input, FoundationDbContext db, HttpContext ctx) => {
            await SettingScope(db, ctx, companyId);
            if (input.MaxUploadBytes is < 1024 or > 3 * 1024 * 1024 || input.AllowedTypes is null || input.AllowedTypes.Length == 0 || input.AllowedTypes.Distinct().Count() != input.AllowedTypes.Length || input.AllowedTypes.Any(t => !Types.Contains(t))) throw new CoreFault(400, "Chính sách file không hợp lệ");
            var s = await db.FilePolicies.SingleOrDefaultAsync(s => s.CompanyId == companyId); Match(ctx, s?.Version ?? 0);
            if (s is null) { s = new FilePolicySetting { CompanyId = companyId }; db.FilePolicies.Add(s); }
            s.MaxUploadBytes = input.MaxUploadBytes; s.AllowedTypes = input.AllowedTypes; Audit(db, ctx, "file_policy_updated", "setting", s.Id, company: companyId); await db.SaveChangesAsync();
            return Results.Ok(new { s.CompanyId, s.MaxUploadBytes, s.AllowedTypes, s.Version });
        });
        core.MapGet("/files", async (FoundationDbContext db, HttpContext ctx) => {
            var a = await Current(db, ctx); var grants = await Grants(db, a.Id);
            return Results.Ok((await db.Files.Where(f => f.ResourceType == "core-admin").OrderByDescending(f => f.UpdatedAt).Take(500).ToArrayAsync()).Where(f => f.CompanyId is Guid company && CorePolicy.CanResource(a, grants, company, f.BusinessUnitId, f.OwnerId, false)).Select(View));
        });
        core.MapPost("/files", async (Guid companyId, Guid? businessUnitId, FoundationDbContext db, IServiceProvider services, HttpContext ctx) => {
            var a = await Current(db, ctx); Demand(CorePolicy.InScope(a, await Grants(db, a.Id), companyId, businessUnitId));
            if (!await db.Companies.AnyAsync(c => c.Id == companyId && c.Active) || (businessUnitId != null && !await db.BusinessUnits.AnyAsync(u => u.Id == businessUnitId && u.CompanyId == companyId && u.Active))) throw new CoreFault(400, "Phạm vi file không hợp lệ");
            var globalPolicy = await db.FilePolicies.SingleOrDefaultAsync(s => s.CompanyId == null) ?? new FilePolicySetting();
            var companyPolicy = await db.FilePolicies.SingleOrDefaultAsync(s => s.CompanyId == companyId);
            var policy = new FilePolicySetting { MaxUploadBytes = Math.Min(globalPolicy.MaxUploadBytes, companyPolicy?.MaxUploadBytes ?? globalPolicy.MaxUploadBytes), AllowedTypes = companyPolicy is null ? globalPolicy.AllowedTypes : globalPolicy.AllowedTypes.Intersect(companyPolicy.AllowedTypes).ToArray() };
            var type = ctx.Request.ContentType?.Split(';')[0] ?? "";
            if (!policy.AllowedTypes.Contains(type) || ctx.Request.ContentLength > policy.MaxUploadBytes) throw new CoreFault(413, "Loại file hoặc dung lượng không được phép");
            using var memory = new MemoryStream(); var chunk = new byte[8192]; int read;
            while ((read = await ctx.Request.Body.ReadAsync(chunk, ctx.RequestAborted)) > 0) { if (memory.Length + read > policy.MaxUploadBytes) throw new CoreFault(413, "File quá lớn"); memory.Write(chunk, 0, read); }
            var bytes = memory.ToArray(); if (!ValidMagic(bytes, type)) throw new CoreFault(400, "Nội dung file không khớp loại khai báo");
            var filename = Path.GetFileName(Uri.UnescapeDataString(ctx.Request.Headers["X-File-Name"].ToString()).Replace('\\', '/'));
            if (string.IsNullOrWhiteSpace(filename) || filename.Length > 128 || filename.Any(char.IsControl)) throw new CoreFault(400, "Tên file không hợp lệ");
            var storage = ResolveStorage(services);
            var file = new StoredFile { OwnerId = a.Id, CompanyId = companyId, BusinessUnitId = businessUnitId, ObjectKey = "core-admin/" + Guid.NewGuid().ToString("N"), Name = filename, ContentType = type, Bytes = bytes.Length, Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)) };
            db.Files.Add(file); Audit(db, ctx, "file_upload_started", "file", file.Id, company: companyId); await db.SaveChangesAsync();
            try
            {
                memory.Position = 0; await storage.PutAsync(file.ObjectKey, memory, type, ctx.RequestAborted);
                using var verification = new BoundedMemoryStream(file.Bytes); await storage.CopyToAsync(file.ObjectKey, verification, ctx.RequestAborted);
                if (verification.Length != file.Bytes || Convert.ToHexStringLower(SHA256.HashData(verification.ToArray())) != file.Sha256) throw new IOException("Checksum verification failed.");
                file.State = "Ready"; Audit(db, ctx, "file_uploaded", "file", file.Id, company: companyId); await db.SaveChangesAsync();
                return Results.Ok(View(file));
            }
            catch
            {
                var cleanup = true;
                try { using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5)); await storage.DeleteAsync(file.ObjectKey, timeout.Token); } catch { cleanup = false; }
                // Database outage can leave Pending; the explicit reconciliation endpoint owns recovery.
                db.ChangeTracker.Clear();
                try { var pending = await db.Files.FindAsync(file.Id); if (pending is not null) { pending.State = cleanup ? "Failed" : "Orphaned"; Audit(db, ctx, "file_upload_failed", "file", file.Id, "failed", companyId); await db.SaveChangesAsync(); } } catch { }
                throw new CoreFault(503, "Không lưu được file; đã ghi nhận để đối soát");
            }
        });
        core.MapGet("/files/{id:guid}/content", async (Guid id, bool? inline, FoundationDbContext db, IServiceProvider services, HttpContext ctx) => {
            var file = await Authorized(db, ctx, id); if (file.State != "Ready") throw new CoreFault(409, "File chưa sẵn sàng hoặc đã lưu trữ");
            using var memory = new BoundedMemoryStream(file.Bytes); await ResolveStorage(services).CopyToAsync(file.ObjectKey, memory, ctx.RequestAborted); var bytes = memory.ToArray();
            if (bytes.Length != file.Bytes || Convert.ToHexStringLower(SHA256.HashData(bytes)) != file.Sha256) throw new CoreFault(409, "Checksum file không khớp; cần đối soát");
            return AttachmentContent(ctx, file, bytes, inline == true);
        });
        core.MapDelete("/files/{id:guid}", async (Guid id, FoundationDbContext db, IServiceProvider services, HttpContext ctx) => {
            var file = await Authorized(db, ctx, id); Match(ctx, file.Version);
            file.State = "DeletePending"; Audit(db, ctx, "file_archive_requested", "file", id, company: file.CompanyId); await db.SaveChangesAsync();
            try { await ResolveStorage(services).DeleteAsync(file.ObjectKey, ctx.RequestAborted); }
            catch { throw new CoreFault(503, "Đang chờ xóa object; cần thử đối soát lại"); }
            file.State = "Archived"; Audit(db, ctx, "file_archived", "file", id, company: file.CompanyId); await db.SaveChangesAsync(); return Results.NoContent();
        });
        core.MapPost("/files/{id:guid}/reconcile", async (Guid id, FoundationDbContext db, IServiceProvider services, HttpContext ctx) => {
            var file = await Authorized(db, ctx, id); Match(ctx, file.Version);
            if (file.State == "Ready") throw new CoreFault(409, "File đang sử dụng; không dọn tự động");
            await ResolveStorage(services).DeleteAsync(file.ObjectKey, ctx.RequestAborted); file.State = "Archived";
            Audit(db, ctx, "file_reconciled", "file", id, company: file.CompanyId); await db.SaveChangesAsync(); return Results.NoContent();
        });
    }

    internal static IResult AttachmentContent(HttpContext http, StoredFile file, byte[] bytes, bool inline)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        http.Response.Headers.XContentTypeOptions = "nosniff";
        var name = inline && file.ContentType is ("image/png" or "image/jpeg") ? null : file.Name;
        return Results.File(bytes, file.ContentType, name);
    }
    public static bool ValidMagic(byte[] bytes, string type) => type switch { "application/pdf" => bytes.AsSpan().StartsWith("%PDF-"u8), "image/png" => bytes.AsSpan().StartsWith(new byte[] { 137,80,78,71,13,10,26,10 }), "image/jpeg" => bytes.Length >= 3 && bytes[0] == 255 && bytes[1] == 216 && bytes[2] == 255, _ => false };
    private static object View(StoredFile f) => new { f.Id, f.Name, f.ContentType, f.Bytes, f.Sha256, f.State, f.OwnerId, f.CompanyId, f.BusinessUnitId, f.Version, resourceType = "core-admin" };
    private static IObjectStorage ResolveStorage(IServiceProvider services) { try { return services.GetRequiredService<IObjectStorage>(); } catch { throw new CoreFault(503, "Storage runtime chưa được cấu hình hoặc xác minh"); } }
    private static async Task<StoredFile> Authorized(FoundationDbContext db, HttpContext ctx, Guid id)
    { var f = await db.Files.SingleOrDefaultAsync(f => f.Id == id && f.ResourceType == "core-admin") ?? throw new CoreFault(404, "Không tìm thấy file"); var a = await Current(db, ctx); Demand(f.CompanyId is Guid company && CorePolicy.CanResource(a, await Grants(db, a.Id), company, f.BusinessUnitId, f.OwnerId, false)); return f; }
    private static async Task SettingScope(FoundationDbContext db, HttpContext ctx, Guid? company)
    { var a = await Current(db, ctx); if (company is null) Demand(a.Role == "director"); else { Demand(CorePolicy.InScope(a, await Grants(db, a.Id), company.Value, null)); if (!await db.Companies.AnyAsync(c => c.Id == company && c.Active)) throw new CoreFault(400, "Công ty không hợp lệ"); } }
}
