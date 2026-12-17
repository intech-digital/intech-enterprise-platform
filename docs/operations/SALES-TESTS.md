# Kiểm thử Phase03 — 16/12/2026

| Thực thi | Kết quả cuối |
|---|---|
| dotnet restore Intech.slnx --locked-mode | PASS7 projects |
| dotnet build Intech.slnx --no-restore | PASS0 warnings/errors |
| Backend unit xUnit | PASS53, FAIL0, SKIPPED0; giữ27 cũ +26 mới |
| Backend integration PostgreSQL/Redis thật | PASS36, FAIL0, SKIPPED0; giữ19 cũ +17 Sales |
| npm ci --ignore-scripts | PASS320 packages installed,321 audited |
| Frontend typecheck/lint | PASS |
| Frontend unit Vitest | PASS6, FAIL0, SKIPPED0 |
| Frontend build | PASS; warning chunk650.99kB/gzip200.26kB |
| Playwright smoke | PASS2 desktop/mobile |
| Playwright Core | PASS2 desktop/mobile |
| npm audit | PASS0 vulnerabilities |
| NuGet include-transitive audit | PASS0 vulnerabilities |
| Worker startup/shutdown | PASS |
| Baseline CLI dry-run | PASS24/45/12, Issues0 |
| Sales CLI dry-run | PASS24/45/12, Issues0; không gọi đây là import runtime |
| Actual synthetic PostgreSQL import | PASS qua xUnit;24 customer/45 opp/12 users/9 stages; rerun idempotent/rollback/money/references |
| Fresh/upgrade migrations và model snapshot | PASS; giữ5 Core migrations, thêm1 Core+2 Sales |
| Local guarded migration | PASS `Verified Local Core and Sales migrations applied` trên127.0.0.1:55432/intech_foundation |
| Idempotent scripts | Xem artifacts/phase03-core.sql và phase03-sales.sql; model pending changes0 |
| Repository guards/Gitleaks8.30.1 | PASS; Git-eligible tracked+untracked, không scan private Local config để xuất dữ liệu |
| dotnet publish và config exclusion | PASS Release; không appsettings.Local.json trong publish output |
| Legacy preservation | PASS63 hashes,0 changed, working-tree status unchanged |
| Actual S3 integration | BLOCKED; không tính là test PASS hoặc SKIPPED |
| GitHub Actions | NOT RUN theo lệnh không remote/push |

TRX full suite cuối: `artifacts/phase03-tests/phase03-acceptance_net10.0_20261216114234.trx` (53 unit), `phase03-acceptance_net10.0_20261216114308.trx` (36 integration). Bao gồm assertion result/reopen/correction và history changed fields/atomic audit. Artifacts ignored, không commit log/test-state/credentials.

Sales unit:18 transition edges;4 illegal edges; prerequisites, array-order quote precedence, money/timezone boundaries, tax/contact/link. Integration17:10 workflow/roles/scopes/concurrency/CSRF/targets/archive cases,2 file cases,5 import/migrations/KPI/decimal cases. File fake chỉ trong TestServer; actual runtime disabled trả503 và không tạo metadata giả thành công.

Golden legacy:3 kỳ ×6 sale với month/YTD target/actual, open/pipeline/near, slow/idle/risk/load/average;2 company blocks mỗi kỳ với target/actual/slow/near/risk. Company/BU/source/service aggregates và6 chiều trends dùng SQL; fallback missingWonDate/zeroContractValue và giá trị vượt JS safe integer test riêng. Không tuyên bố UI legacy hay toàn bộ business parity.

Đã sửa lỗi gặp trong quá trình triển khai, không disable test: LINQ order sau constructor projection không dịch SQL→đưa OrderBy lên group key; expectation trend tháng không có customer được sửa thành so count thật trong rolling window; baseline và Core browser launch profile IDE ghi đè Test→runner dùng --no-launch-profile và cả hai environment Test. Browser rerun2+2 PASS, không nới assertion NotConfigured hoặc cho Test host chạy Development. Những lượt lỗi trước được giữ trong terminal/history; số trên là lượt cuối.

Một lượt build bị Windows giữ DLL bởi API Local vừa mở; đã dừng đúng executable project sau khi xác minh đường dẫn, build lại PASS0 warnings/errors rồi chạy full suite53+36 PASS. Không kill process hoặc container ngoài project.

Các giới hạn chưa test: real S3, Production security/load/latency/HA, custom name-based block config, arbitrary missing-date migration recovery, live migration/files/AI/import-export UI. Xem SALES-RISKS, không gộp các phần này vào PASS Local.
