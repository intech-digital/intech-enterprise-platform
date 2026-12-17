# Notification Platform — Phase06 Local

## Ranh giới module và model

`Intech.Notifications` là module trong Modular Monolith hiện hữu, một API và một Worker. Module có NotificationDbContext/schema `notifications`; dùng Core UUID/user/session/membership/org/audit bằng FK và references excluded from migrations. Không duplicate Sales alert issue, organization, credentials hoặc report outbox. `INotificationSource` là adapter contract cho nguồn nghiệp vụ; Sales triển khai `SalesNotificationSource`. Future HR/Projects/Technical có thể thêm adapter sau khi có use case, chưa triển khai các module đó.

| Entity / bảng | Dữ liệu và constraints chính |
|---|---|
| NotificationPolicy / policies | Company/BU unique nulls-not-distinct, creator Core FK, enabled, scan interval, categories/roles, push flag, initialized/checkpoint, version |
| IssueCursor / issue_cursors | PK policy+issueUUID, episode đã quan sát; checkpoint không nhân bản business issue |
| NotificationEvent / events | SourceModule/SourceId/Occurrence unique; business resource reference, category/code, policy, createdAt, processing lease/attempt/state |
| NotificationInbox / inbox | Unique event+userUUID, readAt/version; FK event và user |
| NotificationPreference / preferences | Unique user, inbox/push/category preference/version |
| PushDevice / subscriptions | User/session FK, sessionVersion, endpointSHA256 unique, browser binding hash, ciphertext subscription, name/preference/revokedAt/version |
| PushDelivery / deliveries | Outbox push unique inbox+device; FK inbox/device, lease/token/state/attempts/retryAt |
| PushAttempt / delivery_attempts | Unique delivery+number, started/finished/state/safe code/correlation UUID |

Foreign keys chỉ tham chiếu dữ liệu owner; resource reference tới Sales qua typed contract thay vì module Notifications ghi bảng Sales. Danh tính không dựa display name. Entity state/version và indexes claim/pagination được migration tạo thật. Không purge history hoặc xóa historical inbox khi resolve; retention chờ duyệt.

## Alert → occurrence → inbox

```mermaid
flowchart LR
  S[Sales data] --> A[AlertEngine detector chung]
  A --> I[reporting.alert_issues ID + episode]
  I --> C[Policy cursor + unique event]
  C --> W[Existing Worker claim]
  W --> R[Current recipient authorization]
  R --> B[Inbox per recipient]
  R --> D[Push outbox per device]
  D --> T[Transport + attempt ledger]
```

Luật phát hiện giữ [SALES-ALERTS](SALES-ALERTS.md): delayed handling, overdue follow-up/closing, due và stale. Notification policy mặc định chỉ `over`; có thể chọn `due`/`stale` bằng cấu hình typed. Nhóm thiếu plan/evaluation không tự thành policy push, không thêm escalation/classification threshold hoặc reminder. Draft không phải Opportunity; archived/terminal bị detector loại. Reconcile nay lấy advisory lock trước khi đọc current conditions để tránh scanner cạnh tranh ghi state cũ.

AlertEngine issue UUID ổn định và episode tăng khi resolved→active. Notification event unique(module,issue,episode), inbox unique(event,recipient), delivery unique(inbox,device). Quét lặp issue không đổi không tạo event/inbox/push mới. Chính sách company và BU chồng nhau: BU policy enabled có ưu tiên cho record thuộc BU; constraints vẫn ngăn event trùng. Việc thay policy/recipient không tự broadcast lại historical occurrence.

Baseline không chạy ngầm khi startup/migration. Policy mới chưa InitializedAt thì Worker không tạo sự kiện. Manager có quyền dùng workflow synthetic rõ ràng: mặc định quan sát im lặng tất cả issue hiện tại; sau đó chỉ lần mới/recurrence. Tùy chọn review có thể đưa tối đa200issue hiện tại vào inbox, không push mặc định; API chỉ cho includePush khi explicit SyntheticFake, không external. Initialize idempotent, không làm lại history khi chạy lần hai.

Policy interval30–3600giây, default60; Worker polling5giây dùng checkpoint PostgreSQL, không chỉ timer trong RAM. Tối đa100policy,500candidate recipients,5000resources/issues per scope,10active devices/user. Vượt ngưỡng từ chối thay vì cắt âm thầm dữ liệu nghiệp vụ. Cần review scalability trước Production. Các lần resolved rồi recur giữa hai scan chỉ quan sát state/episode đã được AlertEngine persist; không tuyên bố event sourcing mọi thay đổi tại mọi thời điểm.

## Giao dịch và failure

Nguồn issue commit độc lập trước transaction Notification, nên failure tạo inbox không rollback/làm mất underlying issue. Cursor+event cùng transaction; thất bại Notification được scan lại từ issue persisted. Worker claim event bằng FOR UPDATE SKIP LOCKED, lease2phút/token/version, tối đa3claim sau crash. Inbox và delivery work commit trong cùng transaction. Không network bên trong transaction tạo inbox. Processing lease hết có thể recover; lỗi xử lý được giữ Failed, hiển thị trong policy event history; không giả thành success. Local hiện cần vận hành review Failed event, chưa có bulk replay tự động.

Delivery claim/attempt persist trước transport. Lease1phút, lease expired → Ambiguous, không tự gửi lại. Backoff/jitter được trích thành `BuildingBlocks.DeliveryReliability`, email Phase05 vẫn dùng cùng công thức30×2^(attempt−1), trần1800s+jitter0–15s. Retry-After phù hợp được ưu tiên nếu dài hơn backoff; >7ngày chuyển Failed để review. Tối đa5autoattempt,10total khi owner manualretry; Ambiguous cần xác nhận có thể gửi trùng. Kết quả Accepted/Expired/RetryScheduled/Failed/Ambiguous/Cancelled được lưu, một thiết bị lỗi không ngăn các thiết bị khác.

## Ma trận người nhận và truy cập

| Vai trò | Nhận thông báo | Quản lý policy |
|---|---|---|
| sale | Chỉ opportunity OwnerId của mình + active explicit company/BU grant | Không |
| manager | Opportunity trong explicit company/BU grant | Trong scope được cấp |
| director | Chỉ explicit company/BU grant cho Notifications; không suy từ global Sales read | Core director hiện có cho phép quản lý scope active |
| admin | Không tự nhận business notification | Trong scope được cấp |
| viewer/inactive | Không nhận; inbox/detail không mở | Không |

Đây là policy bảo thủ Local, không phải owner-approved business escalation. UUID dedup dù memberships chồng nhau hoặc display name trùng. Creator quản lý policy không đồng nghĩa recipient. Demo director chưa có grant nhận Notifications thì không có inbox riêng; review bằng manager có scope, không tự sửa memberships để làm đẹp Demo.

Mỗi API inbox/detail/read/read-all/delivery history xét UserId và current resource authorization. Sale bị reassign sang owner khác hoặc người dùng mất scope/role/active sẽ không mở historical notification; deep link vào Sales vẫn qua quyền Sales hiện có. Mark-all chỉ inbox của requester còn quyền và phù hợp bộ lọc category/read/VNdate trên mọi trang. ReadAt update idempotent, không resolve AlertIssue. Detail kiểm current condition trực tiếp từ detector, không coi read là solved. Historical inbox vẫn tồn tại khi condition hết, có episode để phân biệt recurrence.

Trước push: recheck policy enabled/categories/roles/current creator management, recipient resource/active/grants/preferences, device owner/session/sessionVersion/revocation. Logout hoặc account switch không nhận payload của user trước. Không transaction quyền xuyên SMTP/push; thay quyền ngay sau kiểm vẫn là consistency window cần operational/security review trước Production.

## Báo cáo và phase tiếp theo

Đã review StructuredReport/snapshot Phase05: snapshot read luôn xét current recipient scope/stamp; không duplicate formulas. Phase06 **không tự phát report-ready/push mọi report**, vì chưa có policy report notifications được duyệt; mandatory scope overdue/delayed được thực hiện. Generic resource contract có chỗ mở rộng khi được phép. Không ERP/Phase07 trong phase này.

Xem [Web Push](NOTIFICATION-PUSH.md), [PWA](NOTIFICATION-PWA.md), [API/UI](../operations/NOTIFICATION-API.md) và [gate](../operations/PHASE-06.md).
