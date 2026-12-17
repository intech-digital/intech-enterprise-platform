# Kết quả kiểm thử — Phase09

Baseline người dùng cung cấp:305PASS/0FAIL/0SKIP. Preflight chạy lại backend148unit/105integration **trước sửa lỗi** (TRXphase09-baseline), buildlocked0warnings/errors. Không gọi baselinefrontend/browserreported là lượtpreflightmới; bộ cuối chạy lại đủ chúng.

| Suite cuối | PASS | FAIL | SKIP | Evidence |
|---|---:|---:|---:|---|
| Backendunit |148|0|0|TRXphase09-gate/Intech.UnitTests|
| PostgreSQLintegration |114|0|0|TRXphase09-gate/Intech.IntegrationTests|
| FrontendVitest |30|0|0|7testfiles, run19:26:49Local|
| Browserhealthdesktop/mobile |2|0|0|playwright default|
| BrowserCoredesktop/mobile |2|0|0|test:core-browser|
| BrowserSales/automation/notification/QA |22|0|0|test:sales-browser,3.2minutes|
| **Unique total** |**318**|**0**|**0**|305old +9integration +1frontend +3browser|

Không cộng focusedrerun hoặc8742reconciliationchecks như testcases. Old305tests/securityassertions giữ; oldtestsource thayctor dependency vàthêmassertion readonlymigrationvalidation, khôngbỏ/skipassertion.

Newintegration9: QualityAssuranceTests5 (nullgrantvalidation, malformedJSON/unknownproperties/searchinjection/pagination, login21requestIPcap, set-basedrecipientroles/owner/grants, rawSQLauditimmutability); QualityRecoveryTests1 (fixedendpointPostgres/Redisoutage/readiness/liveness/data-preservation); QualityPerformanceTests1 (bounded2datasets/query/service/Worker/concurrency measurements); QualityStorageTests1 (realisolatedRustFS/S3SDK/API/private/bytes/archive/restart); NotificationPlatformTests1 controlledwriter/checkpoint/LastSeen/business/version preservation. Frontendshared.test1 accessibleprogressbar; browserquality2viewports +nativefreshprofile1. ExistingLegacyApplicationImport test extended readonlyorigin/quarantinevalidation, noextraunique count.

## Initial failures giữ riêng

phase09-reproduce1PASS/5FAIL (outageharnessrandomport/cachedendpoint gâycascade); phase09-defect-reproduce2FAIL độc lập QA01/02; firstaxe2FAIL/1PASS, secondaxe1FAIL/2PASS do desktopmodalheading assumption; firstnewVitest1FAIL/29PASS do MUIspan vs div assertion. Retests vàfullgate PASS, khôngsuppressrule/skip hoặc fakebusinessapproval. Xem [defects](PHASE-09-DEFECTS.md).

## Full gate checks

| Check | Status |
|---|---|
| Locked .NETrestore/build |PASS, finalbuild0warnings/0errors|
| npm ci --ignore-scripts/typecheck/lint/build |PASS; exactpins/lockfile, axedev-only4.14.1|
| npm audit/NuGet audit |PASS0vulnerabilities tại lượtchạy|
| License inventory |99NuGet,1existingxunit.abstractions URLreview; axedevtoolMPL2 reviewed, khôngruntimebundle; nofulllegalcertification|
| EF5contexts/pendingmodels/applicationidempotentSQL |PASS; khôngnewmigration hoặc sửaold33migration/models|
| Worker lifecycle/old2CLI dryrun |PASS, synthetic/disabledonly|
| Migration actualreadonly/approval/rerun/quarantine |PASS subset, actualvalidation6/7/3/27/originalSHA, config5/file5|
| Actualfinancialreconciliation |8742checks/0discrepancies trênapplication +oldrestore +newrestore; fullcoveragePARTIAL|
| Protectedactualbackup/newrestore |PASS49tables,10.308swholeworkflow; oldbackupretained|
| Performance |PASS boundedcharacterization, noerrors; representativeSQLplans, cpu/memory andworkerservices; noSLAclaim|
| S3 |PASS isolatedRustFSsyntheticactualSDK/API; Demo/actualMigrationfiles vẫnchưaenabled|
| Accessibility |12scans/0violations; incompletecontrast/focus PARTIAL/manualreview; selfreviewonly|
| PWA nativepermission |Limitationreproduced freshprofiledenied; OSdisplayNOTVERIFIED; remote/physicaldeviceNOTRUN|
| Repositoryguard/Gitleakspublishablesource/APIpublishexclusion |PASS; source includesuntracked, noactualsourcefixtures|
| Sourcepreservation |363preflightfilespresent,33oldmigration/models,4fixtures,63Legacyhash/status/privateconfigsunchanged|
| ControlledDBpreservation |7existingdatabases/307tables,0changed beforeDemorestart; oldDemoFAIL retained|
| OriginalfullDemo hash |FAIL historique2operationaltables; khôngđổiPASS. Expectedwriterproven synthetic, historiccausalityNOTVERIFIED|
| RemoteGitHubActions/historyscan |NOTRUN: noHEAD/commits/remote. Localworkflowequivalent khôngremoteCIPASS|
| Realemployees/SMTP/push/ERP/AI/MQTT/deploy/cutover/Phase10 |NOTRUN; userprohibits|

## Commands tái chạy

```powershell
dotnet restore Intech.slnx --locked-mode
dotnet build Intech.slnx --no-restore
dotnet test Intech.slnx --no-build --logger "trx;LogFilePrefix=phase09-gate"
npm.cmd ci --ignore-scripts --prefix src/frontend/enterprise-web
npm.cmd run typecheck --prefix src/frontend/enterprise-web
npm.cmd run lint --prefix src/frontend/enterprise-web
npm.cmd test --prefix src/frontend/enterprise-web
npm.cmd run build --prefix src/frontend/enterprise-web
npm.cmd run test:browser --prefix src/frontend/enterprise-web
npm.cmd run test:core-browser --prefix src/frontend/enterprise-web
npm.cmd run test:sales-browser --prefix src/frontend/enterprise-web
npm.cmd audit --prefix src/frontend/enterprise-web --audit-level=high
node tools/audit-backend.cjs
node tools/dependency-report.cjs
node tools/check-repository.cjs
node tools/scan-secrets.cjs
node tools/smoke-worker.cjs
node tools/verify-phase09-preservation.cjs
node tools/phase09-preservation.cjs verify
```

EF has-pending-model-changes --no-build cho FoundationDbContext/SalesDbContext/NotificationDbContext vớiApi startup vàMigrationDbContext/LegacyApplicationDbContext vớiDataMigration startup. ApplicationSQL generate --idempotent; oldfresh/upgrademigrationtestbaoquátcontexts.

APIreleasepublish tại .local/phase09-publish, excludedprivatekeys/env/Localconfig/snapshots/DataMigrationassembly. CIdefinition review vàLocalcommands, khôngremoteActions. ĐừngbuildDebugtrongkhilocalAPI/browserhostgiữDLL; dùngownedcontrollerstop/teardown, khôngbroadkill.

Safeoutput artifacts/phase09-summary.json tổnghợp. Monetary/privatebackupdetail chỉprotectedvault; screenshots chỉsyntheticdata. [Coverage](PHASE-09-COVERAGE.md), [performance](PHASE-09-PERFORMANCE.md), [database/recovery](PHASE-09-DATABASE.md), [migration](PHASE-09-MIGRATION.md).
