# Phase 08.1 — Data Mapping & Migration Completion

Báo cáo lịch sử ngày 16/12/2026, sửa lại tiếng Việt từ nội dung đã lưu trong Phase 09. Người dùng chấp nhận có điều kiện migration một phần và cho phép QA Phase 09; việc đó không đóng các blocker Phase 08.

| Gate Phase 08.1 | Kết quả đã báo cáo |
|---|---|
| Blocking checks |78 ban đầu; 68 giải quyết deterministic (BU50/company7/creation11); 10 nghiệp vụ còn chặn|
| Review checks |33 ban đầu; 28 actor labels xác minh staff.key; 5 duyệt inactive/viewer, chưa duyệt quyền gốc/activation|
| Application import |CompletedPartial, checkpoint189; rerun AlreadyImported=true|
| Imported / quarantine |13/6 khách hàng; 13/7 cơ hội; 2/3 quote rounds; 33/27 history cơ hội|
| Identity |12 inactive/viewer, MustChangePassword=true; 0 credential/session/active employee|
| Dữ liệu khác |14 history khách hàng, 0 care, 72 target rows; 5 config accounted, 3 typed threshold scopes, 1 disabled mail projection|
| Files |5 metadata + bytes protected; 1 stored file không được quote tham chiếu, 0 missing referenced file; S3 lúc đó BLOCKED|
| Financial reconciliation |8.742 checks/0 discrepancy trên subset, 17 scopes × 12 kỳ; full coverage PARTIAL|
| Application backup/restore |49 table fingerprints khớp và cùng financial reconciliation trên DB restore|
| Regression |305 PASS =148 unit +105 PostgreSQL integration +29 frontend +23 browser; 0 FAIL/SKIP|
| Full acceptance/cutover |PARTIAL/BLOCKED; ERP07 DEFERRED; không cutover|

## Snapshot, approval và môi trường

Snapshot cố định `0da64277d9f2475dac58ba1c8ee95832`, checksum `8b731fc7c3eb5f3829389dba7795d8f288bdcfcf97c2a8bfd40bed8a257a4895`, mapping legacy-mapping-v1. Không re-extract hoặc dùng Redis trong Phase 08.1/09. Consistency vẫn BestEffortStableObserved, không transactional.

Người dùng duyệt “import phần đủ điều kiện và 12 identity inactive/viewer; giữ quarantine”. Approval riêng `32220c8efa50463784e1ff4457226a2a`, reference user-phase081-partial-inactive-viewer-20261216, bound snapshot/rules/plan checksum/application instance. Không suy phê duyệt credential, global grant, quyền gốc hoặc schedule. Packet `f4d2096261974e6d8ae43bff010a62e0` giữ matrix đủ12nhân sự, org/ownership/relationships. Packet bổ sung `dd7d4e96fd7f4d4894d8a7c6b5d0858f` giữ đủ11timestamp provenance rows và absent-intake handling. Analyzer thuần không nạp/giả approval; trạng thái PENDING trong packet phân tích là lịch sử, khác approval thực thi riêng. WPF private viewer có sẵn nhưng NOT RUN vì người dùng chọn duyệt subset trực tiếp.

Application instance `67a8ab0ee81f48368eb4ed3ce3cd2ed6` loopback55435, staging `fb50a866e2bd49458598717631eaa079` loopback55434. Database/secret/config/volume riêng; không API hoặc Worker trên actual Migration DB. Raw names/financial values/source paths/hashes chỉ trong vault/DB riêng.

## Mapping, importer và schema

cfg/units composite chính xác code|line|loc →3companies/3BUs; BGD là role/scope, không company. Stable staff.key là identity; display label chỉ hỗ trợ khi unique. Nullable actor UUID và original labels/raw được bảo toàn. 6 customer/5 opportunity thiếu createdAt có đúng một explicit creation event với ts/ngày Việt Nam khớp; không thay bằng updatedAt/stageAt/receivedAt/earliest log hoặc thời điểm import.

Generic importer không phụ thuộc24/45/12: protected manifest, org/identity/customer/opportunity/intake/quotes/cares/negotiation/results/history/targets/config/file relationships; exact decimal/date; versioned dry-run, transaction25rows, checkpoint/resume/idempotency/target fingerprint conflict. Unknown fields giữ raw, top-level business unknown quarantine; parent unresolved giữ cả phụ thuộc. Truly unknown creation giữ nullable historical provenance + ImportedAt riêng và quarantine.

Chỉ thêm `20261216101130_LegacyApplicationImportEvidence`/LegacyApplicationDbContext: executions/imported_rows/origins/configurations/files + own history tại migration_application; CHECK config disabled, PUBLIC revoked. Không sửa13domain migrations hoặc staging migration/model cũ, không nới FK/uniqueness. Migrate explicit trên dedicated target, không startup auto-migrate.

## Đối soát, recovery và preservation

Native Legacy salesStats/teamStats/issues chạy offline private pipe; frozen instant cùng snapshot, exact decimal row checks và existing SalesReports/ReportEngine/AlertEngine. Known differences tách riêng: quarantine coverage, inactive unassigned advisory, target missing_plan/not_evaluated advisory. Full source không được báo MATCHED khi còn quarantine.

Application evidence `fae07f51c2e3428c8da41bf183228482`, restored `fe211851c8144014be410ae57008f8c1`; backup `2060b97dfdea4c7dbb8f5177e873ab60` giữ49tables. Staging backup43tables cũ nguyên vẹn. Same Windows identity/keyring đã verify; cross-host escrow, Object Storage restore, reverse migration sau new writes/RPO/RTO/retention chưa verify.

344 baseline files có mặt,30oldmigration/model files và4fixtures byte-identical;63Legacy hashes/status/privateconfigs giữ nguyên. Foundation40/40tablefingerprints khớp baseline cũ; Demo38/40 khớp, gồm business/identity/credentials/13migrations,24/45/12 verified. **Full Demo fingerprint FAIL** ở notifications.policies và reporting.alert_issues; Worker source có update paths nhưng hash-only baseline không chứng minh lịch sử từng field. Không reset để ép PASS. Phase09 giữ FAIL gốc và thiết lập controlled baseline riêng.

## Quyết định còn mở

1. Chủ nghiệp vụ xác minh owner cho4nhãn trống và2sai company.
2. Chủ dữ liệu phục hồi/xác nhận customer của1cid không tồn tại.
3. Chủ nghiệp vụ/security quyết định3cross-company customer relationships.

Các checks có thể trùng record; quarantine được duyệt không có nghĩa10checks đã được sửa. Credential custody/activation, file migration thật, fullCRM/nativeExcel/AI governance/source freeze/cross-host key recovery/UAT vẫn là gate riêng. Không commit/push/deploy/cutover. [Quality](MIGRATION-QUALITY.md), [reconciliation](MIGRATION-RECONCILIATION.md), [tests](PHASE-08-TESTS.md), [QA hiện tại](PHASE-09.md).
