# Sales PostgreSQL và migrations

## Tham chiếu Notifications Phase06

Sales giữ nguyên6migrations/model, AlertIssue ID+Episode vẫn sở hữu bởi Sales. Notifications dùng schema/context riêng; không thêm Sales column hoặc copy issue. Core/organization references của Notifications excluded from migrations. Migration `20261216081006_NotificationPlatform` tạo các bảng/FK/unique/check/index mô tả tại [Notification model](NOTIFICATION-PLATFORM.md). Foundation/Demo hiện6Core+6Sales+1Notifications; upgrade tường minh giữ29bảng trướcPhase06, credentials/config không đổi và apply lần hai idempotent. Xem artifacts/phase06-migration-*.json và [runbook](../operations/NOTIFICATION-DEMO.md).

## Bổ sung Phase05

Hai additive Sales migrations: `20261216064511_SalesDraftClassification` (nullable Opportunity.Classification + owner draft JSONB/version/FKs/index) và `20261216065900_SalesReportingAutomation` (schema reporting). Không sửa bốn migration Sales đã có hoặc sáu migration Core. Snapshot EF cập nhật theo model; không startup Migrate/EnsureCreated.

| Bảng | Ràng buộc / mục đích |
|---|---|
| sales.opportunity_drafts | CoreUser owner FK, nullable company/BU composite FK, promotedOpportunity FK unique, version concurrency, index owner/discarded/updatedAt |
| sales.opportunities.Classification | Nullable max16, CHECK urgent/potential/not_urgent, index; record cũ vẫnnull |
| reporting.configurations | Core creator/company/BU refs, typed definition JSONB, enabled/activation/version |
| reporting.runs | Frozen config/version/definition, unique config+slot, requester FK, state CHECK/lease/attempts |
| reporting.snapshots | Unique run+recipient, immutable JSONB/calculationversion/watermark trong contract; DB trigger chặn UPDATE/DELETE |
| reporting.deliveries | Unique run+recipient+channel, snapshot/recipient FKs, state CHECK, lease/nextAttemptAt/count/version |
| reporting.delivery_attempts | Unique delivery+number, timestamp/outcome/correlation/safeerror |
| reporting.alert_thresholds | Unique nulls-not-distinct company+BU, typed thresholds/version |
| reporting.alert_issues | Stable issueUUID, unique opportunity+code, active/episode/resolved timestamps |

Không duplicate organization/user credentials hoặc binary attachments. Draft/outbox/snapshot chỉ chứa dữ liệu synthetic trong runtime Phase05; retention chưa được duyệt, không auto purge. Giữ số tiền numeric(20,2), UUID identity và UTC timestamp; VN business calendar thực hiện trong application contract. Chi tiết upgrade/data preservation tại [SALES-MIGRATION](../operations/SALES-MIGRATION.md).

```mermaid
erDiagram
  CORE_USER ||--o{ CUSTOMER : owns
  CORE_USER ||--o{ OPPORTUNITY : owns
  COMPANY ||--o{ CUSTOMER : scopes
  CUSTOMER ||--o{ OPPORTUNITY : relates
  OPPORTUNITY ||--|| INTAKE : snapshots
  OPPORTUNITY ||--o{ QUOTE : rounds
  OPPORTUNITY ||--o{ CARE : activities
  OPPORTUNITY ||--o{ HISTORY : records
  CUSTOMER ||--o{ HISTORY : records
  QUOTE ||--o{ QUOTE_FILE : links
  STORED_FILE ||--o| QUOTE_FILE : metadata
  CORE_USER ||--o{ TARGET : assigned
```

`sales.customers/opportunities/intakes/quotes/cares/history/targets/quote_files/import_runs`; Core identity/organization/audit/storage không đổi quyền sở hữu. PK/FK UUID, delete restrict; không cascade xóa lịch sử. Check stage 9 giá trị, tiền không âm, target year/month, history XOR parent. FK customer/opportunity gồm customerId/companyId/ScopeKey; ScopeKey phải bằng BU hoặc UUID-zero khi không có BU. BU/company composite FK ngăn nối chéo công ty.

Unique customer name chuẩn hóa và tax không rỗng **trong một company**; gồm archived. Chính sách đề xuất, không phải uniqueness toàn tập đoàn. Unique LegacyId; quote/care ordinal theo opportunity; target company/BU/owner/year/month với NULLS NOT DISTINCT. Index company/BU/owner, stage/close, owner/won date, customerId, lịch sử parent/time. Search contains chưa có trigram; cần profiling trước quy mô lớn.

Giữ nguyên năm migration cũ và lịch sử:

1. 202612160001_FoundationBaseline
2. 20261216031250_CoreIdentity
3. 20261216031300_AuditAppendOnly
4. 20261216033306_CoreStorageSettings
5. 20261216034142_AuditRelationships

Migration mới Core `20261216041434_SalesResourceBoundary`: thêm storage.ResourceType default `core-admin`, giữ metadata cũ và chặn generic Core API truy cập `sales-quote`.

Sales history table là `sales.__SalesMigrationsHistory`, khác Core default `__EFMigrationsHistory`:

- `20261216041445_SalesFoundation`: tạo bảng/index/FK/check; DB trigger chặn UPDATE/DELETE history và intake, dùng hàm audit append-only cũ.
- `20261216042405_SalesActivitySummary`: thêm nullable LastActivityAt dẫn xuất cho báo cáo cảnh báo.

Kiểm thử real PG: fresh database, migrate tới đúng Phase02 rồi upgrade, rerun không đổi history, so sánh pending model changes, giữ năm ID cũ. Không chạy down/reset/drop/restore. Resources test do Testcontainers sở hữu, không dùng data người vận hành.

Tạo SQL để review (không apply tự động):

```powershell
dotnet ef migrations script --idempotent --context FoundationDbContext --project src/backend/Intech.BuildingBlocks --startup-project src/backend/Intech.Api --output artifacts/phase03-core.sql
dotnet ef migrations script --idempotent --context SalesDbContext --project src/backend/Intech.Sales --startup-project src/backend/Intech.Api --output artifacts/phase03-sales.sql
```

CLI Local `--core-migrate` kiểm tra loopback, port55432, database `intech_foundation`, rồi áp Core trước Sales. Không migrate khi HTTP startup. Danh tính/credential/config gốc được giữ. Kết quả thực thi nằm PHASE-03, không suy luận từ source.
