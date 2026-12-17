# Demo Notifications và hướng dẫn thiết bị

## Local profile

Project `C:\Intech_2026\intech-enterprise-platform`; dùng Demo PostgreSQL ownedUUID/volume/cổng55433, không Foundation hoặc legacy. `demo.cjs start` phục vụ API5182/Web5183 và Worker hiện hữu. SyntheticFake notifications/reporting explicit enabled; ordinary Development vẫn Disabled. Không SMTP/push/ERP/AI/MQTT thật.

```powershell
dotnet restore Intech.slnx --locked-mode
dotnet build Intech.slnx --no-restore
node tools/upgrade-local-schema.cjs --demo
node tools/demo.cjs start
```

Upgrade notifications additive tường minh, không appstartup migration. DemoSetup CLI preserve credentials/source/account/data; private VAPID keys tạo random một lần ở `.local/demo/push-keys.json`, keyring riêng, không in/commit. Login xem trực tiếp private manifest; không paste mật khẩu lên chat. Tài khoản chưa từng review phải đi qua forced password change như Core, không reset sẵn có. Password đã đổi lưu marker riêng và changedPassword đã provision từ trước.

Mở http://127.0.0.1:5183/notifications/settings bằng manager ISV hoặc INSTI có scope. Tạo policy theo company/BU, interval≥30s, defaultover và allowedroles. Bật policy chưa đủ để replayalerts: chọn “Khởi tạo baseline synthetic”. Mặc định ghi nhận im lặng hiện trạng; tùy chọn thêm≤200currentissue vào inbox để review, pushfalse. Reinitialize/rerun/scan không nhân bản sameoccurrence. Không sửa businessrecords chỉ để làm Demo; baseline review lấy điều kiện actualsynthetic đã có. Các test thay đổi Sales chỉ trong disposableTestDB.

Inbox ở http://127.0.0.1:5183/notifications/; detail/currentcondition/read/filter/linkSales thực. Settings có nút scan và policy event history. Đăng ký “thiết bị kiểm thử” lưu validkeys/endpointsynthetic qua API, không gọi remotePushManager; bật peruserpush+perdevice+policypush khi cần testnewoccurrence. AcceptedFake không chứng minh OSdisplay. Existing directorglobalCore không tự nhận nếu thiếu explicitgrant; không tự thêm grant để có dữ liệu.

Stop chỉ `node tools/demo.cjs stop`, runner kiểm processDLL/manifest/containerlabels; không deletevolume/reset/thu hồi account. Migration artifacts ghi số lượng/matchingboolean, không credentials/hash/rows. Demo phải giữ24customers/45opportunities/12accounts/9stages/quotes64/cares30/targets216/history315. New notifications tables không tính vào baseline Sales.

## Physicaldevice và actualpush — chưa chạy

Không dùng link127.0.0.1máy tính trên điện thoại rồi gọi là connectivityPASS. Hiện API chỉ loopback; không tự bindLAN/tunnel/deploy hoặc tắtTLS. Để test thật cần owner cho phép môi trường HTTPSsynthetic riêng, certificate/domain/trust, controlledprovider egress, VAPIDcustody/rotation và testaccounts. Chưa làm những bước này trong Phase06 Local.

Khi được phê duyệt, checklist operator cần thực hiện:

1. Xác minh originHTTPS, scope/manifest/icons/installcriteria và cookieSecure/CSRF; xác nhận không có data thật.
2. Android Chrome supportedversion: explicitinstall, explicitpermission, registerPushManager từ chínhdevice, verifyownership; background/closedapp/lockscreen/restart và revokedpermission.
3. iPhone/iPad supported iOS/Safari: Add to HomeScreen, mở standalone, explicitpermission; testOSbackground/quota/focus/lowpower behavior. Không suy từ desktopemulation.
4. Approve providerallowlist/DNS publicaddress/connect-time/TLS/firewall/outboundaudit. Adapteractualprovider chỉ được bật sau code/configreview riêng; Local guard hiện từ chối Externalmode.
5. Synthetic delayedcondition trên disposablebusinessrecord; recordevent/inbox/deliveryID; phân biệt provideraccepted/OSdisplay/click/markread. Verifyunknownuser/revokedgrant/logout/revokeddevice, no sensitive lockscreencontent.
6. Đăng xuất/thu hồi và confirmkhông nhận tiếp; lưu bằng chứng không secret, businessowner UAT, đầy đủ thiết bị/browser/OSversions. Không ghi physicalinstall/backgrounddeliveryPASS nếu chưa có evidence.

Các mục thực tế trong phase này chỉ browserdesktop/mobileviewport, localmanifest/SW, controlledpushsimulation và protocolsink. ProductionWebPush/employeephones/ProductionSMTP/ERP vẫn NOT RUN.
