# Release candidate manifest

Version **v0.1.0-rc.1**, Private prerelease, productionReady=false. [Repository Private](https://github.com/intech-digital/intech-enterprise-platform), [release và attachments](https://github.com/intech-digital/intech-enterprise-platform/releases/tag/v0.1.0-rc.1), [trusted release workflow](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/49971185600). Source commit **d61bf6366b7a43243eb1ba3d4cb5220be74b849f**. PR1 đóng gói và PR2 sửa metadata gate đã merge sau exact-head CI PASS; Foundation CI và Packaging CI trên main đúng source SHA PASS trước publication.

Commit công cụ phát hành **a124035b66223adb843fa6569609052d48b62eb8** được kiểm CI riêng, khác source ứng dụng đã giữ tag. PR3 thêm tiếp tục phát hành partial bằng source main ancestor đã kiểm chứng, kiểm lại digest/provenance/Private và từ chối tag xung đột. Reuse image phải scan/SBOM đúng digest đã có, không ghi đè RC tag. Dùng workflow trên main đã sửa khi thao tác maintenance release; workflow trong source tag cũ là lịch sử.

| Image | Registry digest | Kiểm chứng |
|---|---|---|
| intech-api | `sha256:78f8959d301db6745b24feaabfc3e8c9a84ad4dfd5bb334bd505f3f4137b79ab` | Private / pull PASS |
| intech-web | `sha256:ad0b4da5ed7f95a9f541d1d203bc7a46264ec3f020f09afef83411491cf61e15` | Private / pull PASS |
| intech-worker | `sha256:e01bc2e5dd7bcf5a1ddba5b2db3c83c24b3503b96f56fc76fcf93e909b1decf2` | Private / pull PASS |
| intech-maintenance | `sha256:b0275d8b4cdf0d4f088331444bd04bd0c2f0bf461bb8f3f68df4df9e2721bc09` | Private / pull PASS |

Dùng immutable image reference từ JSON đi kèm, không latest. Mỗi package có SHA tag và v0.1.0-rc.1 tag; workflow từ chối ghi đè tags đã có. Private visibility và owner/name/container được API xác nhận; authenticated digest pull bằng repository-scoped GITHUB_TOKEN PASS. OCI source/revision labels đã khớp repository/SHA. Trường repository trong package API là optional; nếu không trả về được ghi null, không gọi đó là bằng chứng liên kết UI đã xác minh. Access qua token của repo đã kiểm.

Machine-readable [manifest](release-candidate-v0.1.0-rc.1.json) là bản sanitize từ attachment Private release: đầy đủ immutable refs, migration IDs, tests và SBOM/scan references. Bản source bỏ trường source SHA-tag lặp vì scanner nhận nhầm chuỗi image API thành generic key; source commit và digest vẫn giữ, không thêm scanner allowlist. Attachment release gốc giữ nguyên. App image ID Local không thay registry digest. Bốn SBOM CycloneDX và bốn scan reports đã đính kèm release; reports giữ MEDIUM findings.

Regression:335 PASS gồm165 unit/114 PostgreSQL integration/30 frontend/26 browser;0 FAIL/SKIP ở source gate cuối. Release policy có14 assertions PASS riêng. Packaged runtime Linux CI:59 PASS (Local55; fresh CI thêm mandatory password changes). Isolated restore40 bảng, S3 objects:1, key ring archive content match. Cơ chế rollback cùng source/schema PASS; historical binary compatibility NOT RUN.

Application migrations6 Core+6 Sales+1 Notifications, IDs giữ nguyên trong JSON. Actual Migration schemas/data ngoài application release. Config bắt buộc: HTTPS/domain/exact trusted proxy, approved PG/Redis/S3 TLS targets, DP certificate/vault/keys, ownership/backup/operation receipts, reviewed capacity/network. Không actual employee activation, schedules hoặc attachments.

Lần phát hành đầu [49962511592](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/49962511592) FAIL sau SHA push đầu, trước RC tag/release: gate yêu cầu field repository optional. SHA tag cũ giữ nguyên; source mới có SHA khác, không xóa/ghi đè lịch sử. CLI token Local thiếu read:packages nên independent Local package API query BLOCKED; CI token đã xác minh visibility/access/digest pull, không tạo broad PAT.

[Lần 2](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/49965228718) xác minh API Private/pull PASS, dừng ở Web push; API RC tag được giữ. Luồng tiếp tục không ghi đè tag đó. CI từng phát hiện JSON receipt đọc giữa lúc ghi, đã sửa atomic rename và Local22 Sales browser PASS. [Main browser](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/49968820894) attempt1 và [PR4](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/49972796403) gặp lỗi hiển thị sau restart. CoreGuard chuyển /login khi tải phiên lỗi mạng/HTTP503 làm mất URL; source sau RC đã sửa giữ URL và chặn nội dung cho tới xác minh, kèm hai unit tests mới. Bản RC này chưa chứa sửa đó và giữ nguyên335 regression/30 frontend unit. Phải phát hành candidate mới chứa sửa đã qua gate trước Staging và kiểm HTTPS/restart/UAT thực tế. Giữ các lần FAIL, không nới assertion hoặc ghi đè RC để che lịch sử.

Branch protection BLOCKED: GitHub403 do gói hiện tại, repository giữ Private. QA05 P2/QA06–07 P3 còn mở; Phase07 DEFERRED, Phase08/08.1 PARTIAL/quarantine/10 business checks; actual identities inactive, full attachments pending; real delivery/physical devices/UAT pending; Phase10.2 awaiting infrastructure; Phase11 NOT STARTED. Không Production readiness.
