# Security và image scans

Trivy0.77.0 digest sha256:6c905f47039ccead7e05e9c452b9a880e02d5a410d7eb6b70fa71fd9f7f54a36, DB lấy17/12/2026. HIGH/CRITICAL gate không ignore-unfixed/allowlist. CycloneDX từng image; scanner không thay pentest/provider acceptance.

Runtime10.0.12 ban đầu có HIGH/CRITICAL .NET/OS; chuyển SDK10.0.405/runtime10.0.16 theo [Microsoft servicing](https://devblogs.microsoft.com/dotnet/dotnet-and-dotnet-framework-december-2026-servicing-updates/). App package pins vốn10.0.16, không major/schema change. Noble thông thường ban đầu báo40 MEDIUM+5 LOW; CI sau đó nhận thêm HIGH login/passwd [CVE-2026-150246](https://ubuntu.com/security/CVE-2026-150246), chưa có bản vá trong báo cáo vendor. Đã chuyển official noble-chiseled-extra, không shadow tools/shell/package manager, giữ ICU/tzdata. Quét sau refresh DB: API/Worker/maintenance mỗi image24 MEDIUM,0 HIGH/CRITICAL/LOW; không ignore CVE. Cần security/base refresh review trước deployment.

Nginx1.30.9 Alpine base có BusyBox HIGH/zlib MEDIUM. Pin busybox/busybox-binsh/ssl_client1.37.0-r34 và zlib1.4-r0; Web0 finding. RustFS1.0.7 base có7 HIGH OS findings; dẫn xuất giữ binary, vá các gói trên + libcrypto3/libssl3 3.5.10-r0:0 finding. Không dùng nginx-unprivileged cũ để đạt non-root.

RustFS upstream digest sha256:d56a18b722567850f35bb11f9767d145809e5a98548d4fd3b20fd77318db8774; [Apache-2.0 license](https://github.com/rustfs/rustfs/blob/1.0.7/LICENSE). [44 advisories](https://github.com/rustfs/rustfs/security/advisories) kiểm lại, patched indicators tới1.0.2, một entry “All versions”/patched alpha.79 không nhất quán nên không kết luận tuyệt đối không lỗ hổng. S3 runtime và scan chỉ là Local candidate. Production support/capacity/legal/provider acceptance chưa duyệt. Redis7.4 RSALv2/SSPLv1 cần distribution/license review riêng.

Gitleaks8.30.1 source/index redacted PASS; full history PASS. Export context cuối280 file/~3.25MB không private/TestResults; review đầu bắt TestResults bị reinclude, đã sửa trước push. 22 runtime layers/4.105 entries không private paths hoặc runtime secret bytes, bốn app images non-root. Context và layers kiểm riêng, không suy từ ignore.

Quét mở rộng dependencies phát hiện PG17.9 base có78 HIGH/1 CRITICAL và Redis7.4.8 base71 HIGH/4 CRITICAL, gồm OS/helper Go findings. Chỉ rehearsal mới chuyển PG17.12/Redis7.4.12 cùng nhánh, digest pin. PostgreSQL chạy UID70 trực tiếp, bỏ gosu chỉ dùng khi root; Redis UID999 và pinned OS patches. Hai image dẫn xuất scan0 finding. Container/volume/versions hiện hữu Foundation/Demo/Migration và pins test lịch sử giữ nguyên; không xem kết quả image mới là đã vá những resources cũ. Default Packaging CI quét/SBOM đủ bảy image runtime/tool, chỉ bốn app packages được publish GHCR.

Sau refresh vulnerability DB, PostgreSQL dẫn xuất có3 MEDIUM,0 HIGH/CRITICAL; Redis/Web/RustFS dẫn xuất0 finding. Lần scan0 trước refresh là lịch sử, không thay kết quả mới. Chiseled đã PASS55 packaged checks/backup40 bảng, ICU tiếng Việt, IANA timezone và certificate-protected DP recovery qua hai container UID1654 bằng certificate synthetic riêng. Certificate/vault thật trên server chưa kiểm. [CI bị chặn bởi finding mới](https://github.com/intech-digital/intech-enterprise-platform/actions/runs/49958264421) giữ FAIL.

npm audit0; NuGet/model/CLI checks theo CI và evidence Local. Không actual data/config/credentials trong Git/images/artifact whitelist. HTTPS/DP validators unit-tested, deployed security/TLS/firewall/real delivery/physical devices/UAT NOT RUN.

