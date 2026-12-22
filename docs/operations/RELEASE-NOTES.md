# v0.1.0-rc.6 — Cập nhật Sales cho Staging

- Khách hàng, Lịch sử khách hàng, Xu hướng và Chỉ tiêu doanh số có bố cục và số liệu mới. Chỉ tiêu hỗ trợ lưu nhiều dòng trong một giao dịch và kiểm tra phiên bản từng tháng.
- Packaging CI build và quét một lần, sau đó chạy ba bài diễn tập độc lập từ cùng bộ image. Release xác minh image ID, SHA nguồn, báo cáo quét và OCI labels trước khi phát hành theo digest trên GHCR Private.
- Triển khai qua operator kiểm tra quyền sở hữu, ngân sách, baseline và đúng schema. Phiên bản này dành cho Staging synthetic.

## v0.1.0-rc.5 — Production nội bộ trước Go-live

Release candidate cho runtime Production độc lập, gateway HTTPS loopback, schema riêng và storage private. Foundation và Packaging CI cùng rehearsal Production là điều kiện phát hành. Manifest ghi các image ứng dụng Private GHCR, archive dependency đã quét và digest dùng để đối chiếu trên server. PostgreSQL giữ phiên bản 17.12 với BusyBox cập nhật theo nhánh Alpine 3.25. Giao diện doanh số thêm chi tiết dự án theo sale, nhóm kết quả và kỳ.

Điều kiện Production Go-live tiếp tục theo [runbook](PRODUCTION-DEPLOYMENT.md). Lưu lượng Internet, dữ liệu thật, tài khoản nhân viên và phát gửi nghiệp vụ chờ nghiệm thu riêng.

## v0.1.0-rc.4 — Giao diện Sales và tự lưu bản đang nhập

Release candidate cho Staging synthetic. Form tạo cơ hội tự khôi phục nháp theo người dùng và phạm vi. Đóng biểu mẫu chờ máy chủ xác nhận. Khi mất phản hồi, lần thử lại dùng cùng mã tạo bản nháp. Pipeline, lịch sử khách hàng, hoạt động sale, doanh số, xu hướng, chỉ tiêu và cấu hình báo cáo được cập nhật theo đối chiếu Legacy. Giữ schema hiện tại và nâng RC.3 trên LAN theo manifest cùng migration IDs. Public Internet còn phụ thuộc hostname và tunnel công ty. Xem [Phase 10.3](PHASE-10.3.md).

## Nội dung RC.3 được giữ lại

Thêm profile LanTls được phê duyệt cho Staging synthetic: IP RFC1918 cụ thể, HTTPS port18081, allowlist Host và mạng nguồn, receipt gắn machine/instance. Giữ mặc định loopback, TLS/data/transport guards và mọi tag/digest RC.1/RC.2. Operator lưu file cấu hình cũ và rollback cấu hình nếu apply lỗi; không reset dữ liệu hoặc credential. Khả năng triển khai này cần kiểm chứng runtime LAN riêng trước khi bàn giao link; xem [STAGING-LAN.md](STAGING-LAN.md).

## Nội dung RC.2 được giữ lại

Release candidate cho triển khai Staging synthetic có kiểm soát. Chưa Production-ready. RC.1 và evidence lịch sử giữ nguyên.

API, Worker, Web/Nginx và maintenance CLI có image riêng; restore dependency locked, runtime Linux non-root, secrets mount ngoài image, Data Protection key ring bền vững và migration chỉ chạy bằng lệnh rõ ràng. CI kiểm tra source, database, browser, container, SBOM và rehearsal qua Nginx trước khi cho phát hành Private GHCR bằng SHA và RC tag. Dùng digest trong triển khai.

Candidate mới chứa sửa CoreGuard giữ URL khi tải phiên gặp lỗi kết nối, cùng guard Staging HTTPS qua tunnel, TLS dữ liệu, role migration/app/backup tách riêng, certificate bảo vệ key ring, bounded fake workers và script kiểm ownership/resource/network/backup. Test counts lấy từ report thực tế đúng source SHA; secure Staging và API restart phải qua gate trước publish.

Giữ QA-05 về danh mục quản trị chưa phân trang làm điều kiện nghiệm thu; QA-06/07 P3 còn mở. Phase07 DEFERRED;08/08.1 PARTIAL,quarantine và10businesschecks giữ nguyên. Nhân viên thật chưa kích hoạt; tệp Migration thật chưa chuyển; UAT PENDING. SMTP/Web Push/AI/ERP/MQTT bên ngoài tắt. Actual server deployment có report riêng sau release; không suy PASS từ CI. Domain/DNS/publicTLS,off-server backup,hard quota và devices còn acceptance riêng. Phase11 NOT STARTED.

Kết quả, SHA, digest, migration và scan của bản phát hành nằm trong `release-manifest.json`, SBOM và báo cáo scan đính kèm Private release. Xem `docs/operations/PHASE-10.1.md` để phân biệt kiểm chứng Local, GitHub và các điều kiện chưa chạy.
