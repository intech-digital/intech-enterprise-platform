# Rehearsal Local

Không Vite trong luồng này. Chạy từ repository:

```text
node tools/release-package.cjs init
node tools/release-package.cjs validate
node tools/release-package.cjs build
node tools/release-package.cjs dependencies
node tools/release-package.cjs migrate
node tools/release-package.cjs seed
node tools/release-package.cjs storage-smoke
node tools/release-package.cjs start
node tools/test-package.cjs
node tools/package-backup.cjs
node tools/package-rollback.cjs
node tools/release-package.cjs ps
```

Web http://127.0.0.1:5188; credentials chỉ private seed file, không in/chat. Seed24/45/12, đổi password bắt buộc, rerun không reset. Smoke tạo thêm synthetic records riêng, không thay baseline Demo24/45/12.

Local55 check PASS: readiness PG/Redis, anonymous/CSRF/RBAC/scope, customer/opportunity/draft/classification, exact decimal/KPI, S3 upload/download/checksum/archive, inbox/PWA/SW, immutable assets/no-store business, cookie/data sau restart và stale If-Match. Fresh CI profile có thêm bốn kiểm mandatory password change. OS notification/external push NOT RUN.

Sửa lỗi thực tế: tmpfs flow YAML chưa quote; AWSSDKv4 null bucket list; /notifications trùng thư mục static; DNS cache khác nhau từng Nginx worker; Linux secret ownership. Không bỏ auth assertions hoặc mở guard actual DB.

Backup40 bảng khớp, S3 bytes/key-ring archives match. Rollback đổi OCI version cùng source/schema, không chứng minh historical GA binary compatibility. Integration suite kiểm nâng năm Core migrations cũ lên hiện tại và giữ metadata. Chỉ proxy loopback publish, không resource Docker ngoài project. Readiness API không thay S3 object readiness; recovery chờ hữu hạn. Giữ các FAIL trước sửa.

Probe outage S3 thật trong packaged stack: dừng riêng provider synthetic, upload trả lỗi, metadata Orphaned được giữ; restart rồi reconcile chuyển Archived PASS. Không dùng actual files. Chiseled-extra có proof UID1654 về ICU tiếng Việt, IANA timezone và certificate-protected DP recovery qua hai container bằng certificate synthetic; không thay nghiệm thu certificate/vault thật.

