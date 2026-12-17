# Đối soát migration — Phase 08.1 và QA Phase09

Snapshot0da64277d9f2475dac58ba1c8ee95832 giữ nguyên. Không Redis/liveLegacy API hoặc so actual với Demo. **MATCHED PROMOTED SUBSET; FULL COVERAGE PARTIAL**.

| Entity | Source | Imported | Quarantine/custody |
|---|---:|---:|---|
| Customers |19|13|6|
| Opportunities |20|13|7|
| Staff |12|12inactive/viewer|0credentials/active sessions|
| Quotes |5|2|3|
| Opportunity history |60|33|27|
| Customer history |Raw giữ đủ|14|Theo parent|
| Care |0|0|Synthetic variants được test|
| Targets |cfg/targets|72monthly rows|0quarantined target|
| Configurations |5|5protected;3typedthresholds|Disabled mail projection, không runtime schedule|
| Files |5|5metadata|Bytes protected;1unreferenced retained;0missingreference|
| Staged documents |44|44byte-exact tại staging cũ|Không thay evidence|

Native public/mailtpl.js code thuần được copy byte-identical (tools/legacy-reference/origin.json), chạy Node offline/private pipe với frozen Date tại manifest.EndedAt, input/output/time budgets, không credential env hoặc fetch/http/https/net/tls/dns. Không render/send mail. Native salesStats/teamStats/issues đối chiếu month/YTD targets/actual, open/pipeline/near/slow/risk và alert categories với PostgreSQL SalesReports/AlertEngine.

Kiểm17scopes (global/company/BU/owner/combined) ×12tháng. Exact .NETdecimal/PostgreSQLnumeric(20,2) kiểm từng value/quoteValue/contractValue/negotiation/quote amount, độc lập JS number. Precedence wonDate||stageAt||updatedAt[:10], contractValue||value. Future JS unsafeprecision phải đánh giá/chặn; không round monetary discrepancy để gọi match.

Source-derived checks thêm stages/won/lost/winrate/year/YTD/customer count/newness/service aggregates. Achievement percentage dẫn xuất từ numerator/denominator đã so, Dashboard không có field percentage riêng. StructuredReport.Generate so won/pipeline cùng Dashboard. Actor phân tích trong process, không persist hoặc HTTPauthbypass/realemployee login.

8.742checks ở application và restore,0mapping/financialdiscrepancies,4knownpolicycategories: quarantine coverage, inactive unassigned advisory, target missing_plan và not_evaluated. Counts là checks qua scope/kỳ, không8.742records. Suppression checks chứng minh0sessions/runtime configurations/alert episodes/report jobs/snapshots/deliveries/notification work. Không chạy scheduler/Reconcile/Worker trên actual DB.

Evidence Phase08.1: fae07f51c2e3428c8da41bf183228482 và fe211851c8144014be410ae57008f8c1; backup2060b97dfdea4c7dbb8f5177e873ab60 khớp49tables. Phase09 re-execute tại artifacts/phase09-actual-reconciliation.json, phase09-restored-reconciliation.json, phase09-new-restored-reconciliation.json và read-only actual-validation.json. Monetary detail/native/dashboards chỉ ở reconciliation-detail.protected, không fixtures/Git/CI. [QA hiện tại](PHASE-09.md); fullcoverage/S3actual/activation còn chặn.
