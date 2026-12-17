# Rủi ro và quyết định pending Phase03

## Cập nhật Phase08 — actual data, không đóng các gaps trước

| ID | Bằng chứng / quyết định còn thiếu |
|---|---|
| MIG-SOURCE |Read-only actual Redis verified,60reads snapshot cuối, no mutation. SCAN availability là quan sát cụ thể; ACL quyền ghi không được test hoặc tự nâng|
| MIG-CONSISTENCY |Known keys captured +two-pass/checksums/watermarks; live extraction không có transactional snapshot. Provider export/freeze/provenance và fullDR acceptance còn thiếu|
| MIG-MAPPING |78blockingchecks gồm BU/company/owner/customer FK/missingtimestamps,33reviewchecks creatorlabels/privilegedscope; không phải78records hỏng. Chưa approved dispositions, không tự normalize hoặc weaken constraints|
| MIG-ENGINE |Staging/checkpoint/resume/rerun/backup chạy thật; generalized Legacy transform và application import còn PARTIAL. Không dùng fixture-only importer24/45/12 cho actual19/20/12|
| MIG-IDENTITY |12scryptformatvalid, private export authorized; actual credentials/roles/activation chưa nhập. Không realemployee login/HMAC sessions/globalBGDgrant; cần custody/mapping/activation approval|
| MIG-FILES |5filebytes valid protected,1orphan không xóa; actualS3 upload/retrieval/recovery BLOCKED. Fake contract không thay provider acceptance|
| MIG-CONFIG |5configdocs protected,0enabledlegacy schedules observed; target runtime config promotion chưa làm. SMTP ciphertext custody, names→UUID, cfg/app/targets/templates/blocks/careDone/AI governance còn pending|
| MIG-PARITY |CRM preview và limited redacted reconciliationXLSX roundtrip PASS; full CRM application restore/Excel templates/actual KPI financial reconciliation chưa verified|
| MIG-RECOVERY |Migration PostgreSQL protected backup→newDB43tables PASS. Same Windowsidentity/keyring; cross-host key recovery/escrow/retention/RPO/RTO/objectbackup chưa verified. Rollback sau newtargetwrites chưa có reverse migration|
| MIG-CUTOVER |Không writers freeze/cutover hoặc activate schedules. Cần owner approvals, consistent snapshot, full reconciliation/S3/identity/UAT/security/ops sign-off; chưa Production readiness|
| ERP-07 |Phase07 DEFERRED vì thiếu owner/API/auth/schema/sandbox; không PASS, không renumber. Phase09 chưa bắt đầu|

[Gate](PHASE-08.md), [quality register](MIGRATION-QUALITY.md), [backup/runbook](MIGRATION-BACKUP-ROLLBACK.md). Giữ S3/AI/ProductionSMTP/WebPush/phoneUAT/remoteCI/infrastructure/security/performance/fullWCAG blockers. Legacy/source Redis không bị sửa; Foundation/Demo không nhận dữ liệu thật.

## Cập nhật Phase06 — Notification Platform

| ID | Hiện trạng / quyết định còn cần duyệt |
|---|---|
| NTF-RECIPIENT | Sale owner-only; manager scoped; director cần explicit grant; admin/viewer none. Là đề xuất Local, chưa phê duyệt escalation/broadcast business |
| NTF-BASELINE | Initialize explicit synthetic; default suppress current historical issues. Include current ≤200 để review, no push mặc định. Không reminder tự động hoặc replay toàn bộ history |
| NTF-RETENTION | Inbox/events/attempt history không tự purge. Retention, administrator visibility, device reassignment và data residency chờ review |
| NTF-DELIVERY | Fake/protocol sink khác remote provider acceptance, OS display và user read. External Web Push/phone install/background delivery NOT RUN |
| NTF-EGRESS | Registration host/path allowlist không là egress permission; API/Worker cấm external mode. Provider/TLS/connect-time DNS/IP firewall/security review cần trước actual push |
| NTF-KEYS | Demo VAPID/keyring private, endpoint/auth encrypted in PostgreSQL, Windows DPAPI. Rotation/backup/key custody/multi-host/Linux protected-at-rest cần operational review |
| NTF-RELIABILITY | Durable slot/cursor/events/inbox/outbox/leases, ambiguity held, bounded retries; Failed events có visibility, chưa bulk replay/operator recovery UI. Không hứa exactly-once |
| NTF-SCALE | Local bounds100policies/500recipient candidates/5000resources/issues/10active devices. Chưa benchmark lớn hoặc SLA/alerting Production |
| NTF-PWA | Static-only offline surface; inbox cần mạng/current auth. Mobile viewport và controlled push không chứng minh physical Android/iOS behavior/fullWCAG |
| NTF-REPORT | StructuredReport/snapshot authorization đã review; report-ready notifications/push chưa bật vì chưa policy, không duplicate formulas |

Giữ nguyên gaps S3 actualruntime BLOCKED; full CRM import/restore, Excel parity, filemigration, AI governance, Production SMTP/push, ERP contract/API, UAT, remoteCI và infrastructure/security review. Phase06 không đóng các gap này. Dừng gate Phase06, Phase07 chỉ là readiness contract sau review, chưa triển khai.

## Cập nhật Phase05 — 16/12/2026

| ID | Hiện trạng / quyết định còn cần duyệt |
|---|---|
| DRAFT-01 | Owner-only Local, kể cả admin không xem nháp người khác; retention/adminvisibility/cross-device policy pending. Không tự purge; chưa có unsaved newcustomer/file autosave |
| CLASS-01 | Nullable single selection urgent/potential/not_urgent; record cũ null. Chưa có sorting ưu tiên/escalation/threshold theo classification |
| REPORT-01 | Typed config/blocks/roles/UUID/CC/templates/preview/manual/history/retry đã có và tested; CC là scoped copy riêng, không header copy report người khác. Owner cần duyệt cách CC và formulas/templates |
| SCHED-01 | Current-hour-only/no historical replay, activation từ slot sau khi bật giữa giờ. Missed-slot/catch-up/SLA/retention pending; Development tắt, synthetic Demo/Test explicit |
| SEND-01 | Fake và dedicated loopback sink PASS; SMTP employee/Production NOT RUN. Accepted không chứng minh inbox. Ambiguous giữ chờ manual duplicate acknowledgement; không hứa exactly-once |
| SCALE-01 | Bounded100config/500recipient candidates/5000records per scope; reject vượt ngưỡng, không silent truncation report. Chưa benchmark Production, chưa operational alerting/SLA |
| AUTH-REPORT | Recheck quyền trước gửi và snapshot read; quyền đổi có thể cancel delivery/refuse snapshot. Không transaction authorization với SMTP; cần duyệt privacy/retention/historical access |
| ALERT-01 | Detector chung/threshold/stableissue/resolve/recurrence có thật; chưa Notification inbox/read/dismiss/PWA/push/escalation. Lịch sử là lần scan, không event log liên tục |
| FILE-01 | Actual S3 vẫn BLOCKED; chỉ fail-closed và fake adapter tests. Không dùng storage/credentials dự án khác |
| LEGACY-01 | Full CRM restore/import, Excel parity, legacy file migration còn gap; không tự map tên legacy mơ hồ |
| AI-01 | Real AI provider/care-summary retention/governance và completed-care policy vẫn pending |
| PROD-01 | Infrastructure/backuprestore/cutover/securityreview/penetration/performance/fullWCAG/manualUAT NOT RUN; remoteCI NOT RUN, không deploy |

Gate Phase05 chỉ PASS trong phạm vi Local automated đã nêu; không đồng nghĩa business-owner acceptance hoặc toàn bộ legacy parity. Các mục Phase04 report/threshold gap bên dưới được phần này cập nhật; gaps khác và quyết định Phase00 tiếp tục giữ. Readiness Phase06: hợp đồng engine/issue/outbox có thể reuse sau review, chưa được phép tự bắt đầu Phase06.

## Cập nhật Phase04 — 16/12/2026

Đây là trạng thái hiện tại; bảng Phase03 phía dưới giữ làm lịch sử.

| Mã | Hiện trạng / quyết định còn thiếu |
|---|---|
| S3-01/02 | BLOCKED actual runtime. MinIO manifest vẫn denied; upstream archive/no-maintenance. SeaweedFS4.58 có manifest nhưng critical GHSA-25hp-4mw7-9c75 vẫn patchedNone. UI/API fail-closed; không lấy fake làm actualPASS. Chi tiết nguồn tại CORE-STORAGE |
| UI-01 | Đã xử lý chunk650.99kB bằng route/vendor split; lớn nhất285.27kB, không tăng threshold. Sales UI và10E2E có actualAPI/PG. Browser cũ thiếu JSON.parse context.source cần compatibility review; Chromium đã test |
| KPI-02 | Đã thêm outstanding-actions scoped SQL và trends6/12/24 +owner. Dynamic thresholds/custom block assignment/automatic report config/send vẫn gap, không tự mở Phase05/06 |
| BIZ-01/02/03 | Duplicate/scope/survey/won/completed-care/archive/reassign/correction/reopen giữ policy Local pending owner; tests không thay business sign-off |
| BIZ-04 | Source adminBGD vẫn inactive/no-grant. Demo/Test-only admin persona active+ISV phục vụ review; không sửa Local admin hoặc quyết định BGD thực |
| AI-01 | Provider thật NOT RUN; disabled503. Adapter quota150attempt/day VN,40messages/30kchars, consent test fake. Summary manual3000chars append-only, cap20/user; khác legacy tự cắtlast20. Chưa quyết retention/deletion/careDone/resolution; chưa Production privacy sign-off |
| DATA-02 | Typed customer synthetic preview/import và scoped business/history export có thật. Chưa fulllegacy restore/reset, OdooCRM shape, Excel hoặc production extraction/files; giữ P08 transformation/reconciliation. Không tự gộp/overwrite |
| REPORT-01 | Reports hiển thị read model; chưa custom block builder, schedule/recipient/template/secret reference/send/retry. F13/F15/F18 được ghi PARTIAL/GAP trong SALES-UI-PARITY, thuộc P05-C theo backlog |
| PERF/SEC | Chưa performance SLA/completeWCAG/businessUAT/Production assessment. Không có auth bypass hoặc critical integrity finding chưa xử lý trong suite đã chạy; không suy thành chứng nhận Production |
| CI-01 | GitHub Actions NOT RUN. Đã thêm Sales browser job step nhưng chưa remote/commit/push/deploy |

Gate Phase04: có thể review Local bằng Demo, **chưa fullPASS** vì actual attachment và parity gaps nêu rõ. Phase05 chưa bắt đầu; cần owner review kết quả, policy/gaps và quyết định xử lý gate.

| Mã | Trạng thái / mức độ | Quyết định hoặc giới hạn |
|---|---|---|
| S3-01 | BLOCKED, gate attachment | Official pinned MinIO image tiếp tục denied/unauthorized ở kiểm tra manifest16/12/2026. Không dùng container MinIO workspace khác, bypass auth/TLS hoặc fake runtime |
| S3-02 | Candidate không chấp nhận hiện tại | SeaweedFS advisory critical [GHSA-25hp-4mw7-9c75](https://github.com/seaweedfs/seaweedfs/security/advisories/GHSA-25hp-4mw7-9c75), metadata kiểm tra16/12 affected≥4.34, patched None. Chưa chọn provider khác hoặc phê duyệt licensing/security |
| BIZ-01 | Pending owner | Duplicate name/tax trong company, kể cả archived; cross-company duplicate cho phép. BU matching customer/opp chính xác; chưa có shared customer xuyên BU |
| BIZ-02 | Pending owner | Survey date bắt buộc trước báo giá, won mới phải đủ số/giá trị/date, completed care immutable, archive/reopen/correction reason/roles là đề xuất Local |
| BIZ-03 | Pending owner | Company/BU/customer gốc không đổi qua PUT; cần quy trình có kiểm toán riêng nếu chuyển tổ chức/merge customer sau này |
| BIZ-04 | Pending owner | BGD admin unresolved không được tự grant. Fixture giữ inactive/no-grant. Production identity mapping cần review từng record |
| KPI-01 | Known difference | Block theo UUID company thay cấu hình tên mail arbitrary; custom multi-company block/assignment governance chưa triển khai |
| KPI-02 | Known limit | Defaults cảnh báo3/24/30; có slow/idle/risk/load aggregate, chưa có cấu hình động hoặc detail issues/stale API; không schedule/delivery |
| DATA-01 | Pending data review | Source thiếu/ambiguous timestamps/owner/unknown fields/orphans phải reconcile; không tự merge/drop. Fixture reviewed không đại diện dữ liệu Production |
| PERF-01 | Chưa benchmark | SQL projections/aggregates và indexes đã kiểm chứng; search contains chưa trigram; dashboard nhiều fixed queries và chưa snapshot transaction; chưa có performance SLA |
| SEC-01 | Trước Production | Membership mutation đồng thời cần đánh giá consistency; TLS/DP keys/distributed limiter/malware/retention/SBOM và security assessment chưa nghiệm thu |
| UI-01 | Known | Frontend chunk650.99kB/gzip200.26kB còn warning Vite; không chặn build. Full Sales frontend Phase04 chưa bắt đầu |
| CI-01 | NOT RUN | Không remote/commit/push theo scope; GitHub Actions chưa chạy, Local PASS không chứng minh remote CI |

Backlog giữ nguyên: spreadsheet import/export và AI care-summary legacy chưa chuyển; Phase04 Sales UI; Phase05 drafts/autosave/new classification/reports và đánh giá AI scope; Phase06 PWA/notifications/WebPush; Phase07 ERP; Phase08 production migration/cutover. Không có SMTP/AI/ERP/MQTT/WebPush calls thật trong phase này.

Không phát hiện lỗi critical về integrity/authorization còn chưa xử lý trong các workflow đã test; đây không phải chứng nhận toàn bộ sản phẩm hoặc security audit Production. Actual attachment runtime vẫn BLOCKED nên Phase03 không full PASS.

## Cập nhật được xác minh Phase 08.1 và Phase09

Phase08.1:68/78blockingchecks giải quyết,10nghiệp vụ còn mở;28reviewdeterministic,5approvedinactive/viewer. Import13customers/13opportunities/12inactiveusers; quarantine6/7.72targets,5configaccounted/disabledprojection,5filemetadata/rawbytes giữ riêng. Explicitcreationevents xác định11createdAtabsence, raw/provenance/ImportedAt tách biệt. Financialsubset8742checks/0discrepancies và49tableapplicationrestore; khôngfullmigration/credentialactivation/cutover. FullDemo oldfingerprintFAIL ởnotifications.policies/reporting.alert_issues giữ nguyên; field-level lịch sử chưa chứng minh. [Phase08.1](../operations/PHASE-08.1.md), [QA09](../operations/PHASE-09.md) ghi hiện trạng/evidence mới. KhôngRedis/Legacywrite/remoteGit/deploy; ERP07DEFERRED.

## Risk register hiện hành Phase09

| ID | Status / kết quả QA / quyết định tiếp |
|---|---|
| QA-LOCAL |318testsPASS,4verifiedP2fixed; khôngP0/P1reproduced. Không pentest/fullsystemcertification|
| QA-SCALE |P2open: Coreglobalusers/orgdirectories unpaginated; perrecipientdevice/reportreads boundednhưngcònN+1; characterize1200opps khôngdirectorySLA|
| QA-CANCEL |P3review: RequestAborted chưa xuyênmọiquery; Redisconcurrentcoldinit chưaleakverified|
| QA-DEMO |OldfullfingerprintFAIL giữnguyên; nguồnWorkerupdatecheckpoint/observations, controlledtestkhôngbusiness/versionchanges; newquiescent307tablematch|
| QA-ENCODING |Lỗi literal? củaPhase08.1 đãconfirmed/fixedUTF8, originalcopiesretained; guard phát hiệnlostcharacters|
| MIG-MAPPING |10businesschecks/quarantine6/7giữnguyên;68resolved/28reviewresolved/5restrictedapproval, khôngfakeapproval|
| MIG-IDENTITY |12inactiveviewer,0actualcredentials/sessions; custody/activation/rolesProductionBLOCKED|
| MIG-ATTACHMENT |IsolatedRustFSsyntheticPASS, actual5files/Demostorage chưabật; conditionalupload/malware/retention/objectrecovery/custody/TLS cònopen|
| MIG-RECOVERY |Newencrypted49tablePGrestore và8742checksPASS; fullfreeze/crosshostkeys/reversemigration/RPO-RTO NOTVERIFIED|
| COMPATIBILITY |FullCRM/nativeExcel/AIofflineassistant/careDone/retention chưafullparity; typedJSON/XLSXreconcile khôngthaytemplateacceptance|
| DELIVERY |RealSMTP/WebPushNOTRUN, Chromiumfreshnativepermissiondenied; simulation khácOSdisplay/physicalinstall|
| UAT |Checklist/Demosẵnreview, businessacceptancePENDING; không ký thayowner|
| OPS/CI |NoHEAD/remoteActions/historyscan/infra/TLS/deploy/cutover; Phase10chỉreadinesschecklist, NOTSTARTED|
| ERP07 |DEFERRED, khôngblockQAđộclập; cầnowner/API/auth/schema/sandbox|

Đọc [Phase09](PHASE-09.md) trước cácbaselinePhase08/03 bêntrên. Khôngđóngrisk bằngđổistatushoặcbỏassertion.
