# Schema migration — Phase 08.1

Giữ13domainmigrations và ProtectedMigrationStaging; additive LegacyApplicationImportEvidence20261216101130 chỉ applicationMigration55435, không Foundation/Demo hoặc sửaoldmodel/FK.

```mermaid
erDiagram
 APPLICATION_EXECUTION ||--o{ IMPORTED_ROW : fingerprints
 APPLICATION_EXECUTION ||--o{ APPLICATION_ORIGIN : provenance
 APPLICATION_EXECUTION ||--o{ DISABLED_CONFIGURATION : protects
 APPLICATION_EXECUTION ||--o{ BLOCKED_FILE_METADATA : preserves
 COMPANY ||--o{ BUSINESS_UNIT : scopes
 CORE_USER ||--o{ MEMBERSHIP : restricted
 CUSTOMER ||--o{ OPPORTUNITY : relates
 OPPORTUNITY ||--|| INTAKE : snapshots
 OPPORTUNITY ||--o{ QUOTE : rounds
 OPPORTUNITY ||--o{ CARE : activities
 OPPORTUNITY ||--o{ HISTORY : records
 CORE_USER ||--o{ TARGET : historical
```

| Table | Contract |
|---|---|
| migration.runs/records |Staging cũ; manifest/checkpoint + encrypteddocuments|
| migration_application.executions |SnapshotUUID, snapshot/rules/plan/approvalchecksums, checkpoint/state/ImportedAt|
| imported_rows |PKexecution/kind/reference, targetfingerprint, FKrestrict|
| origins |PKexecution/reference, state/category, nullableHistoricalCreatedAt +provenance +ImportedAt +protectedoriginal|
| configurations |PKexecution/key, CHECK NOT Enabled, protectedraw/disabledprojection|
| files |PKexecution/reference, BlockedStorage/protectedmetadata, khôngbytes|

5newtables +ownhistory →49applicationtables; staging43. PUBLIC revoked. Stable UUID là identity mapping, khôngauthorizationtoken.11createdAtabsence cóexplicitcreationevents nên không sửaSalesNOTNULL; trulyunknown originnullable+quarantine.6customer/7opportunity quarantine, khôngnớiFK/uniqueness/owner. FileReady/QuoteFile không tạo giả. [Field matrix](PHASE-08-FIELDS.md), [quality](../operations/MIGRATION-QUALITY.md).
