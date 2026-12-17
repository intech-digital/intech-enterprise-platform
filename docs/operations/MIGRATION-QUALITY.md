# Chất lượng dữ liệu và ngoại lệ — Phase 08.1

[Register](PHASE-08-EXCEPTIONS.json) giữ đủ111reference/category/severity gốc và thêm disposition/approval. Không xóa check để giảm số lỗi. Raw names/values/source paths chỉ trong private packet.

| Root cause | Ban đầu | Giải quyết bằng chứng | Còn chặn |
|---|---:|---:|---:|
| BU mapping |50|50 exact cfg/units composite, ghép code/line/loc bằng ký tự pipe|0|
| Company |7|7 danh mục3company, không hardcode hai company|0|
| Missing creation timestamp |11|11 unique explicit creation-event ts + ngày Việt Nam|0|
| Owner rỗng |4|0; đều không được phân công, không phải duplicate name|4|
| Owner/company |2|0; khác company thật, không BGD/global actor hoặc cùng company khác BU|2|
| Missing customer reference |1|0; không tìm được exact path/cid|1|
| Customer/company |3|0; cross-company thật, chưa approved sharing model|3|
| **Blocking** |**78**|**68**|**10**|
| Historical actor labels |28|28 unique roster label→verified staff.key→stable UUID|0|
| Privileged identities |5|5 approved inactive/viewer dispositions; không activation quyền gốc|0 review cho restrictive import|

33review =28deterministic +5approved restrictive; migration review pending0, privileged activation NOT APPROVED. Disposition quarantine6customers/7opportunities được người dùng duyệt; không sửa10businesschecks. Ba nhóm quyết định: phân công owner (4trống+2sai company),1customer thiếu,3cross-company relationships. Không nới scope/FK, gán default owner/company/customer hoặc tự cấp membership.

cfg/units có3company/3BU, có thể cùng company nhiều BU; BGD là scope/role. UUID bound source identity+namespace+path/staff.key. Display name chỉ hỗ trợ khi unique; duplicate không chọn first. Missing actor giữ nullableUUID và original label.

6customer/5opportunity thiếu createdAt đều có unique explicit creation event với ts và ngày Việt Nam khớp log.at. Không dùng earliest log/update/stage/receivedAt hoặc now. Raw absence, HistoricalCreatedAt/provenance và ImportedAt tách riêng trong origins. Generic trulyunknown time nullable origin + quarantine, không thành “khách mới” trong report.

Unknown top-level fields được bảo toàn và quarantine; nested/raw JSON giữ encrypted toàn bộ. Actual checks không thấy unknown stage, precision fault, duplicate normalizedusername/hash orphan; không suy ra mọi futurevariant hợp lệ. Input malformed fail closed.

Private packet f4d2096261974e6d8ae43bff010a62e0 có before/after role/scope matrix12staff và source evidence; supplement dd7d4e96fd7f4d4894d8a7c6b5d0858f có11timestamp rows. Approval32220c8efa50463784e1ff4457226a2a/reference user-phase081-partial-inactive-viewer-20261216 ràng buộc snapshot/rules/plan/target, chỉ restrictive subset; không sửa trạng thái PENDING của analytical packets thay owner. [Gate](PHASE-08.1.md).
