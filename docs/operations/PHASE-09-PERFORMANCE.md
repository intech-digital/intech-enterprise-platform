# Đo hiệu năng và độ tin cậy — Phase09

Chỉ dữ liệu giả. Máy thực tế: AMD Ryzen7 5800H,8cores/16threads, RAM25.614.675.968bytes, Windows10.0.26200, .NET10.0.12/SDK10.0.401, DockerDesktop Linux, PostgreSQL17.9pin, Node24.22.1. Máy chia sẻ với các test khác; kết quả phụ thuộc tải nền. Không chứng nhận năng lực Production hoặc SLA.

## Số đo

Transport: ASP.NET TestServer HTTP trong process + PostgreSQL thật qua loopback; không bao gồm Kestrel/loadbalancer/mạng Production. Hai bộ24customers/45opportunities và240customers/1200opportunities có đủ9stages. Không lấy dữ liệu Demo/Migration. Warmup không tính vào requests; concurrency2–4 cho reads,1cho autosave/report/login. Report/Worker là service calls, tách rõ với HTTP requests.

| Dataset | Operation | Requests | Concurrency | p50 ms | p95 ms | p99 ms | Requests/s | Errors |
|---|---|---:|---:|---:|---:|---:|---:|---:|
|24customers/45opportunities|customer_list|100|4|63.75|108.84|164.76|56.14|0|
|24customers/45opportunities|customer_detail|40|4|56.77|104.22|—|61.86|0|
|24customers/45opportunities|opportunity_list|100|4|83.58|112.27|117.19|48.49|0|
|24customers/45opportunities|opportunity_detail|40|4|89.72|156.47|—|43.69|0|
|24customers/45opportunities|pipeline|40|4|78.17|111.59|—|47.83|0|
|24customers/45opportunities|dashboard|20|2|208.79|311.99|—|8.59|0|
|24customers/45opportunities|alerts|20|2|55.60|127.13|—|31.89|0|
|24customers/45opportunities|inbox|40|4|35.22|55.24|—|104.94|0|
|24customers/45opportunities|draft_autosave|20|1|24.87|35.21|—|38.63|0|
|24customers/45opportunities|report_generate_service|10|1|126.63|—|—|7.66|0|
|240customers/1200opportunities|customer_list|100|4|26.71|44.39|50.71|135.79|0|
|240customers/1200opportunities|customer_detail|40|4|15.67|26.81|—|231.54|0|
|240customers/1200opportunities|opportunity_list|100|4|28.01|48.90|54.26|132.01|0|
|240customers/1200opportunities|opportunity_detail|40|4|30.53|46.79|—|118.26|0|
|240customers/1200opportunities|pipeline|40|4|30.87|37.86|—|131.36|0|
|240customers/1200opportunities|dashboard|20|2|264.80|448.61|—|6.49|0|
|240customers/1200opportunities|alerts|20|2|159.77|292.95|—|11.10|0|
|240customers/1200opportunities|inbox|40|4|22.65|42.59|—|138.62|0|
|240customers/1200opportunities|draft_autosave|20|1|15.30|24.04|—|55.24|0|
|240customers/1200opportunities|report_generate_service|10|1|448.67|—|—|1.89|0|
|240customers/1200opportunities|login|10|1|2548.23|—|—|0.39|0|

Worker backlog (SyntheticFake): 24customers/45opportunities: 5→0 / 2485.61ms; 240customers/1200opportunities: 5→0 / 2637.91ms. 8 concurrentupdates:1success/7conflicts. Không tính pollinginterval5giây hoặc provider/networkdelivery.

Raw evidence artifacts/phase09-performance.json có duration, processCPU/workingSet và EXPLAIN(ANALYZE,BUFFERS,FORMATJSON) cho scoped ordered listquery. CPU/memory là tổngprocesshost/test, không số đo tách riêng PostgreSQL/container. p95 chỉ báo n≥20, p99 n≥100; tail ở100samples còn thăm dò, không confidenceinterval. Login10samples chỉp50; passwordhashing chủý tốnCPU. Inbox workload là emptyinbox/currentauth, chưaloadnotificationhistorylớn.

QA-02 bỏ candidateaccessN+1 bằng set-basedSQL, giữ role/owner/explicitgrant tests. Report/dashboard lớn chậm hơn; cap5000opportunities/500recipients vẫnexplicit. Không thêm index suy đoán: representativequeryplans còn lưu, không gọi auditplanner toàn diện. Coreglobaldirectory vẫnunpaginated (QA-05), cần APIpagingcontract/representativeworkload trướcscale.

Frontend raw/gzip từngchunk ở artifacts/phase09-bundle-size.json: tổngJS816.084bytes, largest MUI289.670bytes (số exact theoartifact). axe dev-only khôngimport vào appbundle. Browser durationload+scan có cả axe, khôngpureloadpercentile hoặc CoreWebVitals. Ảnhdesktop/mobile thực tế và overflowchecks có tại UIreport; chưa networkthrottling/realdevices.

Dependency recovery đo stop/detect/restart/ready trên disposable fixedendpoints; actualapplication backup đo dump/encrypt/newrestore/fingerprints49tables10,308s. Không diễn giải thành ProductionRPO/RTO. Workload/SLA/volumethật/infra/UAT cầnownerreview.
