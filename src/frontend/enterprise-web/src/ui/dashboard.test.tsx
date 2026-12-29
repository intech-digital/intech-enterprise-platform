import { cleanup, fireEvent, render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, expect, it, vi } from 'vitest';
import { periodDates } from '../procurement/DashboardFilters';
import { AlertSummary, CompactDataTable, DashboardFilterBar, ExpandableReportSection, forgetKept, KpiCard, useKept } from '.';

afterEach(() => { cleanup(); forgetKept(); });

it('builds a report only when it is opened and remembers that until sign-out', () => {
  const body = vi.fn(() => <p>Nội dung báo cáo</p>);
  const section = <MemoryRouter><ExpandableReportSection id="test-report" title="Công nợ" count="40 khoản" viewAll={{ to: '/all' }}>{body}</ExpandableReportSection></MemoryRouter>;
  const first = render(section);
  const heading = screen.getByRole('button', { name: /Công nợ.*40 khoản/ });
  expect(heading.getAttribute('aria-expanded')).toBe('false');
  expect(body).not.toHaveBeenCalled();
  expect(screen.getByRole('link', { name: 'Xem tất cả: Công nợ' }).getAttribute('href')).toBe('/all');
  fireEvent.click(heading);
  expect(screen.getByText('Nội dung báo cáo')).toBeTruthy();
  first.unmount();
  const second = render(section);
  expect(screen.getByText('Nội dung báo cáo')).toBeTruthy();
  second.unmount();
  forgetKept();
  render(section);
  expect(screen.queryByText('Nội dung báo cáo')).toBeNull();
});

function Kept({ linked }: { linked?: string }) {
  const [value, set] = useKept('test.linked', '', linked);
  return <input aria-label="Trạng thái" value={value} onChange={event => set(event.target.value)}/>;
}
it('lets a dashboard link win over the filter kept from an earlier visit', () => {
  const first = render(<Kept/>);
  fireEvent.change(screen.getByLabelText('Trạng thái'), { target: { value: 'paid' } });
  first.unmount();
  render(<Kept linked="overdue"/>);
  expect(screen.getByLabelText<HTMLInputElement>('Trạng thái').value).toBe('overdue');
});

it('names every filter in force and clears one or all of them', () => {
  const remove = vi.fn();
  const reset = vi.fn();
  const view = render(<DashboardFilterBar applied={[{ key: 'a', label: 'Công ty: ISV', remove }]} reset={reset}><span/></DashboardFilterBar>);
  const applied = screen.getByRole('group', { name: 'Điều kiện đang áp dụng' });
  fireEvent.click(within(applied).getByTestId('CancelIcon'));
  expect(remove).toHaveBeenCalledOnce();
  fireEvent.click(screen.getByRole('button', { name: 'Đặt lại bộ lọc' }));
  expect(reset).toHaveBeenCalledOnce();
  view.rerender(<DashboardFilterBar applied={[]} reset={reset}><span/></DashboardFilterBar>);
  expect(screen.queryByRole('button', { name: 'Đặt lại bộ lọc' })).toBeNull();
});

it('opens the matching records from the whole figure and lists only the problems that exist', () => {
  const open = vi.fn();
  render(<MemoryRouter><KpiCard label="Còn phải trả" value="389 tr" to="/payments"/>
    <AlertSummary title="Rủi ro" alerts={[{ key: 'a', label: 'Ngoài định mức', value: 0, text: 0 }, { key: 'b', label: 'Trễ giao', value: 3, text: 3, onClick: open }]}/></MemoryRouter>);
  expect(screen.getByRole('link', { name: /Còn phải trả/ }).getAttribute('href')).toBe('/payments');
  expect(screen.queryByText('Ngoài định mức')).toBeNull();
  fireEvent.click(screen.getByRole('button', { name: /Trễ giao/ }));
  expect(open).toHaveBeenCalledOnce();
});

it('shows eight rows of a long report and pages through the rest', () => {
  render(<CompactDataTable label="Dự án" rows={Array.from({ length: 19 }, (_, id) => ({ id: String(id) }))} rowKey={row => row.id} columns={[{ id: 'id', label: 'Mã', render: row => row.id }]}/>);
  expect(screen.getAllByRole('row')).toHaveLength(9);
  fireEvent.click(screen.getByRole('button', { name: 'Trang sau' }));
  expect(screen.getByText('9–16 / 19')).toBeTruthy();
});

it('turns a period into the exact first and last day', () => {
  expect(periodDates('month', '2028-02-10')).toEqual({ fromDate: '2028-02-01', toDate: '2028-02-29' });
  expect(periodDates('quarter', '2026-12-29')).toEqual({ fromDate: '2026-10-01', toDate: '2026-12-31' });
  expect(periodDates('year', '2026-12-29')).toEqual({ fromDate: '2026-01-01', toDate: '2026-12-31' });
});
