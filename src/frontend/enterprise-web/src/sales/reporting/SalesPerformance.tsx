import { useEffect, useRef } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Box, Button, Chip, MenuItem, Stack, TextField, Typography } from '@mui/material';
import { queryString, useSalesQuery } from '../api';
import type { Page } from '../contracts';
import { businessDate, compactMoney, money, moneyCents } from '../money';
import { DataTable, DetailLink, Heading, Money, Pager, Panel, QueryState, Stage, useNames } from '../shared';

type RevenueRow = { ownerId: string; won: number; lost: number; open: number; waiting: number; wonValue: string; lostValue: string; openValue: string; waitingValue: string };
type Revenue = { year: number; month: number; rows: RevenueRow[]; totals: RevenueRow };
type RevenueOpportunity = { id: string; name: string; stage: string; value: string; resultDate: string | null };
type Activity = { ownerId: string; open: number; openValue: string; won: number; wonValue: string; lost: number; noFollow: number; winRate: number | null; overdue: number; due: number; stale: number; care7Days: number; lastActivity: string | null };

const shortMoney = (value: string) => <span title={money(value)}>{compactMoney(value)}</span>;
const countAndValue = (count: number, value: string) => <>{count}<Typography display="block" variant="caption" color="text.secondary">{shortMoney(value)}</Typography></>;
const scope = (params: URLSearchParams) => ({ companyId: params.get('companyId'), businessUnitId: params.get('businessUnitId'), ownerId: params.get('ownerId') });
const resultLabels = { won: 'Trúng', lost: 'Mất', waiting: 'Chờ xác nhận', open: 'Đang theo' };

export function ActivityPage() {
  const [params] = useSearchParams();
  const filters = scope(params);
  const names = useNames();
  const query = useSalesQuery<Activity[]>(['sales-activity', filters], '/sales-activity' + queryString(filters));
  return <Stack gap={2}>
    <Heading title="Tình trạng sale"/>
    <Panel title="Tình trạng làm việc của sale">
      <QueryState pending={query.isPending} error={query.error} retry={query.refetch}/>
      {query.data && <DataTable label="Tình trạng làm việc của sale" rows={query.data.map(row => ({ ...row, id: row.ownerId }))} columns={[
        { label: 'Sale', render: row => <DetailLink to={'/sales/opportunities' + queryString({ ...filters, ownerId: row.ownerId })}>{names.person(row.ownerId)}</DetailLink> },
        { label: 'Đang theo', right: true, render: row => row.open },
        { label: 'Giá trị đang theo', right: true, render: row => shortMoney(row.openValue) },
        { label: 'Trúng', right: true, render: row => countAndValue(row.won, row.wonValue) },
        { label: 'Mất', right: true, render: row => row.lost },
        { label: 'Không chăm sóc', right: true, render: row => row.noFollow },
        { label: 'Tỷ lệ thắng', right: true, render: row => row.winRate == null ? '—' : `${row.winRate}%` },
        { label: 'Quá hạn', right: true, render: row => row.overdue ? <Chip size="small" label={row.overdue} color="error"/> : 0 },
        { label: 'Đến hạn', right: true, render: row => row.due ? <Chip size="small" label={row.due} color="warning"/> : 0 },
        { label: 'Đứng lâu', right: true, render: row => row.stale },
        { label: 'Chăm sóc 7 ngày', right: true, render: row => row.care7Days },
        { label: 'Hoạt động cuối', render: row => businessDate(row.lastActivity) },
      ]}/>}
      <Typography variant="caption" color="text.secondary">Chăm sóc 7 ngày đếm hoạt động trong nhật ký dự án. Cảnh báo theo ngưỡng của công ty hoặc đơn vị kinh doanh.</Typography>
    </Panel>
  </Stack>;
}

export function RevenuePage() {
  const [params, setParams] = useSearchParams();
  const period = params.get('period') || 'year';
  const names = useNames();
  const filters = { ...scope(params), period };
  const query = useSalesQuery<Revenue>(['sales-revenue', filters], '/sales-revenue' + queryString(filters));
  const selected = query.data?.rows.find(row => row.ownerId === params.get('detailSale'));
  const openDetails = (ownerId: string) => {
    const next = new URLSearchParams(params);
    next.set('detailSale', ownerId);
    next.delete('detailResult');
    next.delete('detailPage');
    setParams(next);
  };
  const max = (query.data?.rows ?? []).reduce((value, row) => moneyCents(row.wonValue) > value ? moneyCents(row.wonValue) : value, 1n);
  return <Stack gap={2}>
    <Heading title="Doanh số từng sale"/>
    <Panel title="Tổng hợp doanh số từng sale" action={<TextField select size="small" label="Kỳ doanh số" value={period} onChange={event => {
      const next = new URLSearchParams(params); next.set('period', event.target.value); next.delete('detailPage'); setParams(next);
    }}>
      {[['month', 'Tháng này'], ['quarter', 'Quý này'], ['year', 'Năm nay'], ['previous-year', 'Năm trước'], ['all', 'Tất cả']].map(([key, label]) => <MenuItem key={key} value={key}>{label}</MenuItem>)}
    </TextField>}>
      <QueryState pending={query.isPending} error={query.error} retry={query.refetch}/>
      {query.data && <DataTable label="Doanh số từng sale" rows={[...query.data.rows, query.data.totals].map((row, index) => ({ ...row, id: row.ownerId, total: index === query.data!.rows.length }))} columns={[
        { label: 'Sale', render: row => row.total ? <strong>Tổng cộng</strong> : <Button data-record-detail size="small" sx={{ px: 0, minWidth: 0, textAlign: 'left', justifyContent: 'flex-start' }}
          onClick={() => openDetails(row.ownerId)} aria-expanded={selected?.ownerId === row.ownerId}
          aria-controls={selected?.ownerId === row.ownerId ? 'revenue-details' : undefined}>{names.person(row.ownerId)}</Button> },
        { label: 'Doanh số', right: true, render: row => <strong><Money value={row.wonValue}/></strong> },
        { label: 'So sánh', render: row => row.total ? null : <Box title={money(row.wonValue)} sx={{ minWidth: 60, width: '100%', bgcolor: 'action.hover', height: 8, mt: 1, borderRadius: 1 }}>
          <Box sx={{ width: `${Number(moneyCents(row.wonValue) * 10_000n / max) / 100}%`, bgcolor: 'success.main', height: '100%', borderRadius: 1 }}/>
        </Box> },
        { label: 'Số HĐ trúng', right: true, render: row => row.won },
        { label: 'Mất', right: true, render: row => countAndValue(row.lost, row.lostValue) },
        { label: 'Tỷ lệ thắng', right: true, render: row => row.won + row.lost ? `${Math.round(row.won * 100 / (row.won + row.lost))}%` : '—' },
        { label: 'Chờ xác nhận', right: true, render: row => countAndValue(row.waiting, row.waitingValue) },
        { label: 'Đang theo', right: true, render: row => countAndValue(row.open, row.openValue) },
      ]}/>}
      <Typography variant="caption" color="text.secondary">Doanh số là giá trị hợp đồng của dự án trúng trong kỳ. Đang theo là số hiện tại, gồm cơ hội chờ xác nhận.</Typography>
    </Panel>
    {selected && <RevenueDetails params={params} setParams={setParams} ownerId={selected.ownerId} name={names.person(selected.ownerId)} period={period}/>}
  </Stack>;
}

function RevenueDetails({ params, setParams, ownerId, name, period }: {
  params: URLSearchParams; setParams: (next: URLSearchParams) => void; ownerId: string; name: string; period: string;
}) {
  const panel = useRef<HTMLDivElement>(null);
  useEffect(() => {
    panel.current?.focus({ preventScroll: true });
    panel.current?.scrollIntoView({
      block: 'start', behavior: window.matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth',
    });
  }, [ownerId]);
  const rawResult = params.get('detailResult') || 'won';
  const result = Object.hasOwn(resultLabels, rawResult) ? rawResult : 'won';
  const rawPage = Number(params.get('detailPage') || '1');
  const page = Number.isSafeInteger(rawPage) && rawPage > 0 && rawPage <= 10_000 ? rawPage : 1;
  const filters = { ...scope(params), ownerId, period, result, page };
  const query = useSalesQuery<Page<RevenueOpportunity>>(['sales-revenue-details', filters], '/sales-revenue/details' + queryString(filters));
  const update = (key: 'detailResult' | 'detailPage', value: string) => {
    const next = new URLSearchParams(params);
    next.set(key, value);
    if (key === 'detailResult') next.delete('detailPage');
    setParams(next);
  };
  return <Box id="revenue-details" ref={panel} tabIndex={-1} sx={{ scrollMarginTop: { xs: 112, md: 76 } }}><Panel title={`Cơ hội của ${name}`} action={
    <TextField select size="small" label="Nhóm cơ hội" value={result} onChange={event => update('detailResult', event.target.value)}>
      {Object.entries(resultLabels).map(([value, label]) => <MenuItem key={value} value={value}>{label}</MenuItem>)}
    </TextField>
  }>
    <QueryState pending={query.isPending} error={query.error} retry={query.refetch}/>
    {query.data && <>
      <DataTable label="Chi tiết doanh số" rows={query.data.items} columns={[
        { label: 'Dự án', render: row => <DetailLink to={'/sales/opportunities/' + row.id + queryString(scope(params))}>{row.name}</DetailLink> },
        { label: 'Giai đoạn', render: row => <Stage value={row.stage}/> },
        { label: 'Ngày kết quả', render: row => businessDate(row.resultDate) },
        { label: 'Giá trị', right: true, render: row => <Money value={row.value}/> },
      ]}/>
      <Pager page={page} size={query.data.pageSize} total={query.data.total} onPage={value => update('detailPage', String(value))}/>
    </>}
  </Panel></Box>;
}
