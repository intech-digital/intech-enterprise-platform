# Quy tắc và chuyển giai đoạn

| Hiện tại | Đích được phép |
|---|---|
| moi | khao_sat, khong_cs |
| khao_sat | moi, bao_gia |
| bao_gia | khao_sat, cham_soc |
| cham_soc | bao_gia, thuong_thao |
| thuong_thao | cham_soc, ket_thuc, trung, mat |
| ket_thuc | thuong_thao, trung, mat |
| trung | ket_thuc |
| mat | ket_thuc |
| khong_cs | moi |

Đồ thị dựa NEXTS/PREVS legacy dòng253 và các handler kết quả/evaluation; không phải tuyến tính. API từ chối bước nhảy tùy ý mà client legacy có thể từng lưu qua form.

| Quy tắc | Bằng chứng hoặc chính sách |
|---|---|
| Customer field bắt buộc; tax10/13 digits, phone≥9 digits, email regex; website chỉ bỏ prefix scheme/www và slash cuối | saveCust955, normTax270, normWeb269 |
| Duplicate tên trim/lower và tax digits | saveCust; sửa race bằng unique DB theo company là **đề xuất Local** |
| Opportunity cần customer/owner/scope/name/service/team/source/contact/value>0/close | saveDeal868 |
| Tạo ở moi; intake snapshot không sửa; received actor/date server | saveDeal; server authority là sửa bảo mật |
| moi→khao_sat cần theo; moi→khong_cs cần bo và reason≥10 | evaluation handler/saveDeal |
| khao_sat→bao_gia cần ngày khảo sát, không ở tương lai | **đề xuất Local** để không bỏ bước hoàn thành |
| bao_gia→cham_soc cần round cuối theo ordinal có amount>0 | saveDeal, không chỉ “tồn tại một quote tốt” |
| Summary là quote dương cuối theo thứ tự mảng/ordinal, bỏ soft-deleted; không sort theo date | normQ/qRound/qList/saveDeal |
| PriceOffered>0 ưu tiên; sau đó quoteValue>0 ghi đè khi current hoặc previous stage là bao_gia | saveDeal; covered unit/integration |
| Quote delete thành soft-delete, ordinal không tái sử dụng; không xóa lịch sử | **đề xuất Local** bảo toàn audit; chưa có API reorder |
| Care responsible UUID thuộc scope, completed cần content/date không tương lai; nextDate không trước activity | cdone + **đề xuất Local** validation |
| Hoàn thành care cuối mới copy next/nextDate, blank next xóa deadline; không tự đổi stage | cdone1107 |
| Care đã completed immutable; đính chính bằng hoạt động bổ sung | **đề xuất Local**, tránh sửa lịch sử lặng lẽ |
| Won mới cần contractNo, contractValue>0 và wonDate≤today | Legacy có thể thiếu; **đề xuất Local** nghiêm hơn cho lệnh mới |
| mat cần lý do trong LOST, lostTo giữ riêng | saveDeal/LOST |
| Reopen/correct terminal cần manager/admin/director, cùng scope, reason≥10 | PREVS xác nhận reopening; quyền/reason là **đề xuất Local** |
| Reopen giữ kết quả cũ trong record/history; stage mới khiến kết quả không tính doanh thu | hành vi saveDeal, không tự xóa dữ liệu |
| Archive không hard-delete; customer chỉ archive khi mọi cơ hội đã archive; không restore opp vào customer archived | **đề xuất Local** |
| Không đổi company/BU/customer gốc qua update; ownership qua reassign riêng | **đề xuất Local** chống chuyển phạm vi lén |

Không có contract lifecycle pháp lý, thanh toán kế toán, phân loại Gấp/Tiềm năng/Chưa gấp, scheduler hoặc hệ thống thông báo mới. Các policy đề xuất phải được chủ nghiệp vụ quyết định trước Production; việc chạy Local không được coi là phê duyệt kinh doanh.
