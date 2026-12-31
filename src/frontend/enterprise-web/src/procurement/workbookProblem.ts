export interface WorkbookDetail { sheet?: string | null; row?: number | null; value?: string | null; missing?: string[] | null; sheets?: string[] | null }
export interface WorkbookProblem { title: string; steps: string[] }

const again = 'Lưu tệp rồi chọn lại.';
const resave = 'Trong Excel, chọn Tệp > Lưu dưới dạng (Save As), kiểu Excel Workbook (*.xlsx).';
const template = 'Chưa rõ cách sửa thì tải Excel mẫu, dán dữ liệu vào đúng cột.';

/** What is wrong with a workbook, where, and what to do in Excel. Undefined when the code is not about a workbook. */
export function workbookProblem(code: string, { sheet, row, value, missing, sheets }: WorkbookDetail = {}): WorkbookProblem | undefined {
  const where = sheet ? 'Sheet "' + sheet + '"' : 'Tệp';
  const at = sheet ? 'sheet "' + sheet + '"' : 'tệp';
  switch (code) {
    case 'workbook_protected': return { title: 'Tệp đang đặt mật khẩu mở nên không đọc được.', steps: ['Mở tệp, vào Tệp > Thông tin > Bảo vệ sổ làm việc > Mã hóa bằng mật khẩu, xóa mật khẩu.', again] };
    case 'workbook_old_format': return { title: 'Tệp là Excel đời cũ (.xls), chỉ được đổi đuôi thành .xlsx.', steps: [resave, 'Chọn tệp vừa lưu.'] };
    case 'workbook_not_excel': return { title: 'Tệp không đúng định dạng Excel Workbook (.xlsx).', steps: ['Mở tệp bằng Excel. Nếu mở được: ' + resave.charAt(0).toLowerCase() + resave.slice(1), 'Nếu Excel không mở được, tệp đã hỏng. Xin lại tệp gốc.'] };
    case 'workbook_has_macros': return { title: 'Tệp có chứa macro nên không được nhận.', steps: [resave + ' Khi Excel hỏi, chọn lưu không kèm macro.', 'Chọn tệp vừa lưu.'] };
    case 'workbook_damaged': return { title: where + ' bị lỗi nội dung nên không đọc được.', steps: ['Mở tệp bằng Excel, đồng ý sửa chữa (Repair) nếu được hỏi.', resave, 'Chọn tệp vừa lưu.'] };
    case 'workbook_date_system': return { title: 'Tệp dùng hệ ngày 1904 nên ngày giao có thể bị lệch 4 năm.', steps: ['Trong Excel, vào Tệp > Tùy chọn > Nâng cao, bỏ chọn "Dùng hệ thống ngày 1904".', 'Kiểm tra lại các cột ngày, lưu tệp rồi chọn lại.'] };
    case 'workbook_too_large': return { title: 'Tệp có quá nhiều dữ liệu.', steps: ['Tạo bản sao chỉ giữ sheet cần nhập, xóa các sheet khác.', again] };
    case 'workbook_sheet_too_large': return { title: where + ' có dữ liệu vượt giới hạn' + (row ? ' tại hàng ' + row : '') + '.', steps: ['Bấm Ctrl + End trong Excel để tới ô cuối. Xóa hẳn các hàng, cột thừa nằm ngoài bảng (bấm chuột phải > Xóa).', 'Mỗi sheet nhận tối đa 10.000 hàng và 200.000 ô có dữ liệu.', again] };
    case 'workbook_file_changed': return { title: 'Tệp đã được sửa, đổi tên hoặc di chuyển sau khi chọn.', steps: ['Lưu và đóng tệp trong Excel, rồi chọn lại.'] };
    case 'workbook_file_too_big': return { title: 'Tệp nặng ' + (value ?? 'quá') + ' MB, giới hạn là 4 MB.', steps: ['Xóa hình ảnh và các sheet không dùng. Có thể dán riêng sheet cần nhập sang tệp mới.', again] };
    case 'workbook_wrong_extension': return { title: 'Chỉ nhận tệp Excel đuôi .xlsx.', steps: ['Mở tệp bằng Excel. ' + resave, 'Chọn tệp vừa lưu.'] };
    case 'invalid_workbook_name': return { title: 'Tên tệp quá dài hoặc có ký tự không dùng được.', steps: ['Đổi tên tệp còn dưới 160 ký tự, không chứa / \\ hoặc dấu hai chấm.', 'Chọn lại tệp.'] };
    case 'workbook_name_mismatch': return { title: 'Mã dự án ở đầu tên tệp khác mã dự án ghi trong ' + at + (value ? ' (' + value + ')' : '') + '.', steps: ['Kiểm tra đúng tệp của dự án chưa.', 'Sửa tên tệp hoặc ô Mã dự án cho giống nhau, rồi chọn lại.'] };
    case 'norm_columns_missing': return { title: where + ' thiếu cột ' + (missing ?? []).join(', ') + '.', steps: ['Hàng tiêu đề đọc được là hàng ' + row + '. Đặt đúng tên cột còn thiếu ở hàng này.',
      ...(missing?.some(name => name.startsWith('KL')) ? ['Cột khối lượng định mức có thể ghi: KL BVTC được duyệt, KL được duyệt hoặc KL định mức.'] : []), again] };
    case 'norm_header_missing': return { title: 'Không thấy hàng tiêu đề của bảng định mức.', steps: [
      sheets?.length ? 'Đã xem các sheet: ' + sheets.join(', ') + '. Kiểm tra đúng tệp chưa.' : 'Tệp không có sheet nào chứa dữ liệu. Kiểm tra đúng tệp chưa.',
      'Bảng cần một hàng tiêu đề trong 60 hàng đầu, có đủ Mã Hàng, Đơn vị và KL BVTC được duyệt.', template] };
    case 'norm_rows_missing': return { title: where + ' có tiêu đề nhưng chưa có dòng vật tư nào.', steps: [(row ? 'Nhập vật tư từ hàng ' + (row + 1) + ' trở xuống. ' : '') + 'Mỗi dòng cần mã, đơn vị và khối lượng.', 'Nếu cột tính bằng công thức, mở tệp bằng Excel và lưu lại để có kết quả.', again] };
    case 'norm_too_many_rows': return { title: where + ' có quá ' + Number(value ?? 0).toLocaleString('vi-VN') + ' dòng vật tư' + (row ? ', vượt từ hàng ' + row : '') + '.', steps: ['Chia thành nhiều tệp. Nhập tệp đầu, các tệp sau chọn "Thêm vào cuối bản nháp".', 'Cả bản nháp nhận tối đa 3.000 dòng.'] };
    case 'norm_too_many_groups': return { title: where + ' có quá ' + value + ' hạng mục và nhóm con' + (row ? ', vượt từ hàng ' + row : '') + '.', steps: ['Kiểm tra các hàng chỉ có tên mà thiếu đơn vị, khối lượng. Những hàng này được hiểu là nhóm.', again] };
    case 'invalid_norm_workbook': return { title: 'Không đọc được bảng định mức trong tệp.', steps: ['Mở tệp bằng Excel và lưu lại.', template] };
    default: return undefined;
  }
}

export const problemText = (problem: WorkbookProblem) => [problem.title, ...problem.steps].join(' ');
