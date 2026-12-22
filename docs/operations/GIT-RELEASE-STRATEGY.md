# Git và release

Company repository Private đã duyệt: [intech-enterprise-platform](https://github.com/intech-digital/intech-enterprise-platform). Legacy giữ read-only. Baseline dd679104411b1e0450448c84f93bab70dbc568e6, Conventional Commits/PR template, không force push hoặc rewrite.

Merge PR từ nhánh cùng repository vào `develop` để kiểm tra Foundation CI và Packaging CI, phát hành bốn image Private theo digest và tạo yêu cầu triển khai Staging. GitHub Actions xác minh PR đã merge và đối chiếu đúng commit của nhánh đích trước khi tạo yêu cầu. Push trực tiếp vẫn chạy CI theo nhánh, không tạo yêu cầu triển khai.

Merge PR từ `develop` vào `main` để chạy CI cho commit merge và tạo yêu cầu Production khi cây Git trùng với bản đã kiểm ở Staging. Production lấy chính bốn digest đang hoạt động trên Staging, đối chiếu receipt trên server rồi thay image. Khi cập nhật schema, cần một đợt migration có kiểm chứng riêng.

Tác vụ triển khai trong LAN đọc các ref `delivery/staging` và `delivery/production` bằng GitHub App với quyền Contents chỉ đọc trên repository hoặc fine-grained token tương đương. Các ref chỉ chứa manifest và metadata. Credential nằm trong thư mục riêng của tác vụ trên server. Server dùng registry credential Staging để kéo image theo digest. Production dùng lại image theo digest đã kiểm chứng trong Docker host hiện tại. Timer thuộc riêng dự án, không cần mở cổng inbound từ GitHub.

Đã thử cấu hình main protection: GitHub HTTP403 yêu cầu nâng gói hoặc chuyển public. Giữ Private; branch protection BLOCKED bởi gói hiện tại. Không tự nâng gói hoặc đổi visibility. PR/CI và exact-SHA release gate vẫn hoạt động, nhưng chưa phải server-enforced branch protection.

Khi dùng runner CI riêng, hai bộ Foundation và Packaging được gọi lại như reusable workflows. Job phát hành phụ thuộc vào kết quả cả hai để một runner tuần tự không bị chiếm bởi job chờ. Runner nằm trong máy ảo Linux Docker riêng, 4 vCPU, giới hạn container 10 GiB RAM, đĩa ảo 38 GiB trong ngân sách 50 GiB; truy cập mạng nội bộ bị chặn tại namespace của container máy ảo. Biến repository `INTECH_CI_RUNNER` chọn runner. Bundle image dùng thư mục riêng theo run/attempt trên máy ảo, tránh upload lại tệp lớn. Kiểm thử PR từ nhánh cùng repository chỉ chạy trong phạm vi đó; mã từ fork không chạy trên runner riêng. Việc vận hành runner lâu dài vẫn cần kiểm soát quyền ghi của thành viên repository.

Trước commit: actual staged paths/fixtures/diff secret scan; source và full history scan. Git ignore không bảo vệ tracked file; Docker context phải export/review riêng. Không actual data/config/approval/backup/log/trace trong source.

RC v0.1.0-rc.1 là Private prerelease. Manual release workflow chỉ main, kiểm Foundation+Packaging CI PASS đúng SHA từ trusted push, build OCI revision, scan trước push. SHA/RC tags không dùng latest; kiểm Private identity, OCI provenance và pull bằng digest, đính kèm manifest/SBOM/scan sanitize. Workflow serialize, không ghi đè tag; chỉ reuse tag khi digest/provenance khớp. GHCR tags không phải khóa bất biến phía server, digest là định danh triển khai.

Publish lỗi một phần phải giữ tags đã có, review rồi dùng RC mới; không ghi đè để làm run xanh. Không PAT rộng; GITHUB_TOKEN packages/contents write chỉ trong trusted release job, PR workflows read-only.

Ngoại lệ tiếp tục đúng release partial đã kiểm: source main ancestor và commit công cụ phát hành đều phải có CI PASS, version/source/digest giữ nguyên; package đã có được pull/scan theo digest và đối chiếu RC tag. Xung đột thì dừng, không overwrite. Không trộn source ứng dụng mới vào RC tag cũ. Manifest ghi riêng hai commit. Package API không bảo đảm trả repository metadata: owner/name/type/Private bắt buộc, linkage có mặt phải đúng, nguồn OCI và access bằng repo-scoped token được kiểm riêng. Field thiếu không được trình bày là UI linkage đã xác minh.

