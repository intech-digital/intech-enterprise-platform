# Đối soát quyền Legacy với ERP

Dành cho người vận hành khi nối lại được máy chủ Staging. Công cụ chỉ đọc và chỉ lập kế hoạch. Không có lệnh áp dụng, không ghi vào Legacy, không kích hoạt tài khoản, không đổi mật khẩu.

**Trạng thái 29/12/2026:** công cụ **PASS** với dữ liệu giả lập. Đối soát dữ liệu thật **BLOCKED**: máy Local chưa có cấu hình token chỉ đọc, máy chủ Staging mất kết nối khi kiểm tra lại. Snapshot cũ chỉ để tham khảo.

## Các bước

1. **Lấy dữ liệu Legacy mới.** Dùng REST URL và token Read Only, truyền qua stdin riêng. Không dùng token ghi. Không đặt token trong lệnh, tệp cấu hình hay log.
   - Mua hàng (`kmh:`): `--procurement-source-capture <kho-private> <SHA-256 của URL nguồn>`
   - Kinh doanh (`qlkd:`): `--phase08 source-extract`, theo [Migration CLI](MIGRATION-CLI.md)
2. **Xuất quyền ERP.** Chạy trong image maintenance của Staging, chuyển kết quả vào tệp trong kho private, quyền `600`:

   ```bash
   dotnet Intech.DataMigration.dll --deploy-migrate access-export > <kho-private>/erp-access.json
   ```

   Lệnh đọc trong một giao dịch `READ ONLY`. Tệp có tên đăng nhập, không có mật khẩu hay mã băm.
3. **Lập kế hoạch.** Ba tệp nằm trong cùng kho private:

   ```bash
   dotnet Intech.DataMigration.dll --legacy-access --root <kho-private> --erp <kho-private>/erp-access.json \
     --procurement <snapshot-mua-hàng> --sales <snapshot-kinh-doanh> --output <kho-private>/access-plan.json
   ```

   Màn hình chỉ hiện số lượng. Chi tiết từng tài khoản nằm trong `access-plan.json`.
4. **Duyệt.** Chủ dữ liệu xem từng dòng rồi cấp hoặc thu quyền tại `/admin/users` và `/admin/procurement-projects`. Hai trang này kiểm tra lại quyền và ghi nhật ký.
5. **Chạy lại** bước 2 và 3. Chỉ ghi `PASS` khi `Status` là `CURRENT` và mọi khác biệt còn lại đã có người duyệt.

`Status` là `REFERENCE_ONLY` khi thiếu một nguồn hoặc có nguồn cũ hơn 24 giờ.

## Ý nghĩa kết quả

| Kết quả | Nghĩa | Xử lý |
| --- | --- | --- |
| `MATCH` | Quyền được so khớp nhau. Xem thêm `Notes`. | Không cần làm gì, trừ khi có ghi chú. |
| `MISSING_PERMISSION` | Có ở Legacy, thiếu ở ERP. | Cấp bổ sung sau khi duyệt. `Grant` là danh sách dự án. |
| `EXCESS_PERMISSION` | Có ở ERP, không có ở Legacy. | Hỏi lại trước khi thu. Có thể đã được duyệt sau khi chuyển đổi. |
| `SCOPE_MISMATCH` | Có cùng quyền nhưng khác dự án, công ty hoặc đơn vị. | Sửa phạm vi. |
| `IDENTITY_CONFLICT` | Một tên đăng nhập hoặc tài khoản chỉ tới nhiều người. | Xác minh danh tính. Không tự ghép. |
| `UNRESOLVED_MAPPING` | Chưa có tài khoản ERP, vai trò lạ hoặc dự án chưa liên kết. | Bổ sung ánh xạ rồi chạy lại. |

`Notes` ghi những việc cần người quyết định: `erp_inactive_needs_owner_decision`, `legacy_inactive_erp_active_needs_review`, `identity_needs_owner_confirmation` (chỉ trùng tên đăng nhập), `signing_list_needs_step_review` (danh sách ký Legacy không nói rõ bước ký) và các cờ Legacy không có quyền dự án tương ứng.

## Cách ánh xạ

Nguồn là bảng `PERMS` và `DEFAULT_PERMS` của Legacy Mua hàng, cộng cấu hình `cfg/perms`, `cfg/org` và danh sách dự án của từng người.

| Legacy | Quyền ERP |
| --- | --- |
| Dự án nhìn thấy | `project.read`, `proposal.read`, `norm.read`, `catalog.read` |
| `manageStaff`, `assignProj` | `project.access.manage` trên dự án nhìn thấy. Quyền quản trị tài khoản ERP được cấp riêng. |
| `viewPrice`, `priceProjects` | `price.read` |
| Giám đốc, Quản trị, Ban giám đốc | `contract.read` |
| `docHandover`, `deliver`, `order`, `docQuote` | `handover.write`, `delivery.confirm`, `tracking.write`, `attachment.write` |
| `pdg`, `pdgApprove`, `delPdg` | `evaluation.write`, `evaluation.approve`, `evaluation.archive` |
| `payment` | `payment.read`, `payment.write`, `payment.post` |
| `signCHT` | `proposal.sign.site_lead` |
| `importDX`, `propose`, `assign`, `dxRevoke` | `proposal.write`, `proposal.assign`, `proposal.archive` |
| `importTH`, `dmPropose`, `dmPrice` | `norm.write`, `norm.price` |
| `newCode`, `codeLib`, `quyUoc` | `catalog.request`, `catalog.maintain` |
| `siteUse`, `audit`, `auditApprove`, `supplier` | `inventory.write`, `inspection.write`, `inspection.approve`, `supplier.write` |
| `manageOrg`, `stockFlag`, `staleAlert`, `priceHist`, `dmEditCode` | Không có quyền dự án tương ứng. Chỉ ghi chú. |

Ba quyết định đã duyệt được áp dụng khi so sánh: Ban giám đốc và Giám đốc cần quyền trên mọi dự án, kể cả dự án tạo sau; nhân viên mua hàng (`own`) có quyền trên mọi hồ sơ của dự án được cấp; Quản trị Kinh doanh quản lý mọi công ty.
