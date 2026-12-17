# Phase 10.2 readiness

AWAITING INFRASTRUCTURE. Provisioning/SSH/server deployment NOT RUN. Phase11 NOT STARTED. Không tự mở10.2 từ kết quả10.1.

Đã chuẩn bị multistage non-root images, isolated Compose, HTTPS/secure templates, persistent DP, explicit migration/receipt, private release CI, health/heartbeat/rotation và backup/rollback runbooks. Remote publishing cuối xem manifest, Local không thay GitHub evidence.

Cần server/domain/TLS/private endpoints/capacity/firewall/vault/GHCR read access và phê duyệt thực hiện. Phải kiểm HTTPS/cookie/CSRF/forwarded IP/AllowedHosts/VerifyFull/Redis TLS/S3/DP certificate recovery/offsite backup/isolated restore trên hạ tầng thật. Linux scripts mới syntax/configuration preparation, chưa server acceptance.

QA05 directory scale cần quyết định trước deployment, QA06/07 P3 còn mở. Rollback first-release chỉ cơ chế cùng schema/source; historical compatibility phải review khi có bản trước. MEDIUM/LOW findings cần base refresh/security owner review, không scan exception che lỗi.

Điều kiện availability: giữ các lỗi browser sau API restart ở main CI attempt1 và PR4. Source review xác định CoreGuard chuyển /login khi HTTP503/lỗi mạng tải phiên, làm mất URL hồ sơ; source sau RC sửa thành màn hình lỗi giữ URL, chặn nội dung bảo vệ và cho thử lại, chỉ HTTP401 chuyển đăng nhập. Hai unit tests mới kiểm cả503/lỗi mạng và phục hồi sau xác minh. RC v0.1.0-rc.1 chưa chứa sửa này: phải tạo candidate mới qua gate trước Staging, không thay tag/digest cũ. Phải kiểm cold load/session recovery qua HTTPS proxy trên Staging. Lỗi JSON receipt của test harness là vấn đề khác, đã sửa atomic rename và kiểm lại. Notification delivery/device registration và certificate recovery thật vẫn disabled/chưa nghiệm thu, không suy từ proof Core DP certificate synthetic.

Phase07 DEFERRED; Phase08/08.1 PARTIAL/quarantine/10 business checks giữ nguyên. Employee activation BLOCKED, actual attachments pending, UAT PENDING, external delivery NOT RUN. Không Production readiness.


Release preparation đã có [Private RC](https://github.com/intech-digital/intech-enterprise-platform/releases/tag/v0.1.0-rc.1), bốn image digests/SBOM/scan và exact-source CI/pull verification PASS. Branch protection còn BLOCKED bởi GitHub plan; không mở public để vượt giới hạn. Hạ tầng/server acceptance vẫn AWAITING INFRASTRUCTURE, không có deployment trong Phase10.1.
