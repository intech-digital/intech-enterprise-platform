# Chuyển dữ liệu Mua hàng Legacy sang ERP

## Chụp nguồn

Dùng CLI `Intech.DataMigration --procurement-source-capture <kho-private> <SHA256-cua-HTTPS-origin>`. CLI nhận một dòng JSON qua stdin gồm `KV_REST_API_URL` và `KV_REST_API_READ_ONLY_TOKEN`. Cặp này chỉ phục vụ đúng origin đã duyệt, prefix `kmh:` và các lệnh đọc đã giới hạn. Đặt kho ngoài Git và ngoài thư mục build. Snapshot chỉ được ghi sau khi phiên bản, epoch và số bản ghi trước và sau lượt đọc khớp nhau.

Kho giữ nội dung tài liệu đang hoạt động, gồm dữ liệu tệp và chữ ký đã có trong nguồn. Báo cáo kiểm tra số bản ghi hiện hành và số mục chỉ mục thay đổi riêng. Số mục chỉ mục không chứng minh đã phục hồi lịch sử xóa hay nội dung cũ từng phiên bản. Lượt đọc này chỉ kiểm tra khóa tài khoản có verifier và thông tin nhân viên, không tải verifier từ Redis.

Dùng `Intech.DataMigration --procurement-source-reconcile <kho-private> <snapshot-id>` để kiểm chứng checksum và đọc thống kê mapping. Lệnh không kết nối PostgreSQL. Việc thử ghi sử dụng fixture synthetic trên PostgreSQL riêng qua CLI Legacy hiện có.

## Đối chiếu và xử lý ngoại lệ

| Nhóm dữ liệu | Mức triển khai | Điều kiện để nghiệm thu |
| --- | --- | --- |
| Dự án, định mức, đề xuất, theo dõi, bảng so sánh giá | Đã có một phần phép chiếu synthetic, gồm địa chỉ, mã số thuế, thuế dòng, phí vận chuyển và điều khoản báo giá | Chốt công ty, đơn vị và dự án đích. Kiểm từng dòng vật tư, cung ứng, số lượng, tổng trước/sau VAT và chỉ tiêu báo cáo. Xử lý dòng báo giá có nhiều kết quả ghép |
| Nhà cung cấp | Đã chiếu tên, tên đầy đủ, mã số thuế và địa chỉ hợp lệ | Chốt trùng nhà cung cấp và quyền xem thông tin thanh toán. Đối soát người liên hệ, số điện thoại và trường ngân hàng trước khi ghi |
| Lịch sử duyệt, định mức bổ sung, mã vật tư, danh mục và quy ước | Snapshot được bảo toàn. Còn mapping nghiệp vụ | Phân biệt lịch sử với hàng đợi đang xử lý. Đối chiếu người trình, người duyệt, trạng thái, thời điểm và lớp bổ sung/sửa/xóa của danh mục gốc |
| Thanh toán, nhà cung cấp và chứng từ | Còn mapping hồ sơ duyệt, giao nhận và các sổ | So khớp tổng theo phiếu, khoản tạm ứng, khoản đã trả, dư nợ và liên kết chứng từ. Tránh ghi trùng một khoản từ hai cấu trúc nguồn |
| Tệp và chữ ký | Có manifest loại tệp, kích thước và SHA-256 | Cần mapping tệp tới đúng nghiệp vụ và chủ thể. Kiểm chứng byte, quyền tải và quyền xem chữ ký trên kho private của đích |
| Tài khoản và quyền | Có đối soát số lượng, kiểm tra tương thích mật khẩu trên synthetic | Cần danh sách Legacy → ERP được duyệt, xử lý trùng username, ngoài phạm vi công ty, người không có mật khẩu và tài khoản đã tồn tại. Duyệt rõ phạm vi dự án và vai trò, gồm quyền ký và xem giá |

Mật khẩu cũ ở định dạng PBKDF2-SHA256 có thể biểu diễn dưới định dạng Identity V3 để ERP Core xác minh mật khẩu người dùng cung cấp và nâng cấp hash sau lần đăng nhập đúng. Kiểm tra này không xác nhận các tài khoản thật đã được ghép. Nếu mật khẩu cũ không đạt chính sách ERP, luồng Core hiện hành có thể yêu cầu đổi mật khẩu sau khi đăng nhập.

## Profile PostgreSQL riêng cho UAT Mua hàng

Backend chỉ bật module ở Staging khi `Procurement:AccessEnabled=true`, origin đã duyệt là `https://intech-erp-staging.pages.dev/`, và PostgreSQL đích là `intech_procurement_uat_<Deployment:Instance>` có TLS xác thực và receipt `intech-deployment:<Deployment:Instance>`. Vai trò chạy API là `intech_app`. API kiểm tra toàn bộ migration Mua hàng trước khi đăng ký endpoint, đồng thời giữ các kiểm tra phiên đăng nhập và phân quyền hiện có. Delivery thông báo Mua hàng được tắt trong profile này.

Trên đích UAT đã được provision và xác minh, maintenance dùng vai trò `intech_migration` và lệnh `--deploy-migrate procurement-migrate` để áp dụng các migration Mua hàng có sẵn. Cấu hình không trỏ tới database Staging hiện hành, Production hoặc Legacy. Khi dùng kho chứng từ, bucket riêng là `intech-procurement-uat-<Deployment:Instance>` trên dịch vụ nội bộ của stack UAT. Cần tích hợp operator phát hành, bootstrap Core và quy trình backup riêng trước khi mở UAT. Profile này chưa bật import dữ liệu thực tế, chuyển verifier hoặc cấp quyền tài khoản.

## Gate chuyển Production

- Chốt mapping danh tính, tổ chức, dữ liệu nghiệp vụ và từng ngoại lệ. Dữ liệu có lịch sử duyệt, tệp, chữ ký hoặc khoản thanh toán cần kết quả theo bản ghi, không chỉ đối chiếu tổng.
- Nghiệm thu trên môi trường dữ liệu riêng. Lặp lại import để kiểm tra không sinh bản ghi trùng, phục hồi từ backup và dò bản ghi thiếu. Kiểm tra đăng nhập, quyền dự án, quyền ký và quyền xem giá bằng tài khoản được duyệt.
- Trước khi chuyển, chốt phiên bản nguồn cuối và khoảng dừng ghi hoặc phương án đồng bộ phần phát sinh. Đối chiếu lần cuối với backup đích, có phương án khôi phục và thời điểm chuyển được duyệt.
