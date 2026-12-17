# Phase 10 — Staging LAN/VPN RC.3

**Staging LAN trong phạm vi đã thử: PASS. Phase10 PARTIAL; Production NOT RUN; Phase11 NOT STARTED.** Đội test dùng link LAN trong packet private, không cần tunnel trên máy operator. VPN cần route/ACL tới IP LAN; chưa thử bằng thiết bị VPN riêng.

[Release RC.3](https://github.com/intech-digital/intech-enterprise-platform/releases/tag/v0.1.0-rc.3), source `1055b797db33a1ca33e73222730d2a0f5b858b33`; [PR #7](https://github.com/intech-digital/intech-enterprise-platform/pull/7). [JSON bằng chứng](phase10-lan-acceptance.json), [manifest immutable](release-candidate-v0.1.0-rc.3.json), [cấu hình/vận hành LAN](STAGING-LAN.md). RC.1/RC.2 giữ nguyên; [packet RC.2](PHASE-10-ACCEPTANCE.md) là lịch sử trước khi mở LAN.

## Release và kiểm chứng

- [Foundation CI 50027931339](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/50027931339): PASS đúng source SHA.
- [Packaging CI 50027931319](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/50027931319): PASS đúng source SHA.
- [Private publication 50029872734](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/50029872734): PASS, bốn image Private, digest và OCI revision/version labels kiểm trên server.
- Regression 366: backend unit194, PostgreSQL integration114, frontend unit32, browser26;0 FAIL/0 SKIP. Packaged59, Staging TLS59; operator24 tests trên Windows và Linux cô lập PASS.
- Direct LAN HTTPS: **68 checks PASS**,5 vai trò. CA/IP SAN, readiness, Host denial, login/current passwords, CSRF, scoped sales, viewer403/admin boundary, Secure/HttpOnly/SameSite cookies, logout401, deep URL, manifest/icons/service worker đã kiểm từ client qua IP LAN. Không đi qua SSH tunnel.
- Cookie phiên loopback tạo trước nâng cấp tiếp tục được chấp nhận sau upgrade và mở LAN, không relogin hoặc reset mật khẩu. Chứng chỉ gateway cấp lại SAN localhost/IP bằng cùng key và CA; agent không cài CA vào Windows trust store.

| Image | Immutable digest |
|---|---|
| intech-api | `sha256:18f1bcb9e107db1fce154701ae5c5810fed7fc3fb18a703e7dd0645fe111fcb5` |
| intech-web | `sha256:94e9315a9815f40f0d0e482d0791698c1b5494db52141d83c460f309e511d111` |
| intech-worker | `sha256:08237a2ad4113ec5ed4803e755a99db37dbb46648ee536cf240418aaa6d3181b` |
| intech-maintenance | `sha256:e827f6c89589a44ccba225b8976f1524135cb2b86f462a32e8316f57d1cfdd8a` |

Bốn SBOM CycloneDX và báo cáo exact-image scan đi kèm release. HIGH/CRITICAL đều0; MEDIUM giữ nguyên trong report: intech-api=24, intech-web=0, intech-worker=24, intech-maintenance=24. Không cộng occurrences của các image dùng chung nền thành unique CVEs. Dependency image IDs không đổi so với packet RC.2; phải đọc timestamp của từng scan.

## Server và bảo toàn

Project `intech-staging`, path `/opt/intech-enterprise-platform/staging`;7 services healthy, non-root/cap-drop/no-new-privileges/limits/log rotation kiểm thực tế. Gateway bind đúng IP LAN đã gán và loopback18081; không wildcard/port publish cho DB/Redis/S3/API/Worker. CIDR nguồn và Host allowlist khớp cấu hình được duyệt. Không sửa shared firewall/Nginx/router/VPN/OS/Docker daemon.

CPU caps3.7, RAM caps6.4375GiB; budget4CPU/8GiB và40GiB quản lý giữ nguyên,40GiB không phải hard quota. Raw host/network/volume/image inventories và counters vẫn trong packet private. 12 container hiện hữu so ID/image/state/health/restarts/startAt/networks/mounts/ports/limits khớp baseline; không chạy business/SLA tests của ứng dụng khác.

Mẫu quan sát cuối: host CPU1.701%, IO wait0%, RAM available51.15GiB, disk used6.01%; tổng memory.current của Staging515.29MiB. Đây là mẫu tại timestamp trong JSON, không phải peak/capacity/SLA; counters đầy đủ giữ private.

Upgrade chỉ thay bốn image ref theo digest với cùng migration IDs; không migrate/seed/reset account/thay volumes. Config/certificate/env/manifest cũ giữ private để phục hồi khi apply lỗi. LAN chỉ cho Staging synthetic, không biến actual Migration thành runtime.

Finding Local được giữ: snapshot8DB/356tables khớp lúc09:03 UTC; lần kiểm09:30 UTC ngày17/12/2026 thấy4 bảng Demo thay đổi,7DB còn lại/352tables khớp. Hai draft_discarded lúc09:29 UTC được thấy bằng truy vấn chỉ đọc, caller và nguyên nhân mọi thay đổi chưa xác định. Không reset baseline hoặc dữ liệu để ép PASS. Lần đối chiếu mới nhất lúc10:32:42 UTC vẫn cùng4 bảng Demo khác baseline (command exit1/FAIL), không thêm thay đổi ở7 database còn lại. Chi tiết và timestamps trong JSON.

## Recovery và giới hạn

Backup sau mở LAN PASS,124.299s; mã hóa cả receipt/overlay LAN, release/config/secret/key ring/object data. Restore chỉ tạo DB/volumes mới:40tables/fingerprints, object/key bytes và recovered-key decrypt PASS,122.7s. Bounded host scope0,1CPU/512MiB/PID128/swap0/deadline240s; helper/container caps giữ budget. Đo synthetic cùng máy, không phải Production RTO/RPO.

Restored API proof mới qua gateway đang phục vụ đội test bị từ chối trước stop/reroute; đã xác minh cả7 service ID/startAt/restarts không đổi sau refusal. Bằng chứng restored API/business/financial của RC.2 ở packet lịch sử; không gọi đó là proof API RC.3/LAN. Off-server backup/key escrow/retention/RPO/RTO còn chờ owner.

RC.2 không hỗ trợ LanTls để rollback trực tiếp khi LAN đang mở. Failure path của upgrade/apply khôi phục cấu hình/binary trước đó khi triển khai thất bại; rollback sau đó cần maintenance procedure được duyệt, không restore đè DB đang có writes. Real SMTP/Web Push, business UAT, physical/VPN devices, hard quota, QA05/P3, MEDIUM triage và branch protection403 còn gate. Actual mapping/quarantine/employee activation/files không promote. Phase07 ERP DEFERRED; Production0 containers; Phase11 NOT STARTED.

Tài khoản/mật khẩu hiện tại và public CA/test ZIP được bàn giao qua vùng private. Chỉ chia sẻ public CA và thông tin đăng nhập được chủ hệ thống cấp riêng; không phân phối seed/config/private key. Windows client cần tin đúng CA theo chính sách công ty; không hạ HTTP hoặc tắt kiểm TLS để dùng ứng dụng.
