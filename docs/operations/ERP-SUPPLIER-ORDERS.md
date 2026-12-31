# Đơn hàng theo nhà cung cấp

Cập nhật 31/12/2026. Đã kiểm thử tại Local bằng dữ liệu synthetic và đã phát hành Staging (`40f69b0`). Chưa phát hành Production.

## Đơn hàng là gì

Một đơn hàng là toàn bộ phần hàng của một nhà cung cấp trong một đề xuất. ERP tự lập danh sách từ bảng giá đã duyệt, kể cả hồ sơ Legacy đã duyệt. Người dùng không phải tạo đơn. Nhiều bảng giá của cùng đề xuất và cùng NCC được gộp thành một đơn.

Có hai nơi xem, dùng chung số liệu:

- **Timeline → Theo đơn hàng** cho người theo dõi, ví dụ Giám đốc: mỗi đơn một dòng với năm bước.
- **Chứng từ → Theo đơn hàng** cho người xử lý: tích chứng từ, bàn giao, xác nhận.

Cả hai là tab mở đầu tiên với người có quyền xem đơn hàng.

## Năm bước theo dõi

| Bước | Xong khi |
| --- | --- |
| 1. Hợp đồng | Hợp đồng và báo giá có dấu đã có. Loại nào không đánh dấu cần thì ghi "Chưa ghi", không báo thiếu |
| 2. Thanh toán | Đã trả đủ. Quá hạn thanh toán mà chưa trả đủ thì ghi quá hạn. Chỉ hiện với người có quyền xem giá và thanh toán |
| 3. Giao hàng | Mọi dòng đã có ngày giao. Quá ngày NCC hẹn (hoặc ngày yêu cầu, ngày cần) thì ghi trễ |
| 4. Kỹ sư nhận | Mọi dòng đã xác nhận nhận đủ |
| 5. Hồ sơ, CO/CQ | Không thiếu chứng từ đang cần, kế toán và admin đã xác nhận |

Các bước độc lập, không bước nào chặn bước khác. Bấm ô phía trên bảng để lọc đơn đang vướng ở bước đó.

- **Đã nhận đủ hàng** ở tab Tiến độ mua hàng chỉ nói về hàng.
- **Hoàn tất hồ sơ** là đã nhận đủ hàng và xong bước 5, chưa xét thanh toán.
- **Hoàn tất** là xong hồ sơ và đã trả đủ tiền.

## Mã đơn

Quy tắc giống sổ Excel: `<Số lệnh><mã công ty>_<tên viết tắt dự án>_<tên NCC>`, ví dụ `901ISV_DUANMAU_NCCMAU`.

- **Số lệnh** do người dùng nhập khi lập đề xuất hoặc ở chi tiết đơn hàng. Có thể bổ sung sau khi đề xuất đã duyệt.
- **Tên viết tắt dự án** nhập ở thông tin dự án.
- ERP bỏ dấu, bỏ khoảng trắng và viết hoa. Nếu số lệnh đã có mã công ty ở cuối thì không thêm lần nữa.
- Thiếu số lệnh hoặc tên viết tắt thì đơn vẫn có trong danh sách và ghi "Chưa đủ thông tin tạo mã".
- Hai đơn trong phạm vi đang xem có cùng mã thì ERP cảnh báo, không chặn.
- Lần bàn giao giữ lại mã đơn tại thời điểm đó.

## Bảng kiểm chứng từ

Mở một đơn, mục **Chứng từ**. Các loại chia theo nơi nhận: **Chuyển kế toán** và **Chuyển admin**. Mỗi loại là một dòng:

- **Đã có**: đã nhận được chứng từ. Tích là ghi nhận ngay. Số, ngày, số tiền và tệp đều không bắt buộc, bổ sung sau khi mở dòng.
- **Tải tệp**: chọn một hoặc nhiều tệp. Loại đó tự được ghi "Đã có" nếu chưa tích.
- **Chụp ảnh**: chỉ hiện trên thiết bị cảm ứng như điện thoại, mở máy ảnh. Chưa thử trên điện thoại thật.
- **Mũi tên cuối dòng**: mở tệp, số, ngày, số tiền và ghi chú. **Nhắc khi còn thiếu loại này**: tích nếu muốn hệ thống nhắc, bỏ tích thì không nhắc.

Tệp nhận JPG, PNG và PDF, tối đa 3 MB. Ảnh lớn hơn được tự thu nhỏ khi tải lên; PDF lớn hơn thì phải giảm dung lượng trước. Chứng từ đã tích mà chưa có tệp vẫn hợp lệ; lọc được bằng **Đã có, chưa có tệp**.

Ảnh hoặc biên bản kỹ sư gửi khi xác nhận nhận hàng hiện ở dòng biên bản bàn giao và tab hàng của đơn, không phải tải lại.

Năm loại luôn hiện: hợp đồng, báo giá có dấu, hóa đơn, biên bản bàn giao, CO/CQ. Bảy loại khác nằm ở **Thêm loại chứng từ khác** và chỉ hiện sẵn khi có người tích. Hợp đồng và CO/CQ không mặc định cần. Báo giá, hóa đơn và biên bản vẫn được nhắc như trước; bỏ được ở từng đơn hoặc nhiều đơn cùng lúc.

Bỏ tích "Đã có" được khi chứng từ chưa bàn giao hoặc bị trả lại. Chứng từ đang chờ xác nhận hoặc đã nhận thì ô bị khóa. Dấu tích cũ của báo giá và hóa đơn ở dòng vật tư cũng bỏ được tại đây. Biên bản bàn giao đã ghi khi nhận hàng thì không bỏ ở bảng kiểm.

Mục **Lịch sử** ghi người và thời điểm của mọi lần tích, bỏ tích, sửa thông tin, tải tệp, bàn giao, xác nhận, trả lại, nhận hàng và sửa ghi chú. Lọc được theo loại chứng từ. Chứng từ đã bỏ vẫn còn trong lịch sử. Lịch sử không hiện số tiền. Các lần chọn "Cần" trước bản cập nhật này và việc đổi số lệnh không có trong lịch sử.

Đánh dấu cần hoặc không cần cho nhiều đơn cùng lúc: tích các đơn trong danh sách, chọn loại chứng từ, bấm **Áp dụng**. Mỗi lần tối đa 50 đơn.

Danh sách đơn cho biết từng loại đã có hay còn thiếu, và lọc được theo **Thiếu loại chứng từ**.

## Bàn giao và xác nhận

| Bước | Người làm | Quyền cần có |
| --- | --- | --- |
| Tích "Cần", "Đã có"; sửa thông tin chứng từ; ghi chú; bàn giao | Mua hàng | `tracking.write` và `attachment.write` |
| Xác nhận hoặc trả lại hợp đồng, báo giá, hóa đơn, biên bản và chứng từ khác | Kế toán | `order.papers.accounting` (mới) |
| Xác nhận hoặc trả lại hồ sơ chất lượng CO, CQ | Admin dự án hoặc văn phòng | `order.papers.quality` (mới) |
| Xác nhận nhận hàng kèm biên bản hoặc ảnh | Kỹ sư lập đề xuất | Như trước |

- Xem danh sách cần `proposal.read`, `attachment.read` và `supplier.read`. Số tiền của đơn cần thêm `price.read` và `payment.read`. Số tiền trên chứng từ cần `price.read`.
- Trả lại phải ghi lý do. Chứng từ bị trả lại có thể bàn giao lại hoặc bỏ. Chứng từ đang chờ hoặc đã nhận không bỏ được.
- **Migration không tự cấp hai quyền mới.** Quản trị ERP phải cấp cho đúng người.

### Danh sách chỉ rõ bước tiếp theo

- Trạng thái ghi người phải làm tiếp: **Chờ mua hàng bàn giao**, **Chờ kế toán xác nhận**, **Chờ admin xác nhận**. Bảng kiểm, bộ lọc và Excel dùng cùng cách ghi.
- Nút **Bàn giao … chứng từ** hoặc **Xác nhận … chứng từ** nằm ngay trên dòng đơn, chỉ hiện với người có quyền làm bước đó. Bấm nút mở danh sách chứng từ để xem lại trước khi lưu.
- **Chưa có người nhận** hiện với bên mua hàng khi không ai ở dự án có đủ quyền xác nhận và nhận thông báo. Cảnh báo này không chặn bàn giao.

### Thông báo bàn giao

- Bàn giao xong, mỗi người nhận có một thông báo trong ERP cho mỗi dự án, dù bàn giao nhiều chứng từ. Thông báo ghi số chứng từ, số lệnh hoặc số đề xuất, và dự án.
- Người nhận là người được cấp quyền xác nhận tương ứng, cùng với `notification.read`, `proposal.read`, `attachment.read` và `supplier.read` ở dự án. Tài khoản toàn quyền như Giám đốc xác nhận được nhưng không nhận thông báo này. Người bàn giao không tự nhận thông báo.
- Khi bị trả lại, người đã bàn giao nhận thông báo. Xác nhận đã nhận thì không gửi thông báo; xem ở lịch sử đơn.
- Mở thông báo dẫn tới đúng đơn. Nếu gồm nhiều đơn thì dẫn tới danh sách **Chờ tôi xác nhận** hoặc **Bị trả lại**.
- Trước khi bàn giao, màn hình ghi tên người sẽ nhận, hoặc báo chưa có ai được cấp quyền.
- Mục **Chứng từ** ở menu hiện số chứng từ đang chờ người đăng nhập xác nhận.
- Thông báo do Worker gửi theo chính sách thông báo mua hàng của công ty hoặc đơn vị. Chưa bật chính sách thì không có thông báo, nhưng số ở menu vẫn đúng. Không gửi email hoặc push.

"Còn thiếu" chỉ là cảnh báo, không chặn đặt hàng, nhận hàng hoặc thanh toán:

- Một loại chỉ bị tính là thiếu khi đang tích "Cần" mà chưa có.
- Hóa đơn, biên bản bàn giao, biên bản nghiệm thu và CO/CQ chỉ tính thiếu khi đã có hàng giao. Trước đó ghi "Chờ giao hàng".
- Hợp đồng nguyên tắc được tính thay hợp đồng.

## Các màn hình dùng chung bảng kiểm

Mọi nơi báo thiếu chứng từ đều đọc bảng kiểm của đơn hàng, nên bỏ tích "Cần" ở đơn thì các nơi khác cũng hết báo thiếu.

| Màn hình | Nội dung |
| --- | --- |
| Chứng từ → Theo dự án | Mỗi đơn tính một lần cho từng loại đang cần và đã đến hạn. **Chi tiết** liệt kê các đơn của dự án |
| Chứng từ → Chứng từ còn thiếu | Mỗi đơn một dòng, kèm các loại còn thiếu. **Mở bảng kiểm** dẫn tới đúng đơn |
| Chứng từ → Kho chứng từ | Tệp của đơn hàng hiện tên loại và số chứng từ |
| Đề xuất → Theo dõi giao nhận, Chứng từ | Có danh sách đơn hàng của đề xuất và tình trạng chứng từ |
| Đề xuất → Kiểm soát vật tư | Cảnh báo "Thiếu chứng từ" gồm cả hợp đồng, CO/CQ và loại khác đang tích "Cần" |
| Tổng quan → Thiếu chứng từ | Mở danh sách chứng từ còn thiếu. Khi đang lọc theo thời gian hoặc người mua thì mở bảng theo dự án như trước |

- Tổng quan và Kiểm soát vật tư đếm **dòng vật tư**; mục Chứng từ đếm **đơn hàng và loại chứng từ**. Hai con số có thể khác nhau.
- Dòng đã thuộc một đơn thì tích báo giá và hóa đơn ở bảng kiểm. Người không xem được đơn hàng vẫn tích theo dòng như trước.
- Dòng đã đặt hoặc đã giao mà chưa có bảng giá được duyệt thì chưa thành đơn. Các dòng này gộp theo đề xuất, chỉ xét báo giá, hóa đơn và biên bản, và mở về đề xuất.
- Người không có `supplier.read` vẫn thấy đơn còn thiếu gì, nhưng không thấy mã đơn và tên NCC.

Dấu tích theo dòng vật tư cũ vẫn được tính.

Xuất Excel gồm ba sheet: "Tổng hợp đơn hàng", "Bảng kiểm chứng từ" và "Sổ bàn giao". Cần thêm quyền `report.export`.

## Nhận hàng một phần

Người nhận sửa số lượng của từng dòng. Phần còn lại tiếp tục chờ nhận; tổng các lần không vượt số lượng đề xuất. Khi mới nhận một phần, tồn kho chỉ tính số thực nhận, phần còn lại nằm ở cột hàng đang về. Dòng đã giao nhưng chưa ai xác nhận vẫn tính đủ số lượng như trước.

## Migration và quay lui

`20261230083835_ProcurementSupplierOrders` chỉ thêm: ba bảng `supplier_orders`, `order_documents`, `order_handovers` và các cột `projects.ShortName`, `proposals.OrderNumber`, `receipt_lines.Quantity`, `receipt_lines.Completes`. Phiếu nhận cũ được coi là đã nhận đủ.

`20261230093055_ProcurementOrderChecklist` thêm bảng `order_events` và hai cột `supplier_orders.NeededKinds`, `SkippedKinds`. Lựa chọn hợp đồng và CO/CQ cũ được chuyển sang hai cột này rồi bỏ hai cột `ContractNeed`, `QualityNeed`. Hai cột đó chưa từng có trên Staging hoặc Production. Migration đã chạy thử trên bản sao dữ liệu Demo Local.

`ProcurementOrderNotices` cho phép `workflow_notices.RoundId` trống và thêm `OrderId`, `DocumentIds`. Thông báo ký duyệt cũ giữ nguyên.

Trước khi quay về bản cũ hơn trên cùng database:

- Tạm cất các dòng `workflow_notices` có `OrderId`, vì bản cũ không đọc được thông báo không gắn vòng ký.
- Tạm cất các dòng `project_action_grants` có `Action` là `OrderPapersReceive` hoặc `QualityPapersReceive`, vì bản cũ không đọc được hai quyền này. Cách làm giống `infrastructure/staging/rollback-hold.sql`.
- Bản cũ coi phiếu nhận một phần là đã nhận đủ. Hoàn tất các dòng nhận dở trước khi quay lui.

Lệnh quay lui cho migration này: **NOT RUN**.

## Giới hạn

- Ngày giao và phiếu nhận ghi theo dòng vật tư. Nếu một dòng chia cho hai NCC, hai đơn dùng chung tình trạng giao nhận của dòng đó.
- Hợp đồng nguyên tắc ghi theo từng đơn, chưa dùng chung cho mọi đơn của NCC.
- Dữ liệu sổ Excel cũ chưa được nhập.
