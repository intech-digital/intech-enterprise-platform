# Data dictionary thực tế — Phase 08

Phân biệt bằng chứng: bảng dưới từ Redis snapshot đã được chủ dữ liệu cho phép; mô tả producer/consumer và các variant không xuất hiện được xác minh từ source Legacy. Mọi giá trị cá nhân, tên khách hàng, file name, hash mật khẩu và secret được giữ ngoài repository.

| Collection/category | Actual count | Ý nghĩa / ranh giới |
|---|---:|---|
| docs customers/* |19|Customer JSON; owner là nhãn tên, company/BU là legacy labels, không FK|
| docs deals/* |20|Opportunity JSON, cid nối customer, stage/date/money và nested intake/quotes/log|
| cfg/staff |1 document,12 members|key/username/name/role/co/bu/active/pv/mustChange/email; không password hash trong docs|
| cfg/units |1|Danh mục tổ chức cần mapping ổn định, không tự bỏ BU|
| cfg/app |1|Threshold/catalog/UI settings; chưa tự chuyển arbitrary settings thành runtime config|
| cfg/targets |1|year → display-name → monthly values; phải resolve UUID duy nhất|
| cfg/mail |1|Legacy reporting config; enabled=false trong snapshot; không SMTP secrets|
| cfg/careDone |0|Variant xác minh từ source, chưa có tại nguồn khảo sát|
| pw |12|Cả 12 đúng cấu trúc scrypt:saltHex:hashHex; không xuất giá trị vào report|
| files |5|JSON metadata + Base64; cả 5 decode/declared size/checksum hợp lệ|
| mailcred |1|Ciphertext Legacy phụ thuộc AUTH_SECRET; không giải mã/copy vào settings|
| mailrun |1|Trạng thái gần nhất; không coi là durable delivery ledger|
| care, epoch, aiq:* |0 observed|Không hiện hữu lúc đọc; không tự tạo default nghiệp vụ|
| chg |44|Sorted-set path/revision; không có dangling member hoặc docs thiếu index trong snapshot|

19 khách hàng +20 cơ hội +5 config =44 docs. Năm quote rounds, không có care activity trong 20 cơ hội; 60 history entries của opportunity được đếm trực tiếp trong nguồn. Không suy rằng các variant care/negotiation/lost/no-follow không bao giờ tồn tại: regression synthetic vẫn kiểm những trường hợp này.

[Ma trận từng field](PHASE-08-FIELDS.md) ghi type JSON quan sát, present/missing/null, target, transformation và status. Source string không được ép thành số điện thoại hoặc tự trim/merge khi chưa review. Dùng .NET decimal trên JSON numeric lexemes để tránh round-trip JS double. Ngày business là date; timestamps UTC cần provenance, không mặc định ngày hiện tại khi thiếu.

Khác biệt đã xác minh: createdAt thiếu ở 6 customer và5 opportunity; createdBy có ở13 customer/15 opportunity, là string label trong Legacy, trong khi SalesRecord.CreatedBy là nullable UUID. Đây là mapping/label-preservation gap; không phải lý do tạo thêm cột UUID. Nhiều record có BU nên importer fixture cũ (chỉ chấp nhận BU rỗng và cardinality24/45/12) không được dùng trực tiếp cho nguồn thật.

Không còn top-level custom field chưa nhận diện sau đối chiếu createdBy với source. Điều này không chứng minh toàn bộ nested variants/enum/config đã tương thích: source profile chỉ đưa ra những kiểm tra được triển khai, không phải schema certification cho mọi dữ liệu lịch sử. Kích thước encrypted artifacts và decoded file bytes có tại artifacts; không gọi đó là Redis MEMORY USAGE vì không thực hiện lệnh đó.

Source anchors: Legacy api/_lib.js (pfx/redis/getDocs/writeDocs/staff/hashPw), data.js, backup.js, file.js, password.js/login.js, _mail.js, notify.js, crm.js, ai.js, public/index.html (saveCust/saveDeal/normQ/intake/targets) và public/mailtpl.js (wonDate/wonVal/salesStats). Các tài liệu Phase00/DATA-OVERVIEW/POSTGRESQL-DESIGN được giữ nguyên ở repository chỉ đọc.

## Cập nhật được xác minh Phase 08.1 và Phase09

Phase08.1:68/78blockingchecks giải quyết,10nghiệp vụ còn mở;28reviewdeterministic,5approvedinactive/viewer. Import13customers/13opportunities/12inactiveusers; quarantine6/7.72targets,5configaccounted/disabledprojection,5filemetadata/rawbytes giữ riêng. Explicitcreationevents xác định11createdAtabsence, raw/provenance/ImportedAt tách biệt. Financialsubset8742checks/0discrepancies và49tableapplicationrestore; khôngfullmigration/credentialactivation/cutover. FullDemo oldfingerprintFAIL ởnotifications.policies/reporting.alert_issues giữ nguyên; field-level lịch sử chưa chứng minh. [Phase08.1](../operations/PHASE-08.1.md), [QA09](../operations/PHASE-09.md) ghi hiện trạng/evidence mới. KhôngRedis/Legacywrite/remoteGit/deploy; ERP07DEFERRED.
