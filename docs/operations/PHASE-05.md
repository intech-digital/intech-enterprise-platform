# Phase05 — Business Enhancement & Automation

Ngày16/12/2026. Đã triển khai trong Enterprise Platform hiện hữu, Local/synthetic, giữ phase01–04. **REQ-01/02/03 PASS trong phạm vi kiểm chứng Local; chờ business-owner review và quyết định policy. Không phải toàn bộ modernization/legacy parity PASS.** Dừng gate Phase05, không triển khai Phase06.

## Acceptance độc lập

| Requirement | Kết quả | Bằng chứng / giới hạn |
|---|---|---|
| REQ-01 Draft/autosave | **PASS Local automated** | PostgreSQL partial/owner/version, debounce/saveexit/recovery browser+APIrestart, two-tab/offline warning/retry, transactional concurrent idempotentpromotion, officialmetrics exclude; owner-only/noauto-purge là policy tạm |
| REQ-02 Classification | **PASS Local automated** | Nullable urgent/potential/not_urgent, tạo/sửa/nháp, list/detail/pipeline/filter/history/audit/IfMatch, invalid/unauthorized rejected; record cũ null, không thay theo/bo |
| REQ-03 Automatic reports | **PASS Local fake + dedicated SMTP sink** | Structuredgolden/calculationversion, typedconfig/multiplehours/day/VN, scopedUUID/CC/blocks, previewreadonly, PGslots/lease/outbox/attempts, actualWorker/history/retry/ambiguity/revocation; **Production email NOT RUN** |

## Các gói thực hiện

| Gói | Trạng thái |
|---|---|
| P05-0 Preflight/preservation | PASS: baseline reverified,219target files copied trước sửa,63legacy hashes/status, target DBs tách biệt |
| P05-A Draft | PASS Local: FE–BE–PG, owner-only, no browser durable CRM cache |
| P05-B Classification | PASS Local: nullable single selection, edit/filter/history |
| P05-C Report Engine | PASS phạm vi công thức verified: shared SalesReports/AlertEngine, immutable versioned recipient snapshots, exactmoney/customUUIDblocks |
| P05-D Reporting config | PASS Local: typed schedule/content/role/selected/CC/templates/team/blocks/preview/manual/history/retry |
| P05-E Durable Worker | PASS Local: PGslot/claim/lease/token/recovery, bounded cycles, currenthour-only/nohistoricalreplay |
| P05-F Alert Engine | PASS foundation: shared detector/threshold/issueidentity/resolve/recur; không inbox/PWA/WebPush |
| P05-G Outbox/email | PASS Local fake/sink: durableattempts/backoff/terminal/manualretry, ambiguity held; ProductionSMTP NOT RUN |
| P05-H Frontend | PASS testeddesktop/mobile routes theo DESIGN hiện có; Core accessible selector sửa và hồi quy lại |
| P05-I Migration/tests/docs/gate | PASS Local checks/docs; S3 BLOCKED riêng, manualUAT/remoteCI/Production NOT RUN |

Không bổ sung package version hoặc microservice. Intech.Sales sở hữu OpportunityDrafts và Automation services; Worker tham chiếu module hiện có. API Sales56paths (Phase04:38); routes mới `/sales/drafts`, mở rộng `/sales/opportunities/new`, `/sales/reports`, `/sales/alerts`. Cookie/CSRF/RBAC/IfMatch/audit/cache isolation Core giữ nguyên.

## Runtime review và database

- Web: http://127.0.0.1:5183/sales; báo cáo http://127.0.0.1:5183/sales/reports; login http://127.0.0.1:5183/login.
- API readiness http://127.0.0.1:5182/health/ready và OpenAPI http://127.0.0.1:5182/openapi/v1.json.
- Demo API/Web/Worker synthetic đang chạy; transport SyntheticFake, cấu hình review automatic=false. Manual run Completed/1deliverySent/1attemptfake được persist, không email thật.
- Tài khoản và password xem trực tiếp trong private `.local/demo/manifest.json`/marker đã đổi mật khẩu từ Phase04; không in hoặc commit. Không reset12accounts.
- Foundation55432:6Core+2Sales→6+6; Demo55433:6+4→6+6. Khác biệt cũ do hai Sales assistance migrations Phase04 chỉ được áp dụng Demo/Test. Explicit additive upgrade2lần giữ rowfingerprint bảng cũ/config/credentials, không startupmigration/reset.
- Fresh Testcontainers6+6; EF pendingmodel0/idempotentSQL PASS. Business Demo giữ24customers/45opportunities/12users+credentials/9stages/45intakes/64quotes/30cares/315history/216targets/won5695000000.00.

Kiểm thử: **74backendunit+73PostgreSQLintegration+25frontend+20browser=192PASS**,0FAIL/0SKIP trong kết quả cuối; restore/build/lint/audits/Gitleaks/migration/Worker/CLI/publishconfig guards PASS. Remote GitHub Actions **NOT RUN**. Chi tiết các lần FAIL đã xử lý, lệnh, scope và ảnh tại [PHASE-05-TESTS](PHASE-05-TESTS.md).

## Deliverables

| Số yêu cầu | Tài liệu |
|---|---|
|1Draft architecture +2classification|[SALES-DRAFTS](../architecture/SALES-DRAFTS.md)|
|3Report engine +4config/authmatrix|[SALES-REPORTING](../architecture/SALES-REPORTING.md)|
|5Scheduler +7outbox/retry/email|[SALES-AUTOMATION](../architecture/SALES-AUTOMATION.md)|
|6Alert rules|[SALES-ALERTS](../architecture/SALES-ALERTS.md)|
|8Schema/migrations|[SALES-DATABASE](../architecture/SALES-DATABASE.md), [SALES-MIGRATION](SALES-MIGRATION.md)|
|9API/UIinventory|[PHASE-05-API](PHASE-05-API.md)|
|10Tests/parity/screenshots|[PHASE-05-TESTS](PHASE-05-TESTS.md)|
|11Risk/pendingdecisions|[SALES-RISKS](SALES-RISKS.md), [DECISIONS](../architecture/DECISIONS.md)|
|12Phase05report|Tài liệu này và [checklist](PHASE-05-CHECKLIST.md)|

## Gaps, quyết định và readiness

Actual S3 vẫn **BLOCKED** sau bounded upstream/license/advisory review; không dùng container của workspace khác hoặc bypass. Full CRM import/restore, Excel parity, filemigration, realAI/care-summarygovernance, Productioninfrastructure/securityreview vẫn chưa đóng. SMTP thật/ERP/MQTT/AI/WebPush không được gọi.

Owner cần quyết định retention/adminvisibility/cross-device draft, nullable singleclassification, CCscopedcopy, template/formulabusinessacceptance, missedslot/catchup, thresholddefaults, privacy/historicalsnapshotaccess và recovery/SLA. Existing Phase00 scope/BUsharing/BGD/duplicate/completedcare/archive/reassign/reopen/correction quyết định vẫn giữ. Automatic tests không thay businessacceptance.

Phase06 có thể reuse StructuredReport, AlertFinding stableissue và durableoutbox contract sau khi owner review; chưa có NotificationPWA/inbox/readstate/subscriptions/push hoặc ERP thật. Không tự bắt đầu phase tiếp theo.

Legacy63file và Gitstatus không đổi,219originaltarget files được bảo toàn trong backup, oldmigrations/4fixtures byteidentical, không mất originalfile. Không remotecreation/commit/push/merge/deploy, không ProductionRedis/Vercel, không dữ liệu khách/nhân viên thật. Bằng chứng preservation nằm artifacts/phase05-preservation.json.
