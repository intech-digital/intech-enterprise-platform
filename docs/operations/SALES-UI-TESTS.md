# Business UI test report — 16/12/2026

Phạm vi Local synthetic: .NET API thật, PostgreSQL17.9 thật, browser Chromium/Pixel7; external services tắt. Không mocked API làm bằng chứng E2E. Bộ fake provider/storage chỉ nằm TestServer integration; không tính là S3 hoặc AI runtime thật.

## Kết quả đã chạy

| Kiểm tra | Kết quả |
|---|---|
| `dotnet restore Intech.slnx --locked-mode` | PASS |
| `dotnet build Intech.slnx --no-restore` | PASS,0 warnings/0 errors |
| `dotnet test Intech.slnx --no-build --logger trx` | PASS53 unit +51 integration; FAIL0/SKIPPED0 |
| EF pending model Foundation/Sales và idempotent Sales SQL script | PASS, pending0 |
| `npm.cmd ci --ignore-scripts` | PASS,320 packages; lockfile giữ pins |
| `npm run typecheck`, `lint`, `test`, `build` | PASS;21 unit tests,0FAIL/0SKIP; chunk max285.27kB, không warning chunk500kB |
| `npm run test:browser` | PASS2, desktop/mobile health/shell hiện hữu |
| `node tools/test-core-browser.cjs` | PASS2, Core desktop/mobile hiện hữu |
| `npm run test:sales-browser` | PASS10,8desktop+2mobile, actualAPI+disposablePG;0FAIL/0SKIP ở lần chạy cuối |
| `npm audit --audit-level=high` / `node tools/audit-backend.cjs` | PASS,0 npm vulnerabilities/0 NuGet vulnerable packages |
| Repository guard/Gitleaks8.30.1 publishable source including untracked | PASS; không scan/dump private `.local` |
| Worker smoke / Foundation+Sales migration CLI dry-run | PASS |
| API Release publish, private appsettings exclusion | PASS; không có appsettings.Local.json trong publish output |
| Demo setup rerun và `verify-sales-demo.cjs` | PASS, baseline24/45/12 và10migrations |
| Runtime OpenAPI | PASS200;38 Sales paths, Phase03 có27 |
| Actual S3 integration | BLOCKED; metadata/fake adapter không thay thế actual evidence |
| Real AI/SMTP/ERP/WebPush; Production/deploy | NOT RUN, ngoài scope |
| Remote GitHub Actions | NOT RUN, không remote/commit/push |
| Manual business UAT / toàn bộ WCAG & performance SLA | NOT RUN; cần chủ nghiệp vụ nghiệm thu |

TRX ở `tests/backend/*/TestResults/`; reports/audit/SQL/reconciliation và ảnh ở `artifacts/`, tất cả ignored. Font/license/source manifests là asset được giao, không credential. Git history mới chưa có HEAD để scan; không tuyên bố đã scan remote history.

## Sales browser cases

File `src/frontend/enterprise-web/tests/sales/sales-workflows.spec.ts`, chạy theo thứ tự trong **mỗi DB test mới**, cùng synthetic record IDs private. Test01 lấy golden trước khi các case khác ghi. Test02 lưu record IDs dùng cho scope/concurrency; không chạy riêng test phụ thuộc trên Demo.

| ID | Bằng chứng / assertion thực |
|---|---|
|01 | Login+forced password, dashboard24customers/45opportunities/wonYear5695000000.00;6sale actual/target so golden16/12; filterINSTI6customers; trends render |
|02 | Customer create/edit/reload, duplicate409 giữtext; opportunity9007199254740993.01 roundtrip, intake immutable, illegaltransition409 + UI prerequisite; theo→survey→quote;2rounds khác ngày vẫn lấy ordinal cuối; thêm/sửa/archive3rd và fallback; care completed+pending→completed clear nextDate; negotiation; won83.000.000,05; history; refresh+APIrestart giữTrúng |
|03 | Manager Mất với reason, privileged terminal correction, reopen cần reason và history server |
|04 | Viewer UI/action denial403; other-owner sale đọc nhưng không edit; company/directURL404; manager scoped list và cross-company denial |
|05 | Hai tab sửa cùngcustomer, winner persist, stale412, losing text vẫn còn, không overwrite |
|06 | Manager cập nhật đủ12months decimal100000000.01, API đọc đúng; sale không có write UI và API403 |
|07 | Admin download snapshot schema2 gồm intake/history, không credential/objectkey; previewtyped synthetic, consent required, import thật, duplicate409 không merge |
|08 | Manual reviewed summary consent+PG/reload; chat503 thật, senddisabled; actual fileupload503 và storage-status unavailable |
| Mobile1 | Dashboard/customer list/pipeline/catalogs, navigationdrawer, DOM không overflow viewport |
| Mobile2 | Customer formlabels/required/longname, drawerclose và actioncuối dùng được |

Frontend15 Sales tests +6 Core/health cũ =21: money JSON source+BigInt/decimalvalidation/Vietnam-midnight, native required, conflictversionfreeze,6HTTPstatus recovery, transitionscaps, quotationCSRF/exactmoney, cacheperuser, carepending/responsible/date/version và URLdashboardfilters. Backend giữ53unit/36integration cũ; thêm15integration (lookups/caps5roles, exactdecimal, synthetictransfer, AIquota/consent, summaryprivacy/immutable, Demo+guard4, snapshot, catalog/trends). Chỉ sửa assertion migration count trong SalesImportTests2→4 tương ứng additive migrations, không xóa/skip tests cũ.

Các lỗi trong lần chạy trung gian đã xử lý: selector required-star/combobox accessible name; chờ confirmation archive kết thúc trước kiểm summary; login harness chờ rate limit thật thay vì vượt20request/phút; private Windows ACL ghi DACL riêng thay vì đòi SeSecurityPrivilege; pg_isready dùng TCP sau init. Không giảm validation/server policy để làm tests xanh. Test helper xóa password inputs trước assertion/snapshot lỗi; traces/video tắt và screenshot chỉ chụp business screens. DB test bị dừng và loại disposable container sau test, không reset DB operator.

## Ảnh giao diện thực tế

Ảnh `artifacts/phase04-screenshots/`, không mockup/generated art. `desktop-*`/`mobile-*` chụp test DB sau tác vụ synthetic; số lượng có thể khác baseline hoặc chỉ ISV vì role và delta test. `demo-*` chụp profile Demo baseline riêng24/45.

- Dashboard: `demo-dashboard.png`, `desktop-dashboard.png`, `demo-mobile-dashboard.png`.
- Customer: `demo-customers.png`, `desktop-customer-detail.png`, `desktop-concurrency-conflict.png`, `mobile-customers.png`, `mobile-customer-form.png`.
- Opportunity: `demo-pipeline.png`, `demo-opportunity.png`, `desktop-quotes.png`, `desktop-care.png`, `desktop-results.png`, `desktop-opportunity-history.png`, `desktop-manager-history.png`, `mobile-pipeline.png`.
- Catalog/targets/trends/transfer/assistant: `mobile-catalogs.png`, `demo-targets.png`, `demo-trends.png`, `desktop-transfer.png`, `desktop-assistant.png`; alerts `demo-alerts.png`.

Desktop1440×1000; mobile PlaywrightPixel7 CSS412×839/DPR2.625 theo device descriptor (native screenshot pixels lớn hơn CSS), Demo mobile393×851/DPR1. Drawer chụp viewport, dashboard có full-page để đọc tổng hợp. Review cần mở ảnh native và kiểm mobile rows/labels, longtext, active tabs, unavailable/error, không suy từ build.

Không được dùng test08 (503) để tuyên bố attachment upload/download thành công. Private bucket/anonymous denial/real checksum/archive/interrupted-upload/recovery chưa chạy vì chưa có provider phù hợp. Gate vẫn có điều kiện.

Visual review: independent reviewer reported two focused fixes (date wrapping and mobile currency orphan), applied and recaptured. Final independent Verdict Pass NOT RUN after reviewer usage-limit failure; self-review verifies corrections only. This does not grant whole-surface independent approval. Detector ran once with0findings.
