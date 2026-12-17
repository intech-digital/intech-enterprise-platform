# Ma trận chức năng, phân quyền và parity — Phase09

Evidence mới: TRX phase09-baseline và phase09-gate, Vitest/Playwright của lượt QA. Tên test bên dưới là selector tái chạy, không bằng chứng thay thế kết quả runtime. Source Legacy chỉ đọc: public/index.html, public/mailtpl.js, docs/business/FEATURE-INVENTORY.md, docs/operations/IMPLEMENTATION-BACKLOG.md. Không chạy Legacy trên Production.

## Chức năng Core và Sales

| Nhóm kiểm tra | Implementation chính | Automated evidence thực thi | Acceptance |
|---|---|---|---|
| Login sai, CSRF/cookie, rate limit, concurrent failures/lockout |CoreAuthEndpoints.MapCoreAuth; CoreSecurity|CorePlatformTests.Login_CSRF_cookie_logout_expiration_and_revocation, Parallel_failed_attempts_are_serialized_in_PostgreSQL; QualityAssuranceTests.Login_rate_limiter*|PASS LOCAL; limiter in-process, không distributed|
| Forced change, reset, inactive, session/version expiry/revocation |CoreAuthEndpoints, CoreAdminEndpoints, CoreCookieEvents|CorePlatformTests.Forced_change_inactive_lockout_and_legacy_rehash, Permission_change_and_deactivation*; Core browser desktop/mobile|PASS LOCAL; không actual employee|
| Org company/BU, role/grants, no missing-scope widening |CoreAdminEndpoints/CorePolicy|CorePlatformTests.Five_roles*, company/BU tests; CoreSecurityTests; SalesPlatformTests scope tests|PASS LOCAL; BGD business policy chưa ký|
| Null membership, unknown DTO, invalid JSON/body |ValidateUser; JSON UnmappedMemberHandling; Sales ValidateInput|QualityAssuranceTests.Null_membership*, Unknown_properties*|PASS LOCAL sau fix; không partial user|
| Typed settings, audit immutable, storage metadata |CoreStorageEndpoints/FoundationDbContext|CoreStorageTests; QualityAssuranceTests.SQL_audit_trigger*; QualityStorageTests|PASS LOCAL contracts, synthetic provider riêng|
| Customer CRUD/archive/restore/reassign/duplicates/history |SalesService + SalesEndpoints/shared RecordActions|SalesPlatformTests, SalesWorkspaceTests; Sales browser02/04/05/07|PASS tested API/flows; không full browser từng action riêng|
| Search/filter/sort/pagination/dedup race |SalesEndpoints.Customers/Opportunities + unique indexes|SalesPlatformTests concurrency; SalesWorkspaceTests; QualityAssuranceTests.Unknown_properties*; perf queries|PASS LOCAL; SQL parametrized|
| All9stages,18edges, invalid jump/reopen/results |SalesRules.Transitions; SalesService.Transition|SalesRulesTests, SalesPlatformTests full lifecycle/no-follow/terminal correction; browser02/03|PASS LOCAL; stricter command prerequisites là policy chưa business approve|
| Intake/evaluate/survey |SalesService + immutable Intake trigger|SalesPlatformTests; Sales browser02|PASS LOCAL; theo/bo không classification|
| Quotes multiple/edit/archive/summary/external links |SalesRules.Recalculate, SalesService.Quote|SalesRulesTests precedence; SalesFileTests; browser02 rounds helpers|PASS; không arbitrary reorder|
| Care pending/completed/next clearing |SalesService.Care|SalesPlatformTests; browser02|PASS LOCAL; completed immutable là intentional policy|
| Negotiation/won/lost/no-follow/correction |SalesService.Negotiate/Result; SalesRules|SalesPlatformTests/RulesTests; browser02/03|PASS LOCAL; không kế toán/hợp đồng pháp lý|
| Targets/KPI/month/year/YTD/winrate/newness/grouping |SalesReports/ReportEngine|ReportParityTests/SalesDemoTests; frozen native Legacy actual subset8742checks; browser01/06|PASS promoted subset + synthetic; fullsource PARTIAL|
| Config/export/import scope |SalesTransferEndpoints/SalesSnapshotEndpoint|SalesWorkspaceTests, SalesImportTests, Sales browser07|PARTIAL: scoped JSON/typed customer import; không nativeExcel/fullCRMrestore|

## REQ-01 đến REQ-06 và automation

| Requirement | Contract/expected result | Evidence và giới hạn |
|---|---|---|
| REQ-01 draft/autosave |Partial durable save; refresh/restart/offline/error/conflict/discard/promotion idempotent/owner-only; draft không KPI|SalesDraftTests và DraftSession.test.tsx; browserP05-01/02/04/05, mobileP05; QA stored-XSS/keyboard draft; PASS LOCAL, offline unsaved chỉ RAM, không full offline durability|
| REQ-02 classification |urgent/potential/not_urgent/null; create/edit/filter/history/pipeline/draft; độc lập theo/bo/thresholds|SalesDraftTests.Classification*, AutomationRulesTests; P05browser01/mobile; PASS LOCAL, historical null giữ nguyên|
| REQ-03 report/alerts |Multiple hours/VNday/month boundary; scoped recipient/CC/customblocks; preview không dispatch; disabled schedule/no historical replay; unique slot/claims/leases/retry/ambiguousACK/revokedpermission|ReportingTests, AutomationRecoveryTests, LocalSmtpSinkTests, ReportParityTests, P05browser03; PASS isolated transport. ActualSMTP/secret custody/business schedule policy NOT RUN|
| REQ-04 PWA/inbox |Manifest/SW/offline static/read/unread/readall/preferences/device renewal/revoke/currentauthorization|NotificationRulesTests/NotificationPlatformTests/NotificationProtocolTests; P06desktop/mobile; quality-native freshprofile; PASS contracts. Browser-native OS display chưaverify, physicalinstall NOT RUN|
| REQ-05 delayed alerts/notification |Dedup/resolve/recur, read≠resolve, owner/scoped recipients, expiredendpoint/retry/RetryAfter/partialdevicefailure; safe navigation/payload/cache|NotificationPlatformTests/ProtocolTests và P06Worker/browser; new set-based recipients + controlledcheckpoint tests; PASS LOCAL; externalpush NOT RUN|
| REQ-06 ERP |Owner/API/schema/auth/idempotency/sandbox/reconciliation cần hợp đồng|DEFERRED Phase07, không giả endpoint/mock acceptance hoặc gọi ERP|

## Legacy F01–F20

| ID / Legacy source-function | Target / expected result | Evidence | Policy/gap và status |
|---|---|---|---|
| F01 AUTH/login/password; api/auth.js |Core cookie/session/password authority|CorePlatformTests/Core browser|PASS LOCAL safeguards; không legacy HMAC/session migration|
| F02 vStaff |CoreAdmin users/reset/role/scope|Core tests/nullmembership QA/Corebrowser|PASS tested; global list scale cap còn review|
| F03 vCfg units + buId(index277) |Company/BU composite exact/UUID/scope|LegacyMappingEvidenceTests + actual packet|PASS mapping; BGD globalrole không tự cấp|
| F04 vCust/openCust/saveCust/custDiff(index955) |Customer CRUD/duplicate/archive/history|SalesPlatform/Workspace/browser02/05|PASS LOCAL; company-scoped uniqueness/serverhistory deliberate|
| F05 vDeals/openDeal/rDeal/saveDeal(index868) |Opportunity lifecycle/ownership/concurrency|SalesPlatform/browser02/04/05|PASS LOCAL; server validates, không arbitrary client merge|
| F06 data-ev/survey/intake |Immutable intake/theo-bo/survey|Rules/Platform/browser02|PASS; requiredsurvey stricter policy|
| F07 normQ/qRound/qList/upQuote |Arrayordinal/latestpositive quote summary|Rules/Platform/browserrounds|PASS rounds; softdelete/no reorder deliberate|
| F08 cRound/cdone(index1107)/custHistory/vHist |Care/history/next action|SalesPlatform/browser02/03|PASS; completed immutable, no client-owned logs|
| F09 negoForm/negoSum/saveDeal |Price/payment/warranty/other precedence|Rules/Platform/browser02|PASS; quote overrides in bao_gia, offered-price otherwise|
| F10 saveDeal terminal/evaluation |Won/lost/no-follow/reopen/correct|Rules/Platform/browser02/03|PASS; privilegedreason/newwonfields intentional stricter|
| F11 vRev(index348)/vTarget/vSale/MailTpl.salesStats |Wonfallbackvalue/date,month/YTD/year/targets/winrate|Golden3periods + native8742subset|PASS checked metrics; no bookkeeping revenue promise|
| F12 vDash(index650)/vTrend/contactChart371/blockTable675/svcTable693/srcTable701 |Current snapshot vs period results; customer-source join/newness/grouping|SalesDemo/ReportParity/native subset/browser01|PASS checked formulas; no pixel/chart exactness|
| F13 vReport434/rpRows/rpHTML/MailTpl.blockStats |Structured reports/customblocks/recipient scope|ReportingTests/ReportParity/P05browser|PASS LOCAL; duplicateblockmember rejected, UUID not displayname|
| F14 vAlert754/alerts/MailTpl.issues |over/due/stale + explicit new advisories|Golden/AlertRules/Notification tests/native subset|PASS; missing_plan/not_evaluated/unassigned intentional target categories|
| F15 mailForm/mailcfg/notify |Outbox/syntheticSMTPsink/retry/ACK classification|Reporting/Recovery/LocalSmtpSink|PARTIAL; realSMTP/auth/TLS/custody NOT RUN|
| F16 upQuote/furl/qFiles/fileAPI |Private scoped object metadata + realSDK bytes|Core/SalesFile tests; isolated RustFS QA|PASS isolated Core path; Demo/actual5files migration still BLOCKED|
| F17 vData/backup/restore/crm |Reviewed import/backup/quarantine/reconcile|Migration tests/actual49tablerestore/validation|PARTIAL; no destructivefullCRM/nativeExcel parity|
| F18 vCfg/app/units/staff/targets/mail |Typed settings/org/targets/threshold/reportconfig|Core/Reporting/actual cfg custody|PARTIAL; arbitrarycatalog/secret/mailrun/careDone semantics not all promoted|
| F19 aiAsk/aiSummary/LAI/vCare |Consent/quota/disabledprovider/reviewedsummary|SalesWorkspace/SalesAssistant tests/browser08|PARTIAL; realAI/legacyofflineassistant/fullretention NOT RUN|
| F20 pull/checkRev/tick |PostgreSQLdurability/IfMatch/querycache/drafts/restart|Draft/Platform/APIrestart/browserP05|PASS replacement workflows; no Redis wireprotocol/offline sync guarantee|

Không tái tạo lỗ hổng Legacy để parity. Policy Local được kiểm bằng synthetic data không đồng nghĩa chủ nghiệp vụ đã approve Production.

## Authorization regression matrix

| Actor | Core admin | Sales read/write | Reports | Notifications | Draft/file |
|---|---|---|---|---|---|
| director |Quản trị user khác; self admin mutation denied|All active org; owner validated|Manage; report recipient policy riêng|Chỉ explicit grants, không global implied inbox|Draft self-only; file resource scope|
| admin |Non-director hoàn toàn trong grants; không tăng scope/director|Granted scopes; privileged mutations|Manage scoped; recipient contract allowlist hiện hữu|Không audience/inbox khi role không permitted|Draft self; generic vsSalesfile namespace tách|
| manager |Không Core user/org writes|Granted scopes/reassign/reopen|Scoped manage/preview/targets|Scoped audience/creator|Draft self; resource authorized|
| sale |Không admin|Scoped read; write ownerUUID only|Read scoped outputs; no config/manage/targets writes|Owner opportunity only|Draft self; owned parent file write|
| viewer |Read granted org; không admin|Scoped read; no writes|Không config/recipient activation|Không audience|No drafts/write; file read scoped|
| Inactive/revoked/missing scope |Session rejected|No business query visibility|History/snapshot/send rechecked|Inbox/resource/subscription currentauth|No widening by name/BGD/missingcompany|

Evidence: CorePlatformTests.Five_roles*, SalesPlatform/Workspace/File/DraftTests; ReportingTests.Permission_revoked_before_send*, Snapshot denial; NotificationPlatformTests.Role/UUID/currentpermission; QualityAssuranceTests.RecipientResolution. Resource-ID manipulation denies cross-company/BU; authenticated read404, unauthorized mutation403 as contract. Director Sales-wide read khác notification explicit-grant scope có chủ ý.
