# Phase 02 — Core Platform: báo cáo thực thi

Ngày16/12/2026. Project `C:\Intech_2026\intech-enterprise-platform`; tiếp tục solution Phase01, Git độc lập vẫn chưa commit/remote/push/deploy. Local/Test only. Phase01 được chấp nhận có điều kiện; không coi báo cáo cũ là runtime health hiện tại. Phạm vi không có Sales, notifications, ERP hoặc Phase03.

## Kết quả P02-A và P02-B

| Gate | Kết quả thực tế |
|---|---|
| P02-A Identity/Organization/Auth/Authorization/Audit/frontend | **PASS Local** — PostgreSQL persistence, cookie/CSRF, lifecycle/revocation/forced change, user/org CRUD+archive/reset, scoped policies, bootstrap concurrency, audit và frontend đã kiểm chứng |
| P02-B metadata/settings/authorization/failure recovery | **PASS foundation Local/Test** — typed settings + real PostgreSQL metadata; fake adapter dùng riêng trong tests cho upload/download/checksum/orphan/archive/DB failure |
| P02-B actual S3 runtime | **BLOCKED** — MinIO registry denied/unauthorized; SeaweedFS alternative có manifest nhưng advisory critical chưa có patched version ghi bởi upstream, không adopt workaround chưa verify |

Không claim Production-ready hoặc full S3 integration. Có thể review P02-A và foundation P02-B tại acceptance gate; cần đóng storage runtime blocker/security review và duyệt business scope trước use cases file/Sales ở phase sau. **Chưa triển khai Phase03.**

## Modules và files

- BuildingBlocks/Core: CoreUser/Credential/CoreRole/Company/BusinessUnit/Membership/CoreSession/AuditEvent, StoredFile/FilePolicySetting, CorePolicy, Passwords, CoreBootstrap; shared FoundationDbContext có schema/index/FK/concurrency.
- Api/Core: CoreSecurity/CookieEvents, CoreAuthEndpoints, CoreAdminEndpoints, CoreStorageEndpoints, bounded stream, explicit Test host setup; Program nối auth/CSRF/policies/ProblemDetails/CLI. Không public bootstrap route.
- Frontend hiện có: CorePages/core-api/StoragePages, login/profile/password/users/org/scope/reset/audit/settings/files; route guards, loading/errors, desktop/mobile layout. Không frontend project mới hoặc business mock stats.
- Offline DataMigration: identity/org mappings, unknown/invalid reporting, deterministic reruns, UTF8 synthetic Node scrypt fixtures. Không đọc/import real legacy hashes/data.
- Tests: CoreSecurityTests/IdentityMappingTests, CorePlatformTests/CoreStorageTests; CorePages unit tests và browser Core flow. Giữ Phase01 smoke/mail-free Worker/EF/S3 fake tests.
- Tools: private bootstrap input, UTF8 vector generator, owned disposable browser host/runner. Workflow definitions thêm Core browser checks, không remote execution.
- Docs: CORE-PLATFORM, CORE-STORAGE, CORE-API, CORE-LOCAL, report này; cập nhật AGENTS/README/ADR/module boundaries/dependency baseline/checklist. File diff inventory mới/sửa nằm artifacts/phase02-files.json, file gốc Phase01 được giữ ở .local/phase01-preserved trước khi sửa.

Không mất file gốc trong cả hai repository; không git reset/stash/checkout/force. Legacy được đối chiếu bằng SHA256 và Git porcelain snapshot, kết quả bên dưới. .local/artifacts/bin/obj/node_modules không thuộc bộ source để đưa lên Git.

## API, database và chính sách

Inventory chi tiết: [CORE-API](CORE-API.md). Auth /api/auth csrf/login/me/logout/password; /api/core users/detail/reset, companies/detail, units, audit, typed file-policy, files/content/archive/reconcile. Core APIs default-deny theo phiên/role/scope; health/OpenAPI vẫn public loopback. Không arbitrary document/config/bucket/key API.

Đã xác minh target PostgreSQL `127.0.0.1:55432/intech_foundation`, user intech_local rồi apply explicit CLI. Không reset DB. Các migration đã apply:

| ID | Nội dung |
|---|---|
| 202612160001_FoundationBaseline | Baseline giữ nguyên Up/Down |
| 20261216031250_CoreIdentity | identity/organization/audit tables và roles |
| 20261216031300_AuditAppendOnly | DB trigger cấm UPDATE/DELETE audit |
| 20261216033306_CoreStorageSettings | metadata objects/file_policy |
| 20261216034142_AuditRelationships | FK audit actor/company |

Schemas: identity.users/credentials/roles/memberships/sessions; organization.companies/business_units; audit.events; storage.objects/file_policy. Không Sales tables, không binary/Base64 data trong PostgreSQL/Redis. Snapshot EF generated; migration baseline cũ được bảo toàn, chỉ tách snapshot inline sang file EF chuẩn. Mutations version/If-Match, normalized username unique, composite BU-company FK; UTC timestamps, no hard delete user/company/history.

Role5legacy director/admin/manager/sale/viewer explicit; company/BU grants và ownership UUID, không display name. BGD không implicit privilege. Admin không tạo/sửa/reset director, không self-elevation, không mở scope ngoài grant; missing scope denies. Các giới hạn admin/company/BU/global settings là conservative Local policy, chưa thay business approval. Chi tiết ma trận/differences tại [CORE-PLATFORM](../architecture/CORE-PLATFORM.md).

Cookie ASP.NET Core HttpOnly/SameSiteStrict, absolute8h, PostgreSQL session/user-version checked mỗi request; password/permission/active/scope changes revoke. ASP.NET antiforgery cho mọi unsafe API (kể cả login/logout), no localStorage token. Production cookie option AlwaysSecure có test, **Production runtime/TLS chưa chạy và bị LocalSafety từ chối**. Rate limiter IP20/min + durable account5fail/5min; attempts serialized PG advisory lock và transaction. OIDC là tương lai, không thêm provider hiện tại.

Legacy scrypt candidate: exact Node24 N16384/r8/p1, salt16/output32 UTF8, strict bounded parser, FixedTimeEquals; BouncyCastle2.7.0. Synthetic Node vectors ASCII/tiếng Việt/empty/Unicode-long, malformed/wrong/overlimit passed; successful login rehash bằng ASP.NET PasswordHasher PBKDF2, weak legacy password phải đổi. Không real hashes hoặc old HMAC sessions. Production identity migration/reset vẫn cần owner approval; no real account reset.

CLI report giữ baseline24customers/45opportunities/12users, map12identity +2company. Company mapping explicit khớp UUID ISV/INSTI bootstrap; user StableId contract Phase01 giữ nguyên. Duplicate normalized username, ambiguous display names, invalid role, missing scope, inactive preserving, bad BU-company và BGD unresolved được test; unsupported Core username policy flag thay vì tự rename/merge. Rerun report cuối byte-identical, input checksum không đổi. Đây là validation/mapping foundation, chưa full migration/import.

## Kết quả kiểm chứng đã chạy

| Check | Trạng thái | Kết quả/phạm vi |
|---|---|---|
| dotnet restore --locked-mode | PASS | 6 projects, exact lockfiles |
| dotnet build --no-restore | PASS | 0 warning/error, không hạ nullable/analyzers/security checks |
| Backend unit | PASS | **27 tests**, không skip |
| Backend PostgreSQL/HTTP/Redis/fake storage integration | PASS | **19 tests**, không skip; real PG migrations, real Redis baseline, cookies/CSRF/auth/admin/audit/file metadata |
| npm ci --ignore-scripts | PASS | Lockfile reinstall, không global tools |
| TS strict / ESLint / frontend unit | PASS | **6 frontend unit tests**, 2 files; 401/403/forced/CSRF/412 paths |
| Frontend build | PASS | Warning bundle650.99kB, gzip200.26kB; chưa chia chunks/Core pages, không tăng threshold để giấu warning |
| Phase01 Playwright smoke | PASS | **2 tests**, desktop+mobile, real API Test/Vite, no fabricated health |
| Core Playwright E2E | PASS | **2 tests**, desktop+mobile; login/forced change/relogin/logout, users create/edit/reset, org create/company/BU, settings save, audit, viewer denied route; trace off cho credential inputs |
| Worker smoke | PASS | Startup/cancellation/graceful stop; no jobs or integration sends |
| Offline CLI | PASS | Counts24/45/12, Issues0, 12identity/2company mappings; final reruns byte-identical |
| EF migration script / Local apply | PASS | Idempotent script review + five migration IDs verified Local; no startup automatic migration |
| npm audit / NuGet include-transitive audit | PASS | 0 vulnerabilities tại lần chạy; không audit fix --force |
| Repository safety / Gitleaks8.30.1 source | PASS | Eligible source kể cả untracked, redact100; no secret finding trong publishable set |
| Publish config exclusion | PASS | Build/publish Local artifact không appsettings.Local.json; không deploy |
| Legacy preservation | PASS | 63 source/docs paths byte-identical và Git working-tree status unchanged |
| Actual S3/provider bucket/anonymous deny integration | BLOCKED | Chưa có verified runtime, fake tests không thay thế |
| New GitHub Actions | NOT RUN | Definitions updated; no remote/commit/push |
| Production services/real-data migration/full pentest | NOT RUN | Ngoài scope Local; không claim Production readiness |

Backend integration coverage gồm all5roles/same-company/cross-company/missing scope; BU/ownership stable-ID policy, duplicate names không cấp quyền; username conflict/invalid memberships/stale version/permission-change revoke; parallel attempts và concurrent bootstrap trên test DB mới; reset director/self-elevation denied; audit append-only qua API và SQL/no secret; checksum/corruption/oversize/cross-scope/archive/orphan cleanup; fake storage fail và DB fail sau Put; typed settings/unknown fields/global ceiling.

Các lỗi thực thi đã được xử lý và test lại: process dev cũ khóa DLL (chỉ dừng verified project process); snapshot inline cần tách; EF Relational patch conflict pin10.0.16; selector required/duplicate label trong E2E; PowerShell encoding khi tạo vectors chuyển sang generator UTF8; test fixture company policy gây interference được tách scope; không giảm validation hoặc disable tests. Bộ full baseline Phase01 vẫn được giữ.

## Runtime Local và screenshots

Đã reverify sau restart dev process cuối: Web http://127.0.0.1:5181/login HTTP200; API /health/live HTTP200, /health/ready HTTP200 PostgreSQL=Connected/Redis=Connected, /openapi/v1.json HTTP200. Đã login bootstrap Local HTTP200, xác nhận MustChangePassword=true, protected admin request403 và logout204; credential chỉ ở RAM/private file, không in giá trị. Dùng [CORE-LOCAL](CORE-LOCAL.md) để read input private trong editor. Tài khoản mới bắt buộc đổi password; không hardcoded default password.

Ảnh đã chụp từ backend Test thật với PostgreSQL disposable, chỉ fake records và form rỗng/masked; đã xem kiểm tra layout desktop/mobile:

- [Login](../../artifacts/core-login-desktop.png), [forced change](../../artifacts/core-forced-password.png), [profile](../../artifacts/core-profile-desktop.png).
- [Users desktop](../../artifacts/core-users-desktop.png), [users mobile](../../artifacts/core-users-mobile.png).
- [Organization desktop](../../artifacts/core-organization-desktop.png), [organization mobile](../../artifacts/core-organization-mobile.png).
- [Settings](../../artifacts/core-settings-desktop.png), [files](../../artifacts/core-files-desktop.png), [audit](../../artifacts/core-audit-desktop.png).

Artifacts ignored, không commit. Docker chỉ project-owned PostgreSQL/Redis containers giữ running, ports loopback; disposable test containers đã dọn bởi Testcontainers/runner. Container/volume khác giữ nguyên. Runtime S3 không bật, không dùng MinIO của project khác, không anonymous buckets.

## Security findings, limitations và gate

1. S3 runtime BLOCKED với bằng chứng/advisory/maintenance/license tại [CORE-STORAGE](../architecture/CORE-STORAGE.md). Không chọn Production provider hoặc bỏ TLS checks. Metadata/access/failure tests đã làm độc lập.
2. Production TLS/cookie deployment, Data Protection key custody/rotation, distributed IP limiting, OIDC/SSO, security/backup/audit retention và full pentest chưa verified. Local guards không phải firewall deny-all egress; external integrations vẫn fail closed.
3. File magic allowlist/checksum/size là validation cơ bản, chưa malware scanner. Known interrupted uploads có metadata để reconcile; chưa object-store inventory sweeper tìm orphan không có metadata. Throttling/storage quota theo tenant cần sizing giai đoạn sau.
4. Local policy về director/global, admin/company/BU, BGD, global settings inheritance còn chờ business/security sign-off. Không chốt draft retention/classification/KPI/report/notification/ERP/AI policies ngoài phase.
5. Core username ASCII policy cần quyết định cho legacy username khác chuẩn; CLI flag và giữ LegacyKey/mapping, không tự đổi. Hash compatibility là candidate test bằng synthetic, chưa owner duyệt identity import Production.
6. User/org lists chưa pagination/search quy mô lớn; audit mới nhất200/files500; Chromium viewport tests không phải toàn browser/device/a11y matrix. Bundle size warning còn ghi nhận. LicenseURL-only xunit legacy và Production image/SBOM review vẫn cần theo dõi.

**Dừng tại acceptance gate Phase02.** P02-A sẵn sàng review; P02-B foundation đã verify, actual S3 còn BLOCKED. Chưa tự chuyển Phase03, không remote/commit/push/merge/deploy, không Vercel/Production Redis/SMTP/AI/ERP/MQTT/Web Push, không dữ liệu hay credential nhân viên thật.

## Deliverable index

Core architecture/identity/session/authorization matrix/organization: CORE-PLATFORM.md. Storage design/investigation: CORE-STORAGE.md. API inventory: CORE-API.md. Database migration/bootstrap/local security instructions: CORE-LOCAL.md. Exact security test results/risks/gate: báo cáo này. ADR cập nhật tại DECISIONS.md, dependency pins tại DEPENDENCIES.md và lockfiles.
