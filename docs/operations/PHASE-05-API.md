# API và UI Phase 05

API nằm trong ứng dụng .NET hiện có, cookie authentication/CSRF/no-store/ProblemDetails của Core. Mutation dùng X-CSRF-TOKEN; sửa/bỏ/promote/retry dùng If-Match. Không có public business endpoint hoặc HTTP pump Worker. DTO reject unknown fields; payload lỗi không được log.

## Inventory

Base `/api/sales`:

| Resource | Methods | Nội dung / quyền |
|---|---|---|
| /drafts | GET, POST | Phân trang nháp của mình / tạo partial, non-viewer |
| /drafts/{id} | GET, PUT, DELETE | Owner + current org scope; version cho mutation; delete là discard |
| /drafts/{id}/promote | POST | If-Match, validation đầy đủ, transaction/idempotent |
| /opportunities | GET/POST hiện hữu | Thêm classification filter; POST draftId chuyển qua cùng promotion service |
| /opportunities/{id} | GET/PUT hiện hữu | Classification nullable trong record và payload; history/audit hiện hữu |
| /reporting/status | GET | Mode/Worker/timezone/catch-up/productionSmtpVerified=false, không secret |
| /reporting/recipient-options | GET | companyId/BU, manager+scope, UUID/displayName/role active gồm director không membership |
| /reporting/configurations | GET, POST | Danh sách scope và tạo typed config; manager/admin/director |
| /reporting/configurations/{id} | GET, PUT | Cấu hình/phiên bản, scope immutable |
| /reporting/configurations/{id}/preview | POST | recipientId/year/month, chỉ read/render, không outbox |
| /reporting/configurations/{id}/execute | POST | UUID requestId, durable manual run, không đồng nghĩa sent |
| /reporting/runs | GET | configurationId bắt buộc, phân trang, current Manage scope |
| /reporting/runs/{id}/deliveries | GET | Từng UUID người nhận/copy/status/attemptCount/version |
| /reporting/deliveries/{id}/attempts | GET | Durable history, safe errorCode/correlation |
| /reporting/deliveries/{id}/retry | POST | If-Match, acknowledgePossibleDuplicate khi Ambiguous |
| /reporting/snapshots/{id} | GET | Recipient hoặc config manager, recheck current recipient authorization |
| /alerts | GET | Current findings, kind/company/BU/page/size; Core scoped |
| /alerts/scan | POST | Manage scope; đối soát condition state, không đổi thresholds |
| /alerts/rules | GET, PUT | Typed company/BU defaults/override; If-Match0 khi tạo mới |
| /alerts/history | GET | Scoped issue state/episode, phân trang |
| /actions | GET hiện hữu | Compatibility adapter gọi AlertEngine, giữ DTO cũ |

API list/pagination bounds reuse SalesService.Bounds. Draft ownership sai404; viewer mutation403; stale412; missing If-Match428; invalidenum/config400; đóng draft409; transport disabled503. GET reporting/status không yêu cầu Manage vì chỉ chứa trạng thái kỹ thuật an toàn. Không lộ SMTP credentials, snapshot HTML/outbox body qua ordinary delivery list.

## Routes và tương tác thực

| Route | Component / workflow |
|---|---|
| /sales/drafts | Drafts: list, timestamp, continue, confirm discard |
| /sales/opportunities/new?draft=UUID | OpportunityEditor + useDraftSession: partial restore, autosave, flush, offline/conflict, saveexit/promote |
| /sales/opportunities và ?view=board | ListFilters classification; nhãn trên list/pipeline/detail; create/edit/history |
| /sales/reports | Reports/ReportEditor: scope/giờ/ngày/content/role/UUID/CC/templates/team/blocks; previewiframe; manualconfirm; run/delivery/attempt/snapshot/retry |
| /sales/alerts | Alerts: current findings/kind/company/BU, related opportunity, threshold editor/scan và condition history |

Sale/viewer vào reports vẫn xem Dashboard đọc hiện hữu; không hiện nút cấu hình/gửi. Controls không thay kiểm tra server. Query key chứa userId, Core clear cache khi logout/identity change; không dùng payload demo giả trong production components. React/TS/MUI/TanStack Query và visual identity DESIGN.md tiếp tục dùng nguyên nền Phase04. Reports/Alerts/Drafts lazy chunks; max chunk vẫn285,27kB.

Các màn hình chạy thật trong [screenshots](PHASE-05-TESTS.md), không phải mockup. Inventory parity cũ trong [SALES-UI-PARITY](SALES-UI-PARITY.md) giữ bối cảnh lịch sử; report configuration/customblocks và threshold gaps được Phase05 cập nhật trong gate mới, không coi các gap khác đã đóng.
