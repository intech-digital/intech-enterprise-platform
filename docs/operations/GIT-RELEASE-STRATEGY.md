# Git và release

Company repository Private đã duyệt: [intech-enterprise-platform](https://github.com/intech-digital/intech-enterprise-platform). Legacy giữ read-only. Baseline dd679104411b1e0450448c84f93bab70dbc568e6, Conventional Commits/PR template, không force push hoặc rewrite.

main giữ source đã kiểm, develop tích hợp khi cần, feature/* và release/* dùng thực tế. Không bắt buộc nhiều tầng merge cho nhóm nhỏ. Branch protection chỉ ghi PASS khi API xác nhận quyền/gói hỗ trợ; không coi admin permission là bằng chứng protection đã bật.

Đã thử cấu hình main protection: GitHub HTTP403 yêu cầu nâng gói hoặc chuyển public. Giữ Private; branch protection BLOCKED bởi gói hiện tại. Không tự nâng gói hoặc đổi visibility. PR/CI và exact-SHA release gate vẫn hoạt động, nhưng chưa phải server-enforced branch protection.

Trước commit: actual staged paths/fixtures/diff secret scan; source và full history scan. Git ignore không bảo vệ tracked file; Docker context phải export/review riêng. Không actual data/config/approval/backup/log/trace trong source.

RC v0.1.0-rc.1 là Private prerelease. Manual release workflow chỉ main, kiểm Foundation+Packaging CI PASS đúng SHA từ trusted push, build OCI revision, scan trước push. SHA/RC tags không dùng latest; kiểm Private identity, OCI provenance và pull bằng digest, đính kèm manifest/SBOM/scan sanitize. Workflow serialize, không ghi đè tag; chỉ reuse tag khi digest/provenance khớp. GHCR tags không phải khóa bất biến phía server, digest là định danh triển khai.

Publish lỗi một phần phải giữ tags đã có, review rồi dùng RC mới; không ghi đè để làm run xanh. Không PAT rộng; GITHUB_TOKEN packages/contents write chỉ trong trusted release job, PR workflows read-only.

Ngoại lệ tiếp tục đúng release partial đã kiểm: source main ancestor và commit công cụ phát hành đều phải có CI PASS, version/source/digest giữ nguyên; package đã có được pull/scan theo digest và đối chiếu RC tag. Xung đột thì dừng, không overwrite. Không trộn source ứng dụng mới vào RC tag cũ. Manifest ghi riêng hai commit. Package API không bảo đảm trả repository metadata: owner/name/type/Private bắt buộc, linkage có mặt phải đúng, nguồn OCI và access bằng repo-scoped token được kiểm riêng. Field thiếu không được trình bày là UI linkage đã xác minh.

