# Backup, restore và rollback

Local package-backup.cjs xác minh project label, quiesce API/Worker, lấy object fingerprint, dừng storage, pg_dump custom + tar storage/keys vào private directory với checksums. Restore project UUID mới, kiểm labels/DB rỗng, khớp40 bảng và tar/S3 bytes; giữ volumes nguồn/restore. Không down -v.

Đây khác backup actual Migration49 bảng của Phase08.1/09. Không đọc/restore artifacts thật vào app. Synthetic backup không chứng minh encryption/retention/offsite Production.

Linux operate.sh backup|restore và backup.sh là future template: libpq private files, VerifyFull/receipt, pg_dump custom, GPG company recipient/checksum, restore chỉ DB mới intech_restore_<uuid> rỗng với receipt riêng. Không tạo/xóa DB tự động. Shell syntax PASS; runtime server/external PG/GPG/vault NOT RUN. Cần kiểm client version/roles/company recovery key.

Production S3 cần chốt provider versioning/snapshot/copy, retention/encryption và restore checksum từ bucket mới; không sync-delete. Self-host RustFS dùng quiescent volume+metadata/ownership và kiểm object layer sau restore mới. External S3 backup execution NOT RUN; không coi tar là backup chung cho mọi provider.

DP key ring đi cùng DB/object release; certificate/PFX/password ở vault riêng, giữ historical certificates để giải mã keys cũ. Local archive content match, deployed PFX recovery chưa kiểm. Không regenerate keys hoặc reset employees để che lỗi.

Rollback Local đổi hai Web/proxy images có OCI versions khác rồi quay về current, cùng source/schema, health/SPA PASS. Historical binary compatibility NOT RUN. Phase10.2 phải review schema/model/contract và backup trước rollback digest cũ. Incompatible schema: forward fix hoặc restore môi trường mới rồi reconcile/chuyển traffic được duyệt; không tự down-migrate/ghi đè DB.

