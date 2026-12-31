import { afterEach, describe, expect, it, vi } from 'vitest';
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { NormImport } from './NormImport';
import { ProcurementError, type Project } from './api';
import { workbookProblem } from './workbookProblem';

const api = vi.hoisted(() => ({ previewFile: vi.fn() }));
vi.mock('./api', async original => ({ ...await original<typeof import('./api')>(), previewFile: api.previewFile }));
const project = { id: 'p', code: 'QA-01', name: 'Dự án mẫu', grants: [] } as unknown as Project;
const open = () => render(<QueryClientProvider client={new QueryClient()}><NormImport project={project} price={false} close={() => {}} done={() => {}}/></QueryClientProvider>);
const choose = (name = 'mau.xlsx') => fireEvent.change(screen.getByLabelText('Tệp định mức XLSX'), { target: { files: [new File(['x'], name)] } });
const preview = { sheet: 'DMVT', sheets: ['DMVT', 'Phần điện'], hasPrices: false, canPrice: true, draftVersion: null, repeated: null, kept: 0, added: 0, removed: 0, issues: [], groups: [], lines: [],
  summary: { lines: 0, sections: 0, groups: 0, codes: 0, linked: 0, repeatedCodes: 0, different: 0 } };
afterEach(() => { cleanup(); api.previewFile.mockReset(); });

describe('norm workbook problems', () => {
  it('says where the problem is and how to correct it', () => {
    const problem = workbookProblem('norm_columns_missing', { sheet: 'DMVT', row: 5, missing: ['Đơn vị'] })!;
    expect(problem.title).toBe('Sheet "DMVT" thiếu cột Đơn vị.');
    expect(problem.steps[0]).toContain('hàng 5');
    expect(new ProcurementError(400, 'workbook_protected').message).toContain('mật khẩu');
    expect(new ProcurementError(400, 'something_else').message).toContain('Dữ liệu chưa hợp lệ');
  });
  it('shows the steps after a refusal and accepts a corrected file', async () => {
    api.previewFile.mockRejectedValueOnce(new ProcurementError(400, 'norm_rows_missing', { sheet: 'DMVT', row: 5 })).mockResolvedValue(preview);
    open();
    choose();
    const alert = await screen.findByRole('alert');
    expect(alert.textContent).toContain('Sheet "DMVT" có tiêu đề nhưng chưa có dòng vật tư nào.');
    expect(within(alert).getAllByRole('listitem')[0].textContent).toContain('từ hàng 6');
    expect(within(alert).getByRole('button', { name: 'Chọn lại tệp' })).toBeTruthy();
    choose();
    await screen.findByRole('group', { name: 'Đối soát mã' });
    expect(screen.queryByText('Cách sửa:')).toBeNull();
  });
  it('refuses another file type without sending it', async () => {
    open();
    choose('mau.xls');
    expect((await screen.findByRole('alert')).textContent).toContain('Chỉ nhận tệp Excel đuôi .xlsx.');
    expect(api.previewFile).not.toHaveBeenCalled();
  });
  it('reads another sheet when the file holds several lists', async () => {
    api.previewFile.mockResolvedValue(preview);
    open();
    choose();
    fireEvent.mouseDown(await screen.findByRole('combobox', { name: 'Sheet cần nhập' }));
    fireEvent.click(await screen.findByRole('option', { name: 'Phần điện' }));
    await waitFor(() => expect(api.previewFile).toHaveBeenCalledTimes(2));
    expect(decodeURIComponent(api.previewFile.mock.calls[1][0].replace(/\+/g, ' '))).toContain('sheet=Phần điện');
  });
});
