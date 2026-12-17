# GAP triển khai Phase 10

Baseline source trước thay đổi: `78ea65116f4098132463536f6572a3634b0856e8`. Các sửa Demo Local chưa commit được bảo toàn để review cùng phase. Yêu cầu hoàn thiện Phase10 mới thay thế giới hạn lịch sử chỉ chuẩn bị của10.1; không cho phép Production cutover.

| Hạng mục | Hiện trạng đã kiểm tra | Công việc còn lại |
|---|---|---|
| Source/CI | Repository Private; main Foundation/Packaging PASS đúng SHA baseline | Review source mới, giữ337 tests, thêm coverage cho deployment defects, CI đúng candidate SHA |
| RC | RC.1 giữ nguyên; không có sửa CoreGuard mới | Candidate mới, counts từ evidence thực tế, Private/pull/digest/SBOM/scan |
| SSH/server | SSH strict host key và sudo đã kiểm chứng; baseline chỉ đọc lưu private | So sánh identity/containers/resources trước và sau từng bước ghi |
| Shared services |12 containers chạy;4 có healthcheck đều healthy,8 không khai báo healthcheck | Không sửa/restart; không gọi đó là chứng minh tuyệt đối về health hoặc contention |
| Project root | Chưa tồn tại tại khảo sát | Provision root riêng; không sửa parent/shared permissions |
| Compose cũ | Profile secure yêu cầu endpoints PG/Redis/S3 bên ngoài; proxy cổng mặc định80/443; thiếu CPU/PID limits | Stack dữ liệu tự quản riêng; gateway loopback; ngân sách/cgroup/ownership/resource checks |
| TLS/access | Secure cookie/CSRF/PG VerifyFull/Redis TLS/S3 HTTPS/DP certificate đã có guard | Project CA và HTTPS localhost qua SSH tunnel; giữ Production policy, không dùng HTTP Packaging làm secure Staging |
| Migration | CLI chỉ apply schema với database receipt | Synthetic bootstrap tường minh trong đúng Staging; tách migration/application roles; không actual import |
| Worker | Production/Staging mặc định disabled | Chỉ fake bounded trong Staging synthetic được xác minh; restore suppression và external disabled |
| Registry server | Chưa có project pull credential được xác minh | Project-specific DOCKER_CONFIG, credential read-only; không dùng SSH secret thay thế |
| Storage | Candidate RustFS/derived OS patches đã kiểm Local | TLS đúng image/version, scoped secrets, restart/backup/restore; hard quota chưa có |
| Ops scripts | Có receipt/digest/backup guards cho template external endpoints | Exact project name, root/machine/manifest, concurrency lock, resource gates và owned-container checks |
| Recovery |40-table synthetic restore Local và same-schema rollback đã kiểm | Server encrypted backup/new-target restore/key recovery; previous RC compatibility review, không down migrations |
| UAT/Production | Automated Local checks không thay business acceptance | UAT tiếng Việt, Production config tách riêng và acceptance checklist; không start Production/Phase11 |

QA05 directory scale còn mở; QA06 Redis initializer/QA07 cancellation là review P3, chưa có bằng chứng mới để mở rộng sửa nghiệp vụ. Tài liệu riêng có tên FINAL DEPLOYMENT BASELINE chưa tìm thấy trong workspace/attachments; các mục cụ thể của yêu cầu Phase10 hiện hành là cơ sở GAP, implementation đã kiểm chứng được ưu tiên và khác biệt phải ghi rõ.

Ngân sách Staging cần infrastructure approval riêng theo mục12/31; việc có tài nguyên trống không tự cấp ngân sách. Domain/DNS, trusted public TLS, physical devices, real push/SMTP, off-server backup và business UAT không được suy PASS từ loopback TLS hoặc synthetic tests. Private server inventory/credentials/operational receipts chỉ ở vùng private; không đưa vào Git.
