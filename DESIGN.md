# Giao diện Quản lý Kinh doanh — kế thừa legacy

Nguồn được người dùng chỉ định: `legacy/public/index.html:10–150`; không thiết kế lại nhận diện. Mode Operate: xử lý hồ sơ thường xuyên tại màn hình desktop văn phòng và điện thoại, nền sáng để đọc bảng/biểu mẫu dài.

Sidebar tối250px (#0e1619), hover #16242a, text #c9d3d8, active teal #2dd4bf. Header trắng, breadcrumb và user/role; nội dung nền #f2f4f7, panel trắng, ink #1b2430, muted #5f6b7a, separator #e3e7ed. Primary #0f6b5c; semantic positive #1d7a46, warning #a86100, negative #b42318; soft fills cùng legacy. Không tăng tương phản giả bằng bóng nặng hoặc tạo hero marketing.

Font Be Vietnam Pro (nếu có asset self-host hợp lệ), fallback system/Segoe UI; body14px, table13px, headers12px, page title20px/700. Panel radius10px, border1px, padding14–16px, khoảng cách16px. Button34px+ desktop, touch mobile40px+. Table hàng7–8px/ô, số tabular căn phải. Form2 cột desktop/1 cột mobile. Drawer chi tiết tối đa760px gợi workflow legacy nhưng vẫn có URL trực tiếp.

Menu theo các nhóm legacy: Tổng quan; Kinh doanh (Cơ hội & chăm sóc, lịch sử); Phân tích (sale, xu hướng, báo cáo/chỉ tiêu/doanh số); Theo dõi (khách hàng/AI/cảnh báo); Hệ thống (Core/config/data). Nhãn và thứ tự nhiệm vụ bám source; chỉ hiển thị tác vụ đã triển khai hoặc trạng thái gap rõ ràng. Pipeline9 stages và các tab nghiệp vụ, không dùng drag-drop để lách validation.

Mobile thu menu vào drawer, dữ liệu bảng chuyển thành hàng có nhãn hoặc cards; nội dung dài wrap, không cuộn ngang toàn trang. Loading skeleton, empty/error403/404/conflict riêng, success refetch server; không đóng form tự động khi lỗi. Money không phép tính float, ISO dates hiển thị ngày Việt Nam. Focus rõ; không animation trang trí. Logo lấy nguyên asset legacy, không chế tác lại.

Kiểm chứng bằng browser thật desktop/mobile với PostgreSQL synthetic; ảnh chụp chỉ sau đăng nhập, không chứa mật khẩu. Đây là kế thừa visual system do người dùng yêu cầu, không chọn một visual world mới.
