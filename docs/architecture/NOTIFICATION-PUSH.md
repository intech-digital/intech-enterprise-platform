# Web Push, subscription và egress — Phase06

## Dependency đã chọn

Pin `Lib.Net.Http.WebPush`3.3.1 qua central package management/lockfiles. Package [NuGet](https://www.nuget.org/packages/Lib.Net.Http.WebPush/3.3.1), [source](https://github.com/tpeczek/Lib.Net.Http.WebPush), MIT; net6asset được .NET10 resolve, transitive `Lib.Net.Http.EncryptedContentEncoding`2.1.1 dùng runtime cryptography .NET, không thêm Portable.BouncyCastle cũ ở target này. [Security advisories upstream](https://github.com/tpeczek/Lib.Net.Http.WebPush/security/advisories) không có published advisory tại lần review16/12/2026; NuGet vulnerable audit cũng cần PASS. Đây không là bảo đảm không có lỗ hổng chưa công bố. Restore/build/protocol tests xác minh tương thích actual .NET10.

Candidate WebPush1.0.13 đã xem nhưng dependency Portable.BouncyCastle1.9.0/khác license MPL2 không phù hợp bằng lựa chọn MIT/native crypto hiện có. Không tự vá cryptography hoặc bỏ audit. License/version mới và provider Production cần owner/security review riêng.

## Runtime boundaries

Default Notifications:Transport=Disabled, WorkerEnabled=false. Chỉ owned loopback Test/Demo DB tên `intech_test_<32hex>`/`intech_demo_<32hex>` được SyntheticFake/Worker enabled. LocalSafety tiếp tục cấm External:WebPush.Enabled. Mode external/unknown bị startup từ chối. **Không actual external Web Push call** trong Phase06 Local.

`ProtocolPushTransport` dùng standards package tạo VAPID/encrypted aes128gcm payload; chỉ constructor synthetic + dedicated owned loopback sink port. Transport không đăng ký DI API/Worker để gọi provider bên ngoài. Logical endpoint push.example.invalid được kiểm tra, request cuối map thẳng127.0.0.1 cố định, UseProxy=false, AllowAutoRedirect=false, không DNS; chỉ POST tới sink. Tắt internal library AutoRetryAfter để Worker ledger kiểm soát retry. Integration tests dùng Kestrel loopback port ngẫu nhiên riêng, không mailbox/proxy dự án khác, không chứng minh delivery service remote.

## Endpoint và ownership

Registration endpoint allowlist giới hạn HTTPS443, không userInfo/query/fragment/control/percent-encoded path; canonical Uri.AbsoluteUri trước hash uniqueness. Chỉ các host/path được review:

- fcm.googleapis.com/fcm/send/ hoặc /wp/.
- updates.push.services.mozilla.com/wpush/v2/.
- web.push.apple.com/ với opaque path đủ dài.
- push.example.invalid/subscriptions/ chỉ synthetic.

Allowlist registration **không phải cho phép network egress**. Không generic fetch endpoint, không đổi arbitrary host/IP/port, không theo redirect, không cho private/metadata/localhost. Trước production cần approved provider scopes, DNS/IP public-address validation tại connect, TLS/egress firewall và actual provider compatibility test; chúng chưa được bật bằng một flag đơn giản.

Browser nhận HttpOnly SameSiteStrict device binding cookie ngẫu nhiên từ authenticated CSRF POST. Subscription liên kết UserId+SessionId+SessionVersion+browser-cookie hash+endpoint hash; endpoint đã gắn không được user khác hoặc trình duyệt khác chiếm qua GUID/payload. Renewal cần cùng owner/browser và If-Match; revoked endpoint không tự hồi sinh, cần PushManager unsubscribe rồi tạo mới. Client không gửi userId làm quyền. Keys p256dh65byte/uncompressedP256 validpoint, auth16byte base64urlcanonical, boundedinput. Response/list không trả endpoint/auth/p256dh/ciphertext. Name≤100ký tự,10active devices/user.

Endpoint/auth/key gói trong ASP.NET DataProtection ciphertext ở DB, key ring riêng Notifications không đổi Core cookie purpose. Windows DPAPI bảo vệ keyring; Linux private directory0700, file permissions và disk/keybackup cần operationalreview. Demo private `.local/demo` có ACL riêng từ runner. Keys VAPID random per synthetic environment nằm private push-keys.json ở directoryignore; chỉ publickey endpoint trả public portion, không privatekey trong bundle/API/log/ảnh/artifact. Protocol tests sinh key tạm trong RAM. Không in request headers/VAPID/privatekey khi testfail.

Logout server revoke subscriptions của session và clear protected material; expiry/revokedSession/sessionVersion mismatch chặn dispatch ngay. Frontend unsubscribe browser và gửi logoutmessage đóng displayed notification; failednetworklogout vẫn không coi là serverlogout thành công. Browser/account switch phải đăng ký mới; inbox không dùng localStorage. Perdevice và peruser pushpreferences độc lập; Inbox defaulton/Pushdefaultoff. Bật push không tự đăng ký remote hoặc tự xin permission.

## Payload và outcomes

Payload JSON chỉ `{version:1,id:<opaqueInboxUUID>}`. Không customer/projectname/value/contact/reportbody. SW hiện generic INTECH title/body và tag theo id; không nhận arbitrary URL. Click dựng `/notifications/{id}` cùngorigin. SW kiểm inboxAPI của session hiện tại trước show; loggedout hoặc userkhác404 không hiển thị. API/detail vẫn reauthorize.

| Provider outcome | Durable state |
|---|---|
|2xx|Accepted — không chứng minh hiển thị/đọc|
|404/410|Expired; revoke device, clear protectedsubscription|
|429/5xx|RetryScheduled, boundedbackoff+jitter, honor Retry-After|
|Other4xx/redirect|Failed; không followredirect|
|Timeout/connection/ACKunknown|Ambiguous; không automaticretry|
|Revoked/currentpermission/preference|Cancelled trước transport|

Push lease/attempt/manualretry dùng [module design](NOTIFICATION-PLATFORM.md). Không hứa exactly-once Web Push, không nhắc lại unchanged issue. Physicaldevice/backgrounddelivery/install và employee push **NOT RUN**, cần authorization/testmatrix riêng.
