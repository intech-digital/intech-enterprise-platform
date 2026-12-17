# Field-level mapping Phase 08

Metadata từ snapshot Redis đã duyệt, không chứa giá trị bản ghi. Đây là ma trận tương thích và kế hoạch; chưa phải kết quả import vào bảng nghiệp vụ. Mọi source value vẫn được giữ trong staging mã hóa.

Target entity/column convention: category customer → Customer / `sales.customers`, opportunity → Opportunity / `sales.opportunities`; tên property trong bảng là tên column PostgreSQL được quote. CompanyId/BusinessUnitId/OwnerId/CustomerId/CreatedBy/UpdatedBy/ReceivedBy/EvaluatedBy là `uuid` (nullable theo model); Value/QuoteValue/ContractValue là `numeric(20,2)`; các business dates là `date`; CreatedAt/UpdatedAt là `timestamptz`; các scalar còn lại là text/varchar với bounds EF hiện hữu. Nested history/quote/care/intake trỏ sang các bảng con có FK UUID và ordinal, không phải text coercion. Ghi chú type này áp dụng từng target bên dưới, không có column mới được tạo ở bảng nghiệp vụ.

| Source path/field | Type quan sát | Present/missing/null | Target hiện hữu | Transform/validation | Trạng thái |
|---|---|---|---|---|---|
| customers/*.name | String | 19/0/0 | Name | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| customers/*.unit | String | 19/0/0 | CompanyId | Resolve approved stable UUID; validate FK/current company/BU | BLOCKED mapping/data decisions |
| customers/*.bu | String | 19/0/0 | BusinessUnitId | Resolve approved stable UUID; validate FK/current company/BU | BLOCKED mapping/data decisions |
| customers/*.sale | String | 19/0/0 | OwnerId | Resolve approved stable UUID; validate FK/current company/BU | BLOCKED mapping/data decisions |
| customers/*.industry | String | 19/0/0 | Industry | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| customers/*.region | String | 18/1/0 | Region | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| customers/*.taxCode | String | 18/1/0 | TaxCode | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| customers/*.phone | String | 18/1/0 | Phone | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| customers/*.address | String | 16/3/0 | Address | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| customers/*.contact | String | 17/2/0 | ContactName | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| customers/*.position | String | 17/2/0 | ContactPosition | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| customers/*.contactPhone | String | 17/2/0 | ContactPhone | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| customers/*.email | String | 16/3/0 | Email | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| customers/*.src | String | 19/0/0 | Source | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| customers/*.srcDetail | String | 19/0/0 | SourceDetail | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| customers/*.website | String | 19/0/0 | Website | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| customers/*.note | String | 2/17/0 | Note | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| customers/*.createdAt | String | 13/6/0 | CreatedAt | UTC timestamptz; no invented timestamp | BLOCKED mapping/data decisions |
| customers/*.updatedAt | String | 19/0/0 | UpdatedAt | UTC timestamptz; no invented timestamp | TYPE COMPATIBLE; application import NOT RUN |
| customers/*.createdBy | String | 13/6/0 | CreatedBy | Resolve approved stable UUID; validate FK/current company/BU | BLOCKED mapping/data decisions |
| customers/*.log | Array | 19/0/0 | history[] | Keep array order/nested values; validate relationships | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.name | String | 20/0/0 | Name | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.cid | String | 20/0/0 | CustomerId | Resolve approved stable UUID; validate FK/current company/BU | BLOCKED mapping/data decisions |
| deals/*.unit | String | 20/0/0 | CompanyId | Resolve approved stable UUID; validate FK/current company/BU | BLOCKED mapping/data decisions |
| deals/*.bu | String | 20/0/0 | BusinessUnitId | Resolve approved stable UUID; validate FK/current company/BU | BLOCKED mapping/data decisions |
| deals/*.sale | String | 20/0/0 | OwnerId | Resolve approved stable UUID; validate FK/current company/BU | BLOCKED mapping/data decisions |
| deals/*.team | String | 20/0/0 | Team | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.svc | String | 20/0/0 | Service | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.stage | String | 20/0/0 | Stage | Allowlist nine legacy stages; reject unknown | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.stageAt | String | 20/0/0 | StageDate | ISO business date -> date; preserve absence | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.value | Number | 20/0/0 | Value | Exact decimal -> numeric(20,2); no JS double/rounding | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.close | String | 20/0/0 | CloseDate | ISO business date -> date; preserve absence | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.contactName | String | 20/0/0 | ContactName | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.contactPos | String | 18/2/0 | ContactPosition | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.contactPhone | String | 19/1/0 | ContactPhone | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.contactEmail | String | 11/9/0 | ContactEmail | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.src | String | 20/0/0 | Source | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.srcDetail | String | 20/0/0 | SourceDetail | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.request | String | 14/6/0 | Request | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.note | String | 2/18/0 | Note | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.receivedAt | String | 20/0/0 | ReceivedDate | ISO business date -> date; preserve absence | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.receivedBy | String | 20/0/0 | ReceivedBy | Resolve approved stable UUID; validate FK/current company/BU | BLOCKED mapping/data decisions |
| deals/*.createdAt | String | 15/5/0 | CreatedAt | UTC timestamptz; no invented timestamp | BLOCKED mapping/data decisions |
| deals/*.createdBy | String | 15/5/0 | CreatedBy | Resolve approved stable UUID; validate FK/current company/BU | BLOCKED mapping/data decisions |
| deals/*.updatedAt | String | 20/0/0 | UpdatedAt | UTC timestamptz; no invented timestamp | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.updatedBy | String | 20/0/0 | UpdatedBy | Resolve approved stable UUID; validate FK/current company/BU | BLOCKED mapping/data decisions |
| deals/*.next | String | 20/0/0 | NextAction | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.nextDate | String | 20/0/0 | NextDate | ISO business date -> date; preserve absence | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.log | Array | 20/0/0 | history[] | Keep array order/nested values; validate relationships | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.quotes | Array | 20/0/0 | quotes[] | Keep array order/nested values; validate relationships | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.intake | Object | 20/0/0 | intakes | Keep array order/nested values; validate relationships | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.eval | String | 8/12/0 | Evaluation | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.evalAt | String | 8/12/0 | EvaluatedDate | ISO business date -> date; preserve absence | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.evalBy | String | 8/12/0 | EvaluatedBy | Resolve approved stable UUID; validate FK/current company/BU | BLOCKED mapping/data decisions |
| deals/*.evalReason | String | 8/12/0 | EvaluationReason | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.surveyDate | String | 1/19/0 | SurveyDate | ISO business date -> date; preserve absence | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.decider | String | 2/18/0 | DecisionMaker | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.quoteNo | String | 20/0/0 | QuoteNo | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.quoteDate | String | 20/0/0 | QuoteDate | ISO business date -> date; preserve absence | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.quoteValue | Number | 20/0/0 | QuoteValue | Exact decimal -> numeric(20,2); no JS double/rounding | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.contractNo | String | 1/19/0 | ContractNo | Preserve text/null semantics; apply reviewed target bounds | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.contractValue | Number | 1/19/0 | ContractValue | Exact decimal -> numeric(20,2); no JS double/rounding | TYPE COMPATIBLE; application import NOT RUN |
| deals/*.wonDate | String | 1/19/0 | WonDate | ISO business date -> date; preserve absence | TYPE COMPATIBLE; application import NOT RUN |

Nested/source-only variants: quotes[].{no,date,value,link,files,notes} -> QuoteRound/QuoteFile; cares[] -> CareActivity; nego.* -> Opportunity negotiation columns; intake.* -> immutable Intake; log[].{at,ts,type,txt,by} -> SalesHistory; cfg/targets[year][name][month] -> SalesTarget after unique identity mapping. Actual snapshot has five quote rounds and zero care activities; synthetic regression covers care/negotiation/result variants. Native legacy Excel templates and full CRM application import remain unverified.

CreatedBy already exists as nullable UUID in SalesRecord. Actual legacy createdBy is a string label (13 customers, 15 opportunities): the gap is identity/label preservation and the old fixture importer, not a proven need for another UUID column. Missing creation timestamps affect 11 records. No Core/Sales column or constraint was changed.

## Cập nhật được xác minh Phase 08.1 và Phase09

Phase08.1:68/78blockingchecks giải quyết,10nghiệp vụ còn mở;28reviewdeterministic,5approvedinactive/viewer. Import13customers/13opportunities/12inactiveusers; quarantine6/7.72targets,5configaccounted/disabledprojection,5filemetadata/rawbytes giữ riêng. Explicitcreationevents xác định11createdAtabsence, raw/provenance/ImportedAt tách biệt. Financialsubset8742checks/0discrepancies và49tableapplicationrestore; khôngfullmigration/credentialactivation/cutover. FullDemo oldfingerprintFAIL ởnotifications.policies/reporting.alert_issues giữ nguyên; field-level lịch sử chưa chứng minh. [Phase08.1](../operations/PHASE-08.1.md), [QA09](../operations/PHASE-09.md) ghi hiện trạng/evidence mới. KhôngRedis/Legacywrite/remoteGit/deploy; ERP07DEFERRED.
