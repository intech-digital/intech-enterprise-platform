# CI và Private registry

Foundation CI: locked .NET restore/build, unit/PostgreSQL integration, model checks năm contexts, migration scripts, Worker/CLI smoke, NuGet audit; frontend ci/typecheck/lint/unit/build/audit và 26 browser tests; Gitleaks full history. Actions pin SHA, checkout không persist credentials.

Packaging CI: export/review context thực tế, build 4 app images và RustFS vá OS, Trivy HIGH/CRITICAL gate không allowlist, CycloneDX SBOM, Compose/migrate/seed/S3, packaged browser và isolated backup/restore. Artifacts whitelist chỉ reports/SBOM synthetic, không upload context, secrets/dumps/tars/private directory; retention14 ngày.

Private Release Candidate manual trên main kiểm cả hai CI exact SHA, OCI labels, scan, push Private SHA/RC tags, visibility/repo link, digest pull và prerelease. Không SSH. Server Deployment Disabled trả BLOCKED.

[Baseline CI](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/49948033358) PASS. [Packaging đầu](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/49953643591) FAIL do Linux secret UID; đã sửa quyền riêng từng dịch vụ, không mở secret public-readable. Run CANCELLED do commit mới không gộp vào PASS. Kết quả cuối xem manifest.

Đích duyệt: ghcr.io/intech-digital/intech-api, intech-web, intech-worker, intech-maintenance. RustFS dẫn xuất chỉ Local, không tự tạo package ngoài phạm vi. Package mới GHCR mặc định Private theo [GitHub](https://docs.github.com/en/packages/working-with-a-github-packages-registry/working-with-the-container-registry); workflow vẫn kiểm sau push đầu và từ chối package public có sẵn.


Kết quả cuối: [release workflow](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/49971185600) PASS; [Private prerelease](https://github.com/intech-digital/intech-enterprise-platform/releases/tag/v0.1.0-rc.1) có manifest/SBOM/scan reports. Source d61bf6366b7a43243eb1ba3d4cb5220be74b849f, exact-source main Foundation/Packaging CI PASS.14 package policy assertions mới giữ private/identity/provenance/access checks; package repository metadata optional, không suy liên kết UI khi API thiếu field. [Manifest](RELEASE-CANDIDATE-MANIFEST.md) ghi rõ lần FAIL đầu và SHA tag partial được giữ.
