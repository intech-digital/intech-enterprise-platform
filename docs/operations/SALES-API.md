# Inventory API Sales — Local

Base `/api/sales`, cookie/session và CSRF theo CORE-API. Endpoint không anonymous. OpenAPI `/openapi/v1.json` tạo từ chính mapping; không có contract thay thế độc lập. Request DTO trong `Intech.Sales/Application/Contracts.cs`, dùng schema typed, unknown member bị từ chối toàn API. Không nhận arbitrary documents/history/actor/stage trong PUT cơ hội.

| Method / suffix | Input / output | Điều kiện |
|---|---|---|
| GET catalogs | stages/transitions/services/teams/industries/regions/sources/activities/lossReasons/evaluation/reporting defaults | authenticated |
| GET customers | Page CustomerRow | page1,size25,max100; search/name/tax; companyId/businessUnitId/ownerId/source/industry/region/archived; sort name,-name,created |
| GET customers/{id} | customer fields + UUID/scope/owner/version/metadata | read scope |
| POST customers | CustomerInput | write own/scope |
| PUT customers/{id} | CustomerInput | immutable scope/owner; If-Match |
| GET opportunities | Page OpportunityRow | page/size/search/customerId/companyId/businessUnitId/ownerId/stage/service/closeFrom/closeTo/archived; sort updated,value,close |
| GET opportunities/{id} | opportunity + immutable intake + ordered active quotes + cares | read scope; ETag parent |
| POST opportunities | OpportunityInput | create moi; same customer company/BU |
| PUT opportunities/{id} | OpportunityInput | open stage; immutable customer/scope/owner |
| POST opportunities/{id}/transitions | TransitionInput(stage,reason) | state matrix + prerequisites |
| PUT opportunities/{id}/evaluation | EvaluationInput(decision,reason) | moi; theo/bo |
| PUT opportunities/{id}/survey | SurveyInput(date,decisionMaker) | khao_sat; valid completed date |
| POST opportunities/{id}/quotes | QuoteInput(number,date,amount,externalLink,notes) | parent version |
| PUT/DELETE opportunities/{id}/quotes/{quoteId} | QuoteInput / no body | same parent; soft delete |
| POST opportunities/{id}/cares | CareInput(date,type,responsibleId,content,nextAction,nextDate,completed) | responsible in scope |
| PUT opportunities/{id}/cares/{careId} | CareInput | completed immutable |
| PUT opportunities/{id}/negotiation | NegotiationInput(priceAsked,priceOffered,priceNote,paymentAsked,paymentOffered,warrantyAsked,warrantyOffered,other) | open |
| PUT opportunities/{id}/result | ResultInput(contractNo,contractValue,wonDate,lostReason,lostTo,correctionReason) | prepare result before transition; privileged correction terminal |
| GET customers-or-opportunities/{id}/history | Page SalesHistory | customer history includes visible related opportunity history; stable pagination |
| POST customers-or-opportunities/{id}/reassign | ReassignInput(ownerId,reason) | manager/admin/director |
| POST customers-or-opportunities/{id}/archive | ArchiveInput(archived,reason) | no hard delete |
| GET targets | Page target rows | year required; optional ownerId; page/size |
| PUT targets | `{target:TargetInput,versions:[12 integers]}` | manager/admin/director; target owner active sale in scope |
| GET dashboard | Dashboard DTO | year/month required; companyId/businessUnitId/ownerId optional |
| GET trends | TrendRow[] | rolling12 months ending year/month; dimension source/industry/region/company/line/location; optional companyId/businessUnitId |

Mọi mutation resource trả representation cập nhật và ETag parent; cần `If-Match: "<version>"`. Create không cần If-Match. Target dùng 12 version tháng (0 khi chưa có), không dùng ETag giả cho một collection. Version tăng cả khi lệnh con thay đổi mà scalar parent không đổi. Archive/reassign có reason≥10. History actor/timestamps server tạo, immutable intake không có PUT.

Lỗi ProblemDetails có code/correlationId: 400 validation/catalog/body/date/money, 401 session, 403 sales_forbidden/password_change_required, 404 resource không thấy, 409 invalid_transition/duplicate/terminal_edit/quote hoặc care invalid state, 412 version_conflict/concurrent DB update, 428 if_match_required, 413 file policy, 503 storage_unavailable. DB duplicate/FK/check đi qua mapper chung an toàn (`core_request_rejected`), không phát SQL hoặc giá trị customer. CSRF thiếu/sai trả400 `csrf_invalid` trước nghiệp vụ.

File base `opportunities/{id}/quotes/{quoteId}/files`: GET list; POST raw PDF/PNG/JPEG (`Content-Type`, `X-File-Name`, `If-Match` parent); GET `{fileId}/content`; DELETE `{fileId}`; POST `{fileId}/reconcile`. Limit min(global,company,3MiB), giao allowed types; magic/checksum/stream bound. Upload trả file metadata + opportunityVersion, không object key. Reconcile cho quote đã soft-delete vẫn cần opportunity write và đúng quote relationship; Ready không được dọn bằng reconcile. Actual S3 BLOCKED, disabled runtime trả503.

Ví dụ toàn bộ dữ liệu giả, UUID phải lấy từ tài khoản/tổ chức Test/Local được cấp:

```http
POST /api/sales/customers
Content-Type: application/json
X-CSRF-TOKEN: <token từ GET /api/auth/csrf>

{"companyId":"10000000-0000-0000-0000-000000000001","businessUnitId":null,"ownerId":"11111111-1111-4111-8111-111111111111","name":"Synthetic Company A","taxCode":"0000000001","phone":"0000000000","address":"Synthetic address","industry":"Dược phẩm","region":"Hà Nội","source":"website","sourceDetail":"example.invalid","contactName":"Synthetic contact","contactPosition":"Engineer","contactPhone":"0000000000","email":"synthetic@example.invalid","note":"Fixture only"}
```

```http
PUT /api/sales/opportunities/22222222-2222-4222-8222-222222222222/evaluation
Content-Type: application/json
X-CSRF-TOKEN: <token>
If-Match: "1"

{"decision":"theo","reason":"Synthetic reviewed demand"}
```

```http
POST /api/sales/opportunities/22222222-2222-4222-8222-222222222222/transitions
Content-Type: application/json
X-CSRF-TOKEN: <token>
If-Match: "2"

{"stage":"khao_sat","reason":""}
```

Flow có thực thi qua HTTP+PostgreSQL trong `SalesPlatformTests.Real_PostgreSQL_customer_opportunity_flow_quotes_care_results_history_and_ETag`; ví dụ trên là placeholder, không tài khoản dùng thật. Browser Sales UI Phase04 chưa có.
