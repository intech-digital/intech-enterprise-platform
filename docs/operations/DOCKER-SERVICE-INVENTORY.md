# Danh mục Docker

| Service | Runtime / UID | Dữ liệu và health | RAM rehearsal |
|---|---|---|---|
| intech-api | ASP.NET 10.0.16 Chiseled Extra / 1654 | keys, secrets; live/ready PG+Redis | 512 MiB |
| intech-worker | ASP.NET 10.0.16 / 1654 | keys; heartbeat dưới 30 giây | 512 MiB |
| intech-web | Nginx 1.30.9 Alpine vá OS / 101 | static readonly; live | 128 MiB |
| intech-nginx | cùng Web image / 101 | config readonly; API ready | 64 MiB |
| intech-postgres | PostgreSQL 17.12 Alpine non-root | named volume; pg_isready | 512 MiB |
| intech-redis | Redis 7.4.12 Alpine vá OS | AOF; PING; cache 64 MiB | 128 MiB |
| intech-storage | RustFS 1.0.7 vá OS / 10001 | volume; /health và S3 probe | 1 GiB |
| maintenance | ASP.NET 10.0.16 / 1654 | explicit secret/fixture; exit status | one-shot |

RAM là tham số rehearsal, chưa là sizing Production. App/Web/proxy readonly rootfs, bounded tmpfs, cap_drop ALL, no-new-privileges. .NET SIGTERM, Nginx SIGQUIT, stop grace 30 giây; Docker JSON rotation 10 MiB × 3. Dependencies không publish, console storage tắt.

Multistage SDK 10.0.405, Node24.22.1, locked restore/npm ci --ignore-scripts, Release outputs. OCI source/version/revision, CI truyền SHA. Maintenance chỉ có sales.synthetic.json, không private migration artifacts. Base/scanner digest pin trong Dockerfiles. Image IDs/dung lượng/layers Local ở artifacts/phase101-layer-review.json; không nhầm với registry digest. Runtime images khoảng 81/30/80/80 MB, số chính xác trong artifact.

