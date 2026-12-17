# Phase 01 — Báo cáo thực thi và acceptance gate

Ngày 16/12/2026. Project thực tế: `C:\Intech_2026\intech-enterprise-platform`. Repository Git độc lập, branch `feature/project-foundation`, chưa commit/HEAD, chưa remote/push/merge/deploy. Tổ chức đích được ghi nhận cho lần xuất bản sau là `intech-digital`; không cần tạo remote để thực hiện Phase 01 Local.

Phase 00 được người dùng chấp nhận. Đã dùng bộ tài liệu baseline có sẵn và không thực hiện lại assessment. Fingerprint 63 file Git-eligible của legacy trước/sau: **byte-identical**, Git porcelain status cũng giống hệt. Không đọc/copy env, account passwords, CRM thật hoặc database riêng legacy. Các deliverable Phase 00 và dirty seed work vẫn giữ nguyên.

## Checklist implementation

| Task | Kết quả thực thi |
|---|---|
| P01-A | PASS — independent repo/solution, 4 projects runtime/tool + 2 test, React TS strict shell; boundaries 8 modules trong MODULES.md |
| P01-B | PASS PostgreSQL/Redis Compose thật, resources/cổng riêng; **BLOCKED MinIO runtime** do image availability; không dùng container của project khác |
| P01-C | PASS — DI, config guard, ProblemDetails/exception handler, correlation, safe structured logs, OpenAPI, health, Npgsql/EF foundation, Redis/S3 contracts, OTel foundation |
| P01-D | PASS — responsive Vietnamese MUI shell, Router/Query/API client, actual health, loading/error, theme, basic keyboard/accessibility, unit/browser smoke; chưa Sales screens |
| P01-E | PASS — Worker idle version0.1.0, start/cancel/graceful shutdown test; không job/integration delivery |
| P01-F | PASS foundation — explicit offline synthetic input, schema validation/checksums/stable map/dry-run/reconciliation; không live Redis extraction/import PostgreSQL |
| P01-G | PASS Local boundaries — disabled external integrations, loopback guard, private generated config, ignore/publish exclusions, security/dependency/license review; limitations phía dưới |
| P01-H | PASS local workflow-equivalent checks, pinned CI definitions tạo sẵn. **GitHub Actions NOT RUN** vì không remote/push |
| P01-I | PASS — README, AGENTS, architecture/module/dependency/local operations và báo cáo này |

## Cấu trúc và file tạo mới

```text
Intech.slnx / global.json / Directory.Build.props / Directory.Packages.props
.config/dotnet-tools.json / .github/workflows/ci.yml / .github/pull_request_template.md
src/backend/
  Intech.Api/              startup, health, ProblemDetails, config, design-time factory
  Intech.BuildingBlocks/   LocalSafety, safe logging, EF context/migration, cache/storage contracts
  Intech.Worker/           idle host, cancellation lifecycle
  Intech.DataMigration/    offline CLI + validator/reconciliation
  MODULES.md
src/frontend/enterprise-web/  React/TS/Vite/MUI, tests, package-lock.json
tests/backend/               unit + PostgreSQL/Redis/HTTP integration
tests/fixtures/              business.synthetic.json (không credentials)
infrastructure/compose.yaml  PostgreSQL/Redis version + digest
tools/                      setup/dev/fixture/security/audit/dependency/worker utilities
docs/architecture/          DECISIONS.md, DEPENDENCIES.md
docs/operations/            LOCAL-DEVELOPMENT.md, PHASE-01.md
```

Toàn bộ source mới nằm repo này; không sửa file legacy. Mỗi .NET project có packages.lock.json; frontend package-lock.json và exact dependency pins; no floating latest images. Artifacts/ và .local/ bị ignore, không đưa lên Git. File inventory cuối được xuất vào artifacts/source-files.json để review; source eligibility scanner tính cả untracked.

Dependency chính: SDK10.0.401, .NET/EF/OpenAPI10.0.16, Npgsql EF10.0.4, StackExchange.Redis3.5.0, AWSSDK.S3 4.1.100, OTel hosting1.22.0/ASP.NET instrumentation1.21.0; React19.3.1, TS5.9.3, Vite7.3.8, MUI7.3.11, Query5.108.7, Router7.18.7, Vitest4.1.12, Playwright1.66.0, ESLint10.17.0. Danh sách đầy đủ và lý do chọn phiên bản tại [DEPENDENCIES](../architecture/DEPENDENCIES.md), các quyết định tại [DECISIONS](../architecture/DECISIONS.md).

## Kết quả kiểm chứng cuối

| Kiểm tra thực thi | Trạng thái | Bằng chứng / phạm vi |
|---|---|---|
| `dotnet restore Intech.slnx --locked-mode` | PASS | 6 projects, lockfiles khớp |
| `dotnet build Intech.slnx --no-restore` | PASS | 0 warnings, 0 errors; nullable và warnings-as-errors giữ nguyên |
| `dotnet test Intech.slnx --no-build` | PASS | **16 unit + 3 integration**, 0 fail/skipped; có Docker thật |
| API exception/ProblemDetails | PASS | Generic500/code/correlation, không echo exception message; 404 application/problem+json |
| PostgreSQL/EF integration | PASS | Real postgres17.9-alpine disposable intech_test_UUID; CanConnect, SELECT1, Migrate hai lần, applied migration history |
| Redis integration | PASS | Real redis7.4.8-alpine, direct ping và API readiness Connected |
| S3 abstraction | PASS | AWSSDK adapter qua fake client trong memory, giữ stream bytes/ownership, invalid key/cancellation/delete; **không** dùng làm bằng chứng S3 runtime |
| EF script generation | PASS | Local dotnet-ef10.0.16; artifacts/foundation.sql idempotent. Không apply database không xác minh |
| `npm ci --ignore-scripts` | PASS | Reinstall từ lockfile, 0 vulnerabilities |
| TypeScript / ESLint | PASS | TS strict; lint có rules-of-hooks; không tắt rule để vượt lỗi |
| Vitest | PASS | **2 tests**, health thật từ mocked HTTP contract và safe failure rendering |
| Frontend production build | PASS | Vite build; warning bundle551.01kB, gzip173.59kB, chưa code-split module screens |
| Playwright Chromium | PASS | **2 smoke tests** desktop + Pixel7 viewport, API Test thật/Vite, mobile nav và no horizontal overflow |
| Worker lifecycle | PASS | node tools/smoke-worker.cjs: start→host cancellation→graceful stop/exit0 |
| DataMigration CLI | PASS | 24 customers/45 opportunities/12 users, Issues0; hai output byte-identical, checksum nguồn giữ nguyên; không overwrite input |
| npm audit | PASS | 0 vulnerabilities, gồm dev dependencies |
| NuGet audit | PASS | include-transitive JSON report, script kiểm tra 0 vulnerability |
| Repository safety | PASS | tracked+untracked eligible paths/patterns/ignore guards |
| Gitleaks8.30.1 source scan | PASS | Binary Local verifiedSHA256, eligible source kể cả untracked, --redact100; không secret findings trong publishable set |
| Publish config exclusion | PASS | dotnet publish vào artifacts/api-publish, không appsettings.Local.json; không deploy |
| Docker Compose runtime | PASS | Hai container mới running/healthy; PostgreSQL127.0.0.1:55432, Redis127.0.0.1:56379 |
| Live API/Web manual HTTP + visual | PASS | URLs dưới; screenshots desktop/mobile trong artifacts, đã xem layout thực tế |
| Legacy preservation | PASS | 63 source/docs file hashes + working-tree status unchanged |
| New GitHub Actions | NOT RUN | Definitions có sẵn, chưa remote/commit/push; Local kết quả không phải CI remote |
| MinIO/S3 runtime | BLOCKED | Official image/tag không tải được; không silently substitute provider |
| Production services | NOT RUN | Không Redis/SMTP/AI/ERP/MQTT/Web Push/Vercel/deploy Production |

Lỗi gặp khi xây dựng đã được sửa và chạy lại: nullable validation, deferred Test-host configuration khiến readiness NotConfigured, ambiguous AWS exception interface, PowerShell UTF16 audit report parsing, và Compose internal network không publish host ports. Không giảm validation hoặc bỏ failing tests. Lượt scan rộng ban đầu gồm private Local/build copies có finding; scan metadata xác định API appsettings.Local.json và bản sao bin. Đã chặn CopyToOutput/Publish, bỏ bản sao build cũ; private source config vẫn giữ nguyên/ignore. Scan bộ file Git-eligible sau sửa PASS; không có secret Git history vì repo chưa commit.

## Dịch vụ đang chạy đã xác minh

- Web: http://127.0.0.1:5181/ — HTTP200, responsive shell.
- Liveness: http://127.0.0.1:5180/health/live — HTTP200 Healthy/version0.1.0.
- Readiness: http://127.0.0.1:5180/health/ready — HTTP200 Healthy, PostgreSQL=Connected, Redis=Connected.
- OpenAPI: http://127.0.0.1:5180/openapi/v1.json — HTTP200.

Dev process do tools/dev.cjs tạo được giữ để review. Worker smoke đã dừng. Container có sẵn `bhome-dev-minio-1` trên9000/9001 được giữ nguyên, không dùng để test storage. Local Compose database có 0 public tables ở kiểm tra, chứng minh startup không auto migrate; migration foundation chỉ áp trong Testcontainers. Network bridge riêng không thay firewall và không phải deny-all egress; app config chỉ chấp nhận loopback, external integrations luôn tắt.

## Acceptance criteria 1..20

| Tiêu chí | Trạng thái |
|---|---|
| 1 Independent project / 2 Preserve legacy | PASS |
| 3 .NET restore/build / 4 React install/typecheck/build | PASS |
| 5 API startup / 6 OpenAPI+health | PASS |
| 7 Actual PostgreSQL / 8 EF migration foundation / 9 Redis enabled | PASS |
| 10 Object storage abstraction tests | PASS; runtime S3 BLOCKED riêng |
| 11 Worker lifecycle / 12 Synthetic CLI checksum manifest | PASS |
| 13 Unit / 14 Integration / 15 Browser | PASS |
| 16 No Production integration / 17 No credential exposure | PASS trong phạm vi đã kiểm tra; private generated Local config không xuất/log/publish |
| 18 Reproducible Local docs / 19 Exact versions+locks / 20 Completion report | PASS |

## Known limitations và Phase 02 readiness

Foundation sẵn sàng **để review chuyển Phase 02**, chưa tự triển khai. Blocker kỹ thuật còn lại là S3-compatible runtime/MinIO image availability; không chặn review Identity/Organization độc lập, nhưng storage feature chỉ được nghiệm thu sau integration test với provider Local được duyệt. Production storage/license chưa chọn; NuGet legacy xunit.abstractions có LicenseURL-only, cần version-specific license confirmation trước phân phối. Chưa có image vulnerability scan/SBOM approval hoặc Production security assessment.

Chưa có business tables, authentication/RBAC thực thi, Sales screens, durable drafts/job/outbox, notifications/PWA/Web Push, report scheduler/ERP/AI provider calls. Offline migration chỉ baseline synthetic, không full extraction/import/password/file/reverse migration. Business policies và candidate legacy scrypt giữ pending theo Phase00, không tự reset password hoặc tái tạo lỗ hổng phân quyền legacy. Browser coverage là Chromium desktop/mobile viewport, chưa browser/device matrix hoặc accessibility audit đầy đủ.

**Dừng tại Phase 01 acceptance gate.** Không có thay đổi remote/Production và chưa bắt đầu Phase 02. Hướng dẫn tái lập/dừng services và boundaries tại [LOCAL-DEVELOPMENT](LOCAL-DEVELOPMENT.md).
