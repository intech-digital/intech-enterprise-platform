# Sales Frontend — Phase04

Ứng dụng React/TypeScript strict hiện hữu được mở rộng, không tạo project mới. Nguồn UI do người dùng chỉ định là legacy `public/index.html`; sidebar tối250px, teal, Be Vietnam Pro tự host, bảng gọn và drawer nghiệp vụ được giữ theo cách làm việc quen thuộc. [PRODUCT](../../PRODUCT.md) và [DESIGN](../../DESIGN.md) ghi bối cảnh và tokens. Đây là Web responsive; chưa phải Notification PWA.

## Kiến trúc và hợp đồng

`src/frontend/enterprise-web/src/sales/` chia customers, opportunities, reporting, configuration và assistance. Quote/care nằm cùng workspace opportunity vì cùng parent version. `routes.tsx` lazy-load các feature; `Shell.tsx` dùng Core session, menu theo vai trò, breadcrumb, trạng thái Demo và mobile drawer. `session.tsx` chứa guard dùng chung cho cả Core/Sales. Các trang Core users/organization/audit/storage/settings được tái sử dụng.

`sales/api.ts` gọi coreApi với cookie, CSRF và decoder tiền. Query keys bắt đầu `sales,userUUID`; đăng nhập đổi tài khoản hủy query đang chạy, xóa cache rồi lấy session mới; đăng xuất xóa cache/CSRF. Server trả capabilities và transition prerequisites. UI chỉ ẩn/disable theo response; mọi quyền, trạng thái và scope vẫn do server xét lại, kể cả URL trực tiếp. Lookups trả UUID/tên hiển thị trong phạm vi, không trả username/password/hash; có giới hạn rõ ràng thay vì âm thầm cắt danh sách.

Mọi edit có snapshot If-Match/version cố định trong thời gian biểu mẫu/confirmation mở; targets giữ12 versions. Thành công invalidate/refetch dữ liệu từ server. HTTP401 đưa về login,403 báo quyền,404 báo không có trong phạm vi,409 báo trùng/trạng thái,412 giữ text và hướng dẫn tải bản mới để đối chiếu; không tự ghi đè hoặc retry mutation. Chưa autosave/durable draft.

Tiền JSON được đọc bằng reviver `context.source` trước khi JS Number làm tròn; decoder chuyển các field tiền/12months sang chuỗi lexical, các số đếm/version sang number. Input tiền là text với regex18 chữ số nguyên/2 thập phân; backend decimal là nguồn kiểm tra cuối. Trình bày tiền bằng BigInt/Intl, không cộng tiền bằng float ở UI. Browser thiếu JSON source context bị từ chối rõ ràng; đã kiểm Chromium qua Playwright, các browser cũ cần compatibility review. DateOnly giữ ngày; timestamp trình bày Asia/Ho_Chi_Minh. Công thức KPI hoàn toàn ở backend theo [SALES-PARITY](../operations/SALES-PARITY.md).

Loading skeleton, empty có hướng dẫn, error có phục hồi. Inputs có ID/label/required, dialogs giữ focus theo MUI, có skip link; bảng chuyển sang từng hàng có nhãn trên mobile, nội dung wrap. Chưa chứng nhận WCAG đầy đủ hoặc UAT của phòng kinh doanh.

Bundle cũ650.99kB được tách route và vendor React/MUI/Router/Query: chunk lớn nhất285.27kB (MUI), React222.28kB; feature lớn nhất≈27kB. Build không còn cảnh báo500kB; không tăng warning limit. Không thêm NPM/NuGet package. Font9 WOFF2 subsets có SIL OFL1.1, nguồn/checksum/license đi kèm; logo copy nguyên bản có origin manifest.

## Màn hình, routes và UI–API mapping

Tất cả `/sales/*` cần session đã đổi mật khẩu; `/sales/transfer` cần director/admin và scope. Core guard không thay backend authorization.

| Màn hình / route | Tác vụ / API phụ thuộc | Quyền và bằng chứng |
|---|---|---|
| Tổng quan `/sales` | GET dashboard; period/company/BU/owner; pipeline snapshot, month/YTD/year, contact chart, source/service/company/BU | Đọc scoped; E2E01 đối chiếu golden |
| `/sales/results`, `/sales/salespeople`, `/sales/reports` | Cùng dashboard read model, tiêu đề/ngữ cảnh khác; actual/targets/risk/load/slow | Đọc scoped; không scheduling/email; nguồn/golden backend |
| `/sales/trends` | GET trends,6/12/24 tháng,6 chiều, owner/company/BU | E2E01 mở thật; backend window/scope tests |
| `/sales/customers` | GET customers search/page/source/industry/region/company/BU/owner/sort/archive | E2E02/04/05, mobile |
| `/sales/customers/new`, `/:id` | POST/PUT customer; GET detail/opportunities/history; POST reassign/archive | Backend capabilities; owner hoặc manager/admin/director trong scope; E2E02/04/05 |
| `/sales/opportunities` | GET opportunities; list/pipeline9 stages; company/BU/owner/service/stage/close dates/sort/archive | Board mỗi stage lấy5 và dẫn list phân trang, không drag-drop; mobile |
| `/sales/opportunities/new`, `/:id` | POST/PUT opportunity, paged customer selector và contact prefill | Scope/owner do API validate; E2E02 |
| `/:id?tab=intake`, `survey` | GET immutable intake; PUT evaluation/survey; POST transitions | Theo/bo và prerequisite hiện hữu; E2E02; không REQ02 |
| `/:id?tab=quotes` | POST/PUT/DELETE quote rounds; GET file metadata; actual file APIs khi storage available | E2E02 add/edit/archive/latest; S3 actual BLOCKED |
| `/:id?tab=care` | POST/PUT care; pending/completed, responsible và next action | E2E02 create/complete/clear next; completed history chỉ đọc |
| `/:id?tab=negotiation`, `results` | PUT negotiation/result; explicit transition, privileged terminal correction/reopen | E2E02 Trúng, E2E03 Mất/correction/reopen |
| `/:id?tab=history`, `/sales/history` | GET history phân trang theo customer/opportunity | E2E02/03, history server append-only |
| `/sales/targets` | GET/PUT targets12months+versions; dashboard comparison | Manager/admin/director ghi trong scope; sale/viewer đọc; E2E06 |
| `/sales/catalogs` | GET catalogs/lookups; Core organization/users links | Danh mục nghiệp vụ chuẩn chỉ đọc, vùng bổ sung từ customer scoped; không arbitrary destructive config |
| `/sales/alerts` | GET actions phân trang kind all/over/due/stale/none | Đọc SQL scoped; defaults3ngày/24giờ/30ngày; không inbox/WebPush |
| `/sales/transfer` | GET customer export/snapshot; POST synthetic preview/import | Admin/director;1–50 typed rows; transactional/no reset; E2E07 |
| `/sales/assistant` | GET status/summaries, POST chat/summaries | AI disabled503; consent/manual reviewed summary persistent; E2E08; fake provider chỉ integration tests |
| `/login`, `/password`, `/profile`, `/users`, `/organization`, `/audit`, `/files`, `/settings` | Core APIs hiện hữu | Giữ2 browser Core desktop/mobile; không duplicate account/org |

`/sales/opportunities/:id?tab=overview` là mặc định. Routes `/sales/customers/:id` và opportunity detail vẫn nằm trong list với drawer nên URL reload được; lỗi scope không tiết lộ record.

## Backend bổ sung tương thích

Giữ các API Phase03 và thêm lookups, capabilities, storage-status, outstanding actions, typed synthetic transfer/snapshot và assistant adapter/summary. `ValidateCustomer` tái sử dụng validation/owner rules cho preview/import; import commit revalidate và atomic, không tin preview cũ. Trends bổ sung window/owner; catalog regions hợp nhất chuẩn+giá trị customer scoped. Snapshot schema2 giữ archived records, intake/quotes kể cả soft deleted/cares/history/targets/file metadata theo parent UUID, tối đa50 parents và5000 child mỗi nhóm; vượt ngưỡng báo409, không cắt âm thầm. Không export credentials/object keys/AI summaries/tệp nhị phân. Đây chưa phải full restore format.

Hai additive Sales migrations: `20261216051744_SalesAssistance` thêm summary/usage, immutable summary trigger; `20261216055604_SalesAssistantLegacyQuota` đổi constraint quota20→150 sau đối chiếu source legacy. Giữ nguyên8 migrations Phase01–03; Demo mới có6 Core+4 Sales. Không auto-migrate startup và không áp migration Phase04 vào `intech_foundation` của người vận hành.

Assistant mặc định Disabled provider, không outbound. TestServer inject fake để kiểm consent/quota150/ngày Việt Nam,40messages/30.000chars, reserve attempt trước provider, không lưu prompt/reply trong DB/audit. Summary tự viết hoặc được user duyệt tối đa3000chars, consent bắt buộc, append-only, tự xem hoặc director/admin scoped; giữ tối đa20/người và từ chối thêm khi đủ. Chưa tự xóa20bản cũ như legacy; retention/careDone cần quyết định rõ trước vận hành thực.

Demo cho phép môi trường `Demo` với connection loopback `intech_demo_<uuid>`; cookies HTTP chỉ trong profile Local/Test/Demo bị guard loopback. Production secure-cookie và guard tích hợp ngoài vẫn giữ. `/api/environment` chỉ trả tên profile để dán nhãn; không config dump hoặc auth bypass.
