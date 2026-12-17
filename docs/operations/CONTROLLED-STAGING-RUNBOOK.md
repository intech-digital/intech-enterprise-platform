# Vận hành Staging có kiểm soát

Operator chạy qua SSH xác minh hostkey; credential inject riêng,không commandarguments. Root `/opt/intech-enterprise-platform`,project `intech-staging`;gateway localhost18081. Không động sharedDocker/Nginx/firewall/Tailscale hoặcProduction. Ngân sách đãduyệt4vCPU/8GiB/40GiBmanagement,chưa cóhardquota.

`scripts/staging/configure.py` chỉ tạo directory chưa tồn tại,với project approval receipt,machinehash,instance/subnets đãsoát. CA/privatekeys/PGowner,migration/app/backup roles/Redis/storage/DP/seed đều random mới và filepermission theoUID. Không reuse SSH/Legacy/Localsecret. Không dùng config.json hoặc release.env làmreport.

Sau review/PrivateRC phát hành, lưu exact release manifest và dependency image ID inventory đượcscan trong project. Project-specific registrylogin bằng `DOCKER_CONFIG` riêng,không sửa root/homeDockerconfig. Kéo4appimages theoimmutable digest;dependencyimages giữpinnedversions vàsha256 thực tế. Kiểm OCIrevision/source/arch vàactualcontainerimageID saupull. Không floatinglatest.

Chạy `sudo python3 /opt/intech-enterprise-platform/scripts/staging/manage.py <operation>` với `preflight`, `resource-check`, `config`, `pull`, `dependencies`, `migrate`, `seed`, `storage-smoke`, `start`, `health`, `status`. Lệnh luôn explicitComposeproject/file,exactmachine/engine/instance,concurrencylock vàpreservationguard. Schemaapply tườngminh,khôngstartupmigration. Sauapply revokeappwrite vàohistorytables. `seed` chỉownedStaging synthetic;không resetpassword hoặcimportactual.

`restart --service intech-api`/Worker/storage chỉallowedownedservice,đợihealth vàsoátbaseline. `stop` giữvolumes. Không `down -v`,prune toàncục hoặcdownmigration. Nếu existingbaseline khác,port/subnet/receipt/digest/resource/security khôngđạt thìchặn riêngtácvụ,không tựsửa projectkhác.

Truy cập:

```powershell
ssh -N -o StrictHostKeyChecking=yes -o ExitOnForwardFailure=yes -L 127.0.0.1:18081:127.0.0.1:18081 <operator>@<approved-server>
```

Mở `https://localhost:18081`. CAproject phảiđược cungcấp vàtrust đúngscope;không dùngignoreHTTPS đểcoiTLS đãPASS. Browserautomation rehearsalpin exactleafSPKI,Node/APIrequests xácminhprojectCA+hostname. Khôngđây làpublicHTTPS/physicaldeviceacceptance. Copy bootstrapaccount chỉqua privatepath cóquyền;khôngpastepassword/chat/screenshot.

Backup: `sudo python3 .../recovery.py backup`;restore: `.../recovery.py restore`. EncryptAES256CBC+PBKDF2-600000+HMAC kiểmtrướcdecrypt;configuration/secrets/keyring chỉtrongarchivebảovệ. ChỉStaging synthetic nhỏ,guard boundedDB;newDB/newvolumes,khôngserviceRestore tựchạyWorker. Backupkey cần escrowriêng,offserverdestination vàretention/RPO/RTO approval. HiệnkhôngoffserverDR.

Rollback: giữmanifest/imagecũ;soátmigrationIDs,schemascompatibility vàverifiedbackup. VớiRCđầu cùngmigration13ids,sửaappkhôngschema cóthểrehearsal đổiAPI/Worker/Webimage vàreturn;không suyRC.1fixsession. Nếu schema khôngcompatible,forwardfix hoặcrestoretargetmới vớiwritefreeze đãduyệt,khôngoverwriteDBđangcówrites. Production khôngauto rollback/deploy.

Production chuẩn bị bằng common `compose.yaml` cộng `production.overlay.yaml`, `production.variables.template` và `production.config.template.json`. Overlay thay environment thành Production, DB độc lập và gateway loopback18080; ngân sách đồng thời phải duyệt riêng. Template có `Approved:false`, workers/transports/external delivery disabled; thiếu secret/receipt/domain/budget sẽ fail. Không dùng `configure.py --local` để tạo Production và không chạy `manage.py start` cho Production. Chỉ static Compose validation; actual Production runtime NOT RUN.

Monitoring: actualcontainerhealth/restart/OOM,heartbeat,CPU/RAM/PID,backlog,PGconnections,WAL/storage/keys/logs/backups/imagegrowth,disk/inodes vàCAcert90ngày. HostCPU>80%/RAMavailable<12GiB/disk>70%warning,>80%critical làngưỡngđềxuất;dừngsyntheticload nếu códegradationkhôngđợingưỡng. `resource-check` chặntácvụmới khôngchứngminhfilesystemkhôngđầy. Khôngtựxóa backup hoặcglobalimages.

Server yêu cầu disk usage dưới80% và còn ít nhất6GiB. Rehearsal Local/CI trong namespace tạm riêng chỉ áp dụng ngưỡng còn6GiB vì dùng chung filesystem với toolchain có sẵn; tỷ lệ sử dụng vẫn được ghi nhận. Phân biệt này không áp dụng cho `/opt/intech-enterprise-platform/staging`. Archive export phục vụ kiểm tra image layers được xóa sau kiểm tra, giữ báo cáo hash/layer; không prune Docker.

Packaging run49998584094 bị chặn đúng vì còn5,62GiB, chưa tới6GiB. CI dùng builder riêng theo runID/attempt, nạp image vào engine rồi xóa đúng builder/cache đó; không global prune hoặc xóa image/volume dữ liệu. BuildKit official Moby v0.35.2, Apache-2.0, pin OCI index digest; chỉ là build tool CI, không cài lên server. Server thresholds giữ nguyên.
