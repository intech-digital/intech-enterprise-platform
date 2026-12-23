# API Core Platform

JSON cùng origin, cookie HttpOnly; mọi mutation cần X-CSRF-TOKEN từ GET /api/auth/csrf. Không auth token ở localStorage. Header If-Match="version" áp dụng khi sửa/reset/archive. Các route Core cần phiên không bị MustChangePassword; admin=director/admin thêm scope server-side. Lỗi401/403/409/412/428 và controlled400/413/503; ProblemDetails không exception detail.

| API | Method / DTO | Quyền / persistence |
|---|---|---|
| /api/auth/csrf | GET | Anonymous, antiforgery framework request token, no-store |
| /api/auth/login | POST username,password | CSRF/IP rate limiter/account lock; PostgreSQL attempt transaction+advisory lock, hash verify/rehash, session/audit, cookie8h |
| /api/auth/me | GET | Current user explicit view + memberships, không hash/credential |
| /api/auth/logout | POST | Current session revoked + cookie cleared + audit |
| /api/auth/password | POST oldPassword,password | Self; revoke all sessions via version, forced change cleared, logout |
| /api/core/users | GET / POST UserInput | Admin list scoped; create username/displayName/role/active/memberships/initialPassword, forced change mặc định |
| /api/core/users/{id} | GET / PUT UserInput | Detail/memberships; edit If-Match, no self elevation/deactivation, no admin→director, session invalidation |
| /api/core/users/{id}/reset-password | POST password | Quản trị viên có quyền trên tài khoản và gửi If-Match. Cấp thông tin xác thực lần đầu nếu thiếu. Trả 204, xóa khóa do đăng nhập sai, thu hồi phiên và bắt buộc đổi mật khẩu. Trạng thái kích hoạt do chức năng chỉnh sửa tài khoản quản lý. |
| /api/core/companies | GET / POST code,name,active | Scoped read; create director only |
| /api/core/companies/{id} | GET / PUT code,name,active | Scoped detail; admin company-wide update/archive + If-Match; preserve ISV/INSTI codes |
| /api/core/units | GET / POST companyId,code,name,line,location,active | Scoped read; admin company-wide create; company must active |
| /api/core/units/{id} | PUT same DTO | Admin company-wide + If-Match; company cannot change; deactivate revokes affected user versions |
| /api/core/audit | GET | Director all/admin company-wide events only, newest200; no write/delete route |
| /api/core/settings/file-policy?companyId=optional | GET / PUT maxUploadBytes,allowedTypes | Director global/admin explicit company-wide; If-Match, typed validation, audit; no arbitrary keys/secrets |
| /api/core/files | GET / POST raw file stream with companyId,optional businessUnitId | Only scoped administrative resources; metadata view omits bucket/key; upload size/type/checksum/state audit |
| /api/core/files/{id}/content | GET | Resource authorization, Ready only, checksum before attachment |
| /api/core/files/{id} | DELETE | Scoped admin + If-Match; archive metadata and safe object cleanup |
| /api/core/files/{id}/reconcile | POST | Scoped admin + If-Match; cleanup interrupted states, no arbitrary object key |
| /health/live, /health/ready, /openapi/v1.json | GET | Public on loopback; health remains available without login |

UserInput memberships[{companyId,businessUnitId|null}] must be valid company/BU and inside actor's own grants; role from five allowlisted legacy names. PUT initialPassword must null; reset is separate endpoint. Username normalized UpperInvariant + trim, unique database index; display names may duplicate at runtime without affecting authorization. Migration fixture validator flags ambiguous display names to prevent silently resolving legacy ownership joins.

No public bootstrap endpoint, no Sales/ERP/notification API, no complete application-config export. Max list limits: audit200/files500; users/org Local lists currently not paginated. Full enterprise pagination/search/audit retention sizing belongs later phases.
