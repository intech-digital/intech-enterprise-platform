# INTECH Enterprise Platform

Hiện tại: [Phase10 — controlled Staging](docs/operations/PHASE-10.md). [Private RC.2](https://github.com/intech-digital/intech-enterprise-platform/releases/tag/v0.1.0-rc.2) đã triển khai Staging synthetic:7healthy,348 regression PASS, HTTPS/session/PWA/Worker và recovery40tables đã kiểm trên server. [Báo cáo nghiệm thu](docs/operations/PHASE-10-ACCEPTANCE.md) ghi số đo và giới hạn thực tế. Phase10 PARTIAL; Production NOT RUN, Phase11 NOT STARTED. [Runbook](docs/operations/CONTROLLED-STAGING-RUNBOOK.md), [UAT](docs/operations/STAGING-UAT-PHASE11.md), [Roadmap](docs/ROADMAP.md), [QA defects](docs/operations/PHASE-09-DEFECTS.md).

RC hiện hành: source ứng dụng `b5ae1802798a694c9699daea1dbfecd8e4d0d62f`, [manifest RC.2](docs/operations/release-candidate-v0.1.0-rc.2.json), bốn package Private và immutable digests. [RC.1](https://github.com/intech-digital/intech-enterprise-platform/releases/tag/v0.1.0-rc.1) là bản lịch sử, source `d61bf6366b7a43243eb1ba3d4cb5220be74b849f`; tags/digests giữ nguyên. RC.1 chưa tương thích cấu hình Staging hiện hành để làm binary rollback target.

Phase06 bổ sung Notification Platform Local: [inbox/PWA](http://127.0.0.1:5183/notifications/), read/unread, device preferences và Worker nhận alert occurrence. Xem [gate Phase06](docs/operations/PHASE-06.md), [kiến trúc](docs/architecture/NOTIFICATION-PLATFORM.md), [API/UI](docs/operations/NOTIFICATION-API.md), [hướng dẫn Demo và thiết bị](docs/operations/NOTIFICATION-DEMO.md). Gửi ra dịch vụ push bên ngoài và thiết bị thật chưa kiểm chứng; runtime chỉ SyntheticFake/Disabled. Những đoạn Phase05 phía dưới là baseline lịch sử, không phải giới hạn authorization mới. Phase07/ERP vẫn DEFERRED; Git/deploy hiện hành theo phạm vi Phase10 ở đầu tài liệu.

Nền tảng mới độc lập — Core/Sales, nháp, phân loại, báo cáo tự động và PWA thông báo Local trên PostgreSQL. Giao diện tiếng Việt kế thừa legacy Quản lý Kinh doanh, dùng cookie/CSRF/RBAC/scope/audit của Core. Demo synthetic riêng để review; actual S3 còn BLOCKED. Authentication Production, external push và physical-device acceptance chưa có. Legacy giữ nguyên ở repository riêng.

Yêu cầu: Node24.22.1, npm11.19.1, .NET SDK10.0.405, Docker Linux. Runtime container10.0.16; nâng patch để xử lý CVE, giữ package locks/migrations.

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

Đăng nhập Foundation Local: http://127.0.0.1:5181/login. Chạy migration/bootstrap tường minh theo CORE-LOCAL trước khi dùng database mới. Storage Foundation/Demo mặc định disabled; S3 synthetic đã được thử riêng trên Packaging/Staging. Actual attachment migration vẫn pending.

Review Sales bằng `node tools/demo.cjs setup`, `node tools/demo.cjs start`: http://127.0.0.1:5183/sales. Đọc tài khoản synthetic trực tiếp từ private `.local/demo/manifest.json`; không in hoặc commit mật khẩu. Không dùng Local database gốc để seed Demo.

Packaging rehearsal độc lập qua Nginx tại http://127.0.0.1:5188, theo [hướng dẫn](docs/operations/LOCAL-PACKAGING-REHEARSAL.md); Staging dùng HTTPS localhost18081 qua tunnel riêng. Demo hiện hữu giữ storage disabled và credentials riêng. Actual Migration không có app/Worker/login/dispatch; quarantine, employees, actual files/UAT còn gate. Delivery ngoài tắt. Quyền hiện hành Phase10 cho phép Staging synthetic có kiểm soát; không cho phép Production cutover.
