# Snapshot, backup và giới hạn consistency — Phase 08

Snapshot bàn giao: `0da64277d9f2475dac58ba1c8ee95832`, source type LiveReadOnly, schema1, tool phase08-v1, namespace qlkd:. Endpoint identity SHA-256, approval reference, start/end timestamps, checksums và manifest đầy đủ nằm trong vùng private. Không có token trong manifest.

Vùng dữ liệu: `C:\Intech_2026\.private\migration`. Snapshot directory UUID mới cho mỗi lần; FileMode.CreateNew ngăn overwrite. Raw source records không được ghi plaintext: docs/pw/files/mailcred/mailrun/care/chg/watermarks đều là protected envelopes. DACL chỉ Windows user hiện tại và SYSTEM; keyring riêng, khóa được DPAPI bảo vệ. Dữ liệu chỉ được giải mã trong process migration. Không dùng application keyring/cookie purposes hoặc AI dịch vụ bên ngoài.

Manifest chứa SourceIdentity, namespace, tool/schema version, thời điểm đầu/cuối, counts, plain/cipher SHA-256, coverage, missing collections, consistency/validation. Watermarks rev/epoch lưu private; epoch absent được giữ null. Verify kiểm cipher checksum, decrypt/MAC, plain checksum và collection counts. Bản interrupted không có manifest hoàn chỉnh; không importable. Snapshot đầu trước khi bổ sung change index và các bản trung gian được giữ nguyên, không thay bằng bản cuối.

Lượt cuối có8 artifacts: sáu hash (care rỗng là absence đã quan sát), change index và watermarks. Enumeration kết thúc, không unknown/aiq key hiện hữu; không còn missing known collection trong manifest cuối. Chỉ là **đủ các cấu trúc đã biết tại thời điểm đọc**. Việc scan có thể bỏ qua thay đổi thoáng qua; cấu trúc ngoài namespace không thuộc phạm vi được duyệt.

## Hai workflow tách biệt

1. Provider export/database copy: owner thực hiện theo quy trình provider và cung cấp provenance/consistency evidence. Tool hỗ trợ neutral JSON envelope schema1 được owner duyệt, sau đó seal vào vault. Chưa có native Upstash RDB adapter hoặc export thật từ provider trong phase này; metadata envelope không tự chứng minh snapshot consistency. Không gọi management API tạo backup/restore trên nguồn.
2. Live read-only: bounded HSCAN/ZRANGE, lưu từng collection, đọc lại toàn bộ collections ở pass thứ hai; so counts/hashes và rev/epoch trước/sau. Có thay đổi thì dừng, giữ artifact interrupted, không retry vô hạn. Kết quả thực tế là **BestEffortStableObserved**, không transactional snapshot dù cả hai pass và watermark bằng nhau.

GET /api/backup Legacy chỉ xuất docs nên không dùng làm full Redis backup. Provider cho phép tạo/khôi phục backup theo workflow riêng; restore có thể thay dữ liệu đích nên chỉ operator được duyệt thực hiện. Phase08 không thực hiện thao tác này trên nguồn. [Upstash Backup/Restore](https://upstash.com/docs/redis/features/backup)

Đã xác minh checksum snapshot và byte-exact staging. Full disaster recovery, snapshot freeze consistency, retention/RPO/RTO và khôi phục keyring sang máy khác **chưa được nghiệm thu**. DPAPI đang ràng buộc Windows identity; backup ciphertext không thay thế backup/custody của khóa. Không auto purge dữ liệu thật hoặc snapshot cũ.

Xem [CLI](MIGRATION-CLI.md), [backup/restore](MIGRATION-BACKUP-ROLLBACK.md), [reconciliation](MIGRATION-RECONCILIATION.md).

## Cập nhật được xác minh Phase 08.1 và Phase09

Phase08.1:68/78blockingchecks giải quyết,10nghiệp vụ còn mở;28reviewdeterministic,5approvedinactive/viewer. Import13customers/13opportunities/12inactiveusers; quarantine6/7.72targets,5configaccounted/disabledprojection,5filemetadata/rawbytes giữ riêng. Explicitcreationevents xác định11createdAtabsence, raw/provenance/ImportedAt tách biệt. Financialsubset8742checks/0discrepancies và49tableapplicationrestore; khôngfullmigration/credentialactivation/cutover. FullDemo oldfingerprintFAIL ởnotifications.policies/reporting.alert_issues giữ nguyên; field-level lịch sử chưa chứng minh. [Phase08.1](../operations/PHASE-08.1.md), [QA09](../operations/PHASE-09.md) ghi hiện trạng/evidence mới. KhôngRedis/Legacywrite/remoteGit/deploy; ERP07DEFERRED.
