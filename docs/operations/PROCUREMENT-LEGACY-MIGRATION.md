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

`--procurement-identity-capture <kho-private> <SHA256-cua-HTTPS-origin> <snapshot-id>` là thao tác riêng cho UAT đã được duyệt. Lệnh vẫn dùng credential chỉ đọc qua stdin. Khóa tài khoản lấy từ snapshot đã đối soát, giới hạn truy vấn tới các khóa đó và từ chối nếu revision hoặc epoch nguồn thay đổi. Kết quả tương thích được ghi trong artifact mã hóa của snapshot. Đầu ra chỉ gồm số tài khoản tương thích và số cần đặt lại mật khẩu. Bước này chưa ghi vào bảng danh tính ERP.

## Profile PostgreSQL riêng cho UAT Mua hàng

Backend chỉ bật module ở Staging khi `Procurement:AccessEnabled=true`, origin đã duyệt là `https://intech-erp-staging.pages.dev/`, và PostgreSQL đích là `intech_procurement_uat_<Deployment:Instance>` có TLS xác thực và receipt `intech-deployment:<Deployment:Instance>`. Vai trò chạy API là `intech_app`. API kiểm tra toàn bộ migration Mua hàng trước khi đăng ký endpoint, đồng thời giữ các kiểm tra phiên đăng nhập và phân quyền hiện có. Delivery thông báo Mua hàng được tắt trong profile này.

Trên đích UAT đã được provision và xác minh, maintenance dùng vai trò `intech_migration` và lệnh `--deploy-migrate procurement-migrate` để áp dụng các migration Mua hàng có sẵn sau Core. Cấu hình trỏ tới PostgreSQL riêng của UAT trên mạng Docker nội bộ. Khi dùng kho chứng từ, bucket riêng là `intech-procurement-uat-<Deployment:Instance>` trên dịch vụ nội bộ của stack UAT.

Operator `infrastructure/staging/procurement_uat.py` kiểm tra receipt máy chủ, ngân sách và trạng thái các container có sẵn. PostgreSQL UAT chạy trong network và volume riêng. Operator có thể rehearsal phục hồi vào database mới trong chính cluster này. Quy trình dùng chứng thư riêng để mã hóa gói chuyển và bản sao lưu. Không có cổng PostgreSQL UAT được publish.

`--procurement-uat-preview` đọc snapshot đã đối soát và xuất thống kê phép chiếu theo quy tắc công ty Legacy. `--procurement-uat-package` mã hóa payload bằng chứng thư chuyển của UAT. Sau khi đối chiếu checksum, operator chạy `--procurement-uat-import` qua stdin trong maintenance có TLS và receipt khớp. Import hiện áp dụng phần nghiệp vụ có phép chiếu, ghi trạng thái đối soát cho từng bản ghi và từ chối ghi đè đích đã có dữ liệu khác. Kết quả có hồ sơ chưa ánh xạ cần được xử lý trước khi mở UAT.

Luồng `--procurement-uat-identity-package` và `--procurement-uat-identity-import` chuyển verifier bằng gói mã hóa riêng, gắn với bản chụp nghiệp vụ đã nhập. Trình nhập dùng danh tính tập trung ERP và giới hạn quyền đã có căn cứ ở mức xem dự án, định mức, danh mục và đề xuất. Quyền ký, quyền xem giá và quyền nghiệp vụ ghi cần đối soát thêm. Các tài khoản thuộc riêng module Mua hàng. Trình nhập dừng khi đích đã có người dùng ngoài lô này, không ghi đè mật khẩu hoặc bổ sung vai trò quản trị. Người dùng chưa có verifier tương thích hoặc chưa xác định được dự án truy cập sẽ được giữ inactive.

## ERP Staging tích hợp

Đích phục vụ là database hiện có `intech_staging_<Deployment:Instance>`, với gateway và đăng nhập chung của ERP. Cờ `Procurement:IntegratedStaging` chỉ có hiệu lực trong profile Staging TLS đã xác minh. API kiểm tra receipt và danh sách migration trước khi bật module. Lệnh seed synthetic bị chặn khi cờ tích hợp bật. Tài khoản Legacy vẫn chỉ được vào Mua hàng theo các quyền đã đối soát.

Operator `infrastructure/staging/integrated_procurement.py` thực hiện sao lưu mã hóa, chạy thử trên database phục hồi, xác minh dữ liệu ERP cũ bằng fingerprint, rồi triển khai khi kết quả khớp. Deployment timer giữ nguyên quyền đối với Production. Tác vụ bỏ chọn đích Staging trong cấu hình timer trong thời gian dùng image local của release thủ công. Phiên bản đang chạy được lưu trong receipt của release. Rollback tự động giữ lại dữ liệu nhập để đối soát và khóa tài khoản nhập trước khi phục hồi bản API cũ.

Operator lưu Compose override cùng receipt trong thư mục release riêng trên máy chủ. Khi phải tái tạo API hoặc web trong thời gian release thủ công, dùng đúng override đó. Lệnh `rollback <release-id>` kiểm tra các image hiện hành khớp receipt, phục hồi cấu hình và image trước đó, rồi trả lại trạng thái nhận deploy tự động của Staging. Migrations có tính bổ sung được giữ để tránh ghi đè giao dịch sau thời điểm backup.

Tài khoản Mua hàng Legacy đã nhập có thể giữ mật khẩu cũ trên ERP Staging tích hợp. ERP vẫn xác minh mật khẩu và nâng cấp hash qua luồng đăng nhập chung. Thao tác `legacy-password-hotfix` cùng với image API mới gỡ cờ đổi mật khẩu phát sinh từ lần nhập hoặc lần nâng cấp hash trước đó. Tài khoản đã được quản trị viên đặt lại mật khẩu vẫn phải tuân theo yêu cầu đổi mật khẩu đã áp dụng.

## Tiếp tục xử lý bảng so sánh Legacy

Người có quyền lập bảng so sánh, lập đề xuất hoặc phân công mua hàng theo phạm vi được cấp có thể tạo nháp bảng so sánh cho đề xuất Legacy đã duyệt còn hiệu lực. Dòng cần có liên kết vật tư và số lượng hợp lệ, chưa hủy và chưa nằm trong bảng giá khác. Với dòng đã giao hoặc đã nhận, bản nháp dùng để đối chiếu và chưa được chốt NCC hay trình ký. Các bảng đủ điều kiện trình ký dùng quy trình ERP và liên kết đến phiên bản đề xuất gốc.

Bản ghi Legacy được giữ để xem lịch sử. Người trình đã ghép với tài khoản ERP và có quyền sửa bảng giá có thể tạo phiên bản ERP từ bảng Legacy bị trả lại hoặc đang chờ ký mà chưa có quyết định. Đề xuất phải đã duyệt và còn hiệu lực. Bảng cần có NCC được chọn đã ghép và các dòng vật tư khớp cùng phiên bản đề xuất, chưa có giao dịch hoặc bảng giá khác trùng dòng. Phiên bản ERP giữ tập dòng đã đối soát, yêu cầu trình ký mới và ghi quyết định theo quyền ký hiện hành.

Đối soát chỉ đọc trên Staging ghi nhận 41 đề xuất Legacy, gồm 35 đã duyệt, 5 bị từ chối và 1 đã thu hồi. Có bằng chứng của 72 bảng giá, gồm 70 đã duyệt và 2 chờ ký. Một bảng chờ ký đạt điều kiện dữ liệu để tạo phiên bản ERP, thao tác vẫn phụ thuộc quyền của người trình. Bảng còn lại đã có quyết định và cần đối soát danh tính, bước duyệt trước khi tiếp tục.

## Gate chuyển Production

- Chốt mapping danh tính, tổ chức, dữ liệu nghiệp vụ và từng ngoại lệ. Dữ liệu có lịch sử duyệt, tệp, chữ ký hoặc khoản thanh toán cần kết quả theo bản ghi, không chỉ đối chiếu tổng.
- Nghiệm thu trên môi trường dữ liệu riêng. Lặp lại import để kiểm tra không sinh bản ghi trùng, phục hồi từ backup và dò bản ghi thiếu. Kiểm tra đăng nhập, quyền dự án, quyền ký và quyền xem giá bằng tài khoản được duyệt.
- Trước khi chuyển, chốt phiên bản nguồn cuối và khoảng dừng ghi hoặc phương án đồng bộ phần phát sinh. Đối chiếu lần cuối với backup đích, có phương án khôi phục và thời điểm chuyển được duyệt.
