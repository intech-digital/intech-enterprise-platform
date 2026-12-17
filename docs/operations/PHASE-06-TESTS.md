# Kiểm thử Notification Platform — Phase06

Local synthetic,16/12/2026. Baseline trước sửa đã chạy lại74backendunit+73PostgreSQLintegration+25frontend PASS; Demo xác minh24customers/45opportunities/12accounts,56Salespaths,6Core+6Sales migrations. Giữ toàn bộ suite phase trước; không bỏ assertion bảo mật, không skip để có kết quả xanh.

## Phạm vi và bằng chứng

| Nhóm | Kết quả đã kiểm chứng / bằng chứng |
|---|---|
| NotificationRulesTests16 | Allowlist endpoint, privateIP/metadata/credentials/port/query/encodedpath rejection, safe payload/internal route, runtimeguard, policy không broadcast admin/viewer |
| NotificationPlatformTests11 | Real PostgreSQL; role/UUID/company/BU/currentauthorization, trùng tên/grants, concurrent scan, explicit baseline/no replay, read/readall isolation, resolve/recurrence, archived/terminal/draft exclusion, device binding/renewal/revoke/logout/redaction, providerstates, Retry-After/lease/terminal/manualambiguity/partialdevicefailure |
| NotificationProtocolTests8 | Actual library encryption/VAPID tới Kestrel127.0.0.1 riêng;201,404,410,429,503,400,302(no redirect),droppedconnection; internalretry tắt, encryptedbody không chứa opaqueIDplaintext,125s Retry-After |
| Vitest mới4 | Permissiondenied không tự prompt, externalPushManager không gọi khi chưa authorized, read có CSRF/không Salesmutation, logout unsubscribe và close-safe-notifications message |
| Browser P06-01 | Actual API/PG/Worker: policy initialize im lặng, fake device/preference, thay delayedcondition qua Sales, Worker tự scan, perrecipientinbox/outboxAccepted, currentcondition/readindependence, Sales navigation/resolve, unchangedscan dedup, recurrence, Worker processrestart, logout/userdifferent404 |
| Browser P06-02 | Manifest/icons/starturl/SW registration, actual safe cache keys, offlinefallback; unsupportedbrowser capability mô phỏng có kiểm soát |
| Browser mobile | Inbox/detail/settings, deniedpermission/installguide, no documenthorizontaloverflow; actual persisted API |

Kết quả cuối: **234 PASS, 0 FAIL, 0 SKIP**. Giữ đủ suite trước, thêm 42 test; không cộng lặp các lần chạy focused hoặc chạy lại. Kết quả được ghi trong [gate](PHASE-06.md) và `artifacts/phase06-test-summary.json`.

| Suite cuối | PASS | FAIL | SKIP |
|---|---:|---:|---:|
| Backend unit |90|0|0|
| PostgreSQL integration |92|0|0|
| Frontend Vitest |29|0|0|
| Browser health |2|0|0|
| Browser Core |2|0|0|
| Browser Sales/automation/notifications |19|0|0|
| **Tổng** |**234**|**0**|**0**|

Các kiểm tra ngoài số test: **PASS** locked restore/build, npm ci/typecheck/lint/build, npm audit (0 vulnerability), NuGet audit (0 vulnerability), source guard/Gitleaks, ba EF model không pending, SQL idempotent, nâng Foundation/Demo không mất dữ liệu, Worker smoke, hai CLI dry-run, publish không chứa cấu hình/khóa riêng, preservation. Một license finding cần review đã tồn tại từ trước: `xunit.abstractions 2.0.3` cung cấp license URL; không kết luận tự động rằng toàn bộ license đã được phê duyệt. **NOT RUN** Git history scan vì repository chưa có commit/HEAD; Gitleaks đã quét source có thể publish, gồm untracked files. **NOT RUN** remote GitHub Actions, UAT và push/thiết bị thật; **BLOCKED** S3 riêng.

## PWA evidence phải phân biệt

Manifest và serviceworker chạy thật trong Chromium; cache chỉ4reviewedstaticpaths. AuthenticatedAPI response và notification/report payload không có trong cache. Offline navigation trả trang tĩnh không dữ liệu; không tuyên bố offline inbox. Actual worker process restart giữ issue/inbox/device ciphertext và keyring; tests dùng private owned runtime files, không public test hooks.

Native Notification permission ở Chromium headless của môi trường này trả `denied` dù runner grant. Đã thử native PushEvent/DevTools delivery và chưa hiển thị được notification gốc. Không đổi security flags hoặc thêm app auth bypass để làm xanh. Thay vào đó controlled test gọi **handler thật trong service worker thật** với Event/extend-lifetime promise và display API mô phỏng riêng trong test runtime; vẫn fetch actual authenticateddetail200. Assert title/body/id/tag chính xác, internalclick đi đúng route; không mock business API. Kết quả này là **controlled handler simulation PASS**, không nativeOSdisplay/FCM/APNs/Mozilla delivery PASS.

Artifact `phase06-pwa-evidence.json` ghi nativepermission và nativeNotificationDisplay=NOT VERIFIED, externalPush/physicalDevice=NOT RUN. Mobile permissiondenied/unsupported capability cũng có phần mô phỏng, không suy ra danh sách thiết bị thật. HTTPSphysicalinstallation/backgrounddelivery/OSreadreceipt vẫn riêng.

## Lệnh và kiểm tra vận hành

```powershell
dotnet restore Intech.slnx --locked-mode
dotnet build Intech.slnx --no-restore
dotnet test Intech.slnx --no-build --logger "trx;LogFilePrefix=phase06-gate"
npm.cmd ci --ignore-scripts --prefix src/frontend/enterprise-web
npm.cmd run typecheck --prefix src/frontend/enterprise-web
npm.cmd run lint --prefix src/frontend/enterprise-web
npm.cmd test --prefix src/frontend/enterprise-web
npm.cmd run build --prefix src/frontend/enterprise-web
npm.cmd run test:browser --prefix src/frontend/enterprise-web
npm.cmd run test:core-browser --prefix src/frontend/enterprise-web
npm.cmd run test:sales-browser --prefix src/frontend/enterprise-web
npm.cmd audit --prefix src/frontend/enterprise-web --audit-level=high
node tools/audit-backend.cjs
node tools/check-repository.cjs
node tools/scan-secrets.cjs
node tools/verify-phase06-preservation.cjs
node tools/smoke-worker.cjs
```

EF has-pending-model-changes/idempotentscript cho3contexts, explicitFoundation/Demoupgrade2lần, no credentials/baseline mutation, CLI dryruns và publishprivateconfigguard cũng được ghi ở gate. CIdefinition thêm NotificationDbContext; **GitHub Actions NOT RUN**. Local tương đương không phải remoteCI đã chạy.

Lỗi ở các lần kiểm đầu được xử lý: Retry-After assertion dùng hai clock khác nhau/precision PG đã chuẩn hóa injectedclock; Kestrel protocol test kế thừa AllowedHosts localhost nên từ chối logicalhost synthetic, sửa testhost riêng; E2E dùng nhầm OpportunityDetail wrapper/phiên bản và selector link; Vitest query đọc trạng thái trước khi asyncresponse về; nativepermission limitation được ghi riêng phía trên. Có một lần build bị DLLlock vì test đang chạy; đã chờ test kết thúc rồi build lại, không broadkill/disable tests. Lần hồi quy browser trước cùng đạt18/19: click mô phỏng điều hướng thành công nhưng browser từ chối focus do không có thao tác người dùng thật. SW hiện xử lý lỗi focus riêng, vẫn giữ trang đã điều hướng; bài test tiếp tục kiểm URL thực tế. Test mobile phải chờ và mở detail thật, không còn nhánh bỏ qua khi API chưa trả về. Không coi các lần FAIL là skipped hoặc bỏ chúng khỏi lịch sử.

## Screenshots actual runtime

`artifacts/phase06-screenshots/`, synthetic only, không mật khẩu. Browsertest chụp sau login, trace/video tắt; helperlogin xóa input mật khẩu nếu lỗi. Đã mở ảnh desktopinbox/detail và mobilesettings để tự kiểm; không independent review hoặc fullWCAGapproval.

| Màn hình | Ảnh |
|---|---|
| Inbox/unread + shellbadge | [Desktop](../../artifacts/phase06-screenshots/desktop-notification-inbox.png), [unreadfilter](../../artifacts/phase06-screenshots/desktop-notification-unread.png), [mobile](../../artifacts/phase06-screenshots/mobile-inbox.png) |
| Detail/currentcondition | [Detail](../../artifacts/phase06-screenshots/desktop-notification-detail.png), [resolved](../../artifacts/phase06-screenshots/desktop-notification-resolved.png), [mobile](../../artifacts/phase06-screenshots/mobile-detail.png) |
| Settings/permission/installguide | [Desktop](../../artifacts/phase06-screenshots/desktop-notification-settings.png), [mobiledenied](../../artifacts/phase06-screenshots/mobile-settings.png), [unsupported](../../artifacts/phase06-screenshots/desktop-notification-unsupported.png) |
| Unauthorized/offline | [Denied](../../artifacts/phase06-screenshots/desktop-notification-denied.png), [offline](../../artifacts/phase06-screenshots/desktop-notification-offline.png) |
| Demo control/scope | [Controls](../../artifacts/phase06-screenshots/demo-notification-controls.png), [director explicitgrant](../../artifacts/phase06-screenshots/demo-director-explicit-scope.png) |

Demo initialized8actualsyntheticissues→16inboxitems/4authorizedrecipients, pushbaselinefalse/0deliveries; repeat scans và capture rerun không tạo trùng. Director không tự nhận vì thiếu explicitgrant; không sửa membership/password để làm đẹp ảnh. Ảnh có dữ liệu đại diện từ manager/sale trong disposableTestDB, tách khỏi Demo account preservation. Evidence `phase06-demo-runtime.json` ghi credential/manifestunchanged; businessbaseline tiếp tục24/45/12.

## Giới hạn

ActualexternalWebPush/ProductionSMTP/phoneinstall/backgrounddisplay/employee notification **NOT RUN**. Nativebrowser notification display **NOT VERIFIED do permissiondenied**. Protocolsink/fake không thay các mục đó. ActualS3 **BLOCKED**; fullCRM/Excel/filemigration/AIgovernance/ERP/UAT/productioninfra/security/performance/fullWCAG/remoteCI vẫn pending. Không chạy workflow legacy vì repository chỉ đọc;63hash/status không đổi. Không commit/push/merge/deploy/Phase07.
