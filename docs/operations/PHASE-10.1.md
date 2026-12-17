# Phase 10.1 — release packaging

Ngày 17/12/2026. Chỉ RC và rehearsal Local synthetic; không Production readiness. Người dùng duyệt tạo/sử dụng repository và bốn package Private của intech-digital. Không server/SSH/deploy thực tế.

Baseline `dd679104411b1e0450448c84f93bab70dbc568e6` đã push vào [repository Private](https://github.com/intech-digital/intech-enterprise-platform). [CI baseline](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/49948033358) PASS cả backend/frontend/secrets. Packaging qua [PR #1](https://github.com/intech-digital/intech-enterprise-platform/pull/1); SHA cuối và registry xem [manifest](RELEASE-CANDIDATE-MANIFEST.md).

| Hạng mục | Bằng chứng hiện tại |
|---|---|
| Git/source | 385 file baseline, actual staged review và secret scan PASS trước commit |
| Bảo toàn | 8 DB / 356 bảng khớp; 33 migration/snapshot, 4 fixture, 63 Legacy hash/Git status và private config giữ nguyên |
| Hồi quy Local | 165 unit + 114 PostgreSQL integration + 30 frontend + 26 browser = 335 PASS; 0 FAIL/SKIP ở gate cuối |
| Images | 4 app images Linux amd64, non-root, Release/locked build PASS |
| Nginx/PWA | 55 packaged checks PASS qua loopback 5188, không Vite |
| Migration | 6 Core + 6 Sales + 1 Notifications; CLI explicit, không startup migrate |
| S3 | RustFS 1.0.7 dẫn xuất vá OS: private/checksum/authorization/archive/restart PASS |
| Backup | 40 bảng synthetic khớp ở stack restore mới; S3 bytes và key-ring archive content khớp |
| Rollback | Đổi image version cùng source/schema rồi quay lại PASS; historical binary compatibility NOT RUN vì bản đóng gói đầu |
| Security | Bảy runtime/tool images không HIGH/CRITICAL; .NET chiseled24 MEDIUM/image, PG3 MEDIUM; Web/Redis/RustFS0 finding sau refresh DB |
| GitHub/GHCR | Phải kiểm đúng SHA/visibility/digest thực tế trong manifest; không suy từ Local |
| Server | NOT RUN; Phase 10.2 chờ hạ tầng; Phase 11 NOT STARTED |

Lần integration đầu có 1 FAIL tại S3 object layer sau restart dù /health đã ready. Giữ TRX cũ, thêm chờ hữu hạn chỉ với 503, giữ exact-bytes assertion; chạy lại đủ 279 backend tests PASS. Rehearsal tìm và sửa tmpfs YAML, collection bucket rỗng AWSSDK v4, SPA /notifications, DNS cache khác nhau giữa Nginx workers và quyền Linux secret files. [CI packaging đầu FAIL](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/49953643591) giữ nguyên, không gọi PASS.

QA-05 P2 giữ như điều kiện nghiệm thu trước deployment: danh mục quản trị chưa phân trang; không đổi API/nghiệp vụ ngoài scope. QA-06/07 P3 còn mở. Phase07 DEFERRED; Phase08/08.1 PARTIAL, quarantine và 10 business checks giữ nguyên; actual identities inactive/activation BLOCKED, actual attachments pending, business UAT PENDING, delivery ngoài NOT RUN.

CI bổ sung: [lỗi JSON receipt](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/49966096974) khi test đọc giữa lúc writer cập nhật đã sửa bằng atomic rename; Local22 Sales browser và PR3 CI sau sửa PASS. [Main CI attempt1](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/49968820894/attempts/1) lỗi hiển thị hồ sơ sau restart; attempt2 PASS nhưng [PR4](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/49972796403) tái hiện lỗi này. Source review xác định CoreGuard chuyển sang /login cả khi tải phiên gặp HTTP503/lỗi mạng, làm mất URL hồ sơ. Source sau RC giữ URL và chặn nội dung bảo vệ khi chưa xác minh được phiên; người dùng có nút thử lại. HTTP401 vẫn về đăng nhập, kiểm quyền/đổi mật khẩu giữ nguyên. Hai unit tests mới kiểm lỗi mạng/503, không lộ nội dung provider và chỉ phục hồi sau xác minh. Giữ các run FAIL; không nới assertion hoặc thêm retry test để xóa lỗi.

Sửa CoreGuard thuộc source sau RC, nâng frontend unit inventory lên32 (tổng dự kiến337 khi toàn bộ gate PASS). RC v0.1.0-rc.1 vẫn chứa30 frontend unit/335 regression và chưa có sửa này; không ghi đè tag, digest hoặc release attachment. Trước Staging phải phát hành candidate mới chứa bản sửa đã qua gate, rồi kiểm cold load/session recovery qua HTTPS proxy thực tế.

Kiểm tra preflight độc lập tìm project name có chữ hoa Staging/Production bị Compose từ chối. Runbook hiện hành chuẩn hóa tên project thành chữ thường; đã kiểm parse cả hai profile và bash syntax, chưa chạy server. Bản sửa này không thay source ứng dụng/image đã giữ digest.

Bàn giao: [kiến trúc](DEPLOYMENT-ARCHITECTURE.md), [dịch vụ](DOCKER-SERVICE-INVENTORY.md), [cấu hình](ENVIRONMENT-CONFIGURATION.md), [Git](GIT-RELEASE-STRATEGY.md), [CI/registry](CI-REGISTRY.md), [rehearsal](LOCAL-PACKAGING-REHEARSAL.md), [server](SERVER-DEPLOYMENT-RUNBOOK.md), [backup](RELEASE-BACKUP-ROLLBACK.md), [security](RELEASE-SECURITY-SCANS.md), [manifest](RELEASE-CANDIDATE-MANIFEST.md), [checklist](SERVER-INFORMATION-CHECKLIST.md), [readiness 10.2](PHASE-10.2-READINESS.md).


## Kết quả remote cuối

[Private RC v0.1.0-rc.1](https://github.com/intech-digital/intech-enterprise-platform/releases/tag/v0.1.0-rc.1) phát hành PASS từ source d61bf6366b7a43243eb1ba3d4cb5220be74b849f; [workflow](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/49971185600) PASS. Bốn package Private, API identity/visibility và authenticated digest pull PASS; digests/SBOM/scan/migration/test inventory trong [manifest](RELEASE-CANDIDATE-MANIFEST.md). Linux runtime59 PASS, release policy14 assertions riêng PASS. Branch protection BLOCKED do GitHub plan403; Local package API token scope thiếu được ghi BLOCKED riêng, không ảnh hưởng verification bằng CI token. Phase10.1 hoàn tất phần độc lập với các giới hạn đã ghi; chưa deploy server/Production readiness.
