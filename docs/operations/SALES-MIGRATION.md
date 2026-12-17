# Nhập synthetic và đối soát

## Nâng cấp Phase05 đã kiểm chứng

Foundation và Demo có lịch sử khác nhau vì Phase04 chỉ áp dụng hai Sales assistance/quota migrations vào Demo/Test được phép; không tự thay schema database vận hành Local. Foundation trước Phase05 là6Core+2Sales; Demo là6Core+4Sales. Phase05 đã được người dùng cho phép explicit additive upgrade các DB owned, không reset/seed Foundation.

```powershell
dotnet restore Intech.slnx --locked-mode
dotnet build Intech.slnx --no-restore
node tools/upgrade-local-schema.cjs
node tools/upgrade-local-schema.cjs --demo
node tools/verify-sales-demo.cjs
```

Script xác minh container labels/name/database/loopback và đúng cấu hình private; migrate tường minh hai lần để kiểm idempotency. Foundation dùng `--core-migrate` đã guard đúng 55432/intech_foundation; Demo dùng `--prepare-demo` owned manifest. Không truyền connectionString trên command line, không dump cấu hình/hash credentials. Aggregate fingerprint của tất cả bảng cũ được so sánh trong memory (bỏ field Classification mới nullable); báo cáo chỉ boolean preservation và count, không row thật.

Kết quả16/12/2026: Foundation6+2→6+6,19bảng cũ giữ nguyên; Demo6+4→6+6,21bảng cũ giữ nguyên; private configuration và credentials không đổi, second apply idempotent. Artifact `phase05-migration-foundation.json` và `phase05-migration-demo.json` trong artifacts/. Fresh Testcontainers Core6+Sales6 PASS; EF pending model0, SQLidempotent generation PASS. Bốn migration Sales cũ và fixtures không đổi byte. Không Down/drop/reset hoặc rewrite migration history.

Demo đối soát sau upgrade vẫn24customers/45opportunities/12users+12credentials/9stages/45intakes/64quotes/30cares/315history/216targets/won5695000000.00. Report review config, draft, run/snapshot/outbox nằm bảng mới, không đổi business baseline. verify-sales-demo kiểm6Sales migrations và ghi artifact mới Phase05, không overwrite bằng chứng Phase04. Không seed hoặc thay admin operator Foundation.

Rollback Production chưa được duyệt; không chạy Down trên dữ liệu nháp/snapshot/outbox. Với lỗi Local, giữ database, tắt Worker bằng explicit runtime config và sửa tiến tới sau review; không restore/reset ngầm. Model tests dùng DB disposable riêng, không `.data` hoặc DB vận hành legacy.

Chỉ fixture review `tests/fixtures/sales.synthetic.json`, schemaVersion3, synthetic true, asOf2026-12-16. File mới được tạo bằng pure `buildSeed` và golden bằng pure MailTpl, không load runtime/auth/env/CRM/Redis. `tools/generate-sales-fixtures.cjs` đọc đúng hai module thuần ở legacy, ghi bằng wx; không overwrite fixture. `business.synthetic.json` và scrypt fixture cũ giữ nguyên.

Stable ID giữ thuật toán `SnapshotValidator.StableId`: SHA256 của `intech-synthetic-v1\n` + source path, lấy16 bytes với version/variant bits cố định. Contract UUID-shaped hiện hữu, không tuyên bố RFC UUIDv5. Customer/deal legacy paths giữ trong LegacyId; child IDs từ path+ordinal; users từ key. Cùng display name trong import bị báo ambiguous vì source cũ dùng tên để nối; target runtime dùng UUID và cho phép tên trùng.

Prerequisites: hai company ISV/INSTI ID theo Core; 12 synthetic users, memberships explicit; không import credential/hash/password/session. Director BGD được giữ role director theo Core; **quyết định bảo thủ của fixture** admin BGD inactive và không có company grant do chưa có policy BGD admin được duyệt. Không biến BGD thành global admin. Báo cáo12 mappings vẫn giữ record, không drop admin. Tài khoản nhập không thể dùng đăng nhập vì không có Credential; không cấp mật khẩu mặc định.

Importer kiểm tra unknown root/docs/fields, owner/company/customer, orphan, ambiguity, money precision, stage/counts; không merge. Field lỗi không in giá trị nguồn. Quote ordinal/source array, legacy single-quote fallback, intake/survey/evaluation, care/history/negotiation/results và 12 tháng targets được map. Quote files không được hỗ trợ nhập live: fixture yêu cầu files rỗng. cfg/units/staff/targets là prerequisites; cfg/app/mail chỉ làm bằng chứng golden/settings defaults, không kích hoạt delivery hoặc nhập cấu hình email vận hành.

CLI:

```powershell
dotnet run --no-build --project src/backend/Intech.DataMigration -- --sales-input C:\Intech_2026\intech-enterprise-platform\tests\fixtures\sales.synthetic.json --output C:\Intech_2026\intech-enterprise-platform\artifacts\sales-dryrun-new.json --dry-run
dotnet run --no-build --project src/backend/Intech.DataMigration -- --sales-input <absolute-synthetic-input> --owned-test-config <absolute-private-config> --output <absolute-new-report>
```

Private config chỉ có connectionString, không truyền credential qua command line/chat. Import chỉ cho loopback database `intech_test_<32hex>` do test sở hữu; không cho `intech_foundation`, tên tùy ý hoặc remote. Caller phải quản lý đúng resource test. Output CreateNew trước import tránh ghi đè report cũ. File input bất biến; CLI baseline `--input ... --dry-run` tiếp tục hoạt động.

Migrate explicit Core trước Sales; transaction chung + advisory lock. Import yêu cầu DB nghiệp vụ/prerequisites rỗng, không dùng bootstrap database. ImportRun cùng checksum → báo AlreadyImported không ghi lại. Cùng source khác checksum → dừng review reconciliation; không overwrite. Constraint failure rollback cả Core prerequisites và Sales. Không drop/reset/down.

`SalesImportTests` đã thực thi PostgreSQL thật: fresh import, rerun idempotent, stable IDs, checksum change denial, exact sum values/contracts, relationship/orphan, all9 stages, rollback duplicate tax, invalid precision/unknown fields, Core five-migration upgrade và golden KPI.

Số lượng thực tế, tổng VND và checksum được ghi tại [báo cáo Phase03](PHASE-03.md); dùng counts riêng từ runtime database, không gọi dry-run là import PASS. Không đọc tài khoản nhân viên, hashes thật, Production Redis hoặc file đính kèm thật. Full migration/live extraction/cutover Phase08 chưa được phép.
