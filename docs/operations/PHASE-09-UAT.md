# Checklist UAT tiếng Việt — Phase09

**Business UAT NOT RUN/PENDING.** Agent chuẩn bị checklist và Demo synthetic, không ký thay chủ nghiệp vụ. Dùng tài khoản giả đã có, không actualMigration employees. DemoWeb http://127.0.0.1:5183, login /login, API http://127.0.0.1:5182/health/ready. Credential giữ riêng .local/demo/manifest.json/marker hiện hữu, khôngin/upload. Không đổi/resetmật khẩu để tiệnreview. Trước testmutation cóảnhhưởngbaseline, ưu tiên disposableTestdataset hoặc đượcownerđồngý; Demo đang giữ24/45/12.

Kết quả thực tế để trống “Chưa thực hiện”; người thử điềnPASS/FAIL/PENDING, feedback và ngày/role. AutomatedPASS ởQA khôngđiềnthayUAT.

| ID | Role / điều kiện | Bước kiểm thử | Kết quả mong đợi | Thực tế | Status | Phản hồi |
|---|---|---|---|---|---|---|
| UAT-01 |Director, tài khoảnsyntheticactive|Đăng nhập, xemorg/users, thửselfadminmutation, logout|Quản trị userkhác đúngquyền; khôngtựnângquyền; logoutmấtphiên|Chưa thực hiện|PENDING|—|
| UAT-02 |Admin cóexplicitcompanygrant|Xem/sửausernon-director, thửdirector/crosscompanyscope|Chỉ trongscope; reset/activatecókiểmquyền; unauthorizedbịchặn|Chưa thực hiện|PENDING|—|
| UAT-03 |Manager đúngBU/company|Xemkhách,cơhội, targets/reports; thửCoreadmin|Businessscoped; Coreadminbịchặn|Chưa thực hiện|PENDING|—|
| UAT-04 |Sale cóownerUUID|Tạokhách, sửaowned, tìm/filter/page, thửrecordkhácowner/crosscompany|Validation/duplicates rõ; writesowned; readsđúngscope; crosscompanydenied|Chưa thực hiện|PENDING|—|
| UAT-05 |Viewer grantedscope|Đọcdashboard/customer/opportunity; thửmutation/upload/targets|Chỉđọc; khôngtựnângscope/write; lỗiquyềnrõ|Chưa thực hiện|PENDING|—|
| UAT-06 |Sale, customerhợplệ|Tiếpnhậnmới→theo→khảosát→báogiá→chămsóc→thươngthảo→chờxácnhận→trúng|Intakeimmutable, đủprerequisite, money/date/historyđúng|Chưa thực hiện|PENDING|—|
| UAT-07 |Sale/Manager|Thêm2quoterounds; sửa/archive round; hoànthànhcare; xóanextaction|Latestpositivequoteđúngordinal, nextdateclear, historygiữ|Chưa thực hiện|PENDING|—|
| UAT-08 |Manager, terminalrecord|GhiMất/khôngtheo; correction/reopencóreason; sale thửreopen|Reason/quyền/transitionđúng; khôngoverwritehistory|Chưa thực hiện|PENDING|—|
| UAT-09 |Sale, formpartial|Nhậpnháp, đợisave, refresh/restart, mấtmạng, mở2tabconflict, thửpromotethiếu|Nhápgiữnộidungđãsave; unsavedwarning; conflictgiữtext; khôngKPItrướcpromotion|Chưa thực hiện|PENDING|—|
| UAT-10 |Sale/Manager|ChọnGấp/Tiềmnăng/Chưagấp, filter/pipeline, historicalnull|Classificationđộc lậptheo/bo; khôngthresholdẩn|Chưa thực hiện|PENDING|—|
| UAT-11 |Manager/Director|Đổi tháng/năm/company/BU/owner, xemtargets/actual/YTD/winrate/newness|Côngthức/đơnvị/ngàyVNđúng; currentpipelinekhácresultsperiod|Chưa thực hiện|PENDING|—|
| UAT-12 |Manager, reportingSyntheticFake|Cấuhìnhnhiềugiờ/ngày/recipient/CC/blocks; previewkhôngsend; disabledschedule|Scopedpreview/clearrecipient; khônggửimailthật; retriesfake cóhistory|Chưa thực hiện|PENDING|—|
| UAT-13 |Sale/Manager, delayedissue|Xemcảnhbáoover/due/stale, cậpnhậtwork, resolve/recur|Điềukiệnkhớp; readkhôngresolve; khôngduplicateoccurrence|Chưa thực hiện|PENDING|—|
| UAT-14 |Sale, inbox/deviceSynthetic|Read/unread/readall; logout/chuyểnaccount; permissiondenied/offline|Inboxpersist/scoped; cachekhônglộuserkhác; guidinstallkhônggiảOSpush|Chưa thực hiện|PENDING|—|
| UAT-15 |Desktop/mobilekeyboard|Tab/focus/forms/dialog/error/longVN/money/date/overflow|Đọc/nhậpliềnmạch, khôngmấttext, nhãnrõ|Chưa thực hiện|PENDING|—|
| UAT-16 |Admin/Director transfer|ExportscopedJSON, previewsyntheticcustomer, duplicate/errorcase|KhôngactualPIIupload, khôngreset/fullrestoreẩn|Chưa thực hiện|PENDING|—|

## Tóm tắt sáu yêu cầu cho quản lý

| Yêu cầu | Có thể review Local | Chưa nghiệm thu |
|---|---|---|
| REQ-01 lưu nháp |Tựlưu/khôiphục/conflict/promote cóbảovệ|Retention/shareddevice/full offline durability|
| REQ-02 phân loại |Gấp/Tiềmnăng/Chưagấp, historicnull|Businessdefault/ưu tiên cầnchốt, khôngtựđổialertthreshold|
| REQ-03 báo cáo |Preview/scopedrecipient/blocks/durablejobs/retryfake|RealSMTP/secretcustody/schedulepolicy/businessformula sign-off|
| REQ-04 ứng dụngmobile |Responsiveinbox/PWAmanifest/offlineguide|Android/iOSinstall/HTTPS/OSnative display|
| REQ-05 cảnhbáo |Durableissue/inbox/dedup/read≠resolve/scoperecheck|ExternalWebPush/deliveryOS/recipientescalation/retention|
| REQ-06 ERP |Danh sách contract/dependency đểownerchốt|DEFERRED; chưaAPI/auth/schema/sandboxapproved|

Quyết định vẫn cần:10migrationbusinesschecks/quarantine, actualidentityactivation/custody, actualattachmentmigration, fullCRM/nativeExcel/AIgovernance và UATsign-off. Không bắtđầuPhase10/cutover từ checklistnày.
