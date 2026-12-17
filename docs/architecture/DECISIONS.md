# Quyết định kiến trúc Phase 01

## Bổ sung Phase08

Nguồn Redis được người dùng cho phép read-only discovery và export toàn bộ vào protected staging để phát triển; prefix qlkd: được xác nhận. Dùng riêng REST URL/Read Only token qua pipe, không standard token/env fallback. Extractor thuộc CLI Intech.DataMigration, không API/Worker; LocalSafety không đổi. Exact endpoint identity, TLS/public-connect DNS/no redirect, command/key/arity allowlist và budgets là boundary, không dùng quyền ghi để test ACL. Actual SCAN được chấp nhận dù provider có thể hạn chế với token khác.

ProtectedWorkspace/keyring riêng, Windows DPAPI+DACL; snapshot/backup/real records ngoài repo/Test/Demo/CI. Live two-pass+watermarks được gọi BestEffortStableObserved, không transactional snapshot. Provider input chỉ neutral envelope có provenance, chưa native RDB/consistent export acceptance. MigrationDbContext tạo runs/checkpoints/ciphertext documents trong owned Migration database riêng; không chứa file bytes hoặc bật real identity/dispatch. Thêm2stagingtables vì actual source incompatible với importer fixture; giữ toàn bộ13oldmigrations/models/constraints.

Không tự sửa source, bỏ BU, cấp quyền BGD, invent timestamp/customer hoặc nới FK để đạt count. Application mapping/import và financial parity còn BLOCKED; protected byte-exact staging không là full migration. Phase07 ERP DEFERRED, không renumber hoặc bắt đầu Phase09. Xem [Phase08 gate](../operations/PHASE-08.md).

## Bổ sung Phase06

Notifications là module/context riêng vì có inbox state, subscription secrets và delivery lifecycle dùng được cho nhiều nguồn; Sales adapter gọi AlertEngine hiện có. Không distributed bus/service/scheduler mới. Reuse backoff và claim/lease pattern đã kiểm chứng của Phase05, outbox push có FK riêng tới inbox/device thay vì nhân bản report email record. Baseline initialization explicit, default suppress historical issues; no reminder/escalation. Director recipient cần grant tường minh, admin/viewer không tự nhận, read không resolve. Các policy này bảo thủ Local, chờ business review. Dùng Lib.Net.Http.WebPush3.3.1 MIT/net6asset trên.NET10, audit và isolated protocol tests; external push modes bị từ chối. PWA worker scoped notification zone, static-only offline surface, không cache CRM/API. Không Phase07.

## Bổ sung Phase05

Owner đã cho phép Phase05 Local, giữ nền tảng hiện hữu và dừng trước Phase06. Draft authoritative PostgreSQL/owner-only, nullable single classification, no auto purge. Reporting thuộc namespace Automation trong Sales assembly/context vì use case và transaction hiện tại; không tách service/project rỗng. StructuredReport versioned dùng chung các channel; AlertRules detector chung. PostgreSQL durable slot/lease/outbox/attempt, scheduler current-hour-only/no historical catch-up; Ambiguous không autoretry. CC tạo snapshot riêng theo quyền người CC. Các policy bảo thủ Local này **chưa phải phê duyệt business/Production**. Xem [drafts](SALES-DRAFTS.md), [reporting](SALES-REPORTING.md), [automation](SALES-AUTOMATION.md), [alerts](SALES-ALERTS.md). API/Worker execution guard chỉ synthetic Test/Demo; ordinary Development tắt. Không package version mới; Worker thêm reference assembly Sales đã có.

## Bổ sung Phase04

- Mở rộng frontend hiện có bằng feature routes lazy, giữ MUI/Query/Router/Core session/CSRF; visual system legacy được người dùng chỉ định, không tạo project hoặc nhận diện mới. [SALES-FRONTEND](SALES-FRONTEND.md) là architecture/routes/UI–API mapping hiện tại.
- Tiền ở UI là chuỗi decimal lexical từ JSON source context; BigInt/Intl trình bày, backend tính toán. Browser thiếu source context từ chối thay vì âm thầm mất chính xác.
- Demo là profile loopback/database UUID/volume riêng;12 credentials crypto private file, forced change, seed idempotent không reset. Không đổi Local operator DB/admin. Demo-only adminISV persona được ghi rõ.
- Assistant runtime disabled, fake chỉ TestServer. Manual reviewed summary consent+append-only; quota150attempt/day theo legacy, retention20cap chưa tựxóa. Không gọi AI thật hoặc chốt privacy policy.
- Business snapshot export scoped schema2 và typed synthetic customer import schema1 tách hợp đồng; chưa fullrestore/CRM/Excel. Custom report scheduling/email tiếp tục P05-C, không triển khai sớm.
- Actual S3 fail-closed; MinIO registry/maintenance và SeaweedFScritical chưa giải quyết, không chọn Production provider hoặc đưa fake vào runtime.

Phase01 ở dưới được giữ như lịch sử. Phase02 đã triển khai Core theo [CORE-PLATFORM](CORE-PLATFORM.md), [CORE-STORAGE](CORE-STORAGE.md); các mô tả “chưa authentication/tables” bên dưới áp dụng mốc Phase01, không phải runtime hiện tại.

Phase03 bổ sung [SALES-BACKEND](SALES-BACKEND.md): assembly Sales phục vụ use case thật của API và offline importer, schema/context riêng với references Core excluded from migrations; audit/storage dùng chung, không auth/org mới. DTO typed, UUID ownership, decimal numeric(20,2), parent concurrency và append-only business history. Local policy cần owner review tại [SALES-RISKS](../operations/SALES-RISKS.md). Synthetic import chỉ disposable PostgreSQL; Worker không có job mới. Không package trực tiếp mới, không commit/push/remote/deploy. Actual attachments BLOCKED; dừng gate Phase03, không Phase04.

## Bổ sung ADR Phase02

| ADR | Quyết định / evidence |
|---|---|
| 012 | Mở rộng shared FoundationDbContext thành Core context với schemas identity/organization/audit/storage; không DbContext/layer duplicate. EF snapshot generated, baseline migration Up/Down không đổi |
| 013 | ASP.NET Cookie + antiforgery, DB session/revocation/version mỗi request, PBKDF2 PasswordHasher; không HMAC protocol mới/localStorage token. OIDC future provider, không Identity Provider mới |
| 014 | Role explicit + active company/BU memberships + UUID ownership; BGD không privilege. Conservative Local policy khác vulnerability legacy, chờ business sign-off |
| 015 | Bootstrap CLI private random input, advisory transaction lock/users-empty gate; không HTTP bootstrap. Migrations explicit verified Local/Test-owned targets, không startup auto apply |
| 016 | Scrypt BouncyCastle2.7.0 fixed Node parameters, synthetic Unicode vectors và resource caps; rehash-on-login candidate đã test, weak legacy passwords forced change. Production import/rotation vẫn cần owner approval |
| 017 | Audit cùng mutation transaction, append-only DB trigger + EF guard; failure audit sanitized. Critical mutations concurrency If-Match; rate limiter perIP + durable per-account counter/advisory lock |
| 018 | Storage metadata PostgreSQL / private objects S3 abstraction. Không adopt SeaweedFS candidate vì advisory critical chưa có patched version được ghi bởi upstream; runtime BLOCKED, fake chỉ Test DI |
| 019 | Typed file policy global ceiling + company narrowing, không arbitrary config/secret DB. File pipeline Pending/Ready/cleanup/archive + explicit authorized reconciliation, không distributed transaction giả |

## Baseline ADR Phase01

16/12/2026. Baseline tham khảo: bộ Phase 00 tại repository legacy `C:\Intech_2026\Module_Kinh Doanh\Quan-ly-kinh-doanh`, gồm PHASE-00/RISKS/BACKLOG/MIGRATION-PLAN/TARGET/POSTGRESQL-DESIGN và inventory API/data/business/rules/seed. Không sửa hoặc copy dữ liệu riêng của repository đó.

| ADR | Đã chọn / lý do | Giới hạn |
|---|---|---|
| 001 | Một solution, 4 project runtime/tool + 2 test; API/Worker chia sẻ BuildingBlocks, DataMigration không cần driver DB | Module nghiệp vụ mới là boundaries tại MODULES.md; chưa tạo hàng chục assembly/layer rỗng |
| 002 | PostgreSQL authoritative, Npgsql/EF10; DbContext chưa có entity business, baseline migration chỉ establish migration history | Không SQLite/in-memory substitute, không startup migration. Chỉ test DB disposable đã Migrate; Local Compose DB chưa áp migration |
| 003 | Local/Test-only config, reject offhost DB/Redis/storage/API bindings và external enabled; defaults không có connection string | Chính sách này chưa dùng cho containerized API/Production; cần gate hạ tầng sau này |
| 004 | Health/OpenAPI public trên loopback, không có business/auth endpoint | Không có public auth bypass; Identity/RBAC/org cần Phase 02 |
| 005 | ProblemDetails + correlation và log fields allowlist Code/CorrelationId/StatusCode/exceptionType; OTel tracing foundation không exporter | Không log headers/body/query/connection strings hoặc exception messages. Chưa có collector, distributed tracing, full audit hay monitoring Production |
| 006 | IObjectStorage stream + AWSSDK.S3 adapter, fake S3 automated byte/cancellation tests | Không kết luận MinIO/S3 runtime tương thích: image official đã thử không có/unauthorized; storage disabled. Provider/license Production chưa chọn |
| 007 | React19/TS5.9 strict, MUI7, Query5, Router7, Vite7/Vitest4; same-origin API qua proxy Local cố định | Chưa login/cache business/PWA. Theme trung tính, chỉ dùng tên INTECH; không suy màu/logo corporate từ asset chưa được duyệt |
| 008 | Worker idle, startup/shutdown/cancellation verified, cùng version 0.1.0 | Durable job/outbox PostgreSQL và retry/lease/idempotency ở phase chức năng; hiện không gửi SMTP/ERP/AI/MQTT/Web Push |
| 009 | Migration CLI offline synthetic-only, explicit input/output mới, checksum và deterministic UUID map, dry-run | Không extract Redis, không import PostgreSQL, không migrate passwords/files; không gọi đây là migration hoàn chỉnh |
| 010 | Compose resources tên intech-ep-foundation, cổng 55432/56379 bind 127.0.0.1, image tag+digest | Network bridge riêng để publish host ports; không phải firewall deny-all egress. Application guard chỉ cho Local và integrations disabled; không thay firewall/service khác |
| 011 | Local Git branch feature/project-foundation, chưa commit hoặc remote | Tổ chức đích nếu xuất bản sau này là intech-digital; Phase 01 không cần remote |

Hướng dẫn upstream đã đối chiếu: [ASP.NET Core ProblemDetails](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/error-handling-api?view=aspnetcore-10.0), [Npgsql provider](https://www.npgsql.org/efcore/), [Vite](https://vite.dev/guide/). Phiên bản thực tế được kiểm chứng qua registry, lockfile, restore/build/test; không chạy theo major mới nhất.

Chưa chốt business policies: draft retention/recovery, classification mandatory/default, priority thresholds, KPI changes, cross-company ownership, notification recipient/resolution, ERP contract, Production storage, AI privacy/retention. Legacy scrypt + rehash-on-login là preferred candidate cần test vectors/security review; chưa triển khai hay reset password.

License review Local: npm metadata có MIT, MIT-0, ISC, BSD2/3, Apache2, BlueOak1, CC0, CC-BY4; NuGet có MIT/Apache2/PostgreSQL. Giữ notices/attribution khi phân phối; inventory đầy đủ tại artifacts/license-inventory.json. `xunit.abstractions 2.0.3` chỉ cung cấp licenseUrl, chưa có SPDX expression trong nuspec; URL upstream hiện mô tả Apache2 và một số phần MIT, cần đối chiếu version khi phân phối ([license](https://raw.githubusercontent.com/xunit/xunit/master/license.txt)). Đây là metadata/code review, chưa có approval pháp lý cho Production. PostgreSQL image dùng PostgreSQL license, Redis7.4 cần review RSALv2/SSPLv1 theo distribution; MinIO AGPL/provider chưa duyệt cho Production. Không thêm MinIO dependency unused khi runtime bị chặn.

## Cập nhật được xác minh Phase 08.1 và Phase09

Phase08.1:68/78blockingchecks giải quyết,10nghiệp vụ còn mở;28reviewdeterministic,5approvedinactive/viewer. Import13customers/13opportunities/12inactiveusers; quarantine6/7.72targets,5configaccounted/disabledprojection,5filemetadata/rawbytes giữ riêng. Explicitcreationevents xác định11createdAtabsence, raw/provenance/ImportedAt tách biệt. Financialsubset8742checks/0discrepancies và49tableapplicationrestore; khôngfullmigration/credentialactivation/cutover. FullDemo oldfingerprintFAIL ởnotifications.policies/reporting.alert_issues giữ nguyên; field-level lịch sử chưa chứng minh. [Phase08.1](../operations/PHASE-08.1.md), [QA09](../operations/PHASE-09.md) ghi hiện trạng/evidence mới. KhôngRedis/Legacywrite/remoteGit/deploy; ERP07DEFERRED.

## Phase09 QA — thay đổi có bằng chứng

User cho phép QA Local độc lập, không mở Phase10. Fix nullGrantvalidation400, notificationrecipientset-basedSQL/currentresourcepermission, loadingARIA và UTF8documentationloss; không đổirole/businessscope/schemaoldmigrations. Add read-only migrationvalidate tool để kiểm raworigins/config/filemetadata/quarantine. Newtestclasses QASecurity/Recovery/Performance/Storage +controlledWorkerobservation, axe4.14.1MPL2dev-only; dependencies khác giữpins.

RustFS1.0.7 digest-pinned riêng được syntheticS3/APItests thật; Demo/actualMigrationstorage vẫndisabled, fullattachmentmigration/Productionprovider chưaduyệt. Newcontrolled7DB/307tablebaseline giữoldDemoFAIL, khônghistoriccausalityclaim. [Gate09](../operations/PHASE-09.md), [defects](../operations/PHASE-09-DEFECTS.md).

## Phase10.1 — packaging và release

Người dùng duyệt Private company Git/package và reviewed commits/push. Thêm Packaging profile chỉ owned synthetic Compose DB, Staging/Production fail closed với HTTPS/approved targets/TLS/DP certificate; không mở actual Migration runtime hoặc delivery ngoài. SDK/runtime patch10.0.405/10.0.16 xử lý CVE, không major/schema change.

Nginx1.30.9 non-root, OS pins, shared DNS zone và safe logs không URI/query; RustFS1.0.7 vá OS chỉ Local candidate. Migration explicit/ownership receipt, không startup migrate. Source/context/layers review độc lập; trusted exact-source CI trước Private GHCR, digest deployment. Giữ QA05 và historical FAIL. [Gate10.1](../operations/PHASE-10.1.md), [10.2 readiness](../operations/PHASE-10.2-READINESS.md) thay giới hạn remote Git lịch sử trong đúng scope duyệt, không server deploy/Phase11.

## Phase10 — Staging có kiểm soát

Authorization mới cho phép SSH/read-only baseline, provision đúng project root và Staging synthetic với ngân sách4vCPU/8GiB/40GiB do người dùng xác nhận. Giữ shared infrastructure và Production. Chọn project CA/HTTPS localhost tunnel để giữ Secure cookies, PG VerifyFull/Redis TLS/S3 HTTPS và DP certificate; không hạ policy để chạy HTTP. Edge/data internal và ingress chỉ gateway loopback. Tách role migration/application/backup, bootstrap có receipt không actual import. Notifications key ring riêng được certificate bảo vệ như Core, không dùng ephemeral khi Staging synthetic.

RC.2 yêu cầu exact-source CI/test reports, TLS packaged/session/role/Worker/recovery evidence; không ghi đè RC.1. Restore cryptographic proof kiểm key/certificate đã phục hồi, không chỉ so bytes. Backup cùng server chưa phải off-serverDR và resource guard không phải hard quota. Production chỉ có template/overlay riêng, không chạy hoặc đổi traffic. Chi tiết và acceptance thực tế tại [Phase10](../operations/PHASE-10.md).

Nghiệm thu có điều kiện: RC.2 source b5ae180 đã qua main CI348tests, publish Private và runtime7healthy trên server. API trên DB/key-ring khôi phục so khớp business/financial outputs, source DB giữ nguyên; Worker tắt trên restore target. Operator kiểm Scope/CPU/RAM/PID thực tế trước backup/restore; host job0,1CPU/512MiB và helper tuần tự giữ trong budget4CPU/8GiB. Chỉ tạo transient scope thuộc project, không persistent service/timer hoặc shared configuration. Bản backup prototype nhanh hơn không được dùng làm số đo của job bị quota.

Giữ MEDIUM findings trong reports. RC.1 cấu hình không tương thích LoopbackTls/Synthetic, nên historical binary rollback readiness BLOCKED dù same-schema rehearsal PASS. Phase10 PARTIAL; không gộp synthetic acceptance thành real SMTP/push, actual migration hoặc business UAT. [Báo cáo](../operations/PHASE-10-ACCEPTANCE.md) chứa exact digests, CI links, resource observations và external gates.

## Bổ sung Phase10 — Staging LAN/VPN được duyệt

Đội test cần link chung trong LAN/VPN công ty. RC.3 thêm LanTls chỉ Staging synthetic, exact RFC1918 bind/origin/Host allowlist và receipt gắn host/instance; giữ loopback cho vận hành. Không proxy giả localhost để vượt guard, không HTTP login/Internet/wildcard hoặc sửa shared firewall/VPN. Gateway dùng cùng CA/key với leaf SAN mới; client trust do operator/chính sách công ty. Config/history và schema/data giữ nguyên khi upgrade; backup gồm LAN receipt/overlay. Restored API proof qua gateway bị chặn khi LAN đang mở để tránh reroute đội test sang DB restore. [Acceptance LAN](../operations/PHASE-10-LAN-ACCEPTANCE.md) ghi số đo và giới hạn; Production/Phase11 chưa chạy.
