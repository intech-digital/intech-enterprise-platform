# UI/UX, accessibility và PWA — Phase09

Theo DESIGN.md hiện hữu, giữ bố cục/màu/typography Legacy đã được người dùng yêu cầu. Không redesign hoặc đổiReact/MUI/route model. Kiểm actualsyntheticTestDB qua Chromium160.0.8195.19 desktop1440×1000 và Pixel7 viewport mobile; không realcustomer/employee data.

## Kiểm tra

6màn hình mỗi viewport: dashboard, customers, newopportunitydraft, reports, inbox, notificationsettings. Axe-core/playwright4.14.1 dev-only MPL2 (pinlock; khôngruntimebundle), tags WCAG2A/2AA/2.1AA. Final **12scans/0violations**; reports artifacts/phase09-accessibility-desktop.json/mobile.json. Incomplete color-contrast và aria-hidden-focus cần review thủ công; không suppressrule hoặc gọi fullWCAGPASS.

QA-03 fixed shared loadingstatus: name ở LinearProgress roleprogressbar, không gán aria-label cho genericStack. Vitest + fullaxe/browserretest PASS. Keyboard thực thi bằng automation: focus têncơhội→Tab rờiinput, editablevalue, saved/reload/failedpromotion/conflict và navigationdeny; không tuyên bố keyboardaudit toànapp hoặc screenreader certification.

Old23browserflows chạy lại: navigation/validation/dialog/requiredlabels/loading/error/empty/403-404/concurrency/restart/autosave/classification/report/retry/notification/offline/mobileoverflow. New3tests thêm accessibility, stored-XSSdraft text khôngthựcthi và nativepermissioncharacterization. Desktopnewform là dialog(h2), backgroundh1hidden là đúng; không sửaapp để thỏa harnessh1assumption.

Ảnh actualbrowser artifacts/phase09-screenshots/{desktop,mobile}-{dashboard,customers,draft,reports,notifications,notification-settings}.png. Đã tự xem desktopdraft/mobilecustomers: tiếngViệt/formlabels/cards/spacing/tealnav đúngbảnthiếtkế; khôngfullpagehorizontaloverflow. Desktopdrawerảnhfullpage cóbackgroundbảng dướiviewport, khôngmôphỏngsheetfullheight. Mobilelist dài cópaging; currency sốdài có thểwrap ở bảngdesktop, khôngfinancialvaluechange. **Self-review only**, không independentvisualreview/businessUAT.

## PWA evidence tách biệt

- Manifest/SWregistration/offline/staticcache4assets/currentauth/clicksafeURL: PASS existingP06browser.
- Controlled realSWhandler simulation: PASS oldtest, display/permissionstub chỉtestcontext, khôngproductionbypass.
- Newfreshprofile khôngstub: initial Notification.permission=denied; sau context.grantPermissions vẫndenied; showNotification khôngđượcgọi. artifacts/phase09-native-notification.json ghi limitation. Đây là reproducer, khôngnativeOSdisplayPASS.
- ExternalWebPush/FCM/APNs/Mozilla request: NOTRUN vàkhôngauthorized. PhysicalAndroid/iOSinstall/backgrounddelivery: NOTRUN. Viewport khôngđiệnthoạithật.
- UnsupportedPushManager/permissiondenied/installguidance/offline/sharedaccountcache/logoutsafe: PASS isolatedtests. HTTPSphone/OSpolicies/browserupdates vẫngate.

Accessibility/UIUAT cần người dùng/thiếtbịthật sau policy/infraapproval; không coi12automatedscans như WCAGcertificate.
