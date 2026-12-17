# Release candidate manifest

Version v0.1.0-rc.1, Private prerelease, productionReady=false. [Repository](https://github.com/intech-digital/intech-enterprise-platform). Baseline dd679104411b1e0450448c84f93bab70dbc568e6; packaging b08aaea6e43b237c975bfc7b0a913fd477948524; Linux/ops fix65db769f91fca6cd19c562064f944bcedd608e5e.

Registry/source SHA cuối đang được kiểm chứng, chưa ghi PASS/digest khi workflow chưa hoàn tất. File máy đọc release-manifest.json do workflow tạo/đính kèm Private release: SHA, bốn image digests, migration IDs, CI và SBOM/scan refs. Không thay registry digest bằng Local image ID.

Application DB6 Core+6 Sales+1 Notifications, không đổi migrations cũ. Core: FoundationBaseline/CoreIdentity/AuditAppendOnly/CoreStorageSettings/AuditRelationships/SalesResourceBoundary. Sales: SalesFoundation/SalesActivitySummary/SalesAssistance/SalesAssistantLegacyQuota/SalesDraftClassification/SalesReportingAutomation. Notifications: NotificationPlatform. Actual Migration schemas ngoài app runtime.

Local335 regression PASS,55 package checks PASS,40 bảng restore/S3/key ring match; build/context/layers/scan/SBOM PASS. Required deployed config: HTTPS/domain/trusted proxy, approved PG/Redis/S3 TLS targets, DP certificate/vault/keys, backup/operation receipts, reviewed capacity/network.

Known limitations: QA05 P2, QA06/07 P3; Phase07 DEFERRED, Phase08/08.1 PARTIAL/quarantine/10businesschecks; actual identities inactive/attachments pending; real delivery/device/UAT pending; historical binary rollback NOT RUN; MEDIUM/LOW image findings retained; Phase10.2 awaiting infrastructure; Phase11 NOT STARTED.

