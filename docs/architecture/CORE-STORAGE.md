# Storage và Core settings — P02-B

## Kiểm tra giới hạn Phase05 — 16/12/2026

Đọc lại nguồn chính thức [MinIO](https://github.com/minio/minio): repository archive25/04/2026, AGPL3; không coi bản cũ là maintained. Đọc lại [SeaweedFS GHSA-25hp-4mw7-9c75](https://github.com/seaweedfs/seaweedfs/security/advisories/GHSA-25hp-4mw7-9c75): critical, affected>=4.34, patchedNone tại lần kiểm tra. Hai candidate chưa đáp ứng điều kiện lựa chọn Local; giữ kết quả manifest investigation Phase04 bên dưới, không pull/run/bypass và không chọn provider Production. Actual S3 vẫn BLOCKED độc lập; không chặn công việc draft/reporting không phụ thuộc file. Đây là điều tra có giới hạn, không phải khảo sát toàn bộ thị trường hoặc kết luận không tồn tại lựa chọn khác an toàn.

## Cập nhật Phase04 — 16/12/2026

Kiểm tra lại `docker manifest inspect minio/minio:RELEASE.2025-09-07T16-13-09Z` vẫn denied/unauthorized. [Upstream MinIO](https://github.com/minio/minio) đã archive25/04/2026 và thông báo không còn maintain; AGPL3 và hướng AIStor riêng cần review nếu chọn sau này. Không dùng binary/image cũ không có maintenance hoặc thay license ngầm. Candidate `chrislusf/seaweedfs:4.58` có Linuxamd64 manifest `sha256:58259df0b7271a0143c8e98f0faf0326a6049d8791cb26bb93457d13fab8c485`; upstream có release14/12/2026, Apache2. Tuy nhiên advisory critical GHSA bên dưới vẫn affected≥4.34, patchedNone tại lần đọc lại. Không pull/run/adopt candidate; khả năng tương thích AWSSDK.S3 thực tế chưa được test, dù adapter hỗ trợ endpoint/path-style/SigV4. Không bypass auth/TLS/advisory, không dùng storage container dự án khác.

Sales UI đọc metadata, hiển thị kho tệp chưa sẵn sàng và không bật tải lên/xuống. Browser actual API trả503 cho upload; chỉ chứng minh fail-closed. Private bucket, anonymous denial, upload/download/checksum/archive/interrupted-upload/recovery trên S3 thật vẫn **BLOCKED**, không full Phase04PASS. Không chọn provider Production.

## Runtime investigation

MinIO `minio/minio:RELEASE.2025-09-07T16-13-09Z` tiếp tục trả registry denied/unauthorized khi `docker manifest inspect`, không phải lỗi kết nối ứng dụng hoặc TLS. Không đủ manifest để xác nhận platform compatibility và digest; không dùng tag latest hay đổi registry bí mật. Phase01 đã thử các tag quay.io không có manifest. Docker daemon/postgres/redis vẫn hoạt động nên đây không phải bằng chứng daemon hỏng. Không dùng MinIO container có sẵn của workspace khác, không lấy credential từ nó.

Đã đánh giá SeaweedFS như alternative Local: [release4.58 ngày14/12/2026](https://github.com/seaweedfs/seaweedfs/releases/tag/4.58), image chrislusf/seaweedfs:4.58 trả manifest digest; platform/runtime chưa thử vì không adopt; source có [Apache2 license](https://raw.githubusercontent.com/seaweedfs/seaweedfs/master/LICENSE). Tuy nhiên [GHSA-25hp-4mw7-9c75](https://github.com/seaweedfs/seaweedfs/security/advisories/GHSA-25hp-4mw7-9c75) được upstream ghi critical, affected>=4.34, patched version none tại thời điểm đọc, liên quan S3Tables/Iceberg/Lance/IAM. Không tự chọn bản cũ4.17 để né một advisory và không khẳng định workaround chưa kiểm chứng là đủ. **Không pull/run/adopt alternative này. Actual S3 integration BLOCKED** cho đến khi có runtime/tag/config được xác minh bảo mật. Không tắt TLS validation hoặc mở anonymous/public bucket. Production provider/license/maintenance vẫn chưa chọn.

Giữ nguyên IObjectStorage stream contract và AWSSDK.S3 adapter. App mặc định storage disabled, endpoint upload resolve storage trả503; không có fake fallback trong runtime ứng dụng. Tests inject adapter fake trong TestServer riêng, không phải S3 integration PASS. Không có bucket creation/public policy endpoint. Khi provider đã được duyệt, bucket private phải provision explicit bởi operator; API chỉ dùng configured bucket và opaque keys, không bucket/key do client chọn.

## Metadata, access và failure states

`storage.objects` PostgreSQL chỉ metadata: UUID, owner UUID FK, company FK, optional BU composite FK, opaque key unique, filename/type/bytes/SHA256/state/version/UTC timestamp. Không binary/Base64 ở PostgreSQL/Redis. `resourceType=core-admin`, chỉ director/admin và company/BU grant tương ứng; chưa liên kết Sales. API không trả ObjectKey/bucket. Download xác thực cookie + resource scope lại, Content-Disposition attachment và nosniff; không có query-token hoặc public URL. Future signed URL phải thời hạn ngắn và được xét quyền, chưa cần hiện tại.

Upload raw stream với `Content-Type`, URI-encoded `X-File-Name` và CSRF header. Company/BU query được validate bằng database/policy, không tin frontend. Bounded input<=3MiB; PDF/PNG/JPEG allowlist và magic bytes, filename control/path sanitization. Đây là validation cơ bản, **chưa malware/content-security scan toàn tài liệu**. Đọc object để verify và download cũng dùng bounded output stream theo metadata size, SHA256 exact bytes; checksum mismatch không trả nội dung.

1. Ghi Pending metadata + file_upload_started audit trước Put.
2. Put stream, CopyTo verify length/checksum, sau đó Ready + success audit trong cùng transaction DB.
3. Put/verify/DB completion lỗi → cố Delete với timeout, mark Failed khi cleanup được hoặc Orphaned khi xóa lỗi. Nếu DB outage chặn ghi trạng thái thì Pending còn là nguồn đối soát; không giả định distributed atomic transaction.
4. DELETE bằng file ID + If-Match: mark DeletePending + audit, xóa object, rồi Archived + audit. Xóa object lỗi giữ DeletePending, trả503 để retry/reconcile. Không xóa metadata/history.
5. POST /files/{id}/reconcile với quyền/If-Match: dọn object ở Pending/Failed/Orphaned/DeletePending và archive; Ready bị từ chối409. Không tự chạy sweeper hoặc xóa object ngoài metadata. Chưa có scan inventory phát hiện object không có metadata; các orphan phát sinh sau Pending có record để xử lý.

Tests PostgreSQL + fake adapter đã cover file bytes/checksum/invalid/oversize, cross-company/viewer denial, corrupted read, archive, Put+Delete failure, orphan repair và DB failure **sau** object write/cleanup. Direct AWSSDK stream abstraction tests Phase01 vẫn giữ. S3 private bucket/anonymous deny/TLS/provider behavior chưa runtime test, được ghi BLOCKED.

## Typed settings

`storage.file_policy`: UUID/version/UTC, CompanyId nullable unique nulls-not-distinct; MaxUploadBytes1024..3145728 và AllowedTypes subset PDF/PNG/JPEG không rỗng. Global chỉ director; company scope admin phải có explicit company-wide grant, không cấp qua BU hẹp. CSRF/If-Match/audit áp dụng. Global là trần, company chỉ thu hẹp: upload dùng min(size) và intersection(types). Raw company config có thể rộng hơn nhưng không mở rộng effective permission. Inheritance này là conservative Local security policy, chưa thay đổi business policy được duyệt.

Không có arbitrary settings key/value hoặc config dump. HTTP JSON reject unknown DTO fields, nên gửi `secret` ngoài contract bị400; không lưu real integration secrets hoặc secret values trong bảng. Storage credentials chỉ qua private Local configuration, được guard loopback và không expose. Chưa cần secret-reference setting vì chưa có Core use case cần nó; external SMTP/ERP/AI/MQTT/Web Push luôn disabled.

## Cập nhật được xác minh Phase 08.1 và Phase09

Phase08.1:68/78blockingchecks giải quyết,10nghiệp vụ còn mở;28reviewdeterministic,5approvedinactive/viewer. Import13customers/13opportunities/12inactiveusers; quarantine6/7.72targets,5configaccounted/disabledprojection,5filemetadata/rawbytes giữ riêng. Explicitcreationevents xác định11createdAtabsence, raw/provenance/ImportedAt tách biệt. Financialsubset8742checks/0discrepancies và49tableapplicationrestore; khôngfullmigration/credentialactivation/cutover. FullDemo oldfingerprintFAIL ởnotifications.policies/reporting.alert_issues giữ nguyên; field-level lịch sử chưa chứng minh. [Phase08.1](../operations/PHASE-08.1.md), [QA09](../operations/PHASE-09.md) ghi hiện trạng/evidence mới. KhôngRedis/Legacywrite/remoteGit/deploy; ERP07DEFERRED.

## Phase09: provider Local được kiểm thử bằng dữ liệu giả

Đã đọc license Apache-2.0 của tag1.0.7 và44published advisories qua publicGitHubAPI: các affected/patched ranges ghi nhận đều thuộc bản cũ, không được diễn giải như image vulnerability scan. [RustFS1.0.7 license](https://raw.githubusercontent.com/rustfs/rustfs/1.0.7/LICENSE), [advisories](https://github.com/rustfs/rustfs/security/advisories), [official Docker configuration](https://docs.rustfs.com/en/installation/container/docker). Manifest registry accessible, Linuxamd64 digest `sha256:d56a18b722567850f35bb11f9767d145809e5a98548d4fd3b20fd77318db8774`; không latest/preview/authbypass.

QualityStorageTests khởi tạo containerTestcontainers riêng, randomcredentials chỉmemory, no-new-privileges,1GiB/2CPUcap, chỉloopbackS3port, console khôngpublish, khôngvolumeprojectkhác. ActualAWSSDK.S3/S3ObjectStorage chạy privatebucket/anonymousdeny/exactbytes/checksum/restart và CorefileAPIquaDI thật với isolatedTestconfig: scopedread/write/archive/crosscompanydeny. **PASS LOCAL isolated S3 component/API**, actualMigration5attachments/Demooperatorstorage vẫnchưaenable. HTTPloopback khôngcertificatebypass, ProductionTLS chưaverify; imageSBOM/vulnerabilityscan/hardening/objectbackup/malware/conditionalconcurrentmigrationupload chưafullacceptance.

SeaweedFScritical[GHSA-25hp-4mw7-9c75](https://github.com/seaweedfs/seaweedfs/security/advisories/GHSA-25hp-4mw7-9c75) vẫnpatchedNone khiđọc lại, khôngadopt. Không sửdụngunrelatedMinIO. Kếtquả này cậpnhật blocker“khôngcóproviderđãtest”; không tự đóngfullattachmentmigration/Productionstoragegate.
