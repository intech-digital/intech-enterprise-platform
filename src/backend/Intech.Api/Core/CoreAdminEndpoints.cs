using Intech.BuildingBlocks;
using Intech.BuildingBlocks.Core;
using Microsoft.EntityFrameworkCore;
using static Intech.Api.Core.CoreAuthEndpoints;

namespace Intech.Api.Core;

public sealed class CoreFault(int status, string message) : Exception(message) { public int Status { get; } = status; }
public sealed record GrantInput(Guid CompanyId, Guid? BusinessUnitId);
public sealed record UserInput(string Username, string DisplayName, string Role, bool Active, GrantInput[] Memberships, string? InitialPassword,
    EmployeeProfileInput? Profile = null);
public sealed record EmployeeProfileInput(string? EmployeeCode, string? Email, string? Phone, string? Position);
public sealed record CompanyInput(string Code, string Name, bool Active);
public sealed record UnitInput(Guid CompanyId, string Code, string Name, string Line, string Location, bool Active);
public sealed record ResetInput(string Password);

public static class CoreAdminEndpoints
{
    internal const string ArchivedAccount = "identity.account_archived";

    public static void MapCoreAdmin(this WebApplication app, bool enforceProcurementIsolation, bool procurementEnabled)
    {
        var core = app.MapGroup("/api/core").RequireAuthorization();
        core.MapAccountAdministration(enforceProcurementIsolation, procurementEnabled);
        core.MapOrganizationDirectory();
        core.MapScopedRoles(procurementEnabled);
        core.MapProjectAccess(procurementEnabled);
        core.MapAuditSearch();
        core.MapAdministrationSummary();
        core.MapGet("/companies", async (FoundationDbContext db, HttpContext ctx) => {
            var actor = await Current(db, ctx); var grants = await Grants(db, actor.Id);
            return Results.Ok((await db.Companies.OrderBy(c => c.Code).ToArrayAsync()).Where(c => actor.Role == "director" || grants.Any(g => g.CompanyId == c.Id)));
        });
        core.MapGet("/companies/{id:guid}", async (Guid id, FoundationDbContext db, HttpContext ctx) => {
            var actor = await Current(db, ctx); var grants = await Grants(db, actor.Id);
            Demand(actor.Role == "director" || grants.Any(g => g.CompanyId == id));
            return Results.Ok(await db.Companies.FindAsync(id) ?? throw new CoreFault(404, "Không tìm thấy công ty"));
        });
        core.MapPost("/companies", async (CompanyInput input, FoundationDbContext db, HttpContext ctx) => {
            var actor = await Current(db, ctx); Demand(actor.Role == "director"); ValidateCompany(input);
            var c = new Company { Code = input.Code.Trim().ToUpperInvariant(), Name = input.Name.Trim(), Active = input.Active }; db.Companies.Add(c);
            Audit(db, ctx, "company_created", "company", c.Id, company: c.Id); await db.SaveChangesAsync(); return Results.Ok(c);
        }).RequireAuthorization("Admin");
        core.MapPut("/companies/{id:guid}", async (Guid id, CompanyInput input, FoundationDbContext db, HttpContext ctx) => {
            var actor = await Current(db, ctx); Demand(CorePolicy.InScope(actor, await Grants(db, actor.Id), id, null)); ValidateCompany(input);
            var c = await db.Companies.FindAsync(id) ?? throw new CoreFault(404, "Không tìm thấy công ty"); Match(ctx, c.Version);
            if (c.Code is "ISV" or "INSTI" && c.Code != input.Code.Trim().ToUpperInvariant()) throw new CoreFault(400, "Giữ nguyên mã mapping legacy");
            c.Code = input.Code.Trim().ToUpperInvariant(); c.Name = input.Name.Trim(); c.Active = input.Active;
            await using var tx = await db.Database.BeginTransactionAsync();
            if (!c.Active) await RevokeCompany(db, id);
            Audit(db, ctx, "company_updated", "company", c.Id, company: id); await db.SaveChangesAsync(); await tx.CommitAsync(); return Results.Ok(c);
        }).RequireAuthorization("Admin");
        core.MapGet("/units", async (FoundationDbContext db, HttpContext ctx) => {
            var a = await Current(db, ctx); var grants = await Grants(db, a.Id);
            return Results.Ok((await db.BusinessUnits.OrderBy(u => u.Name).ToArrayAsync()).Where(u => CorePolicy.InScope(a, grants, u.CompanyId, u.Id)));
        });
        core.MapPost("/units", async (UnitInput input, FoundationDbContext db, HttpContext ctx) => {
            var a = await Current(db, ctx); Demand(CorePolicy.InScope(a, await Grants(db, a.Id), input.CompanyId, null)); await ValidateUnit(db, input);
            var u = new BusinessUnit { CompanyId = input.CompanyId, Code = input.Code.Trim().ToUpperInvariant(), Name = input.Name.Trim(), Line = input.Line, Location = input.Location, Active = input.Active };
            db.BusinessUnits.Add(u); Audit(db, ctx, "unit_created", "unit", u.Id, company: u.CompanyId); await db.SaveChangesAsync(); return Results.Ok(u);
        }).RequireAuthorization("Admin");
        core.MapPut("/units/{id:guid}", async (Guid id, UnitInput input, FoundationDbContext db, HttpContext ctx) => {
            var a = await Current(db, ctx); var u = await db.BusinessUnits.FindAsync(id) ?? throw new CoreFault(404, "Không tìm thấy đơn vị");
            Demand(CorePolicy.InScope(a, await Grants(db, a.Id), u.CompanyId, null)); Match(ctx, u.Version); await ValidateUnit(db, input);
            if (u.CompanyId != input.CompanyId) throw new CoreFault(400, "Không di chuyển đơn vị giữa công ty");
            u.Code = input.Code.Trim().ToUpperInvariant(); u.Name = input.Name.Trim(); u.Line = input.Line; u.Location = input.Location; u.Active = input.Active;
            await using var tx = await db.Database.BeginTransactionAsync();
            if (!u.Active) foreach (var user in await db.Users.Where(x => db.Memberships.Any(m => m.UserId == x.Id && m.BusinessUnitId == id)).ToArrayAsync()) user.SessionVersion++;
            Audit(db, ctx, "unit_updated", "unit", u.Id, company: u.CompanyId); await db.SaveChangesAsync(); await tx.CommitAsync(); return Results.Ok(u);
        }).RequireAuthorization("Admin");
        core.MapGet("/users", async (FoundationDbContext db, HttpContext ctx) => {
            var a = await Current(db, ctx); var grants = await Grants(db, a.Id); var memberships = await db.Memberships.ToArrayAsync();
            return Results.Ok((await Directory(db).OrderBy(u => u.Username).ToArrayAsync()).Where(u => VisibleUser(a, u, grants, memberships.Where(m => m.UserId == u.Id))).Select(UserView));
        }).RequireAuthorization("Admin");
        core.MapGet("/users/{id:guid}", async (Guid id, FoundationDbContext db, HttpContext ctx) => {
            var a = await Current(db, ctx); var u = await DirectoryAccount(db, id); var grants = await db.Memberships.Where(m => m.UserId == id).ToArrayAsync();
            Demand(VisibleUser(a, u, await Grants(db, a.Id), grants)); return Results.Ok(new { user = UserView(u), memberships = grants.Select(m => new { m.CompanyId, m.BusinessUnitId }) });
        }).RequireAuthorization("Admin");
        core.MapPost("/users", async (UserInput input, FoundationDbContext db, HttpContext ctx) => {
            var a = await Current(db, ctx); await ValidateUser(db, a, input);
            if (input.InitialPassword is null || !Passwords.ValidNew(input.InitialPassword)) throw new CoreFault(400, "Mật khẩu ban đầu phải có 12–128 ký tự");
            var u = new CoreUser { Username = input.Username.Trim(), NormalizedUsername = input.Username.Trim().ToUpperInvariant(), DisplayName = input.DisplayName.Trim(), Role = input.Role, Active = input.Active };
            db.Users.Add(u); db.Credentials.Add(new Credential { UserId = u.Id, Hash = Passwords.Hash(u, input.InitialPassword) });
            db.SalesAccess.Add(new SalesModuleAccess { UserId = u.Id });
            await SaveProfile(db, u.Id, input.Profile);
            db.Memberships.AddRange(input.Memberships.Select(m => new Membership { UserId = u.Id, CompanyId = m.CompanyId, BusinessUnitId = m.BusinessUnitId }));
            Audit(db, ctx, "user_created", "user", u.Id, company: input.Memberships.FirstOrDefault()?.CompanyId); await db.SaveChangesAsync(); return Results.Ok(UserView(u));
        }).RequireAuthorization("Admin");
        core.MapPut("/users/{id:guid}", async (Guid id, UserInput input, FoundationDbContext db, HttpContext ctx) => {
            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(71523219)");
            var a = await Current(db, ctx); var u = await DirectoryAccount(db, id);
            Demand(CorePolicy.CanManage(a, u)); var old = await db.Memberships.Where(m => m.UserId == id).ToArrayAsync(); Demand(VisibleUser(a, u, await Grants(db, a.Id), old)); Match(ctx, u.Version);
            await ValidateUser(db, a, input, id); if (input.InitialPassword is not null) throw new CoreFault(400, "Dùng quy trình đặt lại mật khẩu riêng");
            if (u.Active && u.Role == "director" && (!input.Active || input.Role != "director"))
                await RequireAnotherDirector(db, id, DateTimeOffset.UtcNow, ctx.RequestAborted);
            var before = new { u.Role, u.Active, Memberships = old.Select(row => new GrantInput(row.CompanyId, row.BusinessUnitId)).ToArray() };
            await SaveProfile(db, id, input.Profile);
            u.Username = input.Username.Trim(); u.NormalizedUsername = u.Username.ToUpperInvariant(); u.DisplayName = input.DisplayName.Trim(); u.Role = input.Role; u.Active = input.Active; u.SessionVersion++;
            db.Memberships.RemoveRange(old); await db.SaveChangesAsync();
            db.Memberships.AddRange(input.Memberships.Select(m => new Membership { UserId = id, CompanyId = m.CompanyId, BusinessUnitId = m.BusinessUnitId }));
            var companies = before.Memberships.Concat(input.Memberships).Select(row => row.CompanyId).Distinct().Take(2).ToArray();
            Audit(db, ctx, "user_updated", "user", id, company: companies.Length == 1 ? companies[0] : null,
                details: new { Before = before, After = new { u.Role, u.Active, input.Memberships } });
            await db.SaveChangesAsync(); await tx.CommitAsync(); return Results.Ok(UserView(u));
        }).RequireAuthorization("Admin");
        core.MapPost("/users/{id:guid}/reset-password", async (Guid id, ResetInput input, FoundationDbContext db, HttpContext ctx) => {
            var a = await Current(db, ctx); var u = await DirectoryAccount(db, id);
            Demand(CorePolicy.CanManage(a, u) && VisibleUser(a, u, await Grants(db, a.Id),
                await db.Memberships.Where(row => row.UserId == id).ToArrayAsync(ctx.RequestAborted))); Match(ctx, u.Version);
            if (!Passwords.ValidNew(input.Password)) throw new CoreFault(400, "Mật khẩu ban đầu phải có 12–128 ký tự");
            var credential = await db.Credentials.SingleOrDefaultAsync(c => c.UserId == id);
            if (credential is null)
            {
                credential = new Credential { UserId = u.Id };
                db.Credentials.Add(credential);
            }
            credential.Hash = Passwords.Hash(u, input.Password);
            await RetireLegacyVerifiers(db, id, ctx.RequestAborted);
            u.SessionVersion++;
            u.MustChangePassword = true;
            u.FailedAttempts = 0;
            if (u.LockedUntil != DateTimeOffset.MaxValue) u.LockedUntil = null;
            Audit(db, ctx, "password_reset", "user", id); await db.SaveChangesAsync(); return Results.NoContent();
        }).RequireAuthorization("Admin");
        core.MapGet("/audit", async (FoundationDbContext db, HttpContext ctx) => {
            var a = await Current(db, ctx); var grants = await Grants(db, a.Id); var ids = grants.Where(m => m.BusinessUnitId == null).Select(m => m.CompanyId).ToArray();
            return Results.Ok(await db.AuditEvents.Where(e => a.Role == "director" || (e.CompanyId != null && ids.Contains(e.CompanyId.Value))).OrderByDescending(e => e.At).Take(200).ToArrayAsync());
        }).RequireAuthorization("Admin");
    }
    // Archived identities retain their keys for historical references and cannot be reactivated through account management.
    internal static IQueryable<CoreUser> Directory(FoundationDbContext db) => db.Users.Where(user =>
        !db.AuditEvents.Any(entry => entry.ResourceId == user.Id && entry.ResourceType == "user" &&
            entry.Action == ArchivedAccount && entry.Outcome == "success"));

    internal static async Task<CoreUser> DirectoryAccount(FoundationDbContext db, Guid id) =>
        await Directory(db).SingleOrDefaultAsync(user => user.Id == id) ?? throw new CoreFault(404, "Không tìm thấy tài khoản");

    internal static async Task RequireAnotherDirector(FoundationDbContext db, Guid excluded, DateTimeOffset now, CancellationToken ct)
    {
        if (!await Directory(db).AnyAsync(row => row.Id != excluded && row.Active && row.Role == "director"
            && (row.LockedUntil == null || row.LockedUntil <= now) && db.Credentials.Any(c => c.UserId == row.Id), ct))
            throw new CoreFault(409, "Cần giữ ít nhất một Giám đốc ERP có thể đăng nhập");
    }

    public static void Demand(bool allowed) { if (!allowed) throw new CoreFault(403, "Không có quyền thực hiện thao tác này"); }
    public static void Match(HttpContext ctx, long version)
    {
        var header = ctx.Request.Headers.IfMatch.ToString().Trim('"');
        if (!long.TryParse(header, out var expected)) throw new CoreFault(428, "Thiếu phiên bản bản ghi");
        if (expected != version) throw new CoreFault(412, "Bản ghi đã thay đổi; hãy tải lại");
    }
    public static Task<Membership[]> Grants(FoundationDbContext db, Guid id) => db.Memberships.Where(m => m.UserId == id && db.Companies.Any(c => c.Id == m.CompanyId && c.Active) && (m.BusinessUnitId == null || db.BusinessUnits.Any(u => u.Id == m.BusinessUnitId && u.Active))).ToArrayAsync();
    internal static bool VisibleUser(CoreUser a, CoreUser u, IEnumerable<Membership> actorGrants, IEnumerable<Membership> targetGrants) => a.Role == "director" || (u.Role != "director" && targetGrants.Any() && targetGrants.All(m => CorePolicy.InScope(a, actorGrants, m.CompanyId, m.BusinessUnitId)));
    internal static void ValidateCompany(CompanyInput input) { if (string.IsNullOrWhiteSpace(input.Code) || string.IsNullOrWhiteSpace(input.Name) || !System.Text.RegularExpressions.Regex.IsMatch(input.Code.Trim(), "^[a-zA-Z0-9_-]{2,32}$") || input.Name.Trim().Length is < 1 or > 120) throw new CoreFault(400, "Tên hoặc mã công ty không hợp lệ"); }
    private static async Task ValidateUnit(FoundationDbContext db, UnitInput input)
    {
        ValidateCompany(new CompanyInput(input.Code, input.Name, input.Active));
        if (input.Line is null || input.Location is null || input.Line.Length > 80 || input.Location.Length > 80 || !await db.Companies.AnyAsync(c => c.Id == input.CompanyId && c.Active)) throw new CoreFault(400, "Công ty hoặc ngành hàng/địa điểm không hợp lệ");
    }
    private static async Task ValidateUser(FoundationDbContext db, CoreUser actor, UserInput input, Guid? id = null)
    {
        if (string.IsNullOrWhiteSpace(input.Username) || string.IsNullOrWhiteSpace(input.DisplayName) || input.Memberships is null || !System.Text.RegularExpressions.Regex.IsMatch(input.Username.Trim(), "^[a-zA-Z0-9_.-]{3,80}$") || input.DisplayName.Trim().Length is < 1 or > 120 || !CorePolicy.Roles.Contains(input.Role)) throw new CoreFault(400, "Thông tin tài khoản không hợp lệ");
        Demand(input.Role is not ("director" or "admin") || actor.Role == "director");
        var username = input.Username.Trim().ToUpperInvariant();
        if (await db.LegacyLogins.AnyAsync(row => row.NormalizedUsername == username && row.UserId != id))
            throw new CoreFault(409, "Tên đăng nhập đang liên kết với tài khoản khác");
        if (input.Memberships.Length > 50 || input.Memberships.Any(m => m is null) || input.Memberships.Distinct().Count() != input.Memberships.Length || (input.Role != "director" && input.Memberships.Length == 0)) throw new CoreFault(400, "Cần phạm vi tổ chức hợp lệ, không trùng");
        var grants = await Grants(db, actor.Id);
        foreach (var m in input.Memberships)
        {
            Demand(CorePolicy.InScope(actor, grants, m.CompanyId, m.BusinessUnitId));
            if (!await db.Companies.AnyAsync(c => c.Id == m.CompanyId && c.Active) || (m.BusinessUnitId != null && !await db.BusinessUnits.AnyAsync(u => u.Id == m.BusinessUnitId && u.CompanyId == m.CompanyId && u.Active))) throw new CoreFault(400, "Đơn vị không thuộc công ty hoặc không hoạt động");
        }
    }
    private static async Task SaveProfile(FoundationDbContext db, Guid id, EmployeeProfileInput? input)
    {
        if (input is null) return;
        static string? Clean(string? text, int max)
        {
            var value = text?.Trim();
            if (value?.Length > max || value?.Any(char.IsControl) == true)
                throw new CoreFault(400, "Thông tin hồ sơ không hợp lệ");
            return string.IsNullOrEmpty(value) ? null : value;
        }
        var code = Clean(input.EmployeeCode, 64);
        var email = Clean(input.Email, 254);
        var phone = Clean(input.Phone, 40);
        var position = Clean(input.Position, 120);
        if (email is not null && (!System.Net.Mail.MailAddress.TryCreate(email, out var address) || address.Address != email))
            throw new CoreFault(400, "Địa chỉ email không hợp lệ");
        var profile = await db.EmployeeProfiles.SingleOrDefaultAsync(row => row.UserId == id);
        if (profile is null)
        {
            if (code is null && email is null && phone is null && position is null) return;
            profile = new EmployeeProfile { UserId = id };
            db.EmployeeProfiles.Add(profile);
        }
        profile.EmployeeCode = code; profile.Email = email; profile.Phone = phone; profile.Position = position;
    }
    private static async Task RevokeCompany(FoundationDbContext db, Guid id)
    { foreach (var user in await db.Users.Where(u => db.Memberships.Any(m => m.UserId == u.Id && m.CompanyId == id)).ToArrayAsync()) user.SessionVersion++; }
}
