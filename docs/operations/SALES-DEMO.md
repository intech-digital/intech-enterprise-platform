# Demo Sales cô lập — Phase04

## Cập nhật Phase06

Demo thêm1Notifications migration riêng, giữ6Core+6Sales. Worker hiện hữu chạy Reporting và Notifications bằng flags riêng, transport giả lập, không external request. Notifications không tự sinh inbox trước khi policy initialized. Hướng dẫn và controls ở [NOTIFICATION-DEMO](NOTIFICATION-DEMO.md), [API/UI](NOTIFICATION-API.md); script `capture-phase06-demo.cjs` dùng director đã có credential hợp lệ để tạo/reuse scoped synthetic baseline, không sửa memberships hoặc đổi/reset password của bất kỳ account nào. Người nhận là các account đã có quyền; director thiếu grant không tự có inbox. Ảnh đại diện có dữ liệu được test bằng manager/sale trong disposable DB, khác với bảo toàn Demo credentials.

## Cập nhật Phase05

Demo đã nâng cấp explicit lên6Core+6Sales migrations, giữ dữ liệu24customers/45opportunities/12users+credentials và thông tin đăng nhập Phase04. `demo.cjs start` nay chạy API5182, Web5183 và một Worker owned với SyntheticFake; không SMTP thật. Cấu hình `P05 · Báo cáo review Local` có nhiều giờ/ngày/khối/recipient thực nhưng lịch automatic **tắt**; có một manual run Completed, một delivery Sent(transport accepted), một attempt fake. Một bản nháp owner director dùng review không tạo opportunity. Setup rerun không reset account/draft/report data.

Mở http://127.0.0.1:5183/sales/reports hoặc /sales/drafts và /sales/alerts; đăng nhập theo private manifest và changedPassword marker hiện có, không in ra chat. `node tools/capture-phase05-demo.cjs` dùng tài khoản director đã đổi mật khẩu, tạo idempotent review configuration/draft/manual UUID và ảnh trong artifacts/phase05-screenshots; không sửa khách hàng/cơ hội/targets. `verify-sales-demo.cjs` kiểm business baseline và ghi artifact Phase05 riêng. `upgrade-local-schema.cjs --demo` là bước explicit schema, không reset hoặc nối DB khác.

Snapshot/runtime evidence trong [PHASE-05-TESTS](PHASE-05-TESTS.md); thông tin Phase04 bên dưới là lịch sử. Muốn stop chỉ `node tools/demo.cjs stop`, kiểm manifest/process path/container labels; không xóa volume. Không dùng container MinIO của workspace khác.

Chạy từ `C:\Intech_2026\intech-enterprise-platform`, Node24.22.1, .NET10.0.401, Docker Linux. Profile riêng không nạp `appsettings.Local.json`, không sử dụng config/credentials/database từ legacy. Không khởi động legacy hoặc SMTP/AI/ERP/MQTT/WebPush.

```powershell
dotnet restore Intech.slnx --locked-mode
dotnet build Intech.slnx --no-restore
npm.cmd ci --ignore-scripts --prefix src/frontend/enterprise-web
node tools/demo.cjs setup
node tools/verify-sales-demo.cjs
node tools/demo.cjs start
```

Web http://127.0.0.1:5183/sales · login http://127.0.0.1:5183/login · API http://127.0.0.1:5182/health/ready · OpenAPI http://127.0.0.1:5182/openapi/v1.json. Giữ terminal chạy `start`. Khi sửa backend, chạy `node tools/demo.cjs stop` từ terminal khác rồi chạy lại `node tools/demo.cjs start`. Lệnh `start` kiểm tra hai cổng Demo và build lại mã .NET với lockfile trước khi mở dịch vụ. Lệnh `stop` xác minh quyền sở hữu API, Vite, Worker và container, đồng thời giữ nguyên volume và dữ liệu.

Setup tạo database `intech_demo_<32hex>`, container/volume riêng có label database/profile, PostgreSQL pinned17.9/digest giống baseline, cổng55433 loopback; API5182/Web5183. Không thay `intech_foundation`55432 hoặc Redis56379, không reset Local admin. Cổng bận thì fail; không chiếm resource dự án khác. Runtime no-auto-migrate; setup CLI explicit thực hiện migrations/import vào đúng UUID owned DB. Guard từ chối remote/non-Demo database cho Demo profile.

Private credentials nằm `.local/demo/manifest.json`, trường accounts (username/password/changedPassword). Mở trực tiếp file riêng trên máy khi cần đăng nhập; không copy giá trị vào chat/report hoặc screenshot. Password được sinh crypto ngẫu nhiên từng tài khoản, không hardcode; phải đổi lần đăng nhập đầu. Có thể chọn changedPassword ngẫu nhiên đã sinh sẵn làm mật khẩu mới để thuận tiện review, hoặc tự chọn và lưu riêng an toàn. Setup rerun không đặt lại credential, mustChange hoặc phiên đang dùng. Windows directory DACL chỉ current user/SYSTEM/Administrators, POSIX mode0700/0600; toàn bộ `.local` ignore Git. Không đưa file này vào zip/code review.

Để tránh dùng nhầm mật khẩu cũ, chạy `node tools/demo.cjs accounts`. Lệnh chỉ in username và tên trường gợi ý, không đọc/in giá trị mật khẩu, không nối database hoặc reset tài khoản. Khi có marker `review-auth-changed.json` của Phase04, `director-demo` dùng `changedPassword` vì mật khẩu review đã đổi; trường `password` là mật khẩu khởi tạo cũ. Marker chỉ phản ánh lần review: nếu sau đó tự đổi, dùng mật khẩu do bạn đặt. Sai từ5 lần có thể khóa tạm5 phút; các lần thử trong lúc khóa cũng có thể kéo dài thời gian. Đợi hết khóa trước khi thử đúng mật khẩu, không chạy lại setup để reset. HTTP401 của `/api/auth/me` trước đăng nhập là bình thường; HTTP401 của `/api/auth/login` cần kiểm thông tin và trạng thái khóa. Log level Information/eventId20101 là hoạt động EF, không phải exception.

Các username synthetic: director-demo; admin-demo; manager-isv-demo, manager-insti-demo; sale-isv-01..04, sale-insti-01..02; viewer-isv-demo, viewer-insti-demo. Tên tài khoản không phải bí mật; mật khẩu chỉ ở private file. Persona admin-demo được kích hoạt và cấp ISV **chỉ trong Demo/Test** để xem UI admin. Source fixture gốc BGD admin vẫn inactive/no-grant; không thay quyết định BGD hoặc account Local.

Đối soát PostgreSQL tại setup sạch:

| Thực thể | Số lượng |
|---|---:|
| Customers / opportunities / mapped users & credentials |24 /45 /12 &12 |
| Stages / immutable intakes |9 /45 |
| Quotation rounds / care activities / histories |64 /30 /315 |
| Target rows |216 |
| Won value |5.695.000.000,00 VND |
| Migrations |6 Core +4 Sales =10 |

Fixture `tests/fixtures/sales.synthetic.json` SHA256 `593ac806f60b11c6335dbf0586c975fd45b6a6b7ccbee7198c51a190a782d180`, không đổi. Demo setup hai lần không thêm/reset business records hoặc passwords; kiểm thêm bằng SalesDemoTests trên DB riêng. `verify-sales-demo.cjs` là reconciliation **baseline24/45**, sẽ FAIL có chủ ý nếu người review đã thêm/sửa dữ liệu; không reset để làm báo cáo xanh. Sau thao tác review cần báo delta riêng.

Browser E2E dùng `node tools/test-sales-browser.cjs`, PostgreSQL container disposable/DB `intech_test_<uuid>`, random PGport, API5184/Web5185, manifest riêng `.local/sales-e2e-<uuid>/`. Không dùng Demo hoặc Local DB làm test fixture. Runner kiểm ownership và dừng đúng resources ở finally; nếu cleanup bị lỗi giữ pointer để điều tra, không broad kill hoặc xóa dữ liệu. Restart test chỉ qua private request file được controller Test theo dõi; không HTTP auth bypass/restart endpoint. Ảnh chỉ chụp sau khi không còn password fields được điền; traces/video tắt. Test login chờ rate limit thực, không tăng/bypass limiter.

AI và storage disabled/fail-closed. Demo hiển thị cảnh báo S3 và không giả upload/download. Các file quote fixture chỉ metadata khi nguồn có; object bytes không được bịa. Không chạy provider Production để đóng gate.
