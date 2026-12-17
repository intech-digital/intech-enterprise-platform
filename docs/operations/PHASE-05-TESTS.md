# Kiểm thử và business parity Phase05

Ngày16/12/2026; Local/synthetic. Không tuyên bố nghiệm thu business owner, Production hoặc CI remote. Baseline Phase04 được reverify trước triển khai:53unit backend+51integration PostgreSQL,21frontend+14browser trước đó. Giữ suite, không bỏ assertion bảo mật/disable test.

## Kết quả đã thực thi

| Nhóm / lệnh | Kết quả cuối | Bằng chứng |
|---|---|---|
| dotnet restore Intech.slnx --locked-mode | PASS | Lockfiles hiện hữu, Worker thêm project reference Sales; không chọn package version mới |
| dotnet build Intech.slnx --no-restore | PASS | 0warning/0error |
| dotnet test Intech.slnx --no-build | **74unit +73integration PASS;0FAIL/0SKIP** | TRX phase05-gate dưới tests/backend/*/TestResults; sau bổ sung recipient options, ReportingTests8case chạy lại PASS |
| npm ci --ignore-scripts | PASS | 320package installed/321audited |
| npm run typecheck / lint / test / build | PASS |25Vitest,5files; maxchunk285,27kB |
| npm run test:browser | PASS2 | Health desktop/mobile .NET actual |
| npm run test:core-browser | PASS2 | Login/forcedchange/org/users/policy/files/audit/denial/logout; owned PostgreSQL |
| npm run test:sales-browser | PASS16 |10case cũ giữ nguyên+6Phase05; actual API/PG/Worker |
| Tổng suite không đếm lặp focused runs | **192PASS;0FAIL/0SKIP ở kết quả cuối** |74+73+25+2+2+16; tăng53 so với139Phase04 |
| npm audit --audit-level=high | PASS |0vulnerability |
| node tools/audit-backend.cjs | PASS |0vulnerable NuGet package, transitive included |
| node tools/check-repository.cjs / scan-secrets.cjs | PASS | Eligible source kể cả untracked, Gitleaks8.30.1 redacted; Git chưa có HEAD nên không có lịch sử commit mới để scan |
| EF pending-model cả Core/Sales | PASS |0modelchange; idempotent SQL generated artifacts/phase05-foundation.sql và phase05-sales.sql |
| Worker lifecycle / migration CLI dryruns | PASS |smoke-worker.cjs, business và Sales synthetic dryrun valid24/45/12 |
| Explicit Foundation/Demo upgrade và rerun | PASS |6+2→6+6 /6+4→6+6; migration-preservation artifacts |
| API publish | PASS |Release output không chứa appsettings.Local.json |
| Demo runtime/reconciliation/capture | PASS |Completed run, Sent fake,1attempt; baseline24/45/12 giữ nguyên;56SalesOpenAPI paths |
| GitHub Actions | **NOT RUN** |Không remote/commit/push trong phase này; local checks không phải CI GitHub đã chạy |

Các lần kiểm đầu phát hiện selector test draft dùng button thay link và Core select ghép label+value làm hai Core browser test FAIL. Draft selector sửa đúng role, Core component sửa aria-labelledby; giữ assertion Core cũ, chạy lại PASS2. Lỗi compile thiếu using trong test bổ sung đã sửa; không giấu failures ban đầu hoặc count chúng là skipped. Kết quả bảng là lần kiểm cuối của từng nhóm, không phải tổng cộng mọi lần chạy.

## Coverage nghiệp vụ mới

Secret scan có một lần FAIL do rule generic-api-key nhận nhầm chuỗi mô tả dài tại dòng36 của chính tài liệu này. Đã kiểm tra đó là văn bản tự viết, không phải credential; viết lại câu có khoảng cách và nghĩa rõ hơn rồi chạy lại Gitleaks PASS. Không thêm allowlist, không tắt rule hoặc bỏ qua finding.

| Test file / cases | Chứng minh |
|---|---|
| SalesDraftTests7 | Partial PG persistence, owner/admin/crosscompany/viewer, simultaneous stale autosave412, discard, failedpromotion giữ nội dung,3promotion đồng thời cùng UUID, KPIexclude, enum null/3values/invalid/filter/history/stale |
| AutomationRulesTests21 | Multiple hours/day/VN boundaries, disabled/activation, strict threshold/terminal/archive, stableissues/backoff, exactdecimal/customUUIDblocks, invalid thresholds, isolated execution/sink guards |
| ReportingTests8 | Xem trước chỉ đọc; kiểm tra cấu hình, CC, phạm vi, mẫu và phiên bản. Danh sách có director không membership; yêu cầu thủ công không tạo trùng; claim đồng thời; snapshot bất biến tại DB; thu hồi quyền; kết quả lỗi/thử lại/không rõ; hai người trùng tên khác BU có snapshot riêng; loại người inactive; slot bền vững không phát lại lịch sử |
| AutomationRecoveryTests3 | Expiredgenerationlease recover, deliverylease→Ambiguous/manualduplicateack, backoff5→terminal, concurrent stableissue/resolve/recurrence episode2 |
| LocalSmtpSinkTests3 | TcpListener riêng trên127.0.0.1; HTML tiếng Việt UTF8, MIME và Message-ID;250ACK→Accepted, mất ACK→Ambiguous, SMTP550 tại RCPT→Rejected trước khi gửi body |
| ReportParityTests1 | Sales structured report từng company/kỳ đối chiếu MailTpl golden month/YTD/targets/open/pipeline/near/slow/risk, exact block totals, scope/escapedrender/version/watermark |
| Vitest mới4 | Nullable classification, state labelkhông nhầm inboxsent, typedconfig+CSRF/frozenversion, explicit save flush edits phát sinh trong requestđangchạy |
| Browser P05-01 | Partial autosave/refresh/APIrestart/failedpromote/saveexit/continue/promote/idempotentclassification/filter/edit/history/otheruser404 |
| Browser P05-02 | Two-tab conflict giữ losingtext; offline rõ chưa durable, online retry/refresh; discardconfirm |
| Browser P05-03 | UI schedule/recipients/blocks persisted; preview khôngrun; actualWorker restart thay fakeRejected→Failed, authorizedretry→Accepted/Sent attempt2; thresholdsave/scan |
| Browser P05-04 | Viewer không cấu hình/gửi/threshold; API403/draftdenial |
| Browser P05-05 | Process Chromium mới login và khôi phục draftserver; logout/login userkhác không thấy payload/GET404 |
| Browser mobile mới | Draft/report/alert routes không documenthorizontaloverflow; ảnh actualmobile |

Legacy goldens/fixtures giữ byte nguyên. Bộ SalesImportTests gốc vẫn kiểm đầy đủ month/YTD/idle/risk/load/average/company/source/UTCfallback; chỉ migrationcount assertion4→6 theo schema thật. Custom block identity chuyển từ legacy displayname sang UUID; import tên mơ hồ vẫn báo lỗi, không tự ghép. Scoped reports chỉ cộng phần được recipient phép xem. Các công thức đã verify không đồng nghĩa đầy đủ Excel/CRM/file parity.

## Ảnh runtime

Ảnh nằm `artifacts/phase05-screenshots/`, dữ liệu synthetic; không chứa mật khẩu. Các screenshot Test từ disposable DB được giữ sau cleanup; bộ Demo từ runtime phục vụ review. Đã mở trực tiếp ảnh desktop/mobile/reporteditor/preview/draftconflict/recovery để tự kiểm. Sửa khoảng cách status và field đầu của draft để không chạm nhãn; Core accessible select cũng được sửa. Không có independent reviewer approval hoặc WCAG audit đầy đủ.

| Màn hình | Ảnh |
|---|---|
| Demo cấu hình đầy đủ | [Desktop](../../artifacts/phase05-screenshots/demo-report-editor.png), [mobile editor](../../artifacts/phase05-screenshots/demo-mobile-report-editor.png) |
| Preview/accepted fake | [Preview](../../artifacts/phase05-screenshots/demo-report-preview.png), [delivery](../../artifacts/phase05-screenshots/demo-report-delivery.png) |
| Nháp bền vững | [Danh sách](../../artifacts/phase05-screenshots/demo-drafts.png), [recovery](../../artifacts/phase05-screenshots/demo-draft-recovery.png), [conflict](../../artifacts/phase05-screenshots/desktop-draft-conflict.png) |
| Phân loại/history | [History](../../artifacts/phase05-screenshots/desktop-classification-history.png) |
| Failure/retryattempts | [Failed](../../artifacts/phase05-screenshots/desktop-report-failed.png), [history](../../artifacts/phase05-screenshots/desktop-report-history.png) |
| Alert Engine | [Demo](../../artifacts/phase05-screenshots/demo-alerts.png), [threshold](../../artifacts/phase05-screenshots/desktop-alert-engine.png), [mobile](../../artifacts/phase05-screenshots/mobile-alerts.png) |
| Authorization | [Denied](../../artifacts/phase05-screenshots/desktop-automation-denied.png) |

`capture-phase05-demo.cjs` tạo/reuse một disabled config + partialdraft + stablemanualrequestId, không thay businessrecords. `phase05-demo-runtime.json` ghi run/delivery/transport và OpenAPI count; `phase05-demo-reconciliation.json` đối soát business. API/Web/Worker profile dùng manifest private giữ thông tin đăng nhập, không in/copy vào report.

## Giới hạn bằng chứng

Production SMTP/employee inbox/credentialprovisioning **NOT RUN**. Actual S3 **BLOCKED**; fake sink/adapter không thay thế S3/email Production. Long-haul/multi-machine recovery, fault injection ở mọi instruction, benchmark lớn, full accessibility/security review/manualUAT **NOT RUN**. Crash/lease được kiểm deterministic với clock và PG; browser có actual Worker processrestart nhưng không khẳng định đã chứng minh mọi failure mode hệ điều hành. Full CRM restore/Excel/filemigration/AIgovernance còn trong riskregister. Không làm Legacy npm workflow trong Phase05 vì Legacy chỉ đọc; source/status63file được xác minh không đổi.
