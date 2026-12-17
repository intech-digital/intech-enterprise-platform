# Phát triển, kiểm thử và vận hành Local

Phase02 bổ sung identity/org/auth/audit/storage settings. Bootstrap/migration và tests Core mới tại [CORE-LOCAL](CORE-LOCAL.md); báo cáo Phase01 là evidence lịch sử, không thay cho runtime hiện tại.

## Khởi động và tài nguyên

Thực hiện từ root repo theo README. Trước lần `up`, kiểm tra `docker info`, `docker ps` và các cổng 5180/5181/55432/56379 chưa dùng (`Get-NetTCPConnection -State Listen`). Không thay hoặc dừng container khác. Project Compose `intech-ep-foundation`, network `_local`, volume `_intech_ep_postgres`; cổng PostgreSQL 55432 và Redis 56379 chỉ loopback. Images có version+digest trong compose và Docker tests.

`node tools/setup-local.cjs` tạo `.local/compose.env` và API `appsettings.Local.json` với password riêng, flag wx/mode0600; chạy lại giữ nguyên. Nếu chỉ còn một file thì dừng để người vận hành kiểm tra, không tự ghi đè. Trên Windows ACL kế thừa vẫn cần giữ private user workspace. Không hiển thị nội dung các file này hoặc dump Compose config. Local config bị loại khỏi Git, build/publish; không nạp `.env.local` legacy.

`node tools/dev.cjs` chạy API + Vite, Ctrl+C dừng process do script tạo. Worker chạy riêng: đặt `DOTNET_ENVIRONMENT=Development`, `dotnet run --no-build --project src/backend/Intech.Worker`. Worker idle; không job/egress. `node tools/smoke-worker.cjs` tự chạy env Test, cancel sau 1 giây, kiểm tra start/stop rồi thoát.

Dừng hạ tầng chỉ thuộc project này bằng `docker compose --env-file .local/compose.env -f infrastructure/compose.yaml stop`. Không dùng `down -v`, prune hoặc xóa volume. Không bật daemon/firewall/service toàn máy từ script. Sau thay đổi Compose dùng up -d --wait; migration không tự chạy.

MinIO: đã thử `minio/minio:RELEASE.2025-09-07T16-13-09Z` (denied/unauthorized), và hai tag quay.io/minio/minio (manifest không có). Không cài/chạy storage thay thế hoặc dùng MinIO container của workspace khác. Storage runtime **BLOCKED**, abstraction tests vẫn chạy offline. Mailpit không cần ở phase chưa có email adapter; mọi integration ngoài đều disabled.

## Configuration contract

| Config / env key .NET | Mặc định / validation |
|---|---|
| ASPNETCORE_ENVIRONMENT / DOTNET_ENVIRONMENT | Chỉ Development hoặc Test; Production/khác bị từ chối |
| ASPNETCORE_URLS (`urls`) | API Development 127.0.0.1:5180; giá trị đặt phải loopback, không wildcard |
| ConnectionStrings__Postgres | Không cấu hình ở tracked files; Local setup thêm host127.0.0.1/port55432/dbintech_foundation. Chỉ localhost/127.0.0.1/::1 và database prefix intech_; không expose connection string trong response/log |
| Redis__Enabled/Host/Port | false; khi bật chỉ loopback và port1..65535 |
| Storage__Enabled/Endpoint/AccessKey/SecretKey/Bucket | false; khi bật cần HTTP(S) loopback, credentials riêng, bucket intech-local mặc định. Không có default cloud credential discovery |
| External__Smtp/Erp/Ai/Mqtt/WebPush__Enabled | false; bất kỳ true làm startup fail |
| Frontend API base | Cố định same-origin /health và /openapi, Vite proxy tới 127.0.0.1:5180; không remote API URL hoặc credential browser |

Order API: base/environment JSON + .NET environment variables; riêng Development thêm appsettings.Local rồi nạp env variables lại để guard kiểm tra override. Test **không đọc appsettings.Local**. Readiness missing PG→503 NotConfigured; configured but unavailable→503 generic; healthy PostgreSQL và optional Redis→200 Connected. Liveness không phụ thuộc database. Storage runtime không nằm trong readiness ở phase đang disabled, phải bổ sung check khi enable chức năng storage.

App guard là boundary của client ứng dụng, không phải deny-all firewall cho Docker/OS. Local bridge cần host port publishing; không chứa SMTP/AI/ERP endpoints. Secrets không log; SafeLog allowlist cố ý bỏ cả framework message/exception text; logs HTTP chỉ code/correlation/status. OTel không exporter nên không đẩy telemetry ra ngoài.

## Database migration

```powershell
dotnet tool restore
dotnet ef migrations script --idempotent --project src/backend/Intech.BuildingBlocks --startup-project src/backend/Intech.Api --output artifacts/foundation.sql
```

dotnet-ef là **local tool** pin10.0.16. DesignTimeFactory dùng connection descriptor Local giả chỉ để sinh script, không mở kết nối. Baseline Phase01 rỗng; Phase02 bổ sung identity/organization/audit/storage. Startup thường không Migrate/EnsureCreated. Apply chỉ qua --core-migrate trên verified Compose intech_foundation:55432 hoặc explicit Test fixture setup; không apply database không xác minh. Xem CORE-LOCAL cho lệnh và lịch sử đã apply.

## Offline DataMigration CLI

```powershell
dotnet run --no-build --project src/backend/Intech.DataMigration -- --input tests/fixtures/business.synthetic.json --output artifacts/reconciliation-new.json --dry-run
```

Input JSON envelope `{synthetic:true,schemaVersion:1,docs:{...}}`, không nhận live Redis URL hay env. Baseline cố định 24 customers/45 deals/12 staff. Generator `tools/generate-fixture.cjs` chỉ tạo file mới và từ chối ghi đè; fixture hiện tại là dữ liệu giả mới theo contract legacy, không copy accounts/pw/env/dump. Nó không có toàn bộ dữ liệu history/files; full parity fixtures/mapping thuộc phase sau.

CLI validate version, document types/paths, baseline counts, staff key/role, stage/value, cid refs, unknown root/document keys, recursive credential fields. Báo lỗi bằng codes không giá trị nghiệp vụ; output machine-readable có counts/issues/source checksum/per-document checksum và UUID map ổn định. SHA-256 trên bytes nguồn/raw JSON, không tuyên bố JSON semantic canonicalization. Output CreateNew, không overwrite hoặc ghi source; output đã tồn tại→exit2. Dry-run là mode duy nhất: exit0 valid,1 invalid fixture,2 usage/input/output failure. Unknown field tùy chỉnh trong doc chưa có full schema validation, ownership/cross-company/quote/file reconciliation còn phase sau. Input/output chỉ Local, không credential/password/hash migration.

## Kiểm thử và security

```powershell
dotnet restore Intech.slnx --locked-mode
dotnet build Intech.slnx --no-restore
dotnet test Intech.slnx --no-build
node tools/smoke-worker.cjs
node tools/audit-backend.cjs
node tools/check-repository.cjs
npm.cmd ci --ignore-scripts --prefix src/frontend/enterprise-web
npm.cmd --prefix src/frontend/enterprise-web run typecheck
npm.cmd --prefix src/frontend/enterprise-web run lint
npm.cmd --prefix src/frontend/enterprise-web test
npm.cmd --prefix src/frontend/enterprise-web run build
npm.cmd --prefix src/frontend/enterprise-web audit --audit-level=high
```

Từ frontend directory: `npx.cmd playwright install chromium`, `npm.cmd run test:browser`. Browser suite tự mở API Test không có DB và Vite trên5180/5181, tự đóng; dừng dev server do mình chạy trước để tránh port conflict, không kill process khác. Unit tests dùng fake/fixture; Docker tests thực sự PostgreSQL+Redis, ports random bind loopback, resources riêng được Testcontainers dọn. Nếu daemon không có: đánh dấu Docker integration BLOCKED, có thể chạy `dotnet test --filter Category!=Docker` riêng; không đổi test thành pass giả.

Windows secret scan: `powershell -File tools/install-gitleaks.ps1` tải bản8.30.1 vào .local, verify SHA256, không global; `node tools/scan-secrets.cjs` copy **chỉ file Git-eligible kể cả untracked** vào thư mục tạm, scan --redact100 rồi dọn đúng temp. Không scan/dump secret Local để đưa vào log. Repo mới chưa commit nên chưa có history để scan; workflow sẽ scan full history khi có repo remote sau này. `node tools/dependency-report.cjs` tạo exact version docs và artifacts/license-inventory.json.

Không cần credentials Production để tái lập. Không chạy script legacy/deploy/reset/migration import. Build output/UI smoke không chứng minh auth/business/ERP đã hoàn thành.
