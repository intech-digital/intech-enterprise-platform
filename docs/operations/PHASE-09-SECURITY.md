# Source architecture và security assessment — Phase09

Phạm vi authorized: Local API/TestServer/PostgreSQL/disposable providers và browser synthetic. Không scan Production/Redis/Legacy live, không external services. Đây là bounded code review + regression assessment, không pentest chứng nhận toàn hệ thống.

## Architecture audit

8projects (API/Worker/BuildingBlocks/Sales/Notifications/DataMigration/2tests), project-reference graph không cycle; artifacts/phase09-source-audit-index.json lưu graph và180 query/SQL/output/exception locations để review. Scan location count không phải180defects. Một API/Worker; PostgreSQLschemas có owner contexts; Core references excluded from Sales/Notification migrations. Notifications qua INotificationSource, Sales adapter; DataMigration không API/Worker reference/startup. Reporting trong Sales hợp lý với usecase/giao dịch hiện hữu; không thêm layers/microservice.

Đã đọc startup/guards/auth/session/policy/endpoints, SalesRules/Service/Reports/Drafts, ReportingAccess/Engine/Coordinator, Notification source/coordinator/inbox/devices/protocol/SW, protected migration/import/backup. Scoped reads và repeat/currentauthorization trướcdispatch giữ nguyên. EF/dynamicSQL identifiers được whitelist/quote; values parameterized. Rawsource/secret không thêm log/header/body/exceptionmessage; SafeLog allowlist giữ. Bounded worker loops/5000alerts/500recipients/budgets/migrationbatches hiện có.

Verified fixes: QA-01 nullGrant validation (P2), QA-02 notification recipient N+1 (P2), QA-03 loading ARIA labels (P2), QA-04 documentation literal ? corruption (P2). Không phát hiện P0/P1 đã tái hiện trong phạm vi review; không suy “không tồn tại vulnerability”.

## Assessment matrix

| Concern | Evidence mới hoặc regression đã chạy | Kết luận / giới hạn |
|---|---|---|
| Invalid/concurrent login/bruteforce/lockout |CorePlatformTests + QualityAssurance rate21requests|PASS LOCAL:20unauthorized rồi429; PostgreSQLaccount lock serialized; thresholds không Production sizing|
| Session fixation/lifecycle/passwordreset |Cookie sid mới mỗi login, authoritative8hexpiry/version/revoke; Core tests|PASS tested; OIDC/Production identity not rollout|
| CSRF/cookie |Unsafe /api antiforgery, strictHttpOnly/non-sliding; Core tests|PASS LOCAL; ProductionSecureAlways config test, actual TLS/cert ops NOT RUN|
| Five roles/scope/IDOR/reassignment/privilegedreset |Coverage authorization matrix/API/browser04/05|PASS tested; BGD no implied grant; proposed business policies remain pending|
| Historical report/inbox after revoke |Reporting snapshot/send denial; NotificationPlatform current resource check|PASS; no auth bypass to recover access|
| SQL injection/massassignment/malformedJSON/pagination |QualityAssurance.Unknown_properties* + EF/source review|PASS synthetic payload; no arbitrarySQL transport|
| Stored/reflectedXSS/template |React text rendering, ReportEngine HTMLencode; unit templates and browser malicious draft persistence|PASS tested vectors; no arbitraryHTML template execution|
| File metadata/traversal/size/MIME/authorization |StorageTests/CoreStorage/SalesFile/realRustFS|PASS contracts; contentmagic ≠ malware scanner; actualuploads not enabled|
| Push SSRF/redirect/endpoint hijacking |PushEndpointPolicy allowlist, Protocol transport tests, devices tests|PASS Local/no externalegress; DNS/TLS/providerProduction gate remains|
| Spreadsheet formula injection |MigrationXLSX inline decimal/text, formula/external links/DTD rejection; exportJSON not executable sheet|PASS supported format; nativeExcel import/export parity PARTIAL|
| Secret/PII/log/privacy |SafeLogProvider, sourceGitleaks, APIpublish exclusion, protected envelope tests|PASS selected source/publish checks; no Git history HEAD/remoteCI|
| VAPID/SMTP/actualhashcustody |Encrypted notification keys/subscriptions; disabled realSMTP; actual hashes vault not credentials|PASS tested isolation; crosshostkeyescrow/Productionsecret delivery unresolved|
| Browser cache/accountswitch |User-scoped Querykeys/logoutclear; P05/P06browser; SW only4staticassets|PASS tests; no authenticatedpayloadcache/localStorage/IndexedDB backup|
| Dependency audit/license |Locked .NET/NPM exactpins, audit0|One oldxunit.abstractions URLlicense review; axe4.14.1 MPL2 dev-only, not runtimebundle; not legal certification|

## Resource/cancellation findings còn theo dõi

QA-05 (P2, open scale limitation): CoreAdminEndpoints /users materializes users/memberships before in-memory visibility filtering; /companies,/units also unpaginated. No unauthorized response observed, but volume not bounded by a paging contract. Recommend scoped SQL + paginated/versioned UI contract; current QA load240customers/1200opportunities không chứng nhận globalidentity-directory scale. Không tự đổi API response shape hoặc businesspolicy trong QA.

ReportAccess.Recipients/Notification ProcessEvent vẫn có per-recipient preference/device reads giới hạn500users/10devices. QA-02 loại candidate access N+1 nhưng không khẳng định mọi engine không N+1. Caps và performance evidence cần workloadthật trướcscaleout. Redis singleton initialization có thể tạo nhiều ConnectAsync khi simultaneous first-use; current tests recovery không chứng minh leak-free concurrentinit. Ghi P3review, không giả fix.

Worker cancellation/lease retry có durable state + boundedloops và smoke; API query cancellation chưa truyền RequestAborted đồng nhất ở mọi endpoint, nên pending requests có thể hoàn thành server-side sau disconnect. P3follow-up, không đổi nghiệp vụ hoặc claimeveryrequestcancelled. SQLtrigger immutable không chống DBsuperuser thay trigger. No Production acceptance.

Native notification freshChromium permission remains denied after browserautomationgrant; không override production permission/display API. ActualWebPush/OS/Android/iOS NOT RUN/NOT VERIFIED. Static simulation và nativeAPI khác nhau.

[Defects](PHASE-09-DEFECTS.md), [coverage/auth matrix](PHASE-09-COVERAGE.md), [risks](SALES-RISKS.md). Production requires TLS/cert/headers policy, leastprivilegeDBroles/keycustody, auditretention/monitoring, providerassurance/egress và owner-approvedroles/recipients/UAT; QA Local không thay các gate đó.
