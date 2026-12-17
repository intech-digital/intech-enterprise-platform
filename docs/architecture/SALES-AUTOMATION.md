# Worker, lịch bền vững và outbox — Phase 05

## Ranh giới và mặc định an toàn

Một Intech.Worker hiện hữu dùng cùng module Intech.Sales; không tạo microservice/project/layer rỗng. Reporting namespace và schema reporting do SalesDbContext sở hữu vì use case đọc Sales và giao dịch cùng DB; Core user/org/audit được tham chiếu, không nhân bản. Notifications/PWA/ERP chưa triển khai.

Development mặc định Reporting:WorkerEnabled=false và Transport=Disabled. Chỉ Test/Demo + loopback database `intech_test_<32hex>` hoặc `intech_demo_<32hex>` được bật xử lý. API/Worker validate startup; mode lạ bị từ chối. SyntheticFake không gọi mạng. LocalSmtpSink cần host127.0.0.1, port1024–65535, SinkOwned=true và DB synthetic. Không dùng SMTP production/employee email; mọi đích là UUID@example.invalid. Sink tích hợp trong test dùng TcpListener loopback riêng, không tái sử dụng mailbox/container khác.

## Lịch và claim

```mermaid
flowchart LR
  C[Typed configuration] --> S[Evaluate VN current hour]
  S --> R[Unique configuration + slot run]
  R --> G[Claim run with lease]
  G --> T[RepeatableRead generation transaction]
  T --> P[Immutable recipient snapshot]
  T --> O[Durable delivery outbox]
  O --> D[Claim delivery + persist attempt]
  D --> A[Recheck current authorization]
  A --> E[Transport adapter]
  E --> H[Delivery and attempt history]
```

Timer 5giây chỉ đánh thức polling; PostgreSQL giữ slot/run/claim/status. Slot Asia/Ho_Chi_Minh có ngày+giờ+offset, unique(configurationId,slot), INSERT ON CONFLICT chống hai Worker enqueue trùng. Ngày1=thứhai,7=chủnhật. Enable lưu activatedAt; không chạy slot bắt đầu trước activation. Restart trong giờ hợp lệ có thể tạo slot giờ hiện tại nếu chưa có; không quét/replay các giờ/ngày cũ. Bật giữa giờ bắt đầu từ slot hợp lệ sau đó. Đây là đề xuất Local về missed-slot/catch-up, không là phê duyệt nghiệp vụ Production.

Yêu cầu chạy thủ công và audit được commit cùng transaction. Nếu audit không ghi được, run mới rollback và Worker không thấy công việc chưa được ghi nhận. PostgreSQL test có fault injection vào audit để xác minh tính nguyên tử này.

Claim dùng FOR UPDATE SKIP LOCKED, token UUID và version/fence. Run lease2phút, tối đa3lần claim generation khi lease cũ hết; delivery lease1phút. Snapshot/outbox/run.Generated commit cùng transaction, generation tách hoàn toàn network. Run frozen definition/version và kỳ từ slot/createdAt, không đổi kỳ khi restart sang tháng mới. Lỗi tạo báo cáo có Failed và safe errorCode, không nuốt thành success. Mỗi vòng tối đa100 lịch,4 generation,20 dispatch; phạm vi report/recipient có giới hạn riêng. --once phục vụ test owned environment; --smoke kiểm lifecycle tắt reporting. Cancellation trước commit giữ durable state/lease cho lần sau.

## Delivery và retry

| State | Ý nghĩa và xử lý |
|---|---|
| Pending | Outbox đã commit, chưa claim |
| Processing | Claim + attempt đã persist trước external call |
| Sent | Transport chấp nhận; không chứng minh inbox thật đã nhận |
| RetryScheduled | Lỗi tạm thời được transport phân loại rõ; NextAttemptAt bền vững |
| Failed | Rejected hoặc đạt giới hạn; có visibility, cần người có quyền xem/thử lại |
| Ambiguous | Có thể đã gửi nhưng không có ACK, crash/lease hết/cancellation trong dispatch; không tự gửi lại |
| Cancelled | Quyền hoặc cấu hình không còn phù hợp, không gọi transport |

Stable deliveryUUID, unique(run,recipient,channel), snapshot unique(run,recipient), attempt unique(delivery,number); run gắn slot unique. Mỗi attempt có timestamp/correlationId/safe errorCode, không log body/secret/exception message. Run aggregate cập nhật dưới row lock để nhiều recipient hoàn tất đồng thời không tạo stale write.

Retryable dùng 30s ×2^(attempt−1), trần1800s + deterministic jitter0–15s; tối đa5 attempt tự động. Manual retry chỉ manager/admin/director đúng scope, If-Match, audit, tổng tối đa10; Ambiguous bắt buộc xác nhận nguy cơ gửi trùng. RetryScheduled có thể đưa về Pending có kiểm soát. Không retry Sent/Cancelled. Manual retry snapshot cũ vẫn recheck config version/quyền trước khi gửi.

Trước send: requester active/manage, configversion hiện tại, recipient active/role/org scope và authorizationStamp, vẫn còn trong resolved recipients. Thu hồi quyền sau generation hủy delivery. SMTP DATA được ghi nhưng ACK mất → Ambiguous. Lease Processing hết cũng Ambiguous, đóng attempt cũ, không đoán “chưa gửi”. Adapter có Message-ID ổn định nhưng không hứa SMTP exactly-once. Lỗi mạng chưa được adapter phân loại rõ cũng được giữ Ambiguous theo hướng bảo thủ.

Transport contract IReportEmailTransport/EmailEnvelope/TransportResult không chứa business calculations. Vietnamese MIME HTML UTF8/base64 và encoded subject; no AUTH/real credential provisioning. Test sink kiểm cả 250 ACK và mất ACK. Provider SMTP thật/TLS/credentialvault, production monitoring/SLA, retention/cleanup, operator recovery policy cần phase vận hành được duyệt; chưa kiểm chứng Production.

Xem [hợp đồng báo cáo](SALES-REPORTING.md), [migration](../operations/SALES-MIGRATION.md) và [test/evidence](../operations/PHASE-05-TESTS.md).
