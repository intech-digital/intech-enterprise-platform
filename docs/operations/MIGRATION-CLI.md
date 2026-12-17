# Migration CLI — Phase 08

Tiếp tục Intech.DataMigration; các lệnh synthetic cũ giữ nguyên. Không gọi extractor từ API/Worker và không nạp env Production vào application config. Toolchain Node24.22.1/.NET10.0.401, dependencies exact pins/lockfiles hiện hữu. Chỉ thêm EF Design cùng phiên bản đã duyệt của solution; không thư viện migration/Excel/Redis mới.

## Profile riêng

```powershell
dotnet restore Intech.slnx --locked-mode
dotnet build Intech.slnx --no-restore
node tools/migration-target.cjs setup
node tools/migration-target.cjs status
```

Setup tạo container/volume/role/credentials riêng, database `intech_migration_<UUID>` bind127.0.0.1:55434, ảnh PostgreSQL17.9-alpine cùng digest đã pin. Chỉ inspect/start resource có labels/instance/port đúng; không reset/drop hoặc chiếm container khác. Private target config/postgres env nằm dưới `.private/migration`, DACL hạn chế; không in password hoặc connection string. Setup chạy explicit additive migration, không có HTTP app hoặc Worker Migration.

## Nguồn Redis

Hai lệnh `source-inventory` và `source-extract` nhận **SourceRequest JSON qua stdin riêng**, gồm Credentials chỉ có hai property `KV_REST_API_URL`, `KV_REST_API_READ_ONLY_TOKEN`, và Approval có endpoint identity SHA256, namespace, ReadOnlyTokenConfirmed, BusinessExport/RestrictedExport/FileExport, ApprovalReference. Unknown credential property bị reject; không env fallback. Token không xuất hiện trong argv, source, report hoặc file cấu hình ứng dụng. Khi tái chạy, nhập từ secret facility/pipe riêng; không paste JSON credential vào shell history hoặc lệnh example.

Người dùng đã thay yêu cầu populate file ban đầu bằng cung cấp trực tiếp credential trong phiên. Lần thực thi Phase08 dùng private process stdin, chỉ hai biến được phép, rồi xóa reference credential khỏi phiên. Không tạo redis-source.env và không dùng standard/read-write token. Approval export toàn bộ đã được ghi nhận từ người dùng; nó không tự chốt role mapping/cutover.

Ví dụ argv **không chứa credential** của child process:

```powershell
dotnet src/backend/Intech.DataMigration/bin/Debug/net10.0/Intech.DataMigration.dll --phase08 source-inventory --root C:/Intech_2026/.private/migration --namespace qlkd: --output artifacts/new-redacted-inventory.json
```

Lệnh chờ stdin đến EOF; không chạy với stdin chứa dữ liệu khác. Không dùng redirect từ env file không được duyệt. `source-extract` cùng options, output file mới; không overwrite snapshot. Capability denied/budget/consistency fault trả exit2, safe code, không raw response. Exit0 của extract nghĩa workflow hoàn tất với giới hạn ghi trong manifest, không có nghĩa full migration PASS.

## Snapshot, profiling, staging và đối soát

Các ví dụ dưới dùng snapshot cuối đã kiểm chứng; outputs đặt tên mới nếu chạy lại.

```powershell
dotnet src/backend/Intech.DataMigration/bin/Debug/net10.0/Intech.DataMigration.dll --phase08 verify --root C:/Intech_2026/.private/migration --snapshot 0da64277d9f2475dac58ba1c8ee95832
dotnet src/backend/Intech.DataMigration/bin/Debug/net10.0/Intech.DataMigration.dll --phase08 profile --root C:/Intech_2026/.private/migration --snapshot 0da64277d9f2475dac58ba1c8ee95832 --output artifacts/new-redacted-profile.json
dotnet src/backend/Intech.DataMigration/bin/Debug/net10.0/Intech.DataMigration.dll --phase08 analyze --root C:/Intech_2026/.private/migration --snapshot 0da64277d9f2475dac58ba1c8ee95832 --output artifacts/new-redacted-analysis.json
dotnet src/backend/Intech.DataMigration/bin/Debug/net10.0/Intech.DataMigration.dll --phase08 stage --root C:/Intech_2026/.private/migration --snapshot 0da64277d9f2475dac58ba1c8ee95832 --config C:/Intech_2026/.private/migration/target.json --output artifacts/new-stage-report.json
dotnet src/backend/Intech.DataMigration/bin/Debug/net10.0/Intech.DataMigration.dll --phase08 files --root C:/Intech_2026/.private/migration --snapshot 0da64277d9f2475dac58ba1c8ee95832 --output artifacts/new-file-report.json
dotnet src/backend/Intech.DataMigration/bin/Debug/net10.0/Intech.DataMigration.dll --phase08 excel-reconcile --root C:/Intech_2026/.private/migration --snapshot 0da64277d9f2475dac58ba1c8ee95832 --output artifacts/new-excel-report.json
```

Stage là import **ciphertext documents vào migration.records**, không import vào bảng nghiệp vụ/identity. Session advisory lock, batches25, checkpoint trong cùng transaction, rollback batch lỗi, resume từ checkpoint; unique RunId+Reference. Snapshot/manifest thay đổi bị conflict, không ghi đè business target. Run giữ trạng thái Blocked khi có exception. Rerun unchanged snapshot đã test không tạo thêm records. Stable reference ràng buộc source identity+namespace+path; encrypted raw snapshot giữ toàn bộ giá trị không chắc chắn.

Source analysis tạo source aggregates theo company/BU/sale/stage/period bằng opaque UUID, không PII. Chưa đối chiếu financial totals với bảng nghiệp vụ vì application import đang chặn. `excel-reconcile` tạo XLSX reconciliation trong encrypted artifact, tiền là decimal text; kiểm roundtrip chính xác, không macro/formula/external link. Không coi đó là full Legacy Excel parity.

## Provider copy và CRM preview

`source-provider --input <private-envelope.json>` chỉ nhận file trong private root. Neutral envelope có schemaVersion1, namespace, sourceIdentity64hex, providerReceipt an toàn, ownerApprovesExport=true và collections dictionary. Collection values là dictionary field→raw string. Chưa parse native Upstash RDB và chưa xác minh consistency dựa trên metadata do owner cung cấp; provider workflow thật vẫn NOT RUN.

`preview-crm --input <private-crm.json>` hỗ trợ Legacy flat document object hoặc docs-only UI backup wrapper; validate/profile, không write/import/restore database. Full CRM application import và legacy workbook/template parity còn gap. Không có destructive restore HTTP endpoint.

## Backup và dừng môi trường

```powershell
dotnet src/backend/Intech.DataMigration/bin/Debug/net10.0/Intech.DataMigration.dll --phase08 backup-rehearse --root C:/Intech_2026/.private/migration --config C:/Intech_2026/.private/migration/target.json --output artifacts/new-restore-report.json
node tools/migration-target.cjs stop
```

Backup/restore chỉ Migration container đã xác minh; restore tạo database UUID mới, không `--clean`, không restore đè. Stop giữ volume/dữ liệu. [Runbook](MIGRATION-BACKUP-ROLLBACK.md) mô tả key custody, rollback và cutover chưa chạy. Không tự xóa snapshot, volume hoặc thu hồi credential nguồn.

## Cập nhật được xác minh Phase 08.1 và Phase09

Phase08.1:68/78blockingchecks giải quyết,10nghiệp vụ còn mở;28reviewdeterministic,5approvedinactive/viewer. Import13customers/13opportunities/12inactiveusers; quarantine6/7.72targets,5configaccounted/disabledprojection,5filemetadata/rawbytes giữ riêng. Explicitcreationevents xác định11createdAtabsence, raw/provenance/ImportedAt tách biệt. Financialsubset8742checks/0discrepancies và49tableapplicationrestore; khôngfullmigration/credentialactivation/cutover. FullDemo oldfingerprintFAIL ởnotifications.policies/reporting.alert_issues giữ nguyên; field-level lịch sử chưa chứng minh. [Phase08.1](../operations/PHASE-08.1.md), [QA09](../operations/PHASE-09.md) ghi hiện trạng/evidence mới. KhôngRedis/Legacywrite/remoteGit/deploy; ERP07DEFERRED.

## Application CLI và QA09 (không Redis)

Tiếp tục --phase081 commands với --root/--snapshot. analyze/dry-run chỉphântích, khôngapprove. migrate-application explicit chỉtargetapplication-binding verified; record-user-approval chỉsauquyếtđịnhownerthật. Approvalexisting32220c8efa50463784e1ff4457226a2a reused đúngsnapshot/plan/target, khôngxinlạihoặctạophêduyệtgiả.

Các commands: import (idempotent/checkpoint/conflict), configure (disabledprojection+typedthresholds, khôngautodispatch), reconcile (offlineLegacy+targetservices), backup-application (encrypteddump/newDBrestore), reconcile-restore --backup <ID> (verifyinstance/name/fingerprints), **validate** (SELECT-only raworigins/quarantine/config/filechecks). --repository cầnchoofflineoracle. --output CreateNew, khôngoverwrite evidence; namesmới khirunlại. Actualconnection/secret khôngargv/output.

```powershell
node tools/migration-target.cjs status --application
dotnet run --no-build --project src/backend/Intech.DataMigration -- --phase081 validate --root C:/Intech_2026/.private/migration --snapshot 0da64277d9f2475dac58ba1c8ee95832 --approval 32220c8efa50463784e1ff4457226a2a --output artifacts/new-qa-validation.json
```

Nativeformula code tools/legacy-reference cóhashByteidentical; stdin/stdoutprivate/capturedandencrypted, khôngprintmoney. Cácphéptính trongprotectedDBkhôngkhởiđộngHTTP/Worker/employeeauth. review --packet <ID> làWPFview-only, NOTRUN, khôngapprovalbutton. Exit0subsetkhôngfullmigrationPASS. Profileapplication55435 khácstaging55434; stop --application giữdata/volume.
