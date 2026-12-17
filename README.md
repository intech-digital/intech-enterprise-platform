# INTECH Enterprise Platform

Hiện tại: [Phase09 — Quality Assurance Local](docs/operations/PHASE-09.md). Tiếp tục từ partial migration Phase08.1; không fullsystem/Production acceptance. Quarantine/identity activation/actual attachments/ERP/UAT còn gate riêng. [Tests](docs/operations/PHASE-09-TESTS.md), [defects](docs/operations/PHASE-09-DEFECTS.md). Không remote Git/deploy/cutover hoặc tự mở Phase10.

Phase06 bổ sung Notification Platform Local: [inbox/PWA](http://127.0.0.1:5183/notifications/), read/unread, device preferences và Worker nhận alert occurrence. Xem [gate Phase06](docs/operations/PHASE-06.md), [kiến trúc](docs/architecture/NOTIFICATION-PLATFORM.md), [API/UI](docs/operations/NOTIFICATION-API.md), [hướng dẫn Demo và thiết bị](docs/operations/NOTIFICATION-DEMO.md). Gửi ra dịch vụ push bên ngoài và thiết bị thật chưa kiểm chứng; runtime chỉ SyntheticFake/Disabled. Những đoạn Phase05 phía dưới là baseline lịch sử, không phải giới hạn authorization mới. Không Phase07/ERP thật hoặc remote Git/deploy.

Nền tảng mới độc lập — Core/Sales, nháp, phân loại, báo cáo tự động và PWA thông báo Local trên PostgreSQL. Giao diện tiếng Việt kế thừa legacy Quản lý Kinh doanh, dùng cookie/CSRF/RBAC/scope/audit của Core. Demo synthetic riêng để review; actual S3 còn BLOCKED. Authentication Production, external push và physical-device acceptance chưa có. Legacy giữ nguyên ở repository riêng.

Yêu cầu: Node 24.22.1, npm 11.19.1, .NET SDK 10.0.401, Docker có Linux daemon.

```powershell
dotnet restore Intech.slnx --locked-mode
dotnet build Intech.slnx --no-restore
npm.cmd ci --ignore-scripts --prefix src/frontend/enterprise-web
node tools/setup-local.cjs
docker compose --env-file .local/compose.env -f infrastructure/compose.yaml up -d --wait
node tools/dev.cjs
```

Web: http://127.0.0.1:5181 · API: http://127.0.0.1:5180/health/live · readiness: http://127.0.0.1:5180/health/ready · OpenAPI: http://127.0.0.1:5180/openapi/v1.json.

Setup tạo credential Local ngẫu nhiên ở file ignore, không ghi đè hoặc in giá trị. Không copy env/database/account từ legacy. Không chạy `docker compose config` để dump cấu hình có secret; dùng `config --quiet` khi cần validation.

- [Báo cáo và acceptance gate Phase 01](docs/operations/PHASE-01.md)
- [Báo cáo và acceptance gate Phase 02](docs/operations/PHASE-02.md)
- [Báo cáo và acceptance gate Phase 03](docs/operations/PHASE-03.md)
- [Báo cáo và acceptance gate Phase 04](docs/operations/PHASE-04.md)
- [Báo cáo, kiểm chứng và acceptance gate Phase 05](docs/operations/PHASE-05.md)
- [Draft và phân loại](docs/architecture/SALES-DRAFTS.md), [Report Engine](docs/architecture/SALES-REPORTING.md), [Worker/outbox](docs/architecture/SALES-AUTOMATION.md), [Alert Engine](docs/architecture/SALES-ALERTS.md)
- [Demo Sales: start/stop và tài khoản riêng](docs/operations/SALES-DEMO.md)
- [Sales Frontend, routes và UI–API mapping](docs/architecture/SALES-FRONTEND.md)
- [Legacy UI parity và gaps](docs/operations/SALES-UI-PARITY.md)
- [Sales API và ví dụ synthetic](docs/operations/SALES-API.md)
- [Bootstrap, migration và kiểm chứng Core](docs/operations/CORE-LOCAL.md)
- [Local, cấu hình, migration và kiểm thử](docs/operations/LOCAL-DEVELOPMENT.md)
- [Quyết định kiến trúc](docs/architecture/DECISIONS.md)
- [Dependency versions](docs/architecture/DEPENDENCIES.md)
- [Module boundaries](src/backend/MODULES.md)

Đăng nhập Local: http://127.0.0.1:5181/login. Chạy migration/bootstrap tường minh theo CORE-LOCAL trước khi dùng trên database mới. Storage runtime S3 đang BLOCKED; fake chỉ dùng trong tests.

Review Sales bằng `node tools/demo.cjs setup`, `node tools/demo.cjs start`: http://127.0.0.1:5183/sales. Đọc tài khoản synthetic trực tiếp từ private `.local/demo/manifest.json`; không in hoặc commit mật khẩu. Không dùng Local database gốc để seed Demo.

Phase06 được giữ tại [gate Local có điều kiện](docs/operations/PHASE-06.md), Phase07 đã hoãn; công việc hiện tại dừng tại gate Phase08 PARTIAL. Không commit/push/remote/deploy. Demo Worker dùng SyntheticFake; reporting Development và thông báo ở profile thông thường mặc định Disabled. Inbox Demo: http://127.0.0.1:5183/notifications/. Migration profile riêng không có app/Worker/login/dispatch. Actual S3 và các parity gaps khác chưa đóng. Push từ xa, thiết bị thật và GitHub Actions chưa chạy.
