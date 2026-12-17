# v0.1.0-rc.1

Release candidate cho packaging và kiểm chứng Local synthetic. Chưa Production-ready.

API, Worker, Web/Nginx và maintenance CLI có image riêng; restore dependency locked, runtime Linux non-root, secrets mount ngoài image, Data Protection key ring bền vững và migration chỉ chạy bằng lệnh rõ ràng. CI kiểm tra source, database, browser, container, SBOM và rehearsal qua Nginx trước khi cho phát hành Private GHCR bằng SHA và RC tag. Dùng digest trong triển khai.

Giữ QA-05 về danh mục quản trị chưa phân trang làm điều kiện nghiệm thu trước deployment; QA-06/07 P3 còn mở. Phase 07 DEFERRED; Phase 08/08.1 PARTIAL, quarantine và 10 business checks giữ nguyên. Nhân viên thật chưa kích hoạt; tệp Migration thật chưa chuyển; business UAT PENDING. SMTP/Web Push/AI/ERP/MQTT bên ngoài tắt. Phase 10.2 chờ thông tin server/domain/TLS và phê duyệt thực hiện. Phase 11 NOT STARTED.

Kết quả, SHA, digest, migration và scan của bản phát hành nằm trong `release-manifest.json`, SBOM và báo cáo scan đính kèm Private release. Xem `docs/operations/PHASE-10.1.md` để phân biệt kiểm chứng Local, GitHub và các điều kiện chưa chạy.
