# Alert Engine — Phase 05

`AlertRules.Detect` là bộ phát hiện chung của AlertEngine, SalesReports slow KPI và adapter `/actions` cũ. Frontend và email không tự tính luật. Engine đọc opportunity chính thức, loại archived và stage terminal/ngoài SalesRules.Open. Không coi toàn bộ open là overdue.

| Stable code | Điều kiện | Category |
|---|---|---|
| overdue_followup | moi/cham_soc, nextDate < ngày VN | over |
| overdue_close | closeDate < ngày VN | over |
| inactive | lastActivity thiếu hoặc cũ hơn slowHours; không có nextDate hôm nay/tương lai | over |
| stale | stageDate hoặc UTC createdAt slice cũ hơn staleDays | stale |
| due | moi/cham_soc, nextDate từ hôm nay đến today+dueDays inclusive | due |
| missing_plan | nextAction rỗng | none |
| not_evaluated | moi chưa có Evaluation | none |
| unassigned | OwnerId còn FK nhưng tài khoản inactive | none |

OwnerId không nullable ở Sales hiện tại nên không tạo thêm trường “chưa gán” trái model. Không dùng classification để thay threshold/escalation. Thiếu plan/evaluation/owner có thể cùng tồn tại với overdue/stale; issue riêng, tổng số opportunity cần xử lý dedup UUID.

Mặc định dueDays3, slowHours24, staleDays30. Typed validation cho phép due0–30, slow1–720, stale1–365. Company threshold có thể được BU override; manager/admin/director chỉ sửa scope được cấp, If-Match (0 cho mới), audit. Không copy zero-fallback `+x || default` của JS; zero dueDays hợp lệ là đề xuất Local đã nêu rõ.

MailTpl.issues và api/notify.js dùng VN date, hrs strict >limit và tương lai nextDate chặn inactive; giữ các quy tắc đã golden. Legacy frontend có thêm nhóm thiếu việc/đánh giá, cách ngày mặc định từng màn hình khác MailTpl và dễ lệch UTC/VN; engine mới gom thành code typed rõ ràng. LastActivityAt reuse materialization đã kiểm chứng: bỏ log “Chuyển từ CRM”, xét stageAt và createdAt non-CRM. Với lịch sử, ngày fallback ISO UTC giữ như baseline; không đổi dữ liệu quá khứ. Alerts chi tiết hiện tại không phải event log đầy đủ tại mọi thời điểm.

IssueId SHA256(opportunityUUID + code) lấy128bit, stable qua run/Worker restart; unique(opportunity,code). Reconcile có advisory lock, upsert cùng ID; lần đầu episode1, condition biến mất → resolvedAt/activefalse, tái xuất hiện → episode++. Không tạo issue thứ hai cho cùng loại/record. Worker đối soát các scope cấu hình; manager có nút scan scope; GET current không ghi state. Lịch sử thể hiện trạng thái tại lần scan gần nhất, không tự coi là điều kiện hiện tại nếu chưa scan.

Không có Notification inbox/read/dismiss, Web Push, PWA hoặc escalation mới. Phân biệt resolved condition và read notification được giữ cho Phase06. Contract AlertFinding gồm stable issueId/opportunityId/ownerId/stage/code/category/action/nextDate để future channel tái sử dụng. Giới hạn5.000 open/scope; vượt ngưỡng yêu cầu thu hẹp, không cắt âm thầm. Xem [tests](../operations/PHASE-05-TESTS.md).
