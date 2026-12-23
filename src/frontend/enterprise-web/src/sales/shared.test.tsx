import { fireEvent, render, screen } from '@testing-library/react';
import { describe, it, expect, vi } from 'vitest';
import { DataTable, QueryState } from './shared';

describe('asynchronous query accessibility',()=>{
  it('labels the progressbar itself and keeps generic containers unnamed',()=>{
    render(<QueryState pending/>);expect(screen.getByRole('progressbar',{name:'Đang tải dữ liệu'})).toBeInTheDocument();
    expect(document.querySelector('[aria-label="Đang tải dữ liệu"]:not([role])')).toBeNull();
  });
});

it('opens details from a data cell and leaves independent row actions intact', () => {
  const open = vi.fn();
  const mark = vi.fn();
  render(<DataTable rows={[{ id: 'fixture' }]} columns={[
    { label: 'Hồ sơ', render: () => <button data-record-detail onClick={open}>Chi tiết</button> },
    { label: 'Trạng thái', render: () => 'Đang theo dõi' },
    { label: 'Thao tác', render: () => <button onClick={mark}>Đánh dấu</button> },
  ]}/>);
  fireEvent.click(screen.getByRole('cell', { name: 'Đang theo dõi' }));
  expect(open).toHaveBeenCalledTimes(1);
  fireEvent.click(screen.getByRole('button', { name: 'Đánh dấu' }));
  expect(mark).toHaveBeenCalledTimes(1);
  expect(open).toHaveBeenCalledTimes(1);
});
