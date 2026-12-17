# Kiến trúc deployment

Một API, một Worker, Web static và maintenance CLI explicit; modular monolith giữ nguyên. PostgreSQL authoritative, Redis cache, S3 adapter cho object storage.

```mermaid
flowchart LR
  Browser --> Proxy[Nginx cùng origin]
  Proxy --> Web[React static và PWA]
  Proxy --> API[ASP.NET Core API]
  API --> PG[(PostgreSQL)]
  API --> Redis[(Redis)]
  API --> S3[(Private S3)]
  Worker[Worker heartbeat] --> PG
  Maintenance[Explicit CLI] --> PG
  API --- Keys[Persistent key ring]
  Worker --- Keys
```

Local project intech-package-<instance>, mạng private internal cho dependencies, ingress chỉ nối proxy; chỉ 127.0.0.1:5188 publish. Volumes postgres/redis/storage/keys mới, không Foundation/Demo/Migration. Restore project UUID riêng, không ghi đè nguồn.

compose.deployment.yaml là template Staging/Production dùng PostgreSQL/Redis/S3 external qua config; không tự dựng database server. Nếu chọn self-host, Phase10.2 phải bổ sung TLS/topology/sizing/backup; RustFS Local chưa được nhận làm provider Production. Không hardcode domain/IP cuối.

Deployed profile yêu cầu HTTPS origin, AllowedHosts exact domain, trusted proxy IP cụ thể, ForwardLimit=1, PostgreSQL VerifyFull, Redis TLS/auth, S3 HTTPS và DP certificate. Proxy đặt lại forwarded headers, không trust-all. HTTP Packaging chỉ dành synthetic loopback. Backend HTTP chỉ trong private network được kiểm soát.

API/auth/business no-store, không shared cache. Proxy JSON log chỉ status/duration/correlation ID; raw error log tắt để tránh URI/query/header/body nhạy cảm. Health/status/safe application logs phục vụ chẩn đoán. SPA/PWA cùng origin, SW scope /notifications/, không cache business. Upload proxy 4 MiB, app policy 3 MiB, timeouts hữu hạn; shared DNS zone cập nhật upstream sau restart.

