# Quy tắc repository Enterprise Platform

Người dùng đã cho phép Phase08: khám phá Redis nguồn chỉ đọc và xuất toàn bộ dữ liệu vào staging mã hóa để phát triển; prefix qlkd: đã được xác nhận. Chỉ dùng REST URL + Read Only token qua pipe riêng, không token ghi hoặc credential fallback. Extractor CLI tách khỏi API/Worker; không sửa LocalSafety. Dữ liệu thật chỉ trong vùng private và Migration DB riêng, không Foundation/Demo/Test/CI. Import nghiệp vụ/identity phải có mapping và xử lý đầy đủ ngoại lệ; không tự cấp quyền hoặc bịa dữ liệu. Giữ Legacy chỉ đọc và toàn bộ Phase01–06. Phase07 ERP DEFERRED; dừng gate Phase08, không Phase09, remote Git, deploy hoặc external dispatch.

- .NET 10, C# nullable/warnings-as-errors; React/TypeScript strict. PostgreSQL là authoritative business DB; không dùng SQLite/in-memory làm bằng chứng PostgreSQL.
- Một API, một Worker, building blocks kỹ thuật; module Identity/Organization/Sales/Reporting/Notifications/Integration/Storage/Audit theo MODULES.md. Không tạo microservices/layers rỗng.
- Local/Test only. External SMTP/ERP/AI/MQTT/Web Push tắt; fail closed với config remote. Không thêm auth bypass/public business API.
- Không đọc/in secret; không log body/header/query/connection string/exception message. Giữ SafeLog allowlist và ProblemDetails chung. Không sửa dữ liệu/config gốc; fixture synthetic, output mới, test resources riêng.
- Không commit/push/remote/deploy trong scope Phase08. Organization được người dùng chỉ định cho tương lai là intech-digital. Không force push/rewrite history hoặc chạm Vercel legacy.
- Dùng lockfiles và exact pins; không audit fix --force, không cài global tools. Review dependency/license trước bổ sung.
- Trước báo hoàn thành: restore --locked-mode, build, dotnet test, npm ci --ignore-scripts/typecheck/lint/test/build/test:browser/audit, security scan, worker+CLI smoke. Ghi PASS/FAIL/BLOCKED/NOT RUN đúng thực tế; CI Local tương đương không phải GitHub Actions đã chạy.
- Không auto Migrate/EnsureCreated khi startup. EF apply chỉ disposable test DB hoặc Local DB được xác minh/phê duyệt rõ.
- Tài liệu tiếng Việt, phân biệt implementation/test/source/proposal, ghi blockers và acceptance gate. Không tự chốt policy business đang pending ở Phase 00.

## Authorization hiện hành Phase09

Người dùng đã cho phép Phase09 QA Local: code/security/performance/accessibility review, non-destructive synthetic testing và sửa lỗi đã xác minh. Chỉ dùng frozen snapshot để reconciliation riêng; không sourceRedis/extraction, API/Worker trên actualMigration DB, employeeactivation, externalSMTP/WebPush/ERP/AI/MQTT, remoteGit/commit/push/deploy/cutover. Phase08.1subset đã approved:13customers/13opportunities/12inactiveviewers; quarantine6/7 và10businesschecks giữ nguyên. Giữ oldmigrations/fixtures, sourceuncommitted/credentials và baselineFAIL; không reset. Phase07DEFERRED; dừng tại gatePhase09, không tự bắt đầuPhase10. Các câu “khôngPhase09” phía trên là authorization lịch sử đã được yêu cầu mới này thay thế. Tài liệuUTF8 và exactPASS/FAIL/BLOCKED/NOTRUN, không dữ liệu thật trongGit/test/CI.

## Authorization hiện hành Phase 10.1

Người dùng đã duyệt release packaging, commit/push source đã review vào repository Private `intech-digital/intech-enterprise-platform`, tạo repository nếu thiếu và các package Private GHCR `intech-api`, `intech-web`, `intech-worker`, image maintenance riêng. Cho phép CI thực tế và rehearsal Compose synthetic mới, tách toàn bộ Foundation/Demo/Migration. Các lệnh cấm Git lịch sử phía trên được thay thế trong đúng phạm vi này. Không deploy server/SSH, không Phase 10.2 hoặc 11, không truy cập Redis nguồn, kích hoạt nhân viên, đưa file Migration thật vào storage hoặc bật delivery ngoài. Giữ baseline FAIL và dữ liệu/config cũ. Profile Packaging không được trỏ sang database thật. Staging/Production phải fail closed nếu thiếu TLS, trusted proxy, target receipt và Data Protection certificate; chỉ là chuẩn bị cấu hình, chưa phải nghiệm thu deployment.

## Authorization hiện hành: hoàn thiện Phase 10

Người dùng đã cho phép triển khai Staging synthetic có kiểm soát trên server công ty được cung cấp qua kênh private: SSH/preflight chỉ đọc, ghi baseline bảo toàn hệ thống hiện hữu, provision đúng project root `/opt/intech-enterprise-platform`, release candidate mới Private sau review/CI và pull image theo digest. Cho phép tạo/chạy/migrate/bootstrap/restart/backup/restore tài nguyên xác minh thuộc `intech-staging`, gateway chỉ loopback18081; Production chỉ chuẩn bị, không khởi động. Phải xác nhận ngân sách hạ tầng trước workload, xác minh host key và quyền, không dùng credential chung của hệ thống khác. Các lệnh cấm SSH/Staging lịch sử phía trên được thay thế trong phạm vi này.

Không tác động Legacy/Redis nguồn/actual Migration/employee activation/external delivery/Phase11. Không sửa shared Docker/OS/Nginx/firewall/Tailscale/filesystem/cron, không restart/xóa tài nguyên hệ thống khác, không public exposure; chỉ thao tác project-owned resources đã xác minh. Không global prune, không `down -v`, không down migrations, không ghi đè database đang có writes. Bảo toàn source uncommitted và Demo Local. Private network inventory/SSH credentials/server-specific secrets và operational evidence chỉ trong vùng private; tracked docs chỉ aggregate/sanitize. Nếu thiếu registry credential, resource approval hoặc cần thay đổi shared infrastructure, chặn riêng bước đó và tiếp tục phần độc lập. Không coi monitoring là hard disk quota hoặc automated tests là UAT/Production readiness.

## Bổ sung quyền Staging LAN/VPN

Người dùng đã yêu cầu link chung cho đội test và chọn chỉ LAN/VPN công ty. Cho phép mở gateway Staging trên đúng IP RFC1918 đã gán cho server, cổng18081, TLS và allowlist mạng nguồn; giữ loopback cho vận hành. Cho phép sửa guard/config/operator có kiểm thử và phát hành RC.3 Private mới qua CI; giữ nguyên RC.1/RC.2. Quyền này thay thế giới hạn chỉ loopback trong đúng phạm vi Staging synthetic. Không mở Internet, bind wildcard, HTTP login, shared firewall/proxy/VPN changes hoặc Production; không reset tài khoản hay dữ liệu.
