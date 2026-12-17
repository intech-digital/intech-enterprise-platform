# Roadmap hiện hành

**Cập nhật RC.3:** Staging đã mở cho đội test LAN/VPN theo phạm vi được duyệt. Xem [nghiệm thu LAN mới](operations/PHASE-10-LAN-ACCEPTANCE.md),366 regression và68 direct LAN checks PASS; các số RC.2 phía dưới là packet lịch sử. Phase10 PARTIAL, Production NOT RUN, Phase11 NOT STARTED.

Phase01–06: Core/Sales/Automation/Notifications kiểm chứng Local synthetic. Phase07 ERP DEFERRED. Phase08/08.1 PARTIAL, promoted subset riêng, quarantine và 10 business checks còn gate. Phase09 QA Local chấp nhận có điều kiện, QA05/06/07 còn theo dõi.

Phase10.1 giữ evidence packaging/RC.1 tại [gate lịch sử](operations/PHASE-10.1.md). [Phase10 controlled Staging](operations/PHASE-10.md) đã phát hành Private RC.2 và triển khai synthetic trên server:7healthy,348 regression,59 server functional checks,5roles/Worker/session/PWA và restore40tables/API financial comparison PASS. [Acceptance](operations/PHASE-10-ACCEPTANCE.md) là PARTIAL: off-serverDR, domain/publicTLS, business UAT/devices/SMTP, hard quota và compatible binary rollback còn gate. Phase11 NOT STARTED; Production, employee activation và delivery ngoài NOT RUN.
