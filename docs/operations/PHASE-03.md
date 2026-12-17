# Phase03 — Sales Backend, gate Local

Đã triển khai Sales Backend trong `C:\Intech_2026\intech-enterprise-platform`, tiếp tục Core hiện hữu. **PASS Local cho workflow Sales đã kiểm chứng; Phase03 chưa full PASS vì attachment runtime S3 BLOCKED.** Dừng tại gate này, không bắt đầu Phase04. Không commit/push/remote/merge/deploy và không thay đổi legacy.

| Gói | Trạng thái | Bằng chứng |
|---|---|---|
| P03-A Domain/application/infrastructure | PASS Local | Intech.Sales, DTO/service/state rules, UUID/decimal/date, schema/FK/check/index, scoped SQL |
| P03-B Customer | PASS Local | CRUD có archive/reassign/history, search/filter/sort/pagination, normalized company duplicates và concurrent test |
| P03-C Opportunity | PASS Local | create/update/detail/list, explicit18 transition edges, parent If-Match và role/scope controls |
| P03-D Intake/survey | PASS Local | immutable snapshot DB trigger, reception/evaluation actor server, theo/bo, survey prerequisites |
| P03-E Quotation/attachments | PARTIAL / BLOCKED runtime | rounds/summary/history/metadata/resource auth và fake failure tests PASS; actual S3 chưa chạy |
| P03-F Care | PASS Local | nhiều activity, responsible UUID, pending/completed, current next action clearing, history |
| P03-G Negotiation/results | PASS Local | price/payment/warranty, won/lost/no-follow, privileged corrections/reopen, value precedence |
| P03-H KPI/dashboard/targets | PASS Local trong phạm vi parity matrix | SQL current snapshot/month/YTD/year, grouped summaries/trends, MailTpl golden3 kỳ; custom block/issue detail còn giới hạn |
| P03-I Synthetic migration | PASS Local | thực nhập PG disposable24/45/12, all9 stages, IDs/relationships/money/history/quotes/cares/targets, idempotency/rollback |
| P03-J Security/migrations/regression/docs/gate | PASS Local checks; gate S3 pending |53unit+36integration+6frontend+4browser; fresh/upgrade, scans,11 deliverables; remote CI NOT RUN |

P03-J được đặt tên cho yêu cầu xuyên suốt security/migrations/testing/documentation/gate; user mô tả các capability A..I nhưng yêu cầu báo cáo A..J. PASS Local không phải phê duyệt các chính sách kinh doanh đề xuất hoặc nghiệm thu Production.

Kết quả test cuối: backend53 unit/36 integration, frontend6 unit/4 browser, **FAIL0/SKIPPED0** trong các suite đã thực thi. Backend build0 warnings/errors, restore locked PASS; npm audit/NuGet audit0 findings; repository safety/Gitleaks PASS; Worker và baseline+Sales CLI PASS. Frontend build còn warning chunk650.99kB. Chi tiết lệnh, TRX, lỗi đã sửa và giới hạn tại [SALES-TESTS](SALES-TESTS.md).

Database: giữ nguyên năm Phase01/02 migrations; thêm Core `20261216041434_SalesResourceBoundary`, Sales `20261216041445_SalesFoundation` và `20261216042405_SalesActivitySummary`. Fresh+upgrade từ đúng Phase02+rerun tested PostgreSQL thật; snapshot pending0. Explicit CLI đã áp vào verified Local127.0.0.1:55432/intech_foundation, không auto migrate startup. Synthetic import chỉ dùng DB `intech_test_<uuid>` disposable; không nhập business fixtures vào DB người vận hành.

Đối soát fixture và PG:

| Thực thể/chỉ số | Nguồn synthetic / kết quả được kiểm tra |
|---|---|
| Customers |24 |
| Opportunities |45, all9 stages;24 open/12 won/6 lost/3 no-follow |
| Users |12 mapped,0 credentials; BGD admin inactive/no-grant có ghi nhận |
| Immutable intake |45 |
| Quotation rounds |64 |
| Care activities |30 |
| Business history |315 |
| Monthly target rows |216 (6 sale×12months×3years) |
| Won contract/value fallback total |5,695,000,000 VND |
| Source checksum SHA256 |593ac806f60b11c6335dbf0586c975fd45b6a6b7ccbee7198c51a190a782d180 |
| Rerun |AlreadyImported, không thêm record |
| Source đổi/unknown/orphan/precision |refused; duplicate constraint rollback cả Core+Sales |

Counts/ID/sum/reference được assert từ PostgreSQL trong SalesImportTests; checksum/counts cũng có report CLI `artifacts/phase03-sales-map-final.json`. Source fixtures cũ không đổi.63 file legacy và porcelain status kiểm tra không thay đổi;110 file target trước Phase03 đã copy giữ trong private `.local/phase02-preserved` trước khi sửa. Không xuất dữ liệu private vào tài liệu.

11 deliverables:

1. [Kiến trúc backend](../architecture/SALES-BACKEND.md).
2. [Domain model](../architecture/SALES-DOMAIN.md).
3. [ERD/database/migrations](../architecture/SALES-DATABASE.md).
4. [Business rules/state matrix](../architecture/SALES-RULES.md).
5. [Authorization matrix](../architecture/SALES-AUTHORIZATION.md).
6. [API inventory và ví dụ synthetic](SALES-API.md).
7. [Business parity matrix/formulas](SALES-PARITY.md).
8. [Synthetic migration/reconciliation](SALES-MIGRATION.md).
9. [Test report](SALES-TESTS.md).
10. [Risk/pending decisions](SALES-RISKS.md).
11. Báo cáo gate này.

Blocker hiện tại: manifest pinned MinIO tiếp tục denied/unauthorized; SeaweedFS candidate chưa được chọn vì critical advisory đã ghi SALES-RISKS. Không workaround auth/TLS/advisory/license, không dùng MinIO của project khác. Runtime storage disabled fail-closed503, không fallback fake. Cần provider Local được duyệt và kiểm thử thật upload/download/checksum/archive/recovery trước khi đóng P03-E và full gate.

Các quyết định owner cần review tiếp: duplicate theo company/archived, customer share xuyên BU, survey/won validation nghiêm hơn, immutable care, reassign/archive/reopen/correction policy, BGD admin scope và custom reporting block. Không tự coi policy Local là owner approval. Giữ import/export và AI care-summary trong backlog; không scheduling/delivery/ERP/notification/drafts/live migration/cutover.

GitHub Actions **NOT RUN**; không có remote/commit/push theo scope. Không gọi external SMTP/AI/ERP/MQTT/Web Push hoặc truy cập Production Redis/Vercel. **Dừng gate Phase03; không full PASS và không tự chuyển Phase04.**

Local review: Web http://127.0.0.1:5181/, API http://127.0.0.1:5180/health/live, readiness PostgreSQL/Redis Connected, OpenAPI http://127.0.0.1:5180/openapi/v1.json có27 Sales paths. Anonymous Sales customer API trả401. Đăng nhập bằng tài khoản Local hiện hữu; không reset hoặc tạo thêm tài khoản demo trong Local DB. Sales UI chưa làm; kiểm chứng workflow Sales qua API/integration tests. Dev runner `node tools/dev.cjs` tôn trọng cổng5180/5181 bằng --no-launch-profile, giữ launchSettings IDE gốc.
