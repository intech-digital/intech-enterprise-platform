# Nguồn Redis và kiểm soát truy cập — Phase 08

Ngày 16/12/2026. Người dùng xác nhận đúng database Legacy, prefix Production `qlkd:`, và cho phép xuất toàn bộ dữ liệu phục vụ phát triển. Chỉ dùng REST URL và Read Only token đã cung cấp qua pipe stdin riêng. Không tạo file chứa token nguồn; không dùng Standard token, KV_URL hoặc KV_REDIS_URL. Tham chiếu credential đã được xóa khỏi phiên thực thi sau extraction. Không đăng nhập tài khoản nhân viên hoặc gọi endpoint Legacy.

Extractor là lệnh tường minh của Intech.DataMigration, tách khỏi API/Worker. LocalSafety và các guard ứng dụng giữ nguyên. Source endpoint được ràng buộc bằng SHA-256 authority trong approval/manifest private; báo cáo không công bố hostname, token hoặc dữ liệu bản ghi. TLS verification mặc định, không proxy/redirect; DNS được kiểm tra địa chỉ public tại lúc connect, không chỉ lúc validate URL. Không chọn server khác khi lỗi.

## Allowlist

`TYPE`, `TTL`, `HLEN`, `STRLEN`, `ZCARD`; `GET` chỉ rev/epoch hoặc quota key đúng cấu trúc; `HSCAN` chỉ sáu hash đã biết, COUNT 20; `HGET` chỉ config paths đã biết; `SCAN` chỉ prefix được duyệt với COUNT 20; `ZRANGE` chỉ change index, tối đa 20 members/lượt với scores. Kiểm tra cả arity, key, cursor và options. COUNT là gợi ý phía Redis, nên client còn giới hạn response bytes và tổng records.

Mọi lệnh khác bị chặn trước HTTP: gồm SET/HSET/DEL/UNLINK/FLUSH*/EXPIRE/CONFIG/EVAL/RESTORE/MULTI/EXEC/ACL/KEYS/HGETALL/DUMP. Không test write để chứng minh quyền. Token được người dùng cung cấp với vai trò Read Only; chưa xác minh độc lập ACL máy chủ bằng lệnh quản trị. Bằng chứng bảo vệ nguồn là allowlist đã test, đúng credential source và ledger chỉ có các lệnh đọc; không tuyên bố một lần đọc thành công chứng minh mọi quyền server.

Concurrency 1, nghỉ 100 ms/lượt, timeout 15 giây gồm đọc body, không auto retry; tối đa 2.000 requests/command, response 8 MiB, tổng response 256 MiB, tối đa 10.000 records/collection, 500 hash pages/100 namespace pages. Lỗi permissions được đổi thành safe capability code, không ghi raw error/response/header. Không fallback token hoặc bỏ TLS khi bị chặn.

Upstash mô tả Standard token có toàn quyền; Read Only có thể bị hạn chế cả SCAN/KEYS. Trong lần kiểm chứng thực tế, SCAN được chấp nhận: đã đi đến cursor 0, không thấy key ngoài các cấu trúc đã biết. Đây là quan sát của credential/nguồn cụ thể tại thời điểm đọc, không bảo đảm cho mọi tài khoản hoặc mọi thời điểm. Khi SCAN/HSCAN bị từ chối, công cụ báo PARTIAL/BLOCKED; operator cần owner-approved export/clone hoặc ACL chỉ đọc phù hợp, không nâng quyền tự động. [Upstash REST API](https://upstash.com/docs/redis/features/restapi)

## Kết quả actual Redis

| Key trong qlkd: | Type | Count | TTL |
|---|---|---:|---:|
| docs | hash |44|-1|
| pw | hash |12|-1|
| files | hash |5|-1|
| mailcred | hash |1|-1|
| mailrun | hash |1|-1|
| care | none |0|-2|
| rev | string |STRLEN 3, không phải revision value|-1|
| epoch | none |0|-2|
| chg | zset |44|-1|

Không thấy aiq/unknown keys trong lượt enumeration. Không suy từ việc không có key rằng AI chưa từng được dùng. Namespace inventory PASS tại thời điểm khảo sát, dưới giới hạn đã nêu; không là inventory giao dịch xuyên thời gian.

Lượt snapshot cuối dùng 60 reads: TYPE 9, TTL 9, HLEN 11, STRLEN 1, ZCARD 3, SCAN 1, GET 4, HSCAN 16, ZRANGE 6. Không có command mutation. Các lượt trước được giữ riêng, không overwrite. Metadata/profile/ledger ở artifacts/phase08-*.json đều redacted; không raw snapshot hoặc credential.

Xem [snapshot/consistency](MIGRATION-SNAPSHOT.md), [quality register](MIGRATION-QUALITY.md) và [gate](PHASE-08.md).

## Cập nhật được xác minh Phase 08.1 và Phase09

Phase08.1:68/78blockingchecks giải quyết,10nghiệp vụ còn mở;28reviewdeterministic,5approvedinactive/viewer. Import13customers/13opportunities/12inactiveusers; quarantine6/7.72targets,5configaccounted/disabledprojection,5filemetadata/rawbytes giữ riêng. Explicitcreationevents xác định11createdAtabsence, raw/provenance/ImportedAt tách biệt. Financialsubset8742checks/0discrepancies và49tableapplicationrestore; khôngfullmigration/credentialactivation/cutover. FullDemo oldfingerprintFAIL ởnotifications.policies/reporting.alert_issues giữ nguyên; field-level lịch sử chưa chứng minh. [Phase08.1](../operations/PHASE-08.1.md), [QA09](../operations/PHASE-09.md) ghi hiện trạng/evidence mới. KhôngRedis/Legacywrite/remoteGit/deploy; ERP07DEFERRED.
