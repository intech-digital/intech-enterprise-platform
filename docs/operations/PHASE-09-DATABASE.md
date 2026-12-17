# PostgreSQL integrity, concurrency và recovery — Phase09

## Preservation và Demo fingerprint

Preflight source baseline363files +63Legacyhashes/status, bản sao .local/phase09-preserved; oldmigrations/fixtures/privateconfigchecksum riêng. Docker ban đầu tắt, không API/Web/Worker sống. Docker Desktop khởi động; chỉ start4PostgreSQLownedtargets (Foundation/Demo/staging/application), không sửa unrelatedcontainers. Docker tự restore restartpolicy của container ngoài project không phải task cấu hình/thao tác lên nó.

Source/labels/loopback/databaseidentity đã kiểm. Controlled baseline .local/phase09-database-baseline.json capture **7databases/307tables** gồm2restoreDBcũ, không host actual API/Worker. So lại307tables **0changed** trước Demo restart; restoreDB mới chỉ được thêm, không overwriteexisting. Baseline là hash/counters, không rowPII.

OldPhase08 fullDemo FAIL giữ nguyên tại phase081-database-preservation và báo cáo lịch sử. Chỉ notifications.policies/reporting.alert_issues khác oldbaseline;38/40Demo,40/40Foundation khớp. Source writers: NotificationCoordinator.ScanDue ExecuteUpdate NextScanAt (khôngversionbump); SalesNotificationSource.Scan→AlertEngine.Reconcile update LastSeen/active/episode. Reporting worker RefreshConfiguredAlerts cũng Reconcile. Existing audit có policy configuration/init; automaticcheckpoint/observation không mỗi lần tạo auditevent. Hash-only baseline không thể chứng minh historicalwriter/fielddelta. Không reset/sửa records để PASS.

New NotificationPlatformTests.Controlled_scan_updates_only_checkpoint_and_issue_observation_without_business_or_configuration_version_changes chứng minh trên disposableDB: repeated scan advances NextScanAt/LastSeen, giữ opportunityfingerprint/configversion và khônghistoricalevent replay. Đây là expected behavior reproduction, không historicalcausation. Baseline mới được thiết lập khi quiescent; sau restart DemoWorker metadata có thể tiến tiếp, phải tách khỏi business preservation.

## EF/integrity/concurrency

5contexts Foundation/Sales/Notification/Migration/LegacyApplication no pendingmodels, scripts idempotent generate; không new schema migration hoặc đổi33oldmigration/model files hiện hữu. Foundation/Demo histories6Core+6Sales+1Notification giữ nguyên. Fresh/upgrade/repeated migration trong Core/Storage/Sales/Notification/Migration tests là realPostgreSQL17.9pinned, khôngSQLite/inmemory.

| Kiểm tra | Evidence |
|---|---|
| FK/compositeCompanyBU/resourceparent |CorePlatform/SalesPlatform/SalesFile/Migration tests; no guessedrelationships|
| Unique username/customername/tax/target/schedule/inbox/device keys |Database uniqueness + concurrent Core/Sales/Reporting/Notification tests|
| Exact money/date/time |Rules/ReportParity/Migration/actual8742subset, numeric20,2 và UTC/VNdate|
| Immutable audit/intake/history/report snapshot |EFguard + PostgreSQLtriggers; new rawSQL update/delete audit denial|
| Customer race/opportunity stale edit |SalesPlatform/Workspace/browser05; new8concurrent reassignments→1success/7preconditionfailed|
| Draft promotion race/rollback |SalesDraftTests idempotentadvisorylock/fulltransaction, failedpromotionkeepspayload|
| Report scheduling/claims/restart/leases |Reporting/AutomationRecovery tests + browserP05|
| Notification dedup/claims/currentauth/RetryAfter |NotificationPlatform/Protocol tests + automaticWorkerbrowserP06|
| Migration approval/resume/conflict/rawquarantine |LegacyApplicationImportTests + read-only actual validation|

Query plans EXPLAIN(ANALYZE,BUFFERS,FORMATJSON) của representative listscopedquery ở2datasets lưu performance.json. No speculativeindex added; plan là examplequery, không exhaustiveplanner certification. Coreunpaginatedadminquery/otherboundedN+1followups ở securityreport.

## Recovery thực thi

QualityRecoveryTests dùng disposablePostgres/Redis **fixedloopbackendpoints** để stop/startkhôngđổiURL, khôngresetdata. Readiness503 khi unavailable, liveness200, sau restartready200 và markerrowcòn. Initialharness randomportrestart làmendpointđổi khiến testfixtureconnstringcũ failed; corrected harnessfixedport, không productguardbypass. Measured stop/detect/restart/recoverms ở artifacts/phase09-dependency-recovery.json, khôngProductionRTO.

Application actual backup mới `d6a1bafc730543aab1e8164094fb556e`: encryptedcustomdump/plaincipherchecksum/newUUIDrestore/fingerprints49tables. Totaldump+encrypt+restore+fingerprint **10.308s** ở lượt này (phase09-application-backup-duration.json); không tách riêng DBrestorewalltime hoặc gọi RPO/RTOapproved. Newrestore service reconciliation8742checks/0discrepancies; originalapproval/quarantineencrypted evidence cũng trong49tablefingerprints. Oldbackups giữ nguyên.

SameWindowsidentity/keyring only. Crosshostescrow, fullsourcefreeze/transactionalsnapshot, S3actualobjectrestore, reversemigration sau targetwrites, Productionretention/RPO/RTO chưaverify. RustFSsyntheticcontainerrestart exactbytes là componentpersistence test, không fullDRbackup.

APIrestart/draftrecovery và Workerrestart giữslots/inbox/subscriptionkeyring được oldbrowserP05/P06 chạy lại. Expiredleases/retry/ambiguousack classified bảo thủ, không exactlyonceSMTP guarantee. [Migration](PHASE-09-MIGRATION.md), [performance](PHASE-09-PERFORMANCE.md).
