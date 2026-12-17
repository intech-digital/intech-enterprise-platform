# Kiểm thử và bằng chứng Phase 08.1

Báo cáo lịch sử; QA mới tại [PHASE-09-TESTS](PHASE-09-TESTS.md). Sửa tiếng Việt trong Phase09, không biến kết quả lịch sử thành lượt chạy mới.

| Suite Phase08.1 | PASS | FAIL | SKIP |
|---|---:|---:|---:|
| Backendunit |148|0|0|
| PostgreSQLintegration |105|0|0|
| FrontendVitest |29|0|0|
| Browserhealth/Core/Sales |23|0|0|
| Tổng |305|0|0|

Giữ287baseline +10unit/8integration mới. LegacyMappingEvidenceTests10: composite/repeatedcompany/reservedBGD, stablekey/ambiguousname, explicitcreation/VNday/noarbitrarytimestamp/duplicateevent, canonicaldecimalfingerprint, zerothreshold/defaultbounds, privatepacketprovenance/absentintake. LegacyApplicationImportTests8: non24/45/12generic/exactmoney/inactiveviewer/suppression; rawunknown/quarantine/dependencies; unknowncreation/crosscompany; approvalbinding; rollbackcheckpoint25/resume/idempotency/newerbusinesseditconflict; disabledconfig/conflict; offlineLegacyformulas detectchangedmoney;49tableapplicationrestore/financialanalysis.

Old MigrationSafety39/File3/Snapshot6/Pipeline5, scrypt,security/scope/CSRF/concurrency/report/outbox/pushassertions giữ nguyên. Original4fixtures byte-identical, actualdata không trongtests/CI. CodeLegacyoracle byte-identical/sourceSHA, khôngbusinessrecords.

TRX cuối unit phase081-final-packet148, integration phase081-final105; frontend29/browser23 thực chạy. Full trước packettest147/105; không cộng focusedreruns. Lockedrestore/build0warnings/errors; npmci/typecheck/lint/build/audit0; NuGetaudit0; Worker/oldCLI smokes; EF5contexts no pending/idempotentapplicationSQL; repository/Gitleaks publishablesource và APIpublishprivateexclusion PASS.99NuGetlicenses có1existingxunit.abstractions URLreview chưafulllegalapproval.

Preservation344files,30oldmigration/models,4fixtures,63Legacyhash/status/privateconfigs PASS. Foundation40/40tablefingerprints PASS. Demo38/40business/identity/credentials/migrations +24/45/12/13migrations PASS; **fullDemo fingerprint FAIL** notifications.policies/reporting.alert_issues so vớioldbaseline, field-levelcausality NOTVERIFIED từhash-onlyevidence. Khôngreset/correctivedatawrite. Githistoryscan/remoteGitHubActions NOTRUN vìnoHEAD/remote, không gọiLocalchecks làremoteCIPASS.

Actualapprovedoperational evidence: checkpoint189rerun,8742checks/0discrepancies,17scopes/12periods,49tablesrestore. FullcoveragePARTIAL quarantine6/7. S3 lúcPhase08.1BLOCKED, credentials/activationNOTRUN. Crosshostkeys/fullCRM/nativeExcel/realpush/phoneUAT/Production cònopen.

Initialtoolerrors giữ rõ: MSB3026/3027 dobrowserhostDLLlock, đợiownedteardown rồicleanbuild/fullretest; CreateNewreportIOException vìoutputđãtồn tại, chạynewpath khôngoverwrite; initialPostgresprobe bắttemporaryinitserver, đổiTCPreadiness rồirerungiữresources. Khôngbỏassertions/guards/skip đểPASS.
