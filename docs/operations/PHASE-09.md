# Phase09 — Quality Assurance & System Validation

Ngày16/12/2026. **PASS LOCAL cho phạm vi QA đã kiểm chứng; fullsystemacceptance/Productionreadiness chưa đạt.** User cho phép Phase09 sau conditionalacceptance partialPhase08.1; không đợi ERP hoặc externaldependencies để QA độc lập. Dừng tại gate09, không tự mởPhase10.

## Kết quả quan trọng

- Giữ305tests/securityassertions, thêm13meaningfultests: **318PASS/0FAIL/0SKIP** =148backendunit +114PostgreSQLintegration +30frontend +26browser.
- Verifieddefects:0P0/0P1reproduced,4P2fixed (nullgrant400, notificationcandidateN+1, loadingARIA, actualdocumentationencodingloss).1P2scalegap và2P3reviews mở, khôngchefinding.
- Fullfunctional/auth/legacyF01–F20 vàREQ01–06matrix, report/golden/automation/notifications/recovery regressions thực chạy. Core/Sales ổn định trong testedLocalscope; businessUAT khôngtựký.
- ActualMigration subset giữ13customer/13opportunity/12inactiveviewer/2quotes/33history/72targets/5cfg/5filemetadata,0credentials/session/schedules/events. Quarantine6/7/3quotes/27history verifiedrawSHA;8742checks/0financialdiscrepancy trênapplication,oldrestore,newrestore.
- Backup mới d6a1bafc730543aab1e8164094fb556e encrypted,49tables/newrestoreexact;10.308swholebackupworkflow, khôngProductionRTO. Oldevidenceretained.
- RustFS1.0.7digest-pinned syntheticS3 thực vớiSDK/API/privatebucket/anonymousdeny/bytes/scope/archive/restart PASS. **Demo vàactual5fileMigration vẫnchưaenable**; fullattachmentmigration/custody/ProductionTLS chưaaccepted.
- Boundedperformance24/45 và240/1200synthetic; concurrency≤4,0errors, measuredSQLplans/workerbacklog. Khôngcapacity/SLAclaim.
-12automatedaccessibilityscans/0violations, actualdesktop/mobile screenshots, keyboardautomation/selfreview; fullWCAG/manualassistive/realdevices chưaaccepted.
- NewfreshChromiumnativeNotificationpermission vẫndenied saubrowserautomationgrant. RealSWhandlersimulationPASS khácnativeOSdisplayNOTVERIFIED, externalWebPush/physicalinstallNOTRUN.

## P09 packages

| Package | Status | Bằng chứng / giới hạn |
|---|---|---|
| P09-0 Preflight/preservation |PASS LOCAL|363filescopied/hash,63Legacy,privateconfigs,ownedresources;7DB/307tablecontrolledbaseline0changed. OriginalDemoFAIL retained; controlledwriterrepro khônghistoriccausation|
| P09-A architecture/source |PASS LOCAL boundedreview|8projectacyclicgraph,180query/SQL/exception/outputreviewlocations;4P2fixed; openCoreglobaldirectoryscale/P3reviews ghi rõ|
| P09-B functional |PASS LOCAL testedcoverage|Core/Salesrules/transactions/API/browserworkflowmatrix; chưafullcompatibility/UAT|
| P09-C Legacy parity |PARTIAL|F01–F20/REQ01–06reviewed; fullCRM/nativeExcel/realAI/actualattachments/ERP/externaldelivery chưaparity|
| P09-D security |PASS LOCAL testedscope|5roles/currentauth/CSRF/lockout/IDOR/SQL/XSS/privacy/scans; khôngProductionpentest/TLS/custodycertification|
| P09-E PostgreSQL |PASS LOCAL|5contextmodels/fresh-upgrade/constraints/immutabletriggers/races/exactmoney/leases; oldmigrationsunchanged|
| P09-F migration |PASS LOCAL subset; PARTIAL fullsource|Readonlysnapshot/approval/rerun/quarantine/8742checks/new49tablerestore;10businesschecks cònmở|
| P09-G enhancement/automation |PASS LOCAL|Draft/classification/report/alert/schedule/lease/retry/ACKtests; SMTPchỉsynthetic/sink|
| P09-H notifications/PWA |PASS LOCAL contracts; PARTIAL native/device|Inbox/currentauth/dedup/retry/SW/cache/offline; permissionlimitationnative, noexternalpush|
| P09-I performance/reliability |PASS LOCAL characterization|2datasets bounded, CPU/memory/queries/worker/httpservice timings; noProductionSLA|
| P09-J UI/accessibility |PARTIAL|Oldflows+newaxe/keyboard/screenshotsPASS; incompletecontrast/focus/manualreview/selfreviewonly|
| P09-K recovery |PASS LOCAL PostgreSQL/components; PARTIAL fullDR|Actual49tablebackup/reconcile, disposablePG/Redis/S3restart, API/Workerrestart; crosshostkeys/objectactual/reversewrites/RPO-RTOopen|
| P09-L UAT preparation |PASS LOCAL preparation; UATPENDING|Vietnamese16scenario/5roles checklist/REQmanagementsummary, syntheticDemoready; owneractualacceptanceNOTRUN|

## Performance và recovery hiện tại

MáyRyzen7 5800H8cores/16threads/RAM25.6GB, Windows/.NET10/DockerLinux, sharedtestload. Dataset240customers/1200opportunities: customerlistp95≈44.39ms, opportunitylistp95≈48.90ms, dashboardp95≈448.61ms (inprocessTestServer+realPG, khôngKestrelnetwork). Reportservicep50≈448.67ms(n10), loginp50≈2548.23ms(n10, khôngp95claim). Worker5pending→0 khoảng2.64sởlargerdataset;8concurrentupdates1success/7conflicts. [Rawmethod/table](PHASE-09-PERFORMANCE.md) giữ sampling/emptyinbox/measurementlimits. PG/Redisfixedendpointrecovery khoảng2.01s/7.99s tại lượtfinal; khôngProductionRTO.

## Preservation và ranh giới

Baselinecopy .local/phase09-preserved và .local/phase09-preservation.json.363originalfilespresent;33oldmigration/model files,4fixtures,63Legacyhash/status vàprivateconfigsunchanged. NoHEAD/remote/commit/push/deploy. ExistingFoundation/Demo domainhistories6Core+6Sales+1Notifications, Demo24/45/12 vàcredentials giữ. Protectedstaging55434/application55435/restoreDBs táchFoundation55432/Demo55433/disposableTest.

OldDemo fingerprintFAIL notifications.policies/reporting.alert_issues khôngbịxóa/đổistatus. SourceWorkerwritescheckpoint/LastSeen, controlledtest giữbusiness/version. Newquiescent307tablebaseline matched trướcDemorestart, khôngchứngminhlịch sửtừngfield. DemoWorker cóthểtiếp tụcmetadatacheckpoint saukhikhởiđộnglại.

KhôngsourceRedisaccess/extraction/Legacycodechanges/actualemployeeauth/credentialactivation/realSMTP/push/ERP/AI/MQTT. NoHTTP/WorkeronactualMigrationDB. NewbackuprestoreDBonly, noreset/drop/restoreoverexisting/unrelatedDockerchanges. Actualnames/financialdetails/hashcredentials khôngGit/test/CI; correctedUTF8docsfromevidence, oldcorruptcopiesretained.

## Review và dependencies

Phase07ERP **DEFERRED**. Phase08/08.1 **PARTIAL**:10businesschecks,quarantine6/7,fullsource/filecoverage,identitycustody/activation,fullCRM/nativeExcel/AIgovernance,consistentfreeze/crosshostkeys/retention/Productionops/UAT vẫncầnowner/externalwork. IsolatedRustFSPASS khôngphêduyệtimportactualfiles hoặcenableProductionstorage.

OpendefectsQA05/P2directoryscale,QA06/P3Rediscoldinitializer,QA07/P3HTTPcancellation làreviewbacklog; không P0/P1verified cònchưa xử lý. Dependency/licenseinventory có1existingNuGetlicenseURLreview; axedev-onlyMPL2giữnotice, khôngfulllegalcertification. RemoteGitHubActions/historyscan NOTRUN vìnoHEAD/remote. Localchecks khôngremoteCIsuccess.

Demo reviewURLs: http://127.0.0.1:5183/sales và http://127.0.0.1:5183/notifications/; API http://127.0.0.1:5182/health/ready. Trạng tháiHTTPthực tế được xác minh cuối tại artifactdemohealth, khônglấybáocáocũ làmruntimeevidence. Credentialchỉprivateexistingmanifest. KhôngbusinessUATonbehalfowner.

[Phase10readiness](PHASE-10-READINESS.md) chỉkhuyếnnghịreview; Phase10 **NOT STARTED**. Cầnexplicitauthorization/infraowners/security/businessgo-no-go; chưaProductionready.

## Deliverables/evidence

[Tests/commands](PHASE-09-TESTS.md), [defectregister](PHASE-09-DEFECTS.md), [functional/legacy/authorizationmatrices](PHASE-09-COVERAGE.md), [architecture/security](PHASE-09-SECURITY.md), [database/concurrency/recovery](PHASE-09-DATABASE.md), [performance](PHASE-09-PERFORMANCE.md), [migration](PHASE-09-MIGRATION.md), [UI/accessibility/screenshots](PHASE-09-UI.md), [VietnameseUAT](PHASE-09-UAT.md), [updatedrisks](SALES-RISKS.md). Machine-readable safeevidence: artifacts/phase09-summary.json. Tấtcảactualsource/monetarydetail chỉprotectedvault.
