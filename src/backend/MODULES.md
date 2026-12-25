# Ranh giới module

Phase08 mở rộng chính Intech.DataMigration: RedisSource allowlist/egress, protected snapshot/profile/analysis, MigrationDbContext runs+encrypted records, checkpoint/resume/reconciliation, provider-neutral input, files/CRM/XLSX và backup/restore tooling. Chỉ explicit CLI vào owned Migration DB; API/Worker không tham chiếu extractor/context mới, LocalSafety không đổi. Source records thật ở private staging, không Demo/Test/CI. Application Legacy mapper vẫn PARTIAL, không dùng importer fixture24/45/12 cho nguồn thật. Phase07 ERP DEFERRED, không Phase09. Xem docs/operations/PHASE-08.md.

Phase06: thêm assembly Intech.Notifications với schema/context notifications, inbox/policy/cursor/event/device/preference/pushdelivery/attempt. Contract INotificationSource không phụ thuộc Sales; SalesNotificationSource adapter ở Sales đọc engine/quyền hiện hữu. API/Worker inject source, giữ một host API và một Worker. Core refs excluded from migrations, không duplicate alerts/org/identity. DeliveryReliability ở BuildingBlocks dùng chung backoff email/push. Report ready integration chỉ review hợp đồng, chưa phát sự kiện nếu chưa policy. Xem docs/architecture/NOTIFICATION-PLATFORM.md. Các đoạn dưới ghi lịch sử phase trước.

Phase05 triển khai OpportunityDrafts trong Sales và Automation namespace dùng chung SalesDbContext/schema reporting cho typed report config/slot/run/snapshot/delivery/attempt/alert thresholds/issues. API và Worker tham chiếu application contracts cùng assembly Intech.Sales; Worker nay poll PostgreSQL khi được bật explicit trên owned synthetic Test/Demo, mặc định Development vẫn tắt. Transaction tạo snapshot+outbox chung database; network delivery ở bước riêng. Core organization/user/audit chỉ references, không duplicate. ReportEngine và AlertEngine là reusable contract cho phase sau, chưa có Notification inbox/PWA/ERP. Các đoạn dưới ghi lịch sử Phase03–04, không mô tả trạng thái Worker hiện tại. Xem docs/architecture/SALES-AUTOMATION.md.

Phase04 thêm SalesWorkspace/Actions/Transfer/Snapshot endpoints và SalesAssistant trong chính module Sales; không thêm microservice, Worker scheduling hoặc business layers rỗng. Frontend feature-based trong enterprise-web; Core auth/org reuse. Care summary/usage thuộc SalesDbContext và có migrations riêng. Explicit Demo bootstrap dùng DataMigration/ownedDB; source baseline và operatorLocal không bị seed/reset. Xem docs/architecture/SALES-FRONTEND.md.

Core identity/organization/session/RBAC/audit/file metadata/settings ở FoundationDbContext. Phase03 thêm Intech.Sales với domain/application/infrastructure, SalesDbContext schema riêng và read models KPI; reuse Core references, không copy auth/org. DataMigration offline có synthetic import chỉ vào disposable test PostgreSQL. Worker idle; notifications/integration/scheduling và drafts còn tương lai. Authentication Local/Test; actual S3 runtime BLOCKED. Xem docs/architecture/SALES-BACKEND.md và CORE-PLATFORM.md.

| Module tương lai / namespace | Owner dữ liệu / contract |
|---|---|
| Identity | users/credentials/membership, stable IDs, session/revocation, RBAC; legacy scrypt chỉ candidate chưa kiểm chứng |
| Organization | companies/BU/line/location, scope policy; không suy quyền từ display name |
| Sales (đã có Phase03) | customer/opportunity/intake/survey/quotes/care/nego/result/targets PostgreSQL; drafts Phase05 |
| Reporting | calculation snapshots, schedules/runs/deliveries, timezone/recipient scope |
| Notifications | issues/inbox/read state/subscriptions; read khác resolve |
| Integration | outbox/adapter/idempotency/retry; ERP mock trước contract thật |
| Storage | stream abstraction S3 + PostgreSQL metadata, file access theo aggregate |
| Audit | append-only security audit, migration map/batch |

Module gọi application contract, không ghi trực tiếp bảng nghiệp vụ module khác. Sales dùng assembly riêng vì API và offline importer cùng dùng; Core audit/storage là technical contracts dùng chung. BuildingBlocks không chứa Sales rules. Khi cần durable job/outbox: một transaction business change + event, unique idempotency key, atomic PostgreSQL claim/lease, retry/backoff, delivery ledger và dead-letter review. Worker hiện không poll/job/send; không dùng in-process timer làm scheduler Production. PostgreSQL schemas/tables chỉ tạo khi module có use case, không sinh toàn ERD trước.

## Hiện hành sau Phase09 QA

Phase08.1 đã có generic Legacy importer và restricted approvedsubset vào dedicatedMigrationDB, contextmigration_application additive riêng; API/Worker vẫnkhôngthamchiếuDataMigration. Phase09 authorizedLocalQA đã kiểmprojectreferencegraph8projects khôngcycle, sửa verifiedvalidation/query/accessibility/docsdefects, khôngmicroservices/layer mới. NotificationSalesadapter dùngFoundationDbContext cho set-basedroles/grants, chỉđọcCoreauthority; khôngghiCoreidentityhoặcmigrateCoretables. ERP07DEFERRED; Phase10NOTSTARTED. Những đoạnWorkeridle/khôngPhase09/mapperincomplete ởbaseline lịch sử khôngphảnánhscope hiện tại.

## Procurement — PROC-P02

`Intech.Procurement` cung cấp domain và persistence PostgreSQL. API đăng ký `ProcurementDbContext`; Worker giữ vai trò hiện có. Context sở hữu schema `procurement` và bảng lịch sử `procurement.__ProcurementMigrationsHistory`. Company, BU, actor và asset tham chiếu UUID của Core. Kiểm quyền và tồn tại của tham chiếu Core thuộc application boundary, không có FK chéo schema trong migration đầu.

Maintenance CLI có lệnh `--procurement-migrate` cho PostgreSQL synthetic cô lập. Lệnh yêu cầu target receipt qua stdin gồm `host`, `port`, `database`, `targetId` và `password`. Host phải là loopback, tên DB có prefix synthetic dành riêng cho Procurement và khớp marker trong PostgreSQL. Chỉ migration Procurement được áp dụng. CI có thể kiểm tra script bằng `dotnet ef migrations script --idempotent --context ProcurementDbContext --project src/backend/Intech.Procurement --startup-project src/backend/Intech.Api`. Luồng API nghiệp vụ, grant chi tiết, UI và importer dữ liệu thật thuộc các phase sau.
