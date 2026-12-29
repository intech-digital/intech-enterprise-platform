# Quản trị ERP và đối soát danh tính

## Triển khai trên mã nguồn

- ERP Portal lấy danh sách ứng dụng từ `/api/auth/me`. API dùng cookie, phiên PostgreSQL, CSRF và chính sách ERP hiện hành. Đăng nhập, đổi mật khẩu và hồ sơ dùng chung ở `/login` và `/account`.
- `/admin` mở theo quyền từ API. Quản trị viên được xem người dùng trong phạm vi hiện có. Người được ủy quyền Mua hàng chỉ có quyền quản trị dự án đã được cấp. Bộ lọc URL và vai trò hiển thị từ Legacy không tham gia cấp quyền.
- Kinh doanh và Mua hàng liên kết đến danh sách người dùng tập trung. Các đường dẫn cũ chuyển hướng tới trang hiện hành. API tương thích và các kiểm tra nghiệp vụ, ký, tạo đề xuất, thu hồi và cấp lại quyền theo dự án được giữ lại.
- Danh mục module đăng ký trên API. Module cung cấp hàm kiểm tra truy cập, danh mục quyền và phép chiếu quyền đã cấp. Hệ thống tiếp tục dùng vai trò Kinh doanh và quyền Mua hàng theo công trình, hành động và phạm vi hồ sơ. Màn hình vai trò/module đọc cấu hình đã đăng ký và dẫn tới quản trị tài khoản theo phạm vi. Một module mới vẫn cần định nghĩa cách lưu và thực thi quyền nghiệp vụ của module đó.
- Core hiện lưu một vai trò hệ thống chính trên mỗi tài khoản. Mô hình cấp nhiều vai trò có phạm vi và danh mục quyền có thể sửa còn cần mapping được duyệt. Màn hình liên kết Legacy phục vụ tra cứu và đối soát.
- Migration `20261228013809_ErpOrganizationDirectory` bổ sung hai bảng tổ chức. Phòng ban, chức vụ và quan hệ trực thuộc có quản trị riêng. Quan hệ trực thuộc không tham gia đánh giá quyền dữ liệu hoặc quyền dự án. Migration không tự ánh xạ chức vụ dạng văn bản, không tạo tài khoản, không cập nhật phân quyền Legacy và không chạy khi API khởi động.
- Đặt lại mật khẩu, khóa, mở khóa và thu hồi phiên có API riêng, kiểm tra `If-Match`, phạm vi và vai trò đích. Khóa đăng nhập thu hồi phiên hiện hành. Thay đổi vai trò, phạm vi tổ chức và quan hệ trực thuộc có audit.

## Bằng chứng đối soát đã có

| Chỉ số | Kết quả quan sát |
| --- | --- |
| Tài khoản nguồn Kinh doanh / Mua hàng | 12 ở revision 358 / 24 ở revision 1937. |
| ERP trước đợt cập nhật quyền Kinh doanh ngày 26/12 | 30 tài khoản. Snapshot cũ có 0 chỉ Kinh doanh, 21 chỉ Mua hàng, 2 có cả hai, 7 chưa có module. Hai tài khoản có cả hai là tài khoản kiểm thử được giữ lại. |
| Liên kết Mua hàng | 24/24 khớp dấu vết định danh trong báo cáo nguồn. Trong snapshot cũ, 21 tài khoản đủ điều kiện đăng nhập. |
| Liên kết Kinh doanh | Biên nhận cập nhật sau snapshot ghi 11 liên kết và 11 phạm vi đã xác minh từ 12 tài khoản nguồn. Số liên kết không phải số tài khoản hiện có thể truy cập module. |
| Xung đột và ngoại lệ | Báo cáo đầu có 7 tên đăng nhập trùng giữa hai nguồn. Biên nhận sau ghi 0 xung đột tên chuẩn và 2 hồ sơ còn chờ xử lý. Một hồ sơ inactive chưa có phạm vi ERP, hồ sơ còn lại active và thuộc diện chỉ Mua hàng trong biên nhận. |
| Quyền hiệu lực trước/sau của lần này | **BLOCKED** cho dữ liệu thật. Chưa có bản so sánh mới với trạng thái sau biên nhận. Chưa kết luận từng thiếu quyền, dư quyền, phạm vi sai hoặc tái gán Chỉ xem. |
| Thay đổi dữ liệu trong lần này | 0 tài khoản được ghép, kích hoạt, đổi mật khẩu hoặc khôi phục quyền trên Staging. |

Các số liệu dùng snapshot và biên nhận nội bộ theo từng thời điểm. Hồ sơ chi tiết nằm trong kho private. Hai ngoại lệ cần xác nhận định danh, phạm vi Kinh doanh và căn cứ của thay đổi ERP trước khi ghi. Đối soát chỉ đọc cần so sánh theo từng bộ `(tài khoản, module, vai trò hoặc hành động, loại và ID phạm vi)` với các thay đổi ERP đã duyệt. Giữ các trường hợp chưa đủ căn cứ ở `UNRESOLVED_MAPPING`, `IDENTITY_CONFLICT` hoặc `SCOPE_MISMATCH` theo bằng chứng. Kết quả tương đương chỉ có thể ghi `MATCH` sau khi so cả trạng thái tài khoản và điều kiện nghiệp vụ.

### Sai lệch quy tắc cần đối soát

- Trong mã Kinh doanh Legacy, vai trò `sale` chịu kiểm tra người phụ trách khi sửa cơ hội. Khách hàng chịu kiểm tra công ty/đơn vị và quyền xóa. ERP hiện áp dụng đúng như vậy từ đợt 28/12.
- Mã Mua hàng Legacy xử lý các cờ `manageStaff`, `assignProj`, `manageOrg` và các danh sách dự án ký, dự án xem giá riêng. Một số quyền Legacy dựa trên mã công ty hoặc chức danh. Trong ERP quyền quản trị tài khoản, quản trị dự án, xem giá và ký được cấp riêng. Cần xác minh từng phạm vi trước khi ánh xạ các cờ Legacy thành quyền ERP.

## Kiểm thử Local

| Kiểm tra | Kết quả |
| --- | --- |
| Khôi phục dependency theo lockfile, .NET build | **PASS**. Build trong thư mục riêng, 0 warnings và 0 errors. |
| Kiểm thử đơn vị .NET | **PASS** 224/224. |
| PostgreSQL tích hợp | **PASS** 43/43 ở lượt chạy theo phạm vi Core, quyền Mua hàng, migration và backup/restore. Có ca Giám đốc được tạo đề xuất trong phạm vi đã cấp và bị từ chối ngoài phạm vi. Lượt kiểm tra lại 4 ca Mua hàng về ký, định mức, chứng từ và giao dịch đều **PASS**. 17/17 ca Core qua ở lượt cuối. |
| Toàn bộ test .NET tích hợp | **FAIL** ở lượt đầu, 179 PASS, 8 FAIL, 1 skipped. Các ca lỗi thuộc phạm vi trên đã được kiểm tra lại. Một lỗi hộp thư Mua hàng từng tái hiện trên `HEAD` trước thay đổi và đã qua ở lượt chạy lại trên bản này. Toàn bộ test tích hợp chưa chạy lại sau các lượt xác minh có trọng tâm. |
| Frontend | **PASS** npm ci, typecheck, lint, 44/44 Vitest, build và audit. |
| Trình duyệt Local | **PASS** 2/2 smoke, 2/2 Core trên desktop/mobile, 3/3 Kinh doanh và nhóm Mua hàng có dữ liệu PostgreSQL riêng gồm công ty/đơn vị, phạm vi tạo đề xuất và xem trước chữ ký. |
| Kiểm tra mã nguồn và dependency | **PASS** repository guard, Gitleaks lịch sử và tệp thay đổi, NuGet audit, kiểm tra mô hình EF, sinh SQL migration, Worker smoke và CLI smoke/dry-run. |
| GitHub Actions và áp dụng migration Staging | **NOT RUN**. |

## Cổng Staging và rollback của lượt trước

Staging trả HTTP 200 cho `/login` và `/api/environment`, API phiên chưa đăng nhập trả HTTP 401. Biên nhận nội bộ gần nhất tìm được ghi revision `8a89053`. HTTP 404 ở `/health/ready` qua địa chỉ công khai khiến trạng thái sẵn sàng của PostgreSQL chưa được xác minh bằng đường dẫn đó.

Triển khai bản mới **BLOCKED** tại cổng đối soát quyền. Trước khi phát hành cần kết quả so sánh cập nhật, xác minh môi trường và quy trình backup/restore riêng đã có. Migration chỉ thêm bảng và ràng buộc. Khi rollback ứng dụng, phục hồi cặp image đã ghi nhận trước phát hành, giữ migration bổ sung và dữ liệu mới để đối soát. Dùng bản backup được xác minh trên database phục hồi riêng khi cần phục hồi dữ liệu, với quy trình xử lý các giao dịch phát sinh. [Quy trình Staging và rollback Mua hàng](PROCUREMENT-LEGACY-MIGRATION.md)

## Đợt tiếp nối ngày 28/12/2026

- Giám đốc theo vai trò hệ thống ERP có quyền trên Sales và Mua hàng theo chính sách toàn ERP. Các quy trình duyệt, gán người ký, kiểm tra phiên, trạng thái và audit tiếp tục được thực thi. Danh sách nhận thông báo Kinh doanh tiếp tục lấy phạm vi thực tế đã cấp.
- Nhân viên Kinh doanh được sửa khách hàng trong công ty và đơn vị được cấp. Sửa cơ hội vẫn theo người phụ trách và các điều kiện chuyển trạng thái. Quyền lưu trữ tuân theo giới hạn xóa của Legacy.
- `20261228021145_ErpScopedRoles` bổ sung danh mục vai trò và quan hệ cấp vai trò theo phạm vi. Mua hàng đánh giá đồng thời quyền trực tiếp và từng vai trò gắn đúng một dự án. Giám đốc có thể cấu hình vai trò và cấp cho người dùng đã tham gia Mua hàng thuộc đúng tổ chức. Kinh doanh tiếp tục dùng vai trò nghiệp vụ hiện có. Cơ sở dữ liệu diễn tập phục hồi từ bản sao Staging mã hóa có 102 bảng hiện hữu khớp fingerprint trước và sau hai migration.
- Baseline Staging hiện tại ghi 30 tài khoản, 7 dịch vụ khỏe và revision `8a89053`. Trong 27 tài khoản active, không bị khóa và không có cờ đổi mật khẩu, 4 có Kinh doanh, 15 có Mua hàng và 8 có cả hai. Điều kiện đếm này phản ánh quyền module, khác với số tài khoản có verifier đăng nhập đã xác minh.
- Dữ liệu Redis mới **NOT RUN** vì phiên làm việc thiếu cấu hình nguồn chỉ đọc đã xác minh. So snapshot đã duyệt với dữ liệu Staging hiện tại cho thấy 10/12 tài khoản liên quan Kinh doanh đã có quyền Sales và 21/24 tài khoản liên quan Mua hàng đã được ghi nhận tham gia. Một hồ sơ Kinh doanh inactive có quyền Sales được tắt rõ ràng. Hồ sơ còn lại có vai trò Giám đốc ERP và được áp dụng chính sách module của vai trò đó. Cả hai hồ sơ giữ nguyên liên kết danh tính và trạng thái. Ba tài khoản Mua hàng chưa tham gia đang inactive.

Tám ca từng lỗi đã được xác minh trong lượt tích hợp cuối.

| Ca kiểm thử | Nguyên nhân hoặc bằng chứng |
| --- | --- |
| `Fresh_and_repeated_migrations_preserve_module_histories_and_restrict_staging` | Mốc lịch sử Core cũ. Đã cập nhật và kiểm tra chạy migration lại. |
| `Fresh_and_Phase02_upgrade_keep_applied_five_migrations_and_existing_storage_metadata` | Mốc lịch sử Core cũ. Đã kiểm chứng cả lịch sử trước nâng cấp và migration cuối. |
| `Application_backup_restores_business_ledger_and_offline_financial_outputs_in_new_database` | Số bảng mong đợi cũ. Đã kiểm tra thêm các bảng mới trong bản phục hồi. |
| `Shared_inbox_delivers_only_current_authorized_assignees_and_rechecks_revocation` | Một lượt trả 403 và tái hiện trên `HEAD` trước thay đổi. Qua ở lượt kiểm tra riêng và lượt cuối. |
| `Procurement_overview_uses_proposal_scope_without_administrative_reports_or_prices` | Một lượt trả 403. Qua khi chạy trên `HEAD` và trên bản ứng viên. |
| `Quotation_receipt_inventory_and_payment_rollback_use_real_postgresql` | Một lượt trả 500 tại kiểm tra từ chối truy cập. Qua khi chạy lại riêng và trong lượt cuối. |
| `Norm_supplement_and_price_rounds_do_not_block_proposals_against_approved_quantities` | Một lượt trả 403 khi cấu hình công trình. Qua khi chạy lại riêng và trong lượt cuối. |
| `Private_document_and_signature_bytes_survive_history_and_are_checked_against_the_exact_parent` | Một lượt trả 503 ở luồng chứng từ. Qua khi chạy lại riêng và trong lượt cuối. |

### Phát hành Staging

| Kiểm tra | Kết quả |
| --- | --- |
| Revision khóa theo image | `985e1899f3b98f9ac4a30f62ed72ecea95d60a11`. Revision trước đó `8a89053`. GitHub Actions **SKIPPED** theo yêu cầu. |
| Migration và phục hồi | **PASS**. Đã áp dụng `20261228013809_ErpOrganizationDirectory` và `20261228021145_ErpScopedRoles`. Backup Staging và cấu hình trước phát hành đã được mã hóa. 102 bảng có fingerprint khớp trong diễn tập. Sau phát hành, 12 bảng dữ liệu và phân quyền được chọn có fingerprint khớp với bản phục hồi, gồm thông tin xác thực, khách hàng, cơ hội, công trình và đề xuất. |
| Dữ liệu tài khoản | **PASS**. Cấu hình 30 tài khoản trước/sau trùng khớp. Danh sách cấp module hiện có 4 tài khoản chỉ Kinh doanh, 14 chỉ Mua hàng, 9 có cả hai và 3 chưa có module. Một tài khoản có thêm Kinh doanh khi áp dụng chính sách Giám đốc ERP. Không đổi mapping, trạng thái, thông tin xác thực hoặc cấp quyền trực tiếp cho tài khoản Legacy. |
| API và trình duyệt | **PASS**. Hai tài khoản kiểm thử đã duyệt đăng nhập được, dùng `/api/auth/me`, mở Quản trị ERP và truy cập danh sách theo phạm vi. Đã kiểm tra chuyển hướng từ danh sách nhân viên Mua hàng. Cổng ERP, đăng nhập, Quản trị, Kinh doanh và Mua hàng trả đúng frontend của revision mới. Readiness nội bộ **PASS**, 7 dịch vụ Staging khỏe, 21 container ngoài phạm vi giữ nguyên. Mẫu log API sau phát hành có 0 sự kiện Error/Critical và 0 HTTP 5xx. |
| Kiểm thử Local cuối | **PASS** 224 test đơn vị .NET, 187 integration PostgreSQL, 44 test frontend, 2 browser smoke và 2 browser Core. Ca Playwright Mua hàng được đánh dấu skipped trong lệnh integration mặc định và **PASS** khi chạy nhóm có trọng tâm với cờ riêng. Build, kiểm tra mô hình/SQL migration, audit dependency, kiểm tra bí mật và Worker/CLI smoke đều **PASS**. |

Phạm vi còn thiếu gồm nguồn Redis cập nhật, đối chiếu từng cờ `manageStaff`, `assignProj`, `manageOrg` với quyền ERP hiện tại, danh tính Legacy chưa có đủ căn cứ ghép, và mô hình nhiều vai trò cấu hình cho Kinh doanh hoặc cấp ERP. Quan hệ trực thuộc đã có trang quản trị. Quan hệ quản lý vẫn cần mô hình riêng. Khi rollback, phục hồi cả hai image của release trước, giữ schema bổ sung và giao dịch phát sinh.

## Đợt hoàn thiện quản trị ngày 29/12/2026

Trạng thái: hoàn tất trên Local, đã triển khai Staging ngày 29/12/2026. Chưa đẩy Git, chưa triển khai Production.

| Nhóm menu | Trang |
| --- | --- |
| Tổng quan | `/admin`: số liệu thật, việc cần xử lý, sao lưu, hoạt động gần đây |
| Người dùng & phân quyền | `/admin/users`, `/admin/users/:id` (5 mục), `/admin/roles`, `/admin/procurement-projects` |
| Cơ cấu tổ chức | `/admin/organizations`, `/admin/departments`, `/admin/positions` |
| Quản trị phân hệ | `/admin/modules` |
| Quản trị dữ liệu | `/admin/backups`, `/admin/legacy-reconciliation`, `/admin/files`, `/admin/file-policy` |
| Hệ thống | `/admin/security`, `/admin/audit-logs` |

**Cấp quyền cho một nhân viên.** Mở Người dùng, chọn nhân viên, mục Phân hệ & quyền hạn. Chọn vai trò ERP và phạm vi, bật Kinh doanh và chọn vai trò nếu cần, cấp Mua hàng theo dự án. Khung bên phải cho thấy quyền hiệu lực trước khi lưu. Quyền Mua hàng lưu ngay sau khi xác nhận, các phần khác lưu bằng nút Lưu thay đổi. Cấp cho nhiều người cùng lúc bằng ô chọn ở danh sách.

**Thay đổi hành vi có căn cứ.** Chỉ tiêu và người nhận báo cáo Kinh doanh nay lấy vai trò Kinh doanh hiệu lực thay cho vai trò ERP. Người chưa đổi mật khẩu lần đầu không còn xuất hiện trong danh sách nhận báo cáo, vì máy chủ vẫn luôn từ chối khi lưu.

**Quy tắc nghiệp vụ đã được duyệt (29/12/2026).**

| Quy tắc | Cách ERP thực thi |
| --- | --- |
| Ban Giám đốc truy cập mọi dự án của mọi công ty | Vai trò Mua hàng cấp với phạm vi **Mọi dự án**, gồm cả dự án tạo sau. Không suy từ chức danh. |
| Giám đốc quản lý dữ liệu mọi công ty | Vai trò ERP Giám đốc. |
| Nhân viên mua hàng xử lý toàn dự án được cấp | Phạm vi "được phân công" mở thành toàn dự án. Quyền ký vẫn theo người được chọn. |
| Giá vật tư và giá trị hợp đồng | Hai quyền riêng: `price.read` và `contract.read`. |
| Xác nhận nhận hàng | Người đề xuất, hoặc người quản lý dự án có quyền nhận hàng. Cần biên bản nhận. |
| Bàn giao vật tư | Quyền riêng `handover.write`. |
| Ký mã vật tư, định mức, bảng giá, thanh toán | Giữ người ký, thứ tự và quy tắc tự ký của Legacy. |
| Nhân viên Kinh doanh | Tạo khách hàng cho đồng nghiệp trong phạm vi, nhận cơ hội chưa phân công. |
| Quản lý Kinh doanh | Đặt chỉ tiêu và cấu hình báo cáo trong phạm vi quản lý. |
| Quản trị Kinh doanh | Mọi công ty, chỉ trong phân hệ Kinh doanh. |

**Migration.** Ba migration mới: `20261229025206_ErpBackups` thêm bốn bảng, `20261229044213_ErpLegacyParityRights` và `20261229044217_ProcurementLegacyParityRights` bổ sung hai quyền `handover.write`, `contract.read` cho người đang có quyền tương ứng.

**Rollback.** Bản ứng dụng cũ không đọc được hai quyền mới trong bảng cấp quyền. Trước khi trả lại image cũ, chọn một trong hai cách:

1. Khôi phục bản sao lưu tạo ngay trước khi nâng cấp vào database trống, rồi trỏ ERP sang đó. Dữ liệu nhập sau thời điểm sao lưu phải đối chiếu riêng.
2. Giữ database, dừng API và Worker, sao lưu lại, rồi xóa các dòng có `Action` là `HandoverWrite` hoặc `ContractValueRead` trong `procurement.project_action_grants` và bỏ hai quyền đó khỏi `identity.scoped_roles` và `procurement.project_creation_grants`. Không chạy down migration.

Cách 2 cần người vận hành duyệt câu lệnh trên bản sao trước.

**Thứ tự triển khai.** Sao lưu bằng `backup.sh` và diễn tập khôi phục, chạy migration bằng image maintenance, cập nhật API, Worker, Web cùng lúc, kiểm tra `/health/ready`, đăng nhập thử từng nhóm người dùng, sau cùng bật sao lưu theo [hướng dẫn](BACKUP-RESTORE.md).

**Kiểm thử Local cuối (29/12/2026).**

| Kiểm tra | Kết quả |
| --- | --- |
| Restore theo lockfile, build | **PASS**, 0 cảnh báo, 0 lỗi |
| .NET đơn vị / tích hợp PostgreSQL | **PASS** 232/232 và 210/210. Ca trình duyệt Mua hàng chạy riêng. |
| Frontend | **PASS** npm ci, typecheck, lint, 49/49 Vitest, build, audit |
| Trình duyệt | **PASS** smoke 2/2, Core 2/2, Kinh doanh 32/32, Mua hàng máy tính và di động |
| Trợ năng | **PASS** axe WCAG 2.2 AA trên 57 màn hình ở 1366 và 390 px sau khi sửa lỗi nhãn. Không tràn ngang. |
| Dung lượng tải lần đầu | 256 KB gzip, trước đó 248 KB |
| Mô hình EF, NuGet audit, Gitleaks, Worker và CLI smoke | **PASS** |
| Dữ liệu Legacy thật, Production, GitHub Actions | **NOT RUN** |

**Triển khai Staging (29/12/2026).**

| Kiểm tra | Kết quả |
| --- | --- |
| Bản phát hành | API, Worker, Web từ commit `8413696`, bản trước `3557196`. Image dựng cục bộ, không qua GitHub Actions. |
| Diễn tập trên bản sao | **PASS** 107 bảng đối chiếu. Chỉ bảng vai trò và hai bảng lịch sử migration thay đổi, thêm 4 bảng sao lưu. Chạy lại migration không đổi gì. |
| Sao lưu trước nâng cấp | **PASS** database và cấu hình, mã hóa trên máy chủ Staging |
| Chạy thật | **PASS** 7/7 dịch vụ khỏe, 21 container ngoài dự án giữ nguyên, 0 lỗi 5xx |
| Trình duyệt | **PASS** 21 trang ở 1366 và 390 px bằng tài khoản Giám đốc kiểm thử, chỉ xem. `/sales` ở 390 px tràn 5 px do tổng giá trị cơ hội 27 triệu tỷ (đính chính bên dưới). |
| Sao lưu tự động trên Staging | **NOT RUN**, chưa bật trong cấu hình máy chủ |
| Quay lui | Bản cũ chạy được trên schema mới khi chưa có quyền trực tiếp `HandoverWrite` hoặc `ContractValueRead`. Lệnh quay lui **NOT RUN**. |

**Chưa thực hiện.** So sánh dữ liệu Legacy trực tiếp và quyền hiệu lực trên Staging: **NOT RUN**. Công cụ và quy trình đã sẵn sàng tại [Đối soát quyền Legacy](LEGACY-ACCESS-RECONCILIATION.md).

## Trang chủ, vùng bấm và quay lui (29/12/2026)

Trạng thái: đã triển khai lên Staging cùng đợt nâng cấp giao diện, xem mục "Nâng cấp giao diện và bật sao lưu trên Staging".

- Trang chủ theo mẫu Enterprise Compact: mỗi phân hệ một thẻ gồm biểu tượng và tên, bấm được toàn bộ, lấy từ danh sách API trả về. Phân hệ mới tự có thẻ với biểu tượng mặc định. "Việc cần xử lý" và "Thông báo chưa đọc" nằm cạnh nhau bên dưới.
- Vùng bấm dùng chung: `recordDetails.ts` quyết định cú bấm nào mở hồ sơ. `DataTable` và `Register` áp dụng cho cả hàng; `LinkRow` cho dòng danh sách. Bấm ô chọn, nút, menu, giữ Ctrl hoặc bôi đen chữ không mở hồ sơ. Hàng không có đích đến không đổi con trỏ.
- Muốn cả hàng của một bảng mở hồ sơ: truyền `onOpen`, hoặc gắn `data-record-detail` cho liên kết chính trong hàng.
- Số tiền từ 1.000 tỷ trong danh sách và báo cáo hiện dạng rút gọn (`27,22 triệu tỷ`), giá trị đầy đủ nằm trong chú thích. Dữ liệu không đổi.
- **Đính chính về 27,22 triệu tỷ trên Staging.** Đơn vị (đồng) và phép cộng đúng. Theo ảnh chụp trang doanh số đã lưu, giá trị đến từ cơ hội của hai người phụ trách: khoảng 9,01 triệu tỷ là bản ghi kiểm thử độ chính xác số (xem PHASE-10.3), khoảng 18,21 triệu tỷ nằm trong 5 cơ hội của một người khác, nhiều khả năng do nhập sai và cần người phụ trách xác nhận. Chưa xác định bản ghi cụ thể: **NOT RUN**, chưa truy cập Staging. Không sửa hoặc xóa dữ liệu. Dashboard hiện cảnh báo khi tổng giá trị đang mở từ 1 triệu tỷ.

| Kiểm tra | Kết quả |
| --- | --- |
| Typecheck, lint, Vitest 53/53 | **PASS** |
| Trình duyệt: smoke 2/2, lõi 2/2, Kinh doanh 32/32, Mua hàng desktop và mobile | **PASS** |
| Tràn ngang với số tiền rất lớn, 53 trang ở 390 px và 1366 px | **PASS** |
| Khả năng tiếp cận (axe), 57 trang ở 390 px và 1366 px | **PASS** |
| Diễn tập quay lui trên cơ sở dữ liệu tạm (dữ liệu giả lập) | **PASS**, xem bên dưới |

### Quay lui về bản trước `8413696`

Bản cũ hơn `8413696` không đọc được hai quyền trực tiếp `HandoverWrite` và `ContractValueRead`. Diễn tập cho thấy người giữ một trong hai quyền này sẽ gặp lỗi 500 khi mở Mua hàng. Quay lui về `8413696` không cần bước này.

1. Sao lưu. Dừng API và Worker.
2. Chạy [rollback-hold.sql](../../infrastructure/staging/rollback-hold.sql): chuyển các quyền đó sang `rollback_hold`, trong một giao dịch.
3. Khởi động bản cũ. Không chạy down migration.
4. Khi quay lại bản mới: dừng dịch vụ, chạy [rollback-release.sql](../../infrastructure/staging/rollback-release.sql), rồi khởi động. Quyền bàn giao của người đã bị thu `TrackingWrite` trong thời gian quay lui được giữ lại để người quản trị quyết định, không tự cấp lại.

Diễn tập với 48 quyền: bản cũ lỗi khi chưa giữ quyền, chạy bình thường sau khi giữ. Khi quay lại bản mới, quyền cấp thêm và quyền thu hồi trong thời gian quay lui đều còn nguyên, chỉ một quyền được giữ lại đúng quy tắc trên.

## Nâng cấp giao diện và bật sao lưu trên Staging (29/12/2026)

Staging chạy `976d1ed`. Không có migration. Quy ước giao diện: [Hệ thống giao diện](DESIGN-SYSTEM.md).

| Kiểm tra | Kết quả |
| --- | --- |
| Sao lưu trước nâng cấp | **PASS** |
| Triển khai API, Worker, Web; 7 dịch vụ khỏe; container ngoài phạm vi giữ nguyên | **PASS** |
| Số tài khoản và quyền trước, sau khi triển khai | **PASS**, không đổi |
| Giám đốc 53 trang, Quản trị 24 trang ở 1366 px, chỉ xem | **PASS** |
| Trang Sao lưu & khôi phục: chỉ Giám đốc mở được, Quản trị nhận 403 | **PASS** |
| Sao lưu thủ công: 111 bảng, 22.949 dòng, 2 tệp | **PASS** |
| Mã kiểm tra SHA-256 tính lại trên máy chủ | **PASS**, khớp |
| Khôi phục thử vào PostgreSQL riêng | **PASS**, khớp 111/111 bảng và 2/2 tệp, không còn cơ sở dữ liệu tạm |
| Lần chạy theo lịch 02:00 đầu tiên | **NOT RUN**, dự kiến 30/12/2026 |
| Bản sao ngoài máy chủ | **BLOCKED**, chưa có nơi lưu được duyệt |
| Kiểm thử các vai trò còn lại trên Staging | **BLOCKED**, chưa có tài khoản kiểm thử đăng nhập được |
| Đối soát Legacy | **BLOCKED**, chưa có token chỉ đọc trong cấu hình private |

Lịch: 02:00 giờ Việt Nam hằng ngày, khôi phục thử sau mỗi lần. Giữ 14 bản ngày, 8 bản tuần, 12 bản tháng; bản thủ công 90 ngày; bản trước nâng cấp 30 ngày. Bản sao lưu, khóa mã hóa và PostgreSQL khôi phục thử nằm ở ba nơi tách riêng trên máy chủ, đều chỉ dùng cho Staging. Khóa mã hóa mới có một bản trên máy chủ: cần cất thêm một bản ở nơi an toàn, mất khóa thì không mở được bản sao lưu.
