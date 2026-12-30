# Phân quyền Sales Local

Reuse cookie/session/CSRF/CorePolicy và memberships của Core. Company và BU không hoạt động bị lọc khỏi truy vấn, kể cả director. BGD và tên hiển thị không tạo quyền. Truy vấn thiếu quyền read trả404 cho resource, list chỉ trả dữ liệu được phép.

| Vai trò | Đọc | Tạo/sửa | Reassign | Reopen/correct terminal | Giao chỉ tiêu |
|---|---|---|---|---|---|
| director | mọi tổ chức active | mọi owner hợp lệ | có | có | có |
| admin | scope explicit | scope explicit | có trong scope | có trong scope | có trong scope |
| manager | scope explicit | scope explicit | có trong scope | có trong scope | có trong scope |
| sale | scope explicit | tạo khách hàng và cơ hội cho mình hoặc đồng nghiệp trong scope; sửa chỉ owner UUID của mình | không | không | không |
| viewer | scope explicit | không | không | không | không |

Đây là chính sách Core Local bảo thủ: sale có thể đọc dữ liệu khác owner trong scope đã được cấp; không phải mở rộng đọc xuyên công ty. Company-wide membership thấy BU con; BU membership chỉ thấy BU đó, không thấy record company-level hoặc BU khác. Owner mới phải active, nonviewer, có phạm vi tổ chức phù hợp. Reassign có reason và history, không dùng trường OwnerId trong PUT để thay người phụ trách.

Mọi mutation Sales ngoại trừ create cần If-Match của aggregate; target dùng 12 versions tháng, 0 cho chưa có. CSRF áp mọi unsafe `/api`; forced password change áp cả Sales. Inactive/missing-scope/revoked session bị Core cookie validation từ chối. Không HTTP bootstrap/test-host bypass.

File: phải authorize opportunity + exact quote + FileId relationship, rồi mới đọc metadata/object. Thay GUID của quote hoặc opportunity không chuyển quyền; namespace bucket/object key không phải authorization. Generic Core files không list/download/delete/reconcile `sales-quote`. Viewer được đọc tệp trong scope nhưng không upload/delete; sale chỉ ghi file của cơ hội mình. Runtime disabled trả503; fake chỉ đăng ký trong TestServer.

History+audit cùng SaveChanges với nghiệp vụ; không chứa credential/token/password. Mọi denial403 vẫn qua Core audit. Không log request bodies, URL query, header, connection string, exception message. Danh sách file chỉ trả metadata an toàn, không object key/bytes. UUID và display name trùng được test riêng.

Scope thay đổi đồng thời ở Core được đánh giá lại ở request tiếp theo; chưa triển khai serializable transaction bao trùm mọi quản trị membership và mutation Sales. Cần đánh giá quy mô/consistency policy trước Production.
