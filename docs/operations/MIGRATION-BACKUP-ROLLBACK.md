# Backup, restore, cutover và rollback — Phase 08

## Đã diễn tập trên Migration

Backup cuối `1230234e2f0a4c5bba5bff432236d05e`. Tool kiểm Migration database receipt, instance/container labels và loopback binding trước pg_dump. PostgreSQL custom dump được đọc qua private pipe, seal trực tiếp vào protected artifact; không ghi plaintext SQL/archive. SHA-256 plain/cipher và logical table fingerprints nằm trong protected manifest.

Đã giải mã đúng backup và pg_restore vào `intech_restore_<newUUID>` vừa tạo trong chính container Migration đã duyệt, không restore đè. Không `--clean`, drop/reset Foundation/Demo hoặc source Redis. Đối chiếu khớp **43 logical tables**, schema/history và staged content; restore schema/table PUBLIC privileges tiếp tục bị thu hẹp. Không startup API, login nhân viên hoặc Worker sau restore. Hai lần rehearsal riêng được giữ, không overwrite backup trước.

PASS này chứng minh restore PostgreSQL của **môi trường Migration hiện tại**, gồm staging ciphertext. Chưa chứng minh toàn bộ dữ liệu thật đã chuyển vào domain tables hoặc khôi phục được full Legacy. Object Storage chưa có runtime nên object backup/integrity restore BLOCKED. Source Redis live extraction vẫn best-effort, tách biệt PostgreSQL pg_dump semantics.

Khóa Data Protection được DPAPI bảo vệ theo Windows identity và giữ ngoài dump. Same-machine/user/keyring restore đã chạy; cross-machine recovery, escrow/key backup, retention, RPO/RTO và Production restore **NOT VERIFIED**. Không chỉ copy dump ciphertext rồi gọi là kế hoạch DR hoàn chỉnh. Operator giữ protected keyring/backup theo custody được duyệt, không đưa lên Git/email/AI.

Synthetic PostgreSQL tests đã gây lỗi trước batch commit: transaction đó rollback, checkpoint trước đó còn nguyên; resume đủ records, rerun/concurrent runs không duplicate, changed manifest bị reject. File fake tests kiểm checksum/conflict/idempotency; actual partial S3 failure/recovery vẫn BLOCKED.

## Runbook cutover tương lai — không thực thi

1. Data/business/security owners phê duyệt mappings và exception dispositions; đóng S3, identity custody, reconciliation, retention và operational acceptance. ERP Phase07 vẫn DEFERRED, không giả định có destination.
2. Duyệt maintenance window, RPO/RTO, người ra quyết định go/no-go và bằng chứng rollback. Lập inventory writers/jobs/in-flight requests thực tế; hiện chưa có runtime freeze evidence.
3. Operator dừng Legacy writers/scheduled jobs trong cửa sổ đã duyệt, drain request; không chỉ đọc watermark rồi gọi là freeze.
4. Lấy final consistent provider snapshot/approved copy kèm metadata và file objects; kiểm đủ keys và custody. Không ghi vào source để thử.
5. Import bằng approved mapping vào target riêng; resolved/quarantined exceptions theo quyết định, không tự hạ constraints. Đối soát counts **và** exact money/dates/FK/history/KPI/targets/config/files theo scope/period.
6. Business/security/ops ra go/no-go. Nếu no-go, giữ target evidence và tiếp tục nguồn cũ theo runbook; không xóa dữ liệu để che lỗi.
7. Chuyển users/endpoints sau approval riêng; không reuse Legacy HMAC sessions, test real sign-in theo identity acceptance riêng.
8. Chỉ activate target schedules/notifications/ERP sau approval và explicit baseline, không replay history.
9. Theo dõi missing/duplicate deliveries, auth/data integrity, errors/performance và lưu evidence; giữ rollback window được duyệt.

Trước khi target có new business writes: có thể bỏ việc chuyển users và tiếp tục Legacy sau khi xác minh nguồn/writers vẫn đúng trạng thái; không restore đè nguồn tự động. Sau khi target có writes: **không bảo đảm rollback an toàn** bằng cách quay lại snapshot cũ. Cần reverse migration/dual-write conflict recovery hoặc phương án phục hồi đã test; chưa có ở phase này. Không execute cutover/rollback Production hoặc bật lịch thật.

## Cập nhật được xác minh Phase 08.1 và Phase09

Phase08.1:68/78blockingchecks giải quyết,10nghiệp vụ còn mở;28reviewdeterministic,5approvedinactive/viewer. Import13customers/13opportunities/12inactiveusers; quarantine6/7.72targets,5configaccounted/disabledprojection,5filemetadata/rawbytes giữ riêng. Explicitcreationevents xác định11createdAtabsence, raw/provenance/ImportedAt tách biệt. Financialsubset8742checks/0discrepancies và49tableapplicationrestore; khôngfullmigration/credentialactivation/cutover. FullDemo oldfingerprintFAIL ởnotifications.policies/reporting.alert_issues giữ nguyên; field-level lịch sử chưa chứng minh. [Phase08.1](../operations/PHASE-08.1.md), [QA09](../operations/PHASE-09.md) ghi hiện trạng/evidence mới. KhôngRedis/Legacywrite/remoteGit/deploy; ERP07DEFERRED.
