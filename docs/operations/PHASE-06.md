# Phase06 — Notification Platform, gate Local

Ngày 16/12/2026. Phase 06 bổ sung module Notifications, inbox bền vững, PWA và luồng AlertEngine → Worker → inbox → push trên nền tảng hiện hữu. **Nghiệm thu Local có điều kiện**, với dữ liệu giả và transport cô lập. Chưa chứng minh khả năng gửi thông báo đến nhân viên hoặc vận hành Production. Dừng tại gate Phase 06.

## Acceptance độc lập

| Requirement | Trạng thái | Bằng chứng / giới hạn |
|---|---|---|
| REQ-04 Mobile notification Web App | PASS Local có điều kiện | Authenticated persisted inbox/read/unread/detail/preferences/device registration, manifest/SW/staticcache/offline và desktop/mobile. Handler push/click dùng controlled simulation trong SW thật; **native display chưa verify do Chromium permissiondenied**; physicalinstall/backgroundpush NOT RUN |
| REQ-05 Delayed opportunity notifications | PASS Local fake + isolated protocol | Reuse AlertEngine, automatic Worker scan, persistent issue episode/event/inbox, UUID/current scope, dedup/resolve/recur/readindependence, push outbox/lease/retry/revocation/partialfailure; **externalWebPush NOT RUN** |

## Trạng thái các gói

| Gói | Kết quả Local |
|---|---|
| P06-0 Preflight/preservation | PASS:263eligible source files copied trước sửa; baseline74+73backend/25frontend reverified; Demo24/45/12, old6+6; legacy63hash/status giữ nguyên |
| P06-A Architecture/model | PASS:Intech.Notifications/context/schema riêng, source/resource/event contracts; Core/Sales không duplicate |
| P06-B Alert workflow | PASS:current detector/issueepisode, explicitsilentbaseline, boundedreviewinitialize, persistentcursor/event, concurrentdedup/recovery; no reminders |
| P06-C Recipients/auth | PASS verified Local policy: saleowner, managerscope, directorexplicitgrant, admin/viewernone; recheck history/dispatch/currentresource |
| P06-D Inbox | PASS:ownerlist/page/filter/VNdates/count/detail/read/readall, no purge/read≠resolve |
| P06-E Push/subscriptions | PASS contract/API/fake/protocolsink: validP256/auth, encryptedendpointkeys, session/browserbinding/renew/revoke/expiry, publicVAPIDonly; **remote registration/egress not enabled** |
| P06-F Worker/reliability | PASS:existingWorker, separateflags/checkpoints, PGatomicclaim/lease/eventtransaction/outbox/attempt/backoff+RetryAfter/ambiguity/manualretry; failed event visibility |
| P06-G MobilePWA | PASS browser implementation/manifest/worker/staticcache/denied/unsupported/offline; controlledhandler simulation PASS; **nativeOSdisplay/physicalinstall NOT VERIFIED** |
| P06-H Reports | REVIEWED:reuse StructuredReport/snapshot currentauthorization. Không tự bật report-ready/broadcastpush khi chưa có policy; mandatorydelayedscope đã triển khai |
| P06-I Migrations | PASS:dedicated Notification migration; fresh PostgreSQL + additiveFoundation/Demo6Core+6Sales+1Notifications,2applyidempotent,29oldtables/credentials/config preserved; pendingmodels0 |
| P06-J Tests/docs/gate | PASS các nhóm đã thực thi; full final results ở mục dưới; UAT/remoteCI/Production NOT RUN, S3 BLOCKED riêng |

## Modules, API và runtime

Intech.Notifications sở hữu policy/cursor/event/inbox/preference/subscription/pushdelivery/attempt. SalesNotificationSource đọc AlertEngine/quyền Sales. DeliveryReliability backoff chia sẻ email/push; không microservice/bus/scheduler mới. Một API và một Worker. API thêm18Notification paths;56Salespaths giữ nguyên. Routes `/notifications`, `/notifications/:id`, `/notifications/settings`; shell link/unreadbadge. Cookie/CSRF/forcedpassword/IfMatch/currentCoreAuthorization giữ nguyên.

- Web Demo: http://127.0.0.1:5183/notifications/; settings http://127.0.0.1:5183/notifications/settings; login http://127.0.0.1:5183/login.
- API readiness http://127.0.0.1:5182/health/ready; OpenAPI http://127.0.0.1:5182/openapi/v1.json.
- Demo dùng SyntheticFake, không actualpush. PolicyISV đã initialize explicit với8currentissues→16inbox/4authorizedrecipients, pushbaselinefalse/0pushdeliveries; repeatrun/scan không trùng. Director không tự nhận vì thiếu grant; ảnh có dữ liệu đại diện được test bằng manager/sale trong disposableDB.
- Không đổi/reset credentials hoặc memberships Demo; director login dùng mật khẩu đã đổi từPhase04. Các account khác vẫn forcedchange như cũ. Private manifest không in/copy vào report.
- Demo business vẫn24customers/45opportunities/12users+credentials/9stages/45intakes/64quotes/30cares/315history/216targets/won5695000000.00;45opportunities vẫnnullclassification.
- Foundation55432 và Demo55433 nâng6+6→6+6+1. Migration `20261216081006_NotificationPlatform` tạo8bảng Notifications; Core/Sales22oldmigrationfiles và4fixtures byteidentical. Không startupMigrate/reset/drop hoặc thay semantic migration đã apply.

## Kiểm chứng

**Kết quả cuối: 234 PASS, 0 FAIL, 0 SKIP**, tăng 42 test so với baseline 192. Tổng chỉ tính một lần mỗi test trong suite cuối, không cộng các lần chạy focused hoặc chạy lại.

| Suite | PASS | FAIL | SKIP |
|---|---:|---:|---:|
| Backend unit | 90 | 0 | 0 |
| PostgreSQL integration | 92 | 0 | 0 |
| Frontend Vitest | 29 | 0 | 0 |
| Browser health desktop/mobile | 2 | 0 | 0 |
| Browser Core desktop/mobile | 2 | 0 | 0 |
| Browser Sales/automation/notifications | 19 | 0 | 0 |
| **Tổng** | **234** | **0** | **0** |

PASS: locked restore, build không warning/error, npm ci/typecheck/lint/test/build, npm audit và NuGet audit không tìm thấy vulnerability, source guard, Gitleaks, kiểm tra model của cả ba context, SQL idempotent, Worker smoke, hai CLI dry-run và publish guard. Chunk frontend lớn nhất 289,67 kB, không có cảnh báo kích thước. [Test report](PHASE-06-TESTS.md) ghi lệnh, phạm vi, lỗi ở các lần chạy trước và giới hạn bằng chứng; kết quả máy đọc được ở `artifacts/phase06-test-summary.json`.

Native Notifications permission bị denied trong Chromiumheadless dù runnergrant. Controlled test thay permission/display API **chỉ trong worker test runtime**, gọi handler thật, API thật, kiểm genericpayload/internalnavigation/safecache; không thay productioncode để bypassquyền và không coi fake là OSdelivery. Externalprovider/physicalAndroid/iOS/PWAinstall/backgrounddisplay vẫn NOT RUN. Browserviewport không chứng minh thiết bị thật. CIdefinitions cập nhật nhưng **GitHub Actions NOT RUN**.

## Deliverables

| Yêu cầu | Tài liệu / bằng chứng |
|---|---|
|1Architecture,2Domain/DB,3Alertworkflow,4Recipientmatrix|[NOTIFICATION-PLATFORM](../architecture/NOTIFICATION-PLATFORM.md)|
|5WebPush/subscription,6Worker/outbox|[NOTIFICATION-PUSH](../architecture/NOTIFICATION-PUSH.md), module reliability trong architecture|
|7PWA/security|[NOTIFICATION-PWA](../architecture/NOTIFICATION-PWA.md)|
|8API/UIinventory|[NOTIFICATION-API](NOTIFICATION-API.md)|
|9Demo/physicaldeviceinstructions|[NOTIFICATION-DEMO](NOTIFICATION-DEMO.md)|
|10Automatedtests,11Actualscreenshots|[PHASE-06-TESTS](PHASE-06-TESTS.md), artifacts/phase06-screenshots|
|12Risks/pendingdecisions|[SALES-RISKS](SALES-RISKS.md), [DECISIONS](../architecture/DECISIONS.md)|
|13Phase06report|Tài liệu này và [checklist](PHASE-06-CHECKLIST.md)|

## Policy pending, gaps và readiness

Business cần duyệt recipient/escalation/directorgrant/viewer/adminpolicy, interval/category/BUoverride, historicalbaseline/reminder, preferences, retention/devicehandoff/privacy, provider/egress/VAPIDcustody/rotation, recovery/SLA/operationalmonitoring. Không tự nhắc lặp unchangedissue hoặc broadcast “mọi người”. Read không giải quyết businesscondition; historicalinbox giữ nhưng luôn currentauthorization.

S3 actualruntime vẫn BLOCKED riêng. FullCRMrestore/import, Excelparity, filemigration, AIgovernance, ProductionSMTP/WebPush, ERP API, UAT, remoteGitHubCI, productioninfrastructure/securityreview/performance/fullWCAG chưa đóng. Không dùng storagecontainer dự án khác, TLS/authbypass hoặc realdata.

Phase07 readiness chỉ gồm reusable event/resource/delivery/report contracts đã có; ERP discovery/sandbox/provider/mapping chưa được xác minh hoặc phê duyệt. Không triển khai Phase07. Legacy không đổi; không Vercel/ProductionRedis/SMTP/ERP/AI/MQTT/externalpush, không remotecreation/commit/push/merge/deploy.
