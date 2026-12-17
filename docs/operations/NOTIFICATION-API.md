# Notification API và UI inventory — Phase06

Base `/api/notifications`, cookie/auth/CSRF/no-store và forced-password guard của Core. Mọi unsafe request cần X-CSRF-TOKEN. Version mutations dùng If-Match,0khi preference mới. Không public business broadcast, URL-fetch endpoint hoặc Worker pump. Policy scan endpoint là explicit authorized synthetic control, không auth bypass.

| Resource | Method | Nội dung / authorization |
|---|---|---|
| /status | GET | Mode/Worker/synthetic/externalauthorization/physicaldevicefalse, canManage; không secret |
| /public-key | GET | Chỉ public VAPID key, nullable khi chưa provision; externalPushAuthorized=false |
| / | GET | Current-user inbox; page/size/category/read/from/to; current resource scope |
| /unread-count | GET | Current-user unread trong quyền hiện tại |
| /{id} | GET | Owner inbox + current resource auth; current condition, occurrence, safe internal resource link, delivery state |
| /{id}/read | POST | Idempotent readAt update, không mutate AlertIssue |
| /read-all | POST | InboxFilter category/read/from/to; requester only, allmatchingpages còn quyền |
| /preferences | GET,PUT | Peruser inbox/push/categories/version; PUTIf-Match |
| /devices/browser | POST | CSRF authenticated, cấp HttpOnlySameSiteStrict random browser binding cookie |
| /devices | GET,POST | Safe device list, register/renew endpoint+validkeys/name/preference; owner/session/browser binding; renewalIf-Match |
| /devices/{id} | PUT,DELETE | Set perdevice push flag / revoke, owner+If-Match |
| /deliveries/{id}/attempts | GET | Inbox owner/current resource auth, safe attempt ledger |
| /deliveries/{id}/retry | POST | Owner+current scope/If-Match; explicit duplicateack nếu Ambiguous; max10 |
| /policies | GET,POST | manager/admin/director; list scoped; create PolicyInput |
| /policies/{id} | PUT | Manage scope/If-Match, scopeimmutable |
| /policies/{id}/initialize | POST | Explicit ownedsynthetic baseline, idempotent, defaultsilent, bounded≤200currentissues |
| /policies/{id}/scan | POST | Manage scope, explicitscan, runtimeWorkerflag vẫn áp dụng |
| /policies/{id}/events | GET | Manage scope; paginated safe event state/attempt/errorcode, không dump payload/subscriptions |

PolicyInput gồm companyId/BU/enabled/scanSeconds/categories/roles/pushEnabled. Không arbitrary config/secrets/emailaddress/customexternalURL. SubscriptionInput nhận endpoint,p256dh,auth,name,pushEnabled, không nhận recipientUserId. Preferences categories over/due/stale; viewer/admin không tự thành recipient dù pushenabled. Error400invalidinput,403policy/rights,404otherinbox/missingresource,409boundendpoint/closedstate/bounds,412stale,428missingversion,503disabledregistration. Denial dùng Core audit hiện hữu.

Routes frontend:

| Route | Component / behavior |
|---|---|
| /notifications | Inbox cards, unreadsummary, category/read/VNdates, pagination, readone/readallconfirm, networkindicator |
| /notifications/:id | Detail, currentcondition/occurrence, authorizedexistingSaleslink, delivery/attempt/retry/ambiguityconfirm |
| /notifications/settings | Preferences, devicefake registration/list/toggle/revoke, permissionstates, installguide, profile; managerpolicyeditor/initialize/scan/eventhistory |
| Shell | Entry link + unreadbadge/poll; mobile navigation unchanged |

Same-origin manifest/SW icons/offlinepage ở `/notifications/`; chỉ static publicassets, không auth data. API56Salespaths Phase05 được giữ; Notificationpath count lấy runtime OpenAPI khi verify. Không tái tạo Sales forms; link opportunityUUID đi vào screen hiện có. TanStackQuery key chứa userUUID và Core clearcache/logout xử lý subscriptionclosure.

Xem [module/model/workflow/recipientmatrix](../architecture/NOTIFICATION-PLATFORM.md), [WebPush](../architecture/NOTIFICATION-PUSH.md), [PWA](../architecture/NOTIFICATION-PWA.md), [demo/device](NOTIFICATION-DEMO.md) và [tests](PHASE-06-TESTS.md).
