import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, expect, it, vi } from 'vitest';
import { Register } from '../procurement/shared';
import { PdfPreview } from '../FilePreview';
import { forgetKept, setDensity, useKept } from '.';
import { bytes } from './format';

afterEach(() => { cleanup(); forgetKept(); setDensity('standard'); localStorage.clear(); });

it('sorts a table that holds every row by value, not by its printed text', () => {
  const rows = [{ id: 'a', total: 900 }, { id: 'b', total: 12000 }, { id: 'c', total: 70 }];
  render(<Register sortable title="Bảng thử" rows={rows} rowKey={row => row.id} headings={['Mã', 'Tổng']} render={row => [row.id, row.total]}/>);
  const order = () => screen.getAllByRole('row').slice(1).map(row => within(row).getAllByRole('cell')[0].textContent);
  fireEvent.click(screen.getByRole('button', { name: 'Tổng' }));
  expect(order()).toEqual(['c', 'a', 'b']);
  fireEvent.click(screen.getByRole('button', { name: 'Tổng' }));
  expect(order()).toEqual(['b', 'a', 'c']);
});

it('uses one density for every table and remembers it', () => {
  setDensity('compact');
  expect(document.documentElement.dataset.density).toBe('compact');
  expect(localStorage.getItem('intech.erp.density')).toBe('compact');
});

function Filter() {
  const [value, set] = useKept('test.filter', '');
  return <input aria-label="Lọc" value={value} onChange={event => set(event.target.value)}/>;
}
it('keeps a list filter between visits and forgets it on sign-out', () => {
  const first = render(<Filter/>);
  fireEvent.change(screen.getByLabelText('Lọc'), { target: { value: 'van' } });
  first.unmount();
  const second = render(<Filter/>);
  expect(screen.getByLabelText<HTMLInputElement>('Lọc').value).toBe('van');
  second.unmount();
  forgetKept();
  render(<Filter/>);
  expect(screen.getByLabelText<HTMLInputElement>('Lọc').value).toBe('');
});

it('reads a PDF only on request and says so when it cannot', async () => {
  const load = vi.fn(() => Promise.reject(new Error('denied')));
  render(<PdfPreview name="Bao gia.pdf" load={load}/>);
  expect(load).not.toHaveBeenCalled();
  fireEvent.click(screen.getByRole('button', { name: 'Xem trước Bao gia.pdf' }));
  await waitFor(() => expect(screen.getByRole('alert').textContent).toContain('Không mở được tệp'));
});

it('prints file sizes in readable units', () => {
  expect([bytes(null), bytes(0), bytes(21322)]).toEqual(['—', '0 B', '20,8 KB']);
});
