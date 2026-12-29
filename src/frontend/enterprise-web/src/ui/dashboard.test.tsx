import { cleanup, fireEvent, render, screen, within } from '@testing-library/react';
import { MemoryRouter, useLocation } from 'react-router-dom';
import { afterEach, expect, it, vi } from 'vitest';
import { periodDates } from '../procurement/DashboardFilters';
import { AlertSummary, axisTicks, ChartCard, ColumnChart, CompactDataTable, DashboardFilterBar, DonutChart, ExpandableReportSection, forgetKept, GaugeChart, KpiCard, RadialProgress, ReportCenter, useKept } from '.';
import { monthlyTotals, reached } from '../sales/reporting/monthly';
import type { TargetRow } from '../sales/reporting/TargetMatrix';

afterEach(() => { cleanup(); forgetKept(); });

it('builds a report only when it is opened and remembers that until sign-out', () => {
  const body = vi.fn(() => <p>Nội dung báo cáo</p>);
  const section = <MemoryRouter><ExpandableReportSection id="test-report" title="Công nợ" summary="40 khoản" viewAll={{ to: '/all' }}>{body}</ExpandableReportSection></MemoryRouter>;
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
  render(<MemoryRouter><KpiCard icon="wallet" label="Còn phải trả" value="389 tr" to="/payments"/>
    <AlertSummary title="Rủi ro" alerts={[{ key: 'a', label: 'Ngoài định mức', value: 0, text: 0 }, { key: 'b', label: 'Trễ giao', value: 3, text: 3, onClick: open }]}/></MemoryRouter>);
  expect(screen.getByRole('link', { name: /Còn phải trả/ }).getAttribute('href')).toBe('/payments');
  expect(screen.queryByText('Ngoài định mức')).toBeNull();
  fireEvent.click(screen.getByRole('button', { name: /Trễ giao/ }));
  expect(open).toHaveBeenCalledOnce();
});

it('shows ten rows of a long report and pages through the rest', () => {
  render(<CompactDataTable label="Dự án" rows={Array.from({ length: 19 }, (_, id) => ({ id: String(id) }))} rowKey={row => row.id} columns={[{ id: 'id', label: 'Mã', render: row => row.id }]}/>);
  expect(screen.getAllByRole('row')).toHaveLength(11);
  fireEvent.click(screen.getByRole('button', { name: 'Trang sau' }));
  expect(screen.getByText('11–19 / 19')).toBeTruthy();
});

it('turns a period into the exact first and last day', () => {
  expect(periodDates('month', '2028-02-10')).toEqual({ fromDate: '2028-02-01', toDate: '2028-02-29' });
  expect(periodDates('quarter', '2026-12-29')).toEqual({ fromDate: '2026-10-01', toDate: '2026-12-31' });
  expect(periodDates('year', '2026-12-29')).toEqual({ fromDate: '2026-01-01', toDate: '2026-12-31' });
});

const Address = () => <output>{useLocation().search}</output>;
it('opens a report beside the dashboard, keeps it in the address and runs it only then', async () => {
  const body = vi.fn(() => <p>Bảng công nợ</p>);
  render(<MemoryRouter initialEntries={['/?company=a']}><ReportCenter reports={[{ id: 'debt', title: 'Công nợ', icon: 'wallet', summary: '40 khoản', warning: '3 quá hạn', viewAll: { to: '/payments' }, children: body }]}/><Address/></MemoryRouter>);
  expect(body).not.toHaveBeenCalled();
  fireEvent.click(screen.getByRole('button', { name: /Công nợ.*40 khoản.*3 quá hạn/ }));
  const dialog = await screen.findByRole('dialog', { name: /Công nợ/ });
  expect(within(dialog).getByText('Bảng công nợ')).toBeTruthy();
  expect(within(dialog).getByRole('link', { name: 'Xem tất cả' }).getAttribute('href')).toBe('/payments');
  expect(screen.getByText('?company=a&report=debt')).toBeTruthy();
});

it('puts clean steps on an axis', () => {
  expect(axisTicks(0)).toEqual([0]);
  expect(axisTicks(2, true)).toEqual([0, 1, 2]);
  expect(axisTicks(41, true)).toEqual([0, 20, 40, 60]);
  expect(axisTicks(203_000_000).at(-1)).toBeGreaterThanOrEqual(203_000_000);
});

it('tells zero from a value that does not exist yet and moves along months with the arrow keys', () => {
  render(<ColumnChart label="Doanh số" categories={['T1', 'T2', 'T3']} highlight={1} series={[{ key: 'a', name: 'Doanh số', color: '#000', values: [5, 0, null] }]}/>);
  const february = screen.getByRole('img', { name: 'T2: Doanh số 0' });
  expect(february.tabIndex).toBe(0);
  fireEvent.keyDown(february, { key: 'ArrowRight' });
  expect(document.activeElement).toBe(screen.getByRole('img', { name: 'T3: Doanh số chưa có' }));
});

it('shows shares, a limit that was passed and a goal that was never set', () => {
  render(<MemoryRouter><DonutChart label="Công nợ" center="75%" slices={[{ key: 'a', name: 'Quá hạn', value: 3, color: '#000', to: '/late' }, { key: 'b', name: 'Chưa quá hạn', value: 1, color: '#111' }]}/>
    <GaugeChart label="Định mức" value={132.5}/><RadialProgress label="Chỉ tiêu" value={null}/></MemoryRouter>);
  expect(screen.getByRole('link', { name: /Quá hạn 75%\s*3/ }).getAttribute('href')).toBe('/late');
  expect(screen.getByRole('img', { name: 'Định mức: 132,5%' })).toBeTruthy();
  expect(screen.getByRole('img', { name: 'Chỉ tiêu: chưa có' })).toBeTruthy();
});

it('gives the numbers of a chart as a table and says when there is nothing to draw', () => {
  const view = render(<ChartCard title="Doanh số" table={{ head: ['Tháng', 'Doanh số'], rows: [['T1', '5 tr']] }}><p>hình</p></ChartCard>);
  fireEvent.click(screen.getByRole('button', { name: 'Xem bảng số liệu: Doanh số' }));
  expect(screen.getByRole('cell', { name: '5 tr' })).toBeTruthy();
  view.rerender(<ChartCard title="Doanh số" empty="Chưa có doanh số."><p>hình</p></ChartCard>);
  expect(screen.getByText('Chưa có doanh số.')).toBeTruthy();
  expect(screen.queryByText('hình')).toBeNull();
});

it('counts the results of one person once when company and unit rows both carry them', () => {
  const row = (ownerId: string, businessUnitId: string | null, actual: string, target: string) => ({ companyId: 'c', ownerId, businessUnitId, months: Array(12).fill(target), actualMonths: Array(12).fill(actual) }) as unknown as TargetRow;
  const { actual, target } = monthlyTotals([row('a', null, '100', '10'), row('a', 'u', '60', '5'), row('b', 'u', '7', '1'), row('b', 'v', '3', '1')]);
  expect(actual[0]).toBe(11000n);
  expect(target[0]).toBe(1700n);
  expect(reached(2026, 11, '2026-12-29')).toBe(true);
  expect(reached(2027, 0, '2026-12-29')).toBe(false);
});
