# Phase 08 — Real Data Discovery, Backup & Migration

Ngày16/12/2026. **PARTIAL tại acceptance gate.** Đã khám phá nguồn Redis chỉ đọc, xuất snapshot mã hóa, đưa đủ documents vào staging Migration và diễn tập backup/restore. Chưa import dữ liệu thật vào bảng nghiệp vụ hoặc identity;78 blocking mapping/data checks, S3 và financial reconciliation chưa đóng. Không gọi đây là migration hoàn chỉnh hoặc Production cutover readiness.

Người dùng xác nhận database/prefix qlkd: và cho phép xuất toàn bộ dữ liệu phục vụ phát triển. Theo chỉ dẫn bổ sung, credential dùng trực tiếp qua bộ nhớ/pipe riêng, chỉ REST URL và Read Only token; không yêu cầu tạo file hoặc sử dụng Standard token. Không ghi nguồn Redis, thay Vercel, sửa Legacy, đăng nhập nhân viên, gửi SMTP/push/AI/MQTT/ERP, tạo remote/commit/push/merge/deploy hoặc cutover. **Phase07 ERP DEFERRED**, giữ số roadmap; Phase09 chưa bắt đầu.

## P08-A đến P08-L

| Gói | Trạng thái | Bằng chứng / phạm vi còn thiếu |
|---|---|---|
| A Preflight/protection | PASS Local |307source files preserved;63Legacy hashes/status; toolchain24.22.1/.NET10.0.401; Phase06 baseline reverified; explicit read-only allowlist/limits/egress/identity; no RW fallback|
| B Actual discovery | PASS bounded actual inventory |9known structures inspected, namespaceSCAN đến0,0unknownkeys lúc đọc;44docs/12pw/5files/1mailcred/1mailrun/44chg; không PII trong report|
| C Snapshot | PARTIAL |8protected artifacts, checksums/counts và complete second pass PASS; đủ known collections lúc đọc; live best-effort, **không transactional/DR full backup**; native provider export NOT RUN|
| D Data quality | PARTIAL |111safe exception entries:78blocking +33review, phân biệt mapping guards với data errors; chưa approved remediation|
| E Schema gaps | PASS analysis, PARTIAL business compatibility |Field mapping/ERD actual; giữ13old migrations; chỉ thêm ProtectedMigrationStaging vào Migration DB; chưa thay business columns/constraints|
| F Full migration engine | PARTIAL |Explicit extraction/verify/profile/analysis/staging/transaction/checkpoint/resume/rerun/reconciliation;44docs staged exact. **General Legacy transform/application import chưa hoàn tất, blocked mappings**; importer24/45/12 cũ không dùng cho nguồn thật|
| G Identity | PARTIAL / activation BLOCKED |12/12scryptformat,0orphan/duplicateusername, synthetic compatibility regression giữ;5privileged mappings pending. Hashes private, không real users/credentials/login/session migration|
| H Files | PARTIAL / S3 BLOCKED |5/5decode/size/checksum,0missing reference,1orphan giữ nguyên; bytes protected ngoàiDB; fake IObjectStorage contract tests. Actual upload/retrieval chưa có|
| I Config/CRM/Excel | PARTIAL |5configdocs staged encrypted; không activate/replay. CRM preview và exact-decimal redacted reconciliationXLSX PASS; full CRM/legacy Excel/templates/config promotion còn gap|
| J Reconciliation | PARTIAL / business gate BLOCKED |44/44source→staging checksums và unchanged rerun PASS;11source aggregate groups. Targetactual KPI/FK/money/config/file reconciliation NOT VERIFIED|
| K Backup/restore/rollback | PASS isolated PostgreSQL rehearsal, PARTIAL recovery |Protected pg_dump→newrestoreDB,43tables exact; interruption/rollback/resume tested. S3/cross-hostkeyDR/cutover/reverse migration NOT VERIFIED/NOT RUN|
| L Regression/security/docs | PASS Local checks |287PASS/0FAIL/0SKIP; build/audits/scans/models/smokes/preservation. RemoteCI/UAT/Production NOT RUN|

## Acceptance độc lập

| Gate | Status |
|---|---|
| Actual Redis connectivity |PASS read-only requests; no write permission probe|
| Known-key inventory |PASS tại thời điểm đọc|
| Complete namespace inventory |PASS bounded cursor walk tại thời điểm đọc; không temporal snapshot guarantee|
| Source snapshot completeness |PARTIAL: captured all known currently observed structures; provider/DR guarantees chưa verify|
| Snapshot consistency |PARTIAL: BestEffortStableObserved, không transactional|
| PostgreSQL schema compatibility |PARTIAL: staging compatible; application mapping blockers|
| Actual data import |PARTIAL encrypted staging44; **application import BLOCKED/NOT RUN**|
| Identity migration |PARTIAL inventory/protected backup; actual credential/role migration BLOCKED|
| File migration |PARTIAL protected bytes/metadata; actual storage/retrieval BLOCKED|
| Configuration migration |PARTIAL protected staging; runtime promotion NOT RUN|
| Data reconciliation |PARTIAL byte-exact staging; actual financial/domain acceptance BLOCKED|
| Restore rehearsal |PASS Migration PostgreSQL43tables; full Legacy/object/key recovery NOT VERIFIED|
| Automated regression |PASS287/0/0|
| Production cutover readiness |BLOCKED; no cutover executed|

## Actual data và schema decisions

19customer +20opportunity +5cfg =44docs;12staff,12validscryptentries,5files,5quote rounds,0careactivities,60opportunity history entries. care/epoch/aiq không hiện hữu lúc kiểm tra; không tự tạo default. Actual counts khác Demo và không được ép về24/45/12.

Blocking checks: BU mapping50, company mapping7, missing createdAt11, missing/ambiguous owner4, owner/company mismatch2, missing customer reference1, customer/company mismatch3. Đây là78checks có thể trùng record, không78records hỏng. Historical creator labels28 và privileged mappings5 cần review. CreatedBy đích **đã có UUID nullable**; gap là string-label mapping/importer, không tự thêm column. Không bịa ngày tạo, user/company/customer, cấp global scope hoặc nới FK để làm import PASS.

Migration DB riêng loopback55434, role/credential/instance/volume khác Foundation/Demo; không API/Worker/sign-in hoặc external dispatch. Tạo migration schema gồm runs/records ciphertext và checkpoint; migration `20261216091713_ProtectedMigrationStaging` chỉ apply tại đó. Original6Core+6Sales+1Notifications và model snapshots cũ giữ nguyên. Actual file bytes/pw/mailcred không chuyển vào PostgreSQL như workaround.

Snapshot cuối `0da64277d9f2475dac58ba1c8ee95832` có source-identity binding, timestamps/checksums/counters trong protected manifest. Lượt đó60commands chỉ đọc; không bị permission restriction. Các snapshots/runs trung gian được giữ riêng; không overwrite hoặc cộng historicalruns vào cardinality của snapshot cuối. Rerun snapshot cuối vẫn44records. Backup cuối `1230234e2f0a4c5bba5bff432236d05e` restored thành newDB và khớp43tables. Cùng Windowsidentity/keyring, chưa cross-host recovery.

## Kiểm thử và preservation

| Suite | PASS | FAIL | SKIP |
|---|---:|---:|---:|
| Backend unit |138|0|0|
| PostgreSQL integration |97|0|0|
| Frontend Vitest |29|0|0|
| Browser health/Core/Sales |23|0|0|
| **Tổng** |**287**|**0**|**0**|

Tăng53test so với Phase06, không cộng focused reruns. Locked restore/build0warning/error, frontend ci/typecheck/lint/build/audit, NuGet audit0, Worker/CLI smoke, bốn models không pending, idempotentMigrationSQL và source/publish/secret/preservation guards được ghi tại [test report](PHASE-08-TESTS.md). License metadata giữ1findingxunit.abstractions cũ để review, không giấu hoặc gọi pháp lý fullPASS. Git history scan/remoteActions NOT RUN vì chưa commit/remote.

307original files còn nguyên;27old applied migration/model snapshot files và4fixtures byte-identical;63Legacy hashes/status giữ nguyên. Private Foundation/Demo config/credentials không đổi. Demo vẫn24customers/45opportunities/12accounts/9stages/64quotes/30cares/315history/216targets; Foundation/Demo giữ13migrations. Fingerprints toàn bảng được capture/verify riêng sau source-only work, không trình bày chúng như fingerprint đã có trước preflight. Fingerprint là bằng chứng tại thời điểm kiểm tra; checkpoint vận hành có thể tiến khi Worker Demo được khởi động lại. Không reset/seed operator database.

## Deliverables và hướng tiếp tục

| Deliverable | Tài liệu / bằng chứng |
|---|---|
|1Source access/safety,2Actual inventory|[REDIS-SOURCE-SAFETY](REDIS-SOURCE-SAFETY.md)|
|3Data dictionary,6Schema gap,7Field mapping,8ERD|[Dictionary](../database/REDIS-DATA-DICTIONARY.md), [fields](../database/PHASE-08-FIELDS.md), [ERD/gaps](../database/PHASE-08-ERD.md)|
|4Snapshot manifest/backup|[Snapshot](MIGRATION-SNAPSHOT.md), protected source manifest; redacted artifact summary|
|5Quality/exceptionregister|[Quality](MIGRATION-QUALITY.md), [safe JSON](PHASE-08-EXCEPTIONS.json)|
|9CLI|[MIGRATION-CLI](MIGRATION-CLI.md)|
|10Identity,11Files,12Config/CRM/Excel|[Identity/files/config](MIGRATION-IDENTITY-FILES-CONFIG.md)|
|13Reconciliation|[Reconciliation](MIGRATION-RECONCILIATION.md)|
|14Restore rehearsal,15Cutover/rollback|[Backup/runbook](MIGRATION-BACKUP-ROLLBACK.md)|
|16Tests|[Test report](PHASE-08-TESTS.md), artifacts/phase08-test-summary.json|
|17Risks/dependencies|[SALES-RISKS](SALES-RISKS.md), [decisions](../architecture/DECISIONS.md), [Phase07 deferred](PHASE-07.md)|
|18Phase08report|Tài liệu này|

Cần owner-approved company/BU/identity/relationship/timestamp/creator-label mappings và exception dispositions trước khi hoàn tất generic Legacy transform/application import. Cần secret custody/activation policy, actualS3 và complete actual domain/financial/config/file reconciliation; consistent source snapshot, key recovery, retention/RPO/RTO, UAT/security/operational sign-off trước cutover. Không tự coi authorization export là phê duyệt sửa các giá trị này.

Giữ các gaps FullCRM/Excel/filemigration/AI governance/ProductionSMTP/WebPush/physicaldevice/remoteCI/infra/security/performance/WCAG. Phase07 ERP **DEFERRED**, Phase09 **NOT STARTED**; chưa đủ migration/cutover acceptance để tự mở phase tiếp. Dừng tại gate Phase08 với trạng thái PARTIAL/BLOCKED đã nêu.

## Cập nhật được xác minh Phase 08.1 và Phase09

Phase08.1:68/78blockingchecks giải quyết,10nghiệp vụ còn mở;28reviewdeterministic,5approvedinactive/viewer. Import13customers/13opportunities/12inactiveusers; quarantine6/7.72targets,5configaccounted/disabledprojection,5filemetadata/rawbytes giữ riêng. Explicitcreationevents xác định11createdAtabsence, raw/provenance/ImportedAt tách biệt. Financialsubset8742checks/0discrepancies và49tableapplicationrestore; khôngfullmigration/credentialactivation/cutover. FullDemo oldfingerprintFAIL ởnotifications.policies/reporting.alert_issues giữ nguyên; field-level lịch sử chưa chứng minh. [Phase08.1](../operations/PHASE-08.1.md), [QA09](../operations/PHASE-09.md) ghi hiện trạng/evidence mới. KhôngRedis/Legacywrite/remoteGit/deploy; ERP07DEFERRED.
