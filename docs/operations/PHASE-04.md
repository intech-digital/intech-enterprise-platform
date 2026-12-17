# Phase04 — Sales Frontend, gate Local

Đã triển khai frontend Sales tiếng Việt trong Enterprise Platform hiện hữu, theo giao diện legacy người dùng chỉ định. Các màn hình dùng API .NET và PostgreSQL thật; Demo cô lập đang phục vụ review. **Sẵn sàng review Local có điều kiện, chưa full PASS**: actual S3 attachment BLOCKED và các khoảng parity được ghi rõ. Không bắt đầu Phase05.

| Gói | Trạng thái | Bằng chứng / giới hạn |
|---|---|---|
| P04-A Architecture/layout | PASS Local | Feature routes lazy, sidebar/header/breadcrumb/mobile, Core guards/session/CSRF, reusable forms/tables/dialogs, exact money, cache user isolation; warning650.99kB xử lý, max285.27kB |
| P04-B Dashboard | PASS trong scope metrics đã verify | Actual period/company/BU/owner filters, pipeline snapshot khác results kỳ, contact chart/owner/company/BU/service/source/KPI; goldenE2E01 và backend |
| P04-C Customers | PASS Local tested workflows | Create/edit/detail/history/related/search/filter/page/sort; duplicate409, viewer/directURL denial, concurrent412 giữtext; archive/reassign backend tested, chưa browsercase riêng |
| P04-D Opportunities/pipeline | PASS Local |9stages, create/detail/edit, customer lookup/contact prefill, scope/service/close filters, list/pipeline, actions do servercaps; không drag/drop bypass |
| P04-E Business workspace | PARTIAL / BLOCKED files | Intake/survey/quotesadd-edit-archive/carepending-complete/nextclear/nego/results/history/reopen thực; metadata và fake storage tests đạt; actual S3 chưa chạy |
| P04-F KPI/targets | PASS verified formulas |12monthly targets+versions, month/YTD/year actual/target, company/BU/service/source, trends6/12/24; exact decimal; không gọi wonValue là doanh thu kế toán |
| P04-G Configuration | PASS supported read/Core scope; PARTIAL parity | Standard catalogs/dynamic scoped regions và Core org/accounts reuse; arbitrary config/threshold/custom blocks chưa approved typed capability |
| P04-H Legacy parity | PARTIAL có register | F01–F20 screen/action/API/rights/test/gap matrix; scoped snapshot export+typed synthetic customer import và AIadapter/manualsummary có thật; fullrestore/CRM/Excel/mailreport config/careDone còn gap |
| P04-I Demo/S3 | Demo PASS; S3 BLOCKED | OwnPG/UUID/volume/ports,12privatecredentials/forcedchange, idempotent seed/no reset, counts24/45; MinIO denied/no-maintenance, Seaweed criticalpatchedNone |
| P04-J Tests/docs/business gate | Automated checks PASS; business/independent finalreview pending |53unit+51integration+21frontend+14browser; audit/scans/migrations/CLI/Worker; manualUAT/completeWCAG/Production/remoteCI NOT RUN; review limitations bên dưới |

## Review runtime và dữ liệu

- Web Demo: http://127.0.0.1:5183/sales; đăng nhập http://127.0.0.1:5183/login.
- API readiness: http://127.0.0.1:5182/health/ready (200); OpenAPI http://127.0.0.1:5182/openapi/v1.json (200,38Sales paths, trước27).
- Tài khoản synthetic và mật khẩu ngẫu nhiên nằm private `.local/demo/manifest.json`; mở trực tiếp trên máy, không in/copy vào report. Director-demo đã đổi mật khẩu lần đầu sang changedPassword riêng trong manifest khi capture; tài khoản khác vẫn forcedchange. Setup rerun không reset.
- Demo baseline PostgreSQL:24customers,45opportunities,12users+12credentials,9stages,45intakes,64quotes,30cares,315history,216targets; totalwon5695000000.00.6Core+4Sales migrations. Setup rerun và stop/start giữ baseline, login đã đổi vẫn hoạt động; `verify-sales-demo.cjs` PASS.
- Local operator `intech_foundation`55432 giữ6Core+2Sales migrations,0customers/0opportunities khi xác minh; không seed hoặc resetadmin. Redis56379 và legacy không dùng cho Demo/Test.

## Thay đổi và xác minh

Kiến trúc/routes/screens/UI–API mapping tại [SALES-FRONTEND](../architecture/SALES-FRONTEND.md). Backend tối thiểu thêm scoped lookups/capabilities/storage-status/actions/transfer/snapshot/assistant; trendswindow/owner và dynamicregions; hai additive migrations summary/usage/quota. Không thay oldmigration semantics hoặc fixture. Không thêm package/runtime fake.

Kết quả cuối: restore/build0warning/0error,53backendunit+51integration,21frontendunit,2healthbrowser+2Corebrowser+10Salesbrowser đều PASS;0FAIL/0SKIP trong các lần chạy cuối. npm/NuGetaudit0findings, Gitleaks/sourceguardPASS, EFmodelpending0, SQLidempotentscriptPASS, Worker/CLI/reconciliationPASS, APIpublish loại privateconfigPASS. Lệnh, caseIDs, ảnh và giới hạn trong [SALES-UI-TESTS](SALES-UI-TESTS.md). CIdefinition đã thêm Salesbrowserstep nhưng **GitHub Actions NOT RUN**.

Đã mở ảnh actual desktop/mobile và sửa label select, wrapping mobile cells, date atom, currency unit. Detector một lần0findings, logo origin embedded+fontslicense/source đầy đủ. Fresh visual reviewer nêu2fix về ngày/currency đã sửa và tự kiểm recapture; reviewer dừng vì usage-limit trước finalVerdictPass. **Không có independent final approval**; self-review không được gọi là toàn diện độc lập. Không đổi DESIGN.md visual identity. Skill firstviewport tool chỉ chụp login do guard, không dùng làm bằng chứng Sales.

## Deliverables

1. [Architecture](../architecture/SALES-FRONTEND.md), gồm screen inventory, route inventory và UI–API mapping (deliverables1–4).
2. [Legacy UI parity matrix](SALES-UI-PARITY.md) F01–F20 và từng action/test/gap.
3. [Demo seed/start/stop/private credentials](SALES-DEMO.md).
4. [Business E2E report và screenshot inventory](SALES-UI-TESTS.md), ảnh trong `artifacts/phase04-screenshots/`.
5. [Risk/pending decisions](SALES-RISKS.md), [S3 investigation](../architecture/CORE-STORAGE.md).
6. Báo cáo Phase04 này và checklist; README/DECISIONS/MODULES cập nhật, tài liệu lịch sử phase trước giữ nguyên.

## Khoảng thiếu và acceptance gate

Actual file privatebucket/anonymous-deny/upload/download/checksum/archive/interrupted-upload/recovery còn BLOCKED; UI khóa thao tác và API503, fake chỉ test. MinIO officialimage chưa truy cập được, upstream archived; SeaweedFS có image nhưng advisory critical chưa patched. Không chọn provider Production hoặc bypass registry/TLS/security.

Gaps công khai: customreport blocks/config/recipient/schedule/template/send/retry (P05-C), dynamicalert thresholds/notification/PWA/WebPush (P06), fulllegacy restore/CRMshape/Excel/filemigration (P08), AIprovider thật và summaryretention/careDone governance. JSONexport có thật nhưng không fullrestore format. Standard catalogs chỉđọc; Coreorg/users vẫn quản lý qua Core.

Business owner còn review duplicate/scope/BUsharing/survey/won/completedcare/archive/reassign/reopen/correction, BGDscope thực, formulas/customblocks và privacy/retention. Test fixture không đại diện Production; manualUAT/performance/completeWCAG/Productionsecurity chưa thực hiện.

Legacy63file SHA256 và `git status --porcelain --untracked-files=all` không đổi;149targetfiles trước Phase04 đã preserve, không mất originalfile; oldmigrations và4fixtures không đổi. Không đọc/copy CRM/secret thật; không ProductionRedis/Vercel/SMTP/AI/ERP/MQTT/WebPush; không remotecreation/commit/push/merge/deploy. Gitworkspace vẫn untracked như đầu phase.

Readiness Phase05: nền tảng frontend và Demo đủ để owner review, chưa có phê duyệt tự động chuyểnphase. Dừng ở gate Phase04, chờ quyết định về S3, gaps và policy; **không tuyên bố fullPASS**.
