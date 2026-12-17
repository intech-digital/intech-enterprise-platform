# Migration validation — Phase09

**PASS LOCAL cho promoted subset và preservation; fullmigration PARTIAL.** Không sourceRedisaccess/extraction, không actualemployee login/credentialactivation, không API/Worker trên actualDB.

Frozen snapshot0da64277d9f2475dac58ba1c8ee95832/cipher/plaincount verified lại bằng --phase08 verify. Userapproval32220c8efa50463784e1ff4457226a2a ràng buộc snapshotchecksum/versionlegacy-mapping-v1/planchecksum/applicationinstance67a8ab0ee81f48368eb4ed3ce3cd2ed6. Không sửaapproval hoặc10businesschecks.

| Verification mới | Kết quả |
|---|---|
| Import rerun |CompletedPartial/AlreadyImported=true/checkpoint189,0activeusers/credentials/schedules/events|
| Actual promoted counts |13customer/13opportunity/12inactiveviewer/2quotes/33opportunityhistory/72targets|
| Config/files |5disabledconfigs/5filemetadata/5originalfilemetadata origins,3typedthresholdscopes từ priorapprovedconfiguration|
| Quarantine |6customer/7opportunity/3quoterounds/27opportunityhistory; businessrows không chứaquarantineUUID|
| Raw/provenance |39businessorigins exactrawSHA, state/nullablehistoricalCreatedAt/provenance đúngplan;5filebyteschecksum/size trongmetadata khớp frozenplan|
| Stable identity/org |Same deterministicIDs + targetfingerprints verified by importer; beforeaftermatrixprivate; no defaultowner/company/globalBGD|
| Financial subset |8742checks/0discrepancies,17scopes/12periods,4knownpolicycategories, existingservices/nativeLegacyoffline|
| Previousrestore |8742checks/0discrepancies từ originalbackup2060b97dfdea4c7dbb8f5177e873ab60|
| Newapplicationbackup |d6a1bafc730543aab1e8164094fb556e encrypted/checksum/newDB/49tablesexact; restoredservicechecks8742/0|
| Isolation |Existing7databases/307tablefingerprints khôngđổi trướcDemo restart; previousbackupretained|

Actual reports: artifacts/phase09-actual-rerun.json, actual-validation.json, actual-reconciliation.json, restored-reconciliation.json, new-restored-reconciliation.json, application-backup.json. Protected detailIDs lần lượt ea00495e84d049bb87cea2b244931607, fac6e4d5c32b47a98c95676e50c4ac29,45acdec34c3d48ec85560fbc628fe587. Monetary/customer/staffdetail chỉprivate, khôngreporttracked/CI.

Read-only --phase081 validate mới issueSELECTs, kiểmorigins/config/files/quarantine; synthetic test giữ unknownfield/rawanddependencies. ExistingMigrationSafety/Snapshot/Pipeline/LegacyApplicationImportTests chạy đủ: pending/wrongapproval/hash/version/target/credentialpolicy rejects, transactionrollback/checkpoint25/resume/idempotency/conflict, originalunknownfields/nullableactor/timestamp provenance. Không dùng actualsnapshot cho automatedfixtures.

68/78blockingchecksresolved;10pending:4emptyowner+2ownercompany+1missingcustomer+3crosscompanycustomer.28actorreviewsresolved;5privilegedreviews chỉinactiveviewerdisposition, chưaactivateprivilege. 6/7quarantinedrecords vàdependentdata nguyên vẹn. Fullcoverage không “MATCHED toànsource”, approvalquarantine khôngbusinessrepair.

S3Phase09syntheticproviderPASS không promote5actualfiles hoặc enableactualstorage. FullCRMrestore/nativeExcel/AIgovernance/consistentfreeze/crosshostkeyrecovery/retention/ProductionRPO-RTO/reversemigration còn riêng. Phase08/08.1vẫnPARTIAL, ERP07DEFERRED. [Quality register](MIGRATION-QUALITY.md), [backup/recovery](PHASE-09-DATABASE.md).
