# Phase 10.3 — Quản lý kinh doanh và truy cập Internet

Phase 10.3 đối chiếu ứng dụng Legacy của INTECH với Enterprise chạy RC.3. Bằng chứng từ mã nguồn, kiểm thử tự động và triển khai được ghi riêng. Mọi dữ liệu kiểm thử là synthetic. Phase 07 ERP tiếp tục DEFERRED. Phase 11 chưa khởi động.

## Hiện trạng đã xác minh

Staging đang chạy RC.3 với 7 container healthy. Kiểm tra trên server đối chiếu 4 image tham chiếu, 13 migration ID theo manifest và metadata của 12 container hiện hữu. Truy cập hiện tại qua LAN và dùng CA của dự án. Public Internet, chất lượng TLS từ nhà cung cấp và kiểm chứng ngoài LAN/VPN vẫn BLOCKED cho đến khi có hostname và quyền của nhà cung cấp.

Truy vấn chỉ đọc xác nhận một cơ hội đang hoạt động do bộ test Packaged tạo, có giá trị decimal `9007199254740993.01`. Khoản này được lưu chính xác và tham gia tổng hợp theo bộ lọc của Staging. Dữ liệu phục vụ phép thử độ chính xác sẽ được tạo trong môi trường tạm của CI và Local. Bộ kiểm thử ghi dữ liệu Packaged từ chối chạy với cấu hình server đã triển khai. Việc lưu trữ bản ghi cũ cần xác định chính xác tài nguyên và liên kết, có backup và theo quy trình nghiệp vụ.

## Ma trận Legacy

Nguồn đối chiếu gồm `public/index.html`, `public/mailtpl.js` và `docs/business/FEATURE-INVENTORY.md` trong checkout Legacy. Cột trạng thái phản ánh phạm vi triển khai, chưa thay cho UAT. `PARTIAL` nghĩa là vẫn còn khác biệt về hình thức, thao tác hoặc dữ liệu, kể cả khi tính năng cơ bản đã có.

| Legacy và vị trí | Enterprise và thành phần | Kết quả đối chiếu / phần còn thiếu | Kiểm chứng dự kiến | Trạng thái |
|---|---|---|---|---|
| Khung, menu, lọc `index.html` CSS, `U`, `S`, `fl` | `Shell.tsx`, `sales/SalesScope.tsx` | Logo, font và nhóm nhiệm vụ giữ nhận diện. Công ty và sale lấy từ lookup theo quyền, cài đặt thu gọn, URL giữ phạm vi khi dùng menu Sales. Badge đếm cảnh báo toàn menu còn thiếu. | Điều hướng qua nhiều trang theo cùng company, xem mobile | PARTIAL |
| F01 xác thực `gate`, `bindPw`, `setup/login` | `/login`, `CoreGuard`, `CoreSecurity` | Cookie, CSRF, session và đổi mật khẩu giữ contract Core. CLI quản trị thay luồng setup public. | Login, logout, session recovery | INTENTIONALLY DIFFERENT |
| F02–03 `vStaff`, `renderUnits` | `/users`, `/organization` | Membership bằng ID, Core quản lý quyền và công ty/BU. Giao diện vẫn ở Core. | Kiểm thử RBAC và scope | INTENTIONALLY DIFFERENT |
| F04 `vCust`, `openCust`, `saveCust` | `/sales/customers`, `Customers.tsx` | CRUD, lọc và drawer có sẵn. Cần so sánh các trường và layout ở desktop/mobile. | Sales workflow và conflict | PARTIAL |
| F05 `vDeals`, `openDeal`, `rDeal` | `/sales/opportunities`, `OpportunityRegister.tsx`, `OpportunityEditor.tsx` | Thanh giai đoạn lấy tổng từ server cùng bộ lọc. Dòng nhóm thông tin khách hàng, nguồn và liên hệ. AlertEngine cung cấp cảnh báo cho trang đang xem. Cần đối chiếu trạng thái thao tác và badge ở cấp giai đoạn. | Stage counts, search, paging, scope | PARTIAL |
| F06 & F09–10 `rDeal`, `negoForm`, `saveDeal` | `WorkflowSections.tsx`, `SalesService`, `SalesRules` | Giữ intake, khảo sát, thương thảo và chuyển trạng thái có validation. Form mới nhóm thông tin tiếp nhận, có phân loại và autosave. Layout các tab chi tiết và thao tác nhanh còn khác Legacy. | Tạo, đánh giá, khảo sát, thương thảo, kết quả | PARTIAL |
| F07 & F16 `qRound`, `upQuote`, `furl` | `QuotesCare.tsx`, API files Core/Sales | Quản lý vòng báo giá, phiên bản và file qua API có quyền. Không phục vụ bucket trực tiếp. File thật Phase 08 chưa chuyển. | Quote workflow, checksum và access denial | PARTIAL |
| F08 `custHistory`, `vHist`, `cdone` | `/sales/history`, `CustomerHistoryPage.tsx`, `/customers/{id}/timeline` | Có tìm theo tên/MST/dự án, đếm dự án và hoạt động, thứ tự cập nhật, thông tin khách hàng, dự án liên quan và timeline nhóm ngày. Các nhóm chăm sóc dùng action types native và nhãn Legacy đã đối chiếu. Cần nghiệm thu đầy đủ cách nhóm của dữ liệu chuyển đổi. | Category count, scope, paginated timeline | PARTIAL |
| F11 `vSale`, `vRev`, `vTarget`, `MailTpl.salesStats` | `/sales/salespeople`, `/sales/results`, `/sales/targets` | Hoạt động và doanh số dùng query riêng. Target có ma trận 12 tháng theo sale với thực đạt, phân bổ năm và revision từng tháng. Chưa có đủ drill-down doanh số và sửa nhiều sale cùng bảng. | Kỳ tháng/quý/năm, win rate, 12 tháng, concurrency | PARTIAL |
| F12 `vDash`, `blockTable`, `svcTable`, `contactChart`, `vTrend` | `/sales`, `/sales/trends`, `DashboardPriorities.tsx`, `TrendChart.tsx` | KPI ưu tiên, việc cần làm, cơ hội lớn, nhóm dịch vụ và chart xu hướng theo tháng có kỳ trống. Khoảng thời gian biểu đồ contact, thống kê top khách hàng và card hợp đồng còn cần so sánh đầy đủ. | Fixture golden, segment scope, clock cố định | PARTIAL |
| F13–15 `vReport`, `rpRows`, `rpHTML`, `vAlert`, `mailForm` | `/sales/reports`, `/sales/alerts`, `ReportEditor`, `AlertEngine` | Có bảng chọn gửi và đưa vào báo cáo, chọn tất cả theo scope, khối, khôi phục mẫu, preview theo người nhận, durable jobs và audit. Chưa có cột email, số dự án/quá hạn theo từng người nhận và chữ ký riêng. SMTP/Web Push thật chưa chạy. | Preview, fake transport, alert threshold | PARTIAL |
| F17–18 `vData`, `vCfg` | `/sales/transfer`, `/sales/catalogs`, `/settings` | Export có scope, preview import riêng, Core quản lý hệ thống. Import dữ liệu thật và cấu hình mở rộng chờ các gate trước. | Export/import preview, authorization | PARTIAL |
| F19 `vCare`, `aiAsk`, `aiSummary` | `/sales/assistant`, `Assistant.tsx` | Ghi nhận quyền sử dụng và trạng thái provider trong phạm vi được duyệt. Chăm sóc nhân sự chưa có màn hình tương đương. | Fail closed khi provider tắt | PARTIAL |
| F20 `checkRev`, `pull` | `DraftSession`, TanStack Query, revision API | Server giữ nháp PostgreSQL và If-Match, đồng bộ theo phiên thay vì polling Redis Legacy. | Refresh, API restart, hai phiên, mất kết nối | INTENTIONALLY DIFFERENT |

## Đối chiếu phép tính

- `vSale` dùng toàn bộ cơ hội theo filter hiện tại, đếm overdue có ưu tiên trên due và đếm distinct cơ hội đang đứng lâu. Hoạt động 7 ngày đếm nhật ký dự án, bỏ các dòng mở đầu bằng `Chuyển từ CRM`. API dùng clock máy chủ; ngày hiển thị theo Việt Nam. Chưa hoàn tất đối chiếu mọi action đã chuyển đổi từ Legacy.
- `vRev` lọc Trúng theo ngày trúng, sau đó theo ngày chuyển và ngày cập nhật. Mất dùng ngày chuyển hoặc ngày cập nhật. Đang theo và chờ xác nhận là snapshot. Chờ xác nhận là một nhóm con của đang theo theo Legacy. Tổng tiền dùng PostgreSQL decimal và .NET decimal. Frontend hiển thị chuỗi decimal bằng BigInt, kể cả khi rút gọn triệu/tỷ.
- Dashboard dùng `AlertEngine` và cùng quyền dữ liệu cho việc cần làm. Kiểm thử fixture golden đã có là điểm đối chiếu chính cho số liệu khác kỳ hoặc khác phạm vi. Ảnh chụp từ hai dataset khác nhau không đủ để kết luận công thức khác nhau.
- `vTarget` chia số năm thành 12 tháng, làm tròn từng tháng đến 0,1 triệu. Enterprise dùng số nguyên theo xu để tái tạo phép làm tròn, sau đó cho phép sửa từng tháng trước khi ghi cùng phiên bản. Báo cáo thực đạt tháng lấy ngày trúng và fallback như `vTarget`.

## Autosave và phục hồi

Mở Thêm cơ hội thì biểu mẫu chờ PostgreSQL trả bản đang nhập gần nhất theo người dùng và bộ lọc công ty/BU. Nút Tạo bản mới mở biểu mẫu độc lập. Nút Chọn bản nháp khác mở danh sách theo quyền. Bản đã bỏ hoặc hoàn tất bị loại khỏi phục hồi tự động. Form rỗng không phát POST.

Sau khoảng 1 giây, form lưu partial fields. Lần tạo gửi UUID ổn định trong cả lần thử lại, dùng advisory lock theo UUID để nhận lại đúng bản nếu mất phản hồi. Các lần cập nhật nối tiếp cùng ID và `If-Match`. Thay đổi đến trong lúc đang gửi tiếp tục được lưu. Đóng form hoặc chuyển trang chờ lưu xong. Nếu lưu thất bại, nội dung ở lại trong form để thử lại hoặc người dùng quyết định rời trang. Đóng tab và refresh khi có dữ liệu chưa được xác nhận sẽ kích hoạt cảnh báo của trình duyệt. Payload không được ghi vào localStorage hoặc service worker.

Mất kết nối giữ nội dung trong trang. Lỗi tạm thời được thử lại với backoff giới hạn. Lỗi revision giữ nội dung đang nhập, cho người dùng tự quyết định nạp bản máy chủ. Tạo cơ hội chính thức chờ flush và gọi promotion có transaction. Form sửa cơ hội chính thức vẫn chỉ ghi khi người dùng xác nhận. Schema PostgreSQL chưa cần migration mới cho các thay đổi này.

## Public access, DNS, HTTPS

Phương án đề xuất dùng tunnel được công ty quản lý với một hostname Staging, một connector riêng, quyền và giới hạn tài nguyên riêng. Hạ tầng hiện tại có Nginx và các Funnel của hệ thống khác. Quyền SSH đã xác minh. Hostname, quyền DNS và credential scoped cho tunnel riêng vẫn chưa được cấp. Không suy quyền của connector dự án từ sự tồn tại của binary `cloudflared` trên máy chủ.

Luồng đề xuất: Internet HTTPS → chính sách tester tại edge → connector theo tunnel UUID riêng → listener TLS riêng của Enterprise Gateway → Web và API cùng origin. Connector xác minh CA của dự án và hostname ở origin. Mẫu `infrastructure/staging/public-tunnel.config.template.yaml` dùng `caPool`, `originServerName` và route mặc định trả 404. Listener nội bộ 8444 và profile ứng dụng public là phần cần cấu hình/kiểm chứng cùng hostname đã được duyệt. Cần lập receipt ràng buộc hostname, instance và IP connector. Gateway chỉ tin thông tin client do đúng connector chuyển vào. Không sử dụng `Host` giả `localhost` để chạy qua guard của RC.3. Tham khảo [thiết lập tunnel](https://developers.cloudflare.com/tunnel/get-started/) và [tham số origin](https://developers.cloudflare.com/tunnel/reference/origin-parameters/).

Chỉ công khai website và API cùng origin qua gateway. Edge phải bỏ cache response xác thực và giới hạn login. Vhost loại health/debug/OpenAPI/internal và chỉ chấp nhận Host được duyệt. Kiểm tra logout, session mới, CSRF, proxy header, file có quyền và PWA trên một nguồn độc lập ngoài LAN/VPN. Danh sách tester thật, DNS, chứng chỉ public, quyền connector và kết quả ngoài mạng là gate trước công bố link. Backup và rollback giữ bản LAN hiện tại để phục hồi khi tháo route public, chỉ thay tài nguyên dự án đã được duyệt.

## UAT và rủi ro còn mở

Chạy đối chiếu Legacy và Enterprise cùng fixture, quyền, clock và bộ lọc. Chụp desktop 1440×900, 1920×1080 và mobile 390×844. Kiểm tra đóng drawer ngay sau khi gõ, chuyển route, refresh, mở lại từ browser khác, xung đột hai phiên, retry khi lỗi mạng và tạo cơ hội chính thức duy nhất. Kiểm tra giá trị lớn bằng đầy đủ chữ số, cùng số lượng trên trang và backend.

Các mục hiện còn mở gồm hạ tầng public, UAT nghiệp vụ, fixture và ảnh đối chiếu đầy đủ, off-server backup, tải thực tế, Phase 08/quarantine/file thật, danh tính nhân viên, SMTP/Web Push thật và Phase 11. Kết quả test, Git, release và server được ghi dựa trên run/receipt thực tế.
