# Legacy UI parity — Phase04

Nguồn read-only: legacy `docs/business/FEATURE-INVENTORY.md` F01–F20, `docs/operations/IMPLEMENTATION-BACKLOG.md`, `public/index.html`, `mailtpl.js`, `api/ai.js`. UI giống bố cục và workflow legacy theo chỉ dẫn người dùng; không tuyên bố pixel parity hoặc giữ giao thức Redis. [Routes/API](../architecture/SALES-FRONTEND.md), [công thức đã đối chiếu](SALES-PARITY.md), [test IDs](SALES-UI-TESTS.md).

PASS Local nghĩa là tác vụ được chỉ rõ đã có implementation và bằng chứng; source review không được coi là browser test. Gap không được tự chuyển sang trạng thái xong chỉ vì có menu.

| ID / màn hình legacy | Màn hình/tác vụ mới; API | Quyền | Bằng chứng thực tế | Trạng thái và gap |
|---|---|---|---|---|
| F01 AUTH/login/password | Core login/password/profile, cookie/CSRF | Auth/inactive/mustChange | Core browser desktop/mobile; Sales tất cả tests login/forced change | PASS Local; không Production identity rollout |
| F02 vStaff | `/users` Core create/edit/reset/lock | Admin/director scoped | Core browser create user; backend role/session tests | Giữ Core; không copy hash/password từ legacy |
| F03 vCfg units/lines/locs | `/organization`, scope selectors/lookups | Core policy company/BU | Core browser create unit; Sales04 scope; backend lookups | PASS Local; BGD scope thực chưa chốt |
| F04 vCust/openCust/saveCust | Customers list/filter/page/create/edit/detail/related/history; archive/reassign | Owner hoặc privileged scoped | Sales02 create/edit/409;04 directURL/viewer;05 concurrent412; backend archive/reassign | PASS tác vụ đã test; browser archive/reassign chưa có case riêng |
| F05 vDeals/openDeal | Opportunity list/pipeline/create/edit8tabs; GET/POST/PUT | Backend caps/owner/scope | Sales02 thực tạo và workflow; mobile pipeline/form | PASS Local; không durable draft/autosave |
| F06 rDeal/data-ev/survey | Immutable intake, theo/bo, survey, explicit stage transition | Backend prerequisites | Sales02 valid+invalid;53 unit18edges; integration no-care/reopen | PASS hiện hữu; classification REQ02 chưa làm |
| F07 normQ/qadd/qrm/qdel | Quote multiple rounds/add/edit/archive/latest summary/external link | Parent If-Match và canEdit | Sales02 thêm2, thêm/sửa/lưu trữ3rd, summary theo ordinal; unit exactmoney | PASS metadata/rounds; không reorder arbitrary |
| F08 cRound/cdone/custHistory/vHist | Care pending/completed/responsible/next; customer/opportunity history | Scoped read/write, completed immutable | Sales02 completed + pending→completed + clear nextDate;03 history; Vitest care | PASS Local; immutable completed là policy pending owner |
| F09 negoForm/negoSum | Negotiation price/payment/warranty/other, persisted result/value | CanEdit scoped | Sales02 thỏa thuận+Trúng; backend precedence tests | PASS; không lifecycle hợp đồng pháp lý/kế toán |
| F10 saveDeal terminal | Trúng/Mất/không_cs, correction/reopen reason | Privileged terminal correction | Sales02 Trúng,03 Mất/correction/reopen; backend no-follow | PASS tested; no-follow UI có controls, chưa browser case riêng |
| F11 vRev/vTarget/vSale | Results/targets/salespeople,12months, actual/month/YTD/year | Manager/admin/director targets | Sales01 golden theo sale;06 cập nhật12 decimal targets và sale denial | PASS read models; policy KPI cần business sign-off |
| F12 vDash/vTrend/contactChart | Dashboard pipeline/contact chart/company/BU/source/service; trends6/12/24 | Scoped SQL reports | Sales01 count24/45, won5.695tỷ, golden6sale, companyfilter; backend trends | PASS verified metrics; top opportunity widget/chips không sao chép nguyên vị trí |
| F13 vReport/rpRows/rpHTML | `/sales/reports` đọc actual/target/risk | Scoped read | Dashboard API/golden; không test sending | PARTIAL parity: custom block builder, recipients/schedule/template preview chưa làm; P05-C REQ03 |
| F14 vAlert/alerts/MailTpl.issues | `/sales/alerts` over/due/stale/none, paginated actual actions | Scoped SQL | SalesWorkspace role requests; source query; chưa browser assertions từng category | PASS implementation read; chưa dynamic thresholds, inbox/resolution/WebPush; P06 |
| F15 mailForm/mailcfg/notify | Core không có SMTP credentials/report sender UI | Chưa approved | Offline guard tests; actual email NOT RUN | GAP theo P05-C: mail config/secret reference/recipient governance/send/retry; không nút gửi giả |
| F16 upQuote/furl/qFiles | Quote file metadata + upload/download/archive/reconcile adapter | Parent/resource scope/CSRF | Backend fake file tests giữ nguyên; Sales08 actual503+UI khóa | BLOCKED actual S3 private/anonymous/checksum/archive/recovery; fake không tính là runtime PASS |
| F17 vData backup/restore/crm | `/sales/transfer` scoped snapshot schema2 và customer typed preview/import schema1 | Admin/director; import Demo/Test synthetic | Sales07 download history, preview/consent/import/duplicate409; integration atomic/scope | PARTIAL: không full legacy document restore/reset/Odoo CRM format/spreadsheet Excel. P08 reviewed transformation/reconciliation; gap giữ rõ |
| F18 vCfg app/units/staff/targets | Catalogs + Core org/accounts/settings + targets | Standard catalogs read-only; existing references protected | Core browser, Sales06, backend dynamicregions scope | PARTIAL: arbitrary catalog editing/alert thresholds/custom mail blocks/careDone chưa có approved typed contract |
| F19 aiAsk/aiSummary/vCare | AI adapter/chat consent/quota; manual reviewed summary persistence/list | Self; admin/director scoped list | Fake provider150quota/consent in real PG integration; Sales08 manual summary+AI503 | PASS isolated adapter/summary; real AI NOT RUN. Legacy last20 pruning thay bằng cap20 không tự xóa; retention và careDone pending |
| F20 pull/rev/recovery | TanStack Query invalidation/session cache isolation/If-Match; PostgreSQL persistence | Per-user/session/scoped | Sales05 two pages412,02 reload+APIrestart; unit cacheuserA/B | PASS replacement behavior; không Redis polling protocol/offline sync; durable drafts P05 |

UI actions đối chiếu: nút tạo/sửa có servercaps; pipeline không drag/drop; archive là giữ hồ sơ, không hard delete; reassign cần reason; chuyển Trúng/Mất là bước riêng sau lưu result; mutation luôn refetch. Không có arbitrary stage jump dù legacy từng quyết định ở client.

Các policy Local chưa duyệt vẫn nằm [risk register](SALES-RISKS.md): duplicate company kể cả archived; fixed customer/company/BU; survey/won validation; archive/reassign/reopen/correction; immutable completed care; summary retention; custom reporting blocks. Không dùng bản Demo để tự chốt các policy này.

## Phase09 hiện hành

BảngPhase04 ởtrên làbaseline lịch sử, khôngnóiREQ01–05vẫnchưalàm. [Ma trậnF01–F20/REQ01–06hiện hành](PHASE-09-COVERAGE.md) cậpnhật drafts/classification/reportblocks/alerts/inbox/PWA, evidenceAPI+browser/golden/native actualsubset. ERP06requirement vẫnDEFERRED; typedJSON/fullCRM/nativeExcel/realAI/actualattachmentmigration khôngfullparity. [UI/accessibility](PHASE-09-UI.md) giữDESIGN, actualscreenshots/selfreview, khôngpixel/WCAG/fullbusinessacceptance.
