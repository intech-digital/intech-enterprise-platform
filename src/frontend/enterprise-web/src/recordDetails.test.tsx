import { fireEvent, render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { expect, test, vi } from 'vitest';
import { compactMoney } from './sales/money';
import { Money } from './sales/shared';
import { DataTable, LinkRow } from './ui';

const rows = [{ id: 'a', name: 'Hồ sơ A' }];

test('a row opens from any data cell but not from its checkbox, buttons or a text selection', () => {
  const open = vi.fn();
  const lock = vi.fn();
  const select = vi.fn();
  render(<DataTable label="Hồ sơ" rows={rows} rowKey={row => row.id} onOpen={open} selection={{ selected: new Set(), onChange: select, label: row => row.name }}
    columns={[{ id: 'name', label: 'Tên', render: row => row.name }, { id: 'action', label: 'Thao tác', render: () => <button onClick={lock}>Khóa</button> }]}/>);
  fireEvent.click(screen.getByRole('button', { name: 'Khóa' }));
  fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn Hồ sơ A' }));
  fireEvent.click(screen.getByRole('checkbox', { name: 'Chọn Hồ sơ A' }).closest('td')!);
  expect(lock).toHaveBeenCalledTimes(1);
  expect(select).toHaveBeenCalledTimes(1);
  const cell = screen.getByRole('cell', { name: 'Hồ sơ A' });
  const selection = vi.spyOn(document, 'getSelection').mockReturnValue({ type: 'Range' } as Selection);
  fireEvent.click(cell);
  selection.mockRestore();
  fireEvent.click(cell, { ctrlKey: true });
  expect(open).not.toHaveBeenCalled();
  fireEvent.click(cell);
  expect(open).toHaveBeenCalledExactlyOnceWith(rows[0]);
});

test('a row without onOpen follows its marked control, and a read-only row does nothing', () => {
  const follow = vi.fn();
  render(<><DataTable label="Có chi tiết" rows={rows} rowKey={row => row.id} columns={[{ id: 'name', label: 'Tên', render: row => row.name },
    { id: 'go', label: 'Mở', render: () => <button data-record-detail onClick={follow}>Mở</button> }]}/>
  <DataTable label="Chỉ xem" rows={rows} rowKey={row => row.id} columns={[{ id: 'name', label: 'Tên', render: row => row.name }, { id: 'other', label: 'Khác', render: () => <button onClick={follow}>Khác</button> }]}/></>);
  fireEvent.click(within(screen.getByRole('table', { name: 'Chỉ xem' })).getByRole('cell', { name: 'Hồ sơ A' }));
  expect(follow).not.toHaveBeenCalled();
  fireEvent.click(within(screen.getByRole('table', { name: 'Có chi tiết' })).getByRole('cell', { name: 'Hồ sơ A' }));
  expect(follow).toHaveBeenCalledTimes(1);
});

test('a list line is one link that contains all of its text', () => {
  render(<MemoryRouter><LinkRow to="/muc"><span>Hồ sơ chờ ký</span><span>12</span></LinkRow></MemoryRouter>);
  expect(screen.getByRole('link', { name: /Hồ sơ chờ ký.*12/ })).toHaveAttribute('href', '/muc');
});

test('very large amounts are shortened and keep the exact value', () => {
  expect(compactMoney('27217235758740993.01')).toBe('27,22\u00a0triệu\u00a0tỷ');
  expect(compactMoney('999000000000')).toBe('999\u00a0tỷ');
  const { rerender } = render(<Money value="27217235758740993.01"/>);
  expect(screen.getByTitle(/^27.217.235.758.740.993,01/)).toHaveTextContent('27,22 triệu tỷ');
  rerender(<Money value="999999999999"/>);
  expect(screen.getByText('999.999.999.999 ₫')).toBeInTheDocument();
});
