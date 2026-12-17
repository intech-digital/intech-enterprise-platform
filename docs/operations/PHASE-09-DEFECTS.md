# Defect register — Phase09

Ngày16/12/2026. Không phát hiện P0/P1 được tái hiện trong bounded Local assessment. Không suy rằng đã chứng minh hệ thống không có lỗ hổng. Bốn P2 đã sửa; một P2 scale limitation và hai P3follow-ups giữ mở. External/business blockers tách riêng, không gọi đã fixed.

| ID / mức | Module / vị trí | Reproduction, expected / actual trước sửa | Impact / fix | Regression / retest | Giới hạn |
|---|---|---|---|---|---|
| QA-01 / P2 / FIXED |Api/Core/CoreAdminEndpoints.cs ValidateUser|POST /api/core/users với memberships:[null] bằng director synthetic: expected400/no partial user, actual500. TRX phase09-defect-reproduce tái hiện độc lập|Array element bị dereference trước validation. Thêm null-element rejection trước scope loop|QualityAssuranceTests.Null_membership_element_is_validation_error_and_never_partially_creates_user; final PASS|Không thay quyền hoặc APIshape|
| QA-02 / P2 / FIXED |Sales/Automation/SalesNotificationSource.cs Recipients|Nhiều audience candidates: mỗi user gọi Actor/grants/resourcequery; query-count test vượt3. Expected bounded setreads, actualN+1|Worker phí truy vấn theo candidatecount. Resolve current resource scope rồi set-based user/membership SQL, Take501/limit500, role/saleowner/directorexplicitgrants giữ nguyên|QualityAssuranceTests.Notification_recipient_resolution* và toàn NotificationPlatformTests; final PASS|Không tuyên bố mọireport/notificationpath hếtN+1; perrecipientdevice/preference còn bounded|
| QA-03 / P2 / FIXED |Web/src/sales/shared.tsx QueryState|Axe loadstate: progressbar không name, genericdiv có aria-label prohibited; desktop/mobile QA report lưu finding|Chuyển aria-label lên LinearProgress thật, bỏ nhãn genericcontainer|shared.test.tsx + quality.spec.ts, final12route scans0violations; oldflows PASS|incompletecontrast/focus cần review riêng|
| QA-04 / P2 / FIXED |docs Phase08.1/companions, AGENTS/README|ReadUTF8roundtrip hợp lệ nhưng literals ASCII0x3F thay dấu Việt; PHASE08.1 có319 dấu hỏi, replacementU+FFFD0. Expected readableVN, actual lostcharacters|Khôi phục phần baseline từ .local/phase08-preserved, viết lại phần081 từ evidence/summary, không đổicounts/approval. Writes dùng Unicodeescapes/UTF8, không PowerShell ANSI pipe|Repositoryguard fatalUTF8/suspectedlostcharacters; corrected docs đọc lại; source backups retained|Không khôi phục bằng decodeguess; originalcorruptcopies ở .local/phase09-preserved|
| QA-05 / P2 / OPEN SCALE LIMIT |Api/Core/CoreAdminEndpoints.cs /users,/companies,/units|Source: unpaginated ToArrayAsync, users/memberships lọc visibility trongRAM. Expected boundedscoped directory API atscale; currentcontractarray|Không thấy dataexposure trong5roles/scope tests. Recommend scopedSQL+pagingversioned UI, testlargeidentitycatalog trướcdeploy|Source review + current authorization PASS; stressdirectory NOTRUN|Không sửa APIresponse/businessscope tùy ý; Localcapability vẫn tested, Production capacity chưaaccepted|
| QA-06 / P3 / OPEN REVIEW |BuildingBlocks/InfrastructureContracts.cs RedisConnection.PingAsync|Concurrent coldstart có thể nhiều ConnectAsync trước assignment, không có gate; chưa reproduceresourceleak|Recommend singleasyncinitializer/disposalrace test|Dependency outage/recovery PASS không thay concurrentcoldstart evidence|Không gọi verifiedsecuritydefect hoặc leak đãđo|
| QA-07 / P3 / OPEN REVIEW |Một số Core/Sales endpoint asyncqueries|RequestAborted chưa truyền đồng nhất; cancelled request có thể vẫn hoàn thànhDBread|Recommend cancellation propagation theo service boundary, giữ transactional semantics|Worker/gracefulcancel/lease recovery PASS; everyHTTPcancellation NOTVERIFIED|Không tự thêm retry/rollbackpolicy|

## Initial failures và retest

- phase09-reproduce:1PASS/5FAIL do shared recoveryharness stop/start container randomhostport làm cachedAPIendpoint cũ; lỗi cascading login/list không phải5independent productdefects. Chuyển recovery sang dedicated fixedloopbackport, markerrow/recovery test PASS. Không đổi runtimeguard.
- phase09-defect-reproduce:2FAIL độc lập đúng QA-01/02 trước fix; giữTRX.
- Accessibility lượt đầu2FAIL/1PASS với2ARIA rules QA-03; lượt kế1FAIL/2PASS vì harness giả định desktopdraft h1, thực tế dialogh2 hợp lệ. Sửa readinessselector theo modal, không bỏaxeassertion; final3QAnewbrowserPASS và old23PASS.
- Newunit loadingtest từng FAIL do selector chỉ tìmdiv trong khi MUIrender span; sửa assertion kiểmprogressbaraccessible name/no unnamed genericrole. Final30VitestPASS.
- Initial preflightpsql chạy khi existingDBstartingup: thêm boundedTCPpg_isready, khôngreset.
- Ghi PASS/FAIL theo suite cuối và giữinitialTRX/artifacts riêng; không cộng reruns vào318uniquePASS.

## Không phải defect đã được phép sửa

10businesschecks/quarantine6customer7opportunity; actualcredentialactivation; fullCRM/nativeExcel/AIgovernance; actualattachmentpromotion/Productionstorage; realSMTP/WebPush/phoneUAT; ERP07; remoteCI; crosshostkeys/infra/UATapproval. NativeChromiumpermission limitation được tái hiện, không thêm appbypass. FullDemo oldfingerprintFAIL giữ nguyên; newcontrolledbaseline không xóa lịch sử FAIL.

[Security](PHASE-09-SECURITY.md), [tests](PHASE-09-TESTS.md), [risks](SALES-RISKS.md).
