# INTECH Quản lý Kinh doanh

<!-- impeccable:product-schema 1 -->

## Platform

web

## Người dùng và công việc

Nhân viên kinh doanh, quản lý, admin, giám đốc và người xem sử dụng khách hàng, cơ hội, tiếp nhận/khảo sát, báo giá, chăm sóc, thương thảo/kết quả và chỉ tiêu. Phạm vi dữ liệu theo UUID company/BU/owner và vai trò do backend quyết định.

## Mục tiêu

Tiếp tục Enterprise Platform hiện có, đưa workflow Sales đã kiểm chứng lên React/TypeScript/MUI, kết nối API và PostgreSQL thật; nghiệp vụ và bố cục quen thuộc của legacy là cơ sở đối chiếu.

## Ràng buộc được xác nhận

Hiện tại Phase08 cho phép source Redis read-only discovery/export toàn bộ vào staging mã hóa để phát triển; không cho sửa nguồn. Profile Migration riêng, application/identity promotion chờ mapping và exceptions. Phase07 ERP DEFERRED; không Phase09, remote Git/deploy/cutover. Giao diện/Demo synthetic tiếp tục giữ nguyên; các dòng Phase04 dưới đây là lịch sử, không giới hạn authorization hiện tại.

Người dùng yêu cầu giao diện giống `C:\Intech_2026\Module_Kinh Doanh\Quan-ly-kinh-doanh`. Tái sử dụng nội dung, asset logo và quy tắc thị giác từ public/index.html read-only. Desktop bảng gọn, mobile responsive, tiếng Việt, không mock array hay localStorage authoritative. Core auth/session/CSRF và administration tiếp tục hoạt động. Demo synthetic riêng, không reset Local admin. Không Production/remote/push/deploy, không Phase05. Actual S3 còn blocker phải thể hiện đúng.

## Bằng chứng

Yêu cầu Phase04 và chỉ dẫn UI trực tiếp của người dùng; legacy public/index.html, logo.png, mailtpl.js; SALES-PARITY/SALES-API/PHASE-03; fixtures synthetic và golden, không có dữ liệu thực để trình diễn.

## Tiếp cận và nguyên tắc

Inputs có label, tương tác bằng bàn phím, errors có hướng xử lý, không mất nội dung khi conflict. Trình bày tách pipeline snapshot khỏi kết quả kỳ, số tiền decimal chính xác, quyền do server cung cấp. Các policy business chưa được owner duyệt tiếp tục ghi pending.
