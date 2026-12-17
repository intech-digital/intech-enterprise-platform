# Phase 10 — release và Staging có kiểm soát

**Cập nhật RC.3:** Staging đã mở cho đội test LAN/VPN theo phạm vi được duyệt. Xem [nghiệm thu LAN mới](PHASE-10-LAN-ACCEPTANCE.md),366 regression và68 direct LAN checks PASS; các số RC.2 phía dưới là packet lịch sử. Phase10 PARTIAL, Production NOT RUN, Phase11 NOT STARTED.

**Staging synthetic: PASS trong phạm vi đã kiểm. Phase10: PARTIAL. Production: NOT RUN. Phase11: NOT STARTED.**

[Nghiệm thu chi tiết](PHASE-10-ACCEPTANCE.md), [JSON đã lọc thông tin](phase10-acceptance.json), [manifest RC.2](release-candidate-v0.1.0-rc.2.json), [runbook](CONTROLLED-STAGING-RUNBOOK.md) và [UAT gate](STAGING-UAT-PHASE11.md) là bộ bàn giao hiện hành.

| Hạng mục | Kết quả |
|---|---|
| Git/release | Private RC.2, source `b5ae1802798a694c9699daea1dbfecd8e4d0d62f`; PR5/main CI và publication thực tế PASS; RC.1 giữ nguyên |
| Regression |348 unique PASS,0FAIL,0SKIP;176 backend unit,114 PostgreSQL integration,32 frontend unit,26 browser |
| Server | Expected host/machine/engine/operator verified qua strict known_hosts; project riêng `/opt/intech-enterprise-platform/staging`,7healthy |
| Limits | Active3,7CPU/6,4375GiB; kể maintenance3,9CPU/6,9375GiB; host recovery0,1CPU/512MiB trong transient scope riêng |
| Access/security | HTTPS localhost18081 qua SSH tunnel; Secure cookies, trusted proxy, PG VerifyFull/Redis TLS/S3 HTTPS, certificate-protected key rings |
| Functional |59 server checks,5roles,Worker fake contracts,PWA và outage/session recovery PASS |
| Recovery | Encrypted new-target restore40tables/object/key bytes; recovered-key decrypt và restored API business/financial outputs PASS; original stack resume/source unchanged |
| Existing systems |12container IDs/health/restarts/networks/mounts/ports/limits matched;4defined healthchecks healthy,8without healthcheck; không suy đó là toàn bộ business SLA |
| Local/Legacy/Migration |8DB/356tables matched,33old migrations/snapshots và4fixtures byte-identical,63Legacyhashes/status unchanged; actual data/identity/file runtime không bật |
| Security findings |0HIGH/CRITICAL ở exact scanned targets; .NET images24MEDIUM mỗi image,PostgreSQL3MEDIUM; giữ reports/SBOM để review |
| Production | Template/overlay static,Approved:false,0containers; không start/cutover |

Budget40GiB là management guard, chưa có hard storage quota. Backup cùng máy chưa phải off-serverDR; retention/RPO/RTO/key escrow còn owner approval. Public DNS/TLS, desktop CA trust, physical-device Push/SMTP và business UAT pending. RC.1 không phải compatible rollback target cho cấu hình LoopbackTls hiện hành. QA05/P3, actual migration/quarantine/employee activation/files và Phase07ERP vẫn giữ gate.

Các failure không bị xóa: modal accessibility readiness,CI disk headroom,CA strict keyUsage,Mounts ordering,prototype GPG agent và SSH timeout của bounded recovery. Chi tiết nguyên nhân, số đo và giới hạn bằng chứng có trong acceptance report; không ghi credential hoặc raw server inventory vào Git.
