# Ma trận parity và công thức

Phân biệt: **source** là đối chiếu legacy, **runtime** là test đã chạy trên PostgreSQL/API, **golden** là so sánh với output JS legacy thuần. Không tuyên bố mọi workflow legacy đã parity.

| Legacy | Target / bằng chứng | Giới hạn/chủ ý |
|---|---|---|
| vCust/openCust/saveCust/custDiff | customer fields, normalized duplicate DB company scoped, history/API real PG | history ghi event/reason/tên field thay đổi và UUID owner trước/sau; không copy giá trị liên hệ/financial vào audit hoặc mô phỏng HTML custDiff |
| custHistory | parent customer + visible related opportunity history, paginated | không nhận client logs |
| vDeals/openDeal/rDeal/saveDeal | list/detail/create/update, ownership/archive/concurrency | chưa có frontend Sales |
| NEXTS/PREVS/handlers | 18 edges unit tested, forward+terminal/reopen API tests | bỏ client arbitrary jumps; policy mới có nhãn |
| intake/evaluation/survey | snapshot trigger immutable, reception/evaluation actor server, theo/bo riêng | REQ02 chưa làm |
| normQ/qRound/qList/upQuote | multiple rounds, array-order/latest-positive summary, legacy single-quote fallback | soft delete; tạo ordinal tăng, không có drag reorder |
| cRound/cdone | pending/completed/responsible UUID, next/date clearing | completed immutable theo đề xuất |
| negoForm/negoHas/negoSum | price/payment/warranty/other và precedence | không kế toán/contracts subsystem |
| vRev | selected month won/lost, fallback dates, contractValue/value, winrate | không đổi tên thành “doanh thu kế toán” |
| vTarget/MailTpl.salesStats | 12 targets, month/YTD/year actual và targets | golden3 kỳ ×6 sale; year target khác YTD |
| vDash | current stage snapshot, active pipeline loại ket_thuc, waiting riêng, explicitWonYear | explicit wonDate cố ý khác vRev fallback |
| blockTable/MailTpl.blockStats | company/BU summary và block read model theo UUID | golden2 company blocks+totals; không tái tạo membership tên tùy ý/cross-block double count |
| svcTable | service open6/pipeline/won/lost/fallbackvalue/winrate | SQL aggregate |
| srcTable | join CUSTOMER source với related deals; active open5 | không dùng deal.source; customer source counts riêng |
| contactChart/vTrend | customer month và opportunity reception month; dimension source/industry/region/company/line/location; rolling12 trends | imported createdAt phải hợp lệ; thiếu timestamp được flag để review, không bịa ngày |
| MailTpl.teamStats | open6/openVal/slow/idle/nearVal/risk/load/average | golden3 kỳ; chỉ read không scheduling/sending |

Nguồn: index.html vRev348, contactChart371, vDash650, blockTable675, svcTable693, srcTable701, normQ824, saveDeal868, saveCust955, cdone1107; `public/mailtpl.js` salesStats/teamStats/blockStats; `scripts/seed/business-data.js`. File SHA của hai module JS dùng tạo golden ghi trong `tests/fixtures/sales-kpi.golden.json`.

Công thức:

- Won amount = contractValue khác0 ? contractValue : value. Ngày revenue = wonDate ?? stageAt ?? ngày ISO UTC updatedAt. Lost dùng stageAt ?? updatedAt. Winrate = round JS (won/(won+lost)*100), null nếu mẫu số0; C# dùng decimal AwayFromZero.
- Dashboard explicitWonYear chỉ tính wonDate thực, giữ khác biệt legacy; regression với contractValue0/missingWonDate và decimal lớn đã test.
- Current pipeline không dùng bộ lọc kỳ; open6 gồm ket_thuc; active tile/source open5 bỏ ket_thuc. NearValue = thuong_thao + ket_thuc.
- Month target là tháng chọn; YTD target sum1..tháng chọn; annual target sum12. Actual chỉ stage trung, theo ngày fallback. Không dùng display name grouping.
- Slow theo `MailTpl.issues` loại over: >24h không hoạt động và không có hẹn chưa quá hạn; moi/cham_soc nextDate quá hạn; close quá hạn. Idle là trung bình ngày của slow có LastActivityAt, JS round. Risk: không YTDtarget→blank; gap≤0→low; gap>nearValue→high; còn lại mid. Load: open≥1.5avg và≥3→nhiều; ≤0.5avg→ít; còn lại bình thường. Defaults dueDays3/slowHours24/staleDays30 công bố qua catalog; chưa có hệ thống settings cảnh báo động hoặc API chi tiết issues/stale cho từng opportunity.
- Golden giữ Date.now tại `2026-12-16T01:00:00Z`, business period lần lượt 2026-01-31/06-30/12-16. SQL dùng cùng clock, mốc asOf cuối tháng cho kỳ cũ; không giả realtime trên dữ liệu Production.

Chủ ý: archive loại khỏi báo cáo mặc định; identity trùng tên không gộp; cross-company/BU không nối; missing/unknown/orphan fixture bị từ chối toàn batch. Block mặc định theo company ID thay cho cấu hình mail block bằng tên; custom block governance còn pending. Sale/manager/director sở hữu opportunity đều giữ stable owner ID, không lặng lẽ bỏ non-sale owner khỏi dữ liệu.

Chưa parity toàn bộ: UI interaction/import-export spreadsheet legacy, AI care-summary, full permission matrix Production, attachment thật và production extraction/cutover. Giữ trong backlog Phase04/05/08; AI provider chưa được phê duyệt. Không sinh email/job/scheduler/outbox trong phase này.
