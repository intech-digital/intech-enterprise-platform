# Core Local: migration, bootstrap, tests và security boundaries

## Database đã xác minh và apply

Target Local duy nhất của CLI vận hành: PostgreSQL127.0.0.1:55432, database **intech_foundation**, user intech_local do project Compose riêng tạo. Đã kiểm tra current_database/current_user trước apply. Không dùng hoặc reset database legacy; không destructive reset/delete/restore. Sau restore/build, đặt `$env:ASPNETCORE_ENVIRONMENT='Development'` và chạy từ root:

```powershell
dotnet run --no-build --no-launch-profile --project src/backend/Intech.Api -- --core-migrate
```

Đây là thao tác explicit, không startup migration. Guard yêu cầu Local/Test, loopback, đúng database và port. Không nhận URL/connection từ request HTTP. Connection secret lấy private appsettings.Local, không log/in ra terminal. Các migration hiện tại:

1. 202612160001_FoundationBaseline — giữ baseline cũ.
2. 20261216031250_CoreIdentity — users/credentials/roles/memberships/sessions/company/BU/audit.
3. 20261216031300_AuditAppendOnly — immutable trigger.
4. 20261216033306_CoreStorageSettings — objects metadata và typed file_policy.
5. 20261216034142_AuditRelationships — audit actor/company FK restrict.

Năm migration trên là baseline Phase02 đã apply, giữ nguyên semantics/history. Phase03 bổ sung Core SalesResourceBoundary và hai Sales migrations; `--core-migrate` hiện áp Core trước Sales trong đúng Local target. Xem [SALES-DATABASE](../architecture/SALES-DATABASE.md) và [PHASE-03](PHASE-03.md). Không tự rollback/down migration hoặc drop dữ liệu.

## Bootstrap Local, không public bypass

Chỉ lần đầu trên database mới chưa có user:

```powershell
node tools/bootstrap-account.cjs
$bootstrapInput=(Resolve-Path -LiteralPath '.local/bootstrap-account.json').Path
dotnet run --no-build --project src/backend/Intech.Api -- --core-bootstrap $bootstrapInput
```

Generator ghi input private bằng wx/mode0600, không overwrite hoặc in username/password. **Đọc file đó bằng editor riêng** để đăng nhập; không dán password vào chat/Issue/log. Phải truyền absolute input path vì dotnet run dùng project working directory. File đã tồn tại thì giữ nguyên; bootstrap đã có user sẽ từ chối, không reset tài khoản hoặc đổi password. Trên Windows bảo vệ ACL/workspace user; không publish/copy file Local. CLI không có HTTP endpoint tương ứng, khóa PostgreSQL transaction chống concurrent bootstrap. Mặc định người bootstrap phải đổi password; đổi xong đăng nhập lại, không lưu auth token localStorage.

Local admin mới được tạo trong đợt này, không phải tài khoản nhân viên thật. ISV/INSTI seed là organization mappings; BGD không được seed thành quyền global. Không tự tạo tài khoản thường/manager giả trong Local DB để “chứng minh” auth: các persona đó chỉ ở disposable test DB. Local chỉ có bootstrap user nếu người vận hành chưa tạo thêm.

Chạy Web/API bằng `node tools/dev.cjs`; mở http://127.0.0.1:5181/login. Public health/home chỉ dành kiểm tra phát triển, các route profile/users/organization/settings/files/audit đều có server và UI guards phù hợp. Đăng xuất trên mobile trong navigation drawer. Các policy hạn chế được mô tả ở CORE-PLATFORM, chưa là business approval.

## Kiểm chứng

Giữ toàn bộ lệnh Phase01 tại LOCAL-DEVELOPMENT. Bổ sung:

```powershell
dotnet restore Intech.slnx --locked-mode
dotnet build Intech.slnx --no-restore
dotnet test Intech.slnx --no-build
node tools/test-core-browser.cjs
node tools/generate-scrypt-vectors.cjs
node tools/audit-backend.cjs
node tools/check-repository.cjs
node tools/scan-secrets.cjs
```

Core browser runner tạo container/database UUID riêng, random credentials ở .local, API Test trên5180 + Vite5181 và cleanup **đúng resource nó tạo** kể cả khi browser fail; không chạm Compose DB hoặc container khác. Nếu previous E2E state tồn tại thì dừng để kiểm tra, không tự xóa tài nguyên chưa xác minh. Dừng dev process của project trước browser tests để tránh port conflict; không kill process khác. `npm run test:browser` vẫn chạy smoke Phase01 không DB; `npm run test:core-browser` chạy Core suite. Auth tests tắt traces để tránh ghi input credentials vào trace; screenshots chụp form rỗng hoặc fake records, không password.

Scrypt generator UTF8 riêng tạo test vectors synthetic, không require thư viện legacy có runtime/Redis, không sao chép pw/accounts/env thật. Regenerate fixture scrypt là thao tác có chủ ý với fixture giả của phase này; tests đảm bảo có non-ASCII thật. BouncyCastle N/r/p cố định, malformed hash/oversized/iteration-bound tests; compatibility không đồng nghĩa Production migration đã approved.

Offline CLI vẫn dry-run, explicit input và new output (không overwrite):

```powershell
dotnet run --no-build --project src/backend/Intech.DataMigration -- --input tests/fixtures/business.synthetic.json --output artifacts/identity-review-new.json --dry-run
```

Report baseline mở rộng 12 identity mappings + ISV/INSTI organization mappings, giữ StableId contract Phase01; validate normalized duplicates, ambiguous display names, unknown role, missing scope, inactive preserving, BU/company mismatch và BGD unresolved. Username ngoài conservative Core ASCII3..80 policy được flag unsupported_username_policy để owner quyết định. Phase03 thêm importer synthetic vào disposable PostgreSQL theo [SALES-MIGRATION](SALES-MIGRATION.md); không import dữ liệu thật/password hoặc migrate sessions HMAC.

## Security test coverage và limits

Backend tests dùng PostgreSQL thật: correct/wrong/inactive, forced change, expired/revoked/logout/password/reset, perIP429 và parallel per-account lockout, all5roles, cross-company denial, BU/ownership policy, missing scope, escalation/director denial, valid/invalid org membership, username unique, stale If-Match, permission-change revoke, concurrent bootstrap, audit immutability/no secret, file fake failures + real metadata and typed settings. Frontend tests cover protected routes/401/403/412+CSRF acquisition; E2E login/change/logout/users create-edit-reset/company-BU/settings/audit desktop+mobile. Exact executed counts/results nằm PHASE-02; không coi source check là runtime PASS.

Actual S3 **BLOCKED**; file API khi disabled trả503, không fake fallback. Production TLS/Secure cookies/DP key custody/OIDC/SSO/distributed IP rate limiter/malware scan/operational retention và full security assessment chưa nghiệm thu. Không có audit mutate API, credentials/hashes trong DTO/log; log allowlist giữ nguyên. No external SMTP/ERP/AI/MQTT/Web Push activated. Không commit/push/remote/deploy; hiện dừng gate Phase03, không Phase04.
# Cập nhật review Sales Phase04

Sales UI review dùng [Demo cô lập](SALES-DEMO.md) trên API5182/Web5183/PG55433. Local operator `intech_foundation`55432 giữ6Core+2Sales migrations,0customers/0opportunities tại lần xác minh16/12/2026; không seed hoặc reset admin. Các chỉ dẫn Phase02/03 bên dưới là lịch sử vận hành Local, không tự chạy migration mới vào DB gốc. Demo mới6Core+4Sales migrations, chuẩn bị bằng CLI explicit; không auto-migrate startup.

