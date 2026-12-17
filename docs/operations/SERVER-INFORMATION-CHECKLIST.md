# Thông tin cho Phase 10.2

Cấp qua kênh private, không secret trong source/Issue/log. Chưa có thông tin dưới đây, không tự suy IP/domain hoặc SSH.

| Nhóm | Cần xác nhận |
|---|---|
| Server | Owner/env/Linux/architecture/hostname/machine identity/public-private IP/access method/maintenance window |
| Capacity | CPU/RAM/disk/IOPS/filesystem/UID/Docker limits/log-backup budget/expansion |
| Network | Subnet/proxy IP/firewall ingress-egress/operators/managed endpoints/DNS |
| Domain/TLS | FQDN/DNS owner/issuer/chain/SAN/renewal/traffic policy |
| PG | Version/host/db/roles/CA VerifyFull/migration-backup roles/ownership receipt/libpq services |
| Redis | Managed-selfhost/TLS/ACL/cache/persistence/license |
| Storage | Provider/license/support/HTTPS/private bucket/scoped credentials/console/versioning/backup acceptance |
| Secrets/DP | Vault/UID/modes/PFX/password delivery/rotation/recovery/retention |
| Registry | Read access bốn Private packages, network/digest selection |
| Operations | Monitoring owner/on-call/retention/offsite/GPG recipient/RPO-RTO proposal/restore drill/rollback reviewer |
| Acceptance | QA05 decision/UAT/10mapping decisions/quarantine/employee activation/actual files separate approvals |

SMTP/WebPush/AI/ERP/MQTT có approval riêng. Thông tin server không tự cho phép Production cutover.

