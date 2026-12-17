# Core Platform — P02-A

Phạm vi Local/Test, chưa Production-ready. Giữ solution 6 project; FoundationDbContext được mở rộng thành shared Core context với schema identity/organization/audit; không tạo DbContext thứ hai hoặc business Sales tables. Core entities/policies/password/bootstrap ở BuildingBlocks/Core, HTTP/cookie ở Api/Core; tách module persistence khi module nghiệp vụ có nhu cầu riêng. Snapshot EF cũ inline được chuyển sang snapshot do EF sinh; baseline migration vẫn giữ nguyên Up/Down rỗng.

## Identity/session

ASP.NET Core Cookie Authentication + Data Protection và PasswordHasher, không custom HMAC/session từ legacy. Cookie intech.core HttpOnly, SameSite=Strict, tuyệt đối8 giờ, không sliding; sid + session version trong cookie được đối chiếu PostgreSQL **mỗi request**. Account inactive, revoked/expired session, permission/password version thay đổi hoặc mất active organization scope → reject. Không localStorage token. Production SecurePolicy.Always; HTTP loopback Development/Test SameAsRequest là ngoại lệ Local rõ ràng, Production startup vẫn bị guard từ chối. Chưa triển khai OIDC, nhưng stable user ID/cookie scheme không ngăn thêm provider sau này.

GET /api/auth/csrf cấp ASP.NET antiforgery cookie HttpOnly và request token. Mọi unsafe /api request, gồm login/logout/password, cần header X-CSRF-TOKEN; token không log và chỉ giữ RAM frontend. Sau login/logout đổi identity phải lấy token mới. Không CORS credential hoặc forwarded IP trust. IP fixed window20/phút/login+password, queue0; account counter PostgreSQL5 failures khóa5 phút. Các ngưỡng này là conservative Local policies, cần security review/sizing trước Production; IP limiter chưa distributed. Responses incorrect/inactive/locked/no-scope dùng thông báo chung; dummy PBKDF2 verification cho username không có.

Password mới12–128 ký tự, UTF8<=512 bytes, PasswordHasher PBKDF2 iteration210000. Admin reset bằng password tạm nhập qua request bảo vệ CSRF, không trả plaintext ở ordinary API; user phải đổi ở lần đăng nhập, mọi phiên cũ bị revoke bằng version. Không email reset hoặc tự reset tài khoản thật.

Legacy source `_lib.hashPw`: Node24 scryptSync, format scrypt:saltHex:hashHex, salt16 random bytes, N16384/r8/p1 mặc định, output32 bytes, UTF8. BouncyCastle.Cryptography2.7.0 SCrypt verifier chỉ chấp nhận đúng format/length/lowercase hex và fixed parameters, password<=1024 UTF8 bytes; FixedTimeEquals, clear output. Node-generated synthetic vectors ASCII/tiếng Việt/empty/unicode-long, wrong/malformed/oversized tests. Successful legacy login rehash sang PasswordHasher; không nhập real hashes, không migrate HMAC sessions. Production identity migration vẫn cần owner approval; reset được duyệt là alternative nếu dữ liệu/model khác baseline. BouncyCastle selected từ stable2.x, restore/build/audit/license review áp dụng như dependency khác.

## Model và organization

- identity.users: UUID, normalized username unique, display name, FK role, active/mustChange, session version, failed attempts/lock; version concurrency + UTC UpdatedAt, optional unique legacy key.
- identity.credentials: user FK/PK, encoded hash riêng; không có DTO xuất hash.
- identity.roles: 5 tên legacy seeded. Role global trên user; membership chỉ cấp organization/data scope.
- organization.companies: UUID, unique code, name/active/version; ISV/INSTI mappings giữ mã.
- organization.business_units: company FK, code unique theo company, line/location, active/version; composite key(id,company) cho membership FK chống cross-company.
- identity.memberships: user/company FK, BU nullable; unique(user,company,BU) nulls-not-distinct. BU null = company-wide grant **explicit**, thiếu membership không phải grant.
- identity.sessions: UUID, user FK, expires/revoked; cookie version vẫn kiểm tra user hiện hành.
- audit.events: actor/action/resource/scope/time/outcome/correlation/details; append-only EF guard + PostgreSQL BEFORE UPDATE/DELETE trigger. Không có mutate/delete API.

Bootstrap là CLI, không HTTP route: random private .local input do tools/bootstrap-account.cjs tạo; migrations phải apply explicit trên verified Local target trước. CoreBootstrap dùng PostgreSQL advisory transaction lock, users-empty check và transaction user/credential/company/audit; race và retry không tạo thêm admin. Default role director là **tài khoản bootstrap giả Local**, không mapping BGD thành director. Không hardcoded password. --core-test-host chỉ environmentTest + đúng database UUID do runner tạo + synthetic manifest, thực hiện setup để E2E qua login thực, không bypass HTTP authentication.

## Authorization matrix — conservative Local policy

| Operation | director | admin | manager | sale | viewer |
|---|---|---|---|---|---|
| Profile/change password/logout | Self | Self | Self | Self | Self |
| List/view org | All | Granted scope | Granted scope | Granted scope | Granted scope |
| Create company | Yes | No | No | No | No |
| Update/archive company, manage BU | All | Explicit company-wide grant | No | No | No |
| List/detail users | All | Only non-director wholly inside grants | No | No | No |
| Create/update/activate/reset | Other users; self admin mutations denied | Other non-directors inside grants, assign only own scopes | No | No | No |
| Assign director | Other users | No | No | No | No |
| Audit history | All | Only company-wide granted company events | No | No | No |
| Generic resource policy | Scope + role | Scope + role | Scope + role | Write only own UUID | Read only |

No missing-scope widening, no name-based ownership, no BGD privilege. Admin cannot broaden a BU grant to company grant; any target's grants must be entirely within actor's allowed scopes. Self elevation/deactivation is denied through administrative endpoints; self credential changes have a separate flow. Inactive company/BU grants do not authorize requests. User role/membership/active changes increment SessionVersion. Concurrency requires If-Match (428 missing,412 stale); database unique conflicts409, invalid FK400. API validators allowlist DTO fields; no generic arbitrary document merge.

Differences from legacy are deliberate conservative security policies pending business confirmation: legacy cfg read broadly is removed; missing scope denies; stable UUID not sale display name; file scope cannot be inferred from absent unit; admin organization writes require explicit grant. No claim of business approval for cross-company ownership, BGD policy, notification recipients, KPI/draft rules.

Successful critical mutations and audit inserts use one SaveChanges transaction (or explicit transaction for membership replacement). Audit details contain only field names/action codes, no password/hash/token/username/body. Current audit read returns latest200 in permitted scope; immutable API is not a tamper-proof security boundary against a database superuser dropping triggers. Production DB roles/backup/retention and audit export need later operational approval.
