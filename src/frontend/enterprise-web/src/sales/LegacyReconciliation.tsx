import { useState } from 'react';
import { Link } from 'react-router-dom';
import { Alert, Box, Button, Dialog, DialogActions, DialogContent, DialogTitle, Stack, Typography } from '@mui/material';
import { useSession } from '../session';
import { queryString, useSalesQuery } from './api';
import type { Page } from './contracts';
import { money } from './money';
import { DataTable, Heading, Pager, Panel, QueryState, Stage } from './shared';

interface Entry {
  id: string;
  category: 'customer' | 'opportunity';
  name: string;
  company: string;
  owner: string;
  customer: string;
  stage: string;
  amount: string;
  reasons: string[];
  details: Record<string, string>;
  imported: boolean;
}

const reasonLabels: Record<string, string> = {
  organization_unresolved: 'Chưa xác định đơn vị kinh doanh',
  owner_unassigned_or_ambiguous: 'Chưa xác định người phụ trách',
  owner_scope_unapproved: 'Phạm vi người phụ trách cần xác nhận',
  historical_creation_unknown: 'Thiếu ngày tạo',
  source_updatedAt_unknown: 'Thiếu ngày cập nhật',
  unknown_field_preserved_pending_review: 'Có trường dữ liệu cũ cần đối soát',
  name_bounds: 'Tên cần đối soát',
  tax_bounds: 'Mã số thuế cần đối soát',
  duplicate_customer_constraint: 'Có khả năng trùng khách hàng',
  customer_missing_or_quarantined: 'Khách hàng liên quan cần đối soát',
  customer_scope_unapproved: 'Phạm vi khách hàng cần xác nhận',
  unknown_stage: 'Giai đoạn cần đối soát',
  quote_external_link_unsafe: 'Liên kết báo giá cần xác nhận',
  care_responsible_unresolved: 'Chưa xác định người chăm sóc',
};

export default function LegacyReconciliation() {
  const director = useSession().data?.user.role === 'director';
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState<Entry | null>(null);
  const size = 20;
  const query = useSalesQuery<Page<Entry>>(['legacy-reconciliation', page], '/legacy-reconciliation' + queryString({ page, size }), director);
  if (!director) return <Alert severity="warning">Chỉ Giám đốc có quyền xem dữ liệu đối soát.</Alert>;

  return <Stack spacing={2}>
    <Heading title="Đối soát dữ liệu cũ" description="Tra cứu thông tin nguồn và mở hồ sơ đã chuyển vào danh sách kinh doanh."/>
    <Panel>
      <QueryState pending={query.isPending} error={query.error} retry={query.refetch}/>
      {query.data && <>
        <DataTable label="Hồ sơ cần đối soát" rows={query.data.items} empty="Chưa có hồ sơ cần đối soát." columns={[
          { label: 'Hồ sơ', render: row => <><Button onClick={() => setSelected(row)} sx={{ p: 0, textAlign: 'left', justifyContent: 'start' }}>{row.name || 'Hồ sơ thiếu tên'}</Button><Typography variant="caption" display="block">{row.category === 'customer' ? 'Khách hàng' : 'Cơ hội'}</Typography></> },
          { label: 'Công ty', render: row => row.company || '—' },
          { label: 'Sale trên hệ thống cũ', render: row => row.owner || '—' },
          { label: 'Khách hàng liên quan', render: row => row.customer || '—' },
          { label: 'Giai đoạn', render: row => row.stage ? <Stage value={row.stage}/> : '—' },
          { label: 'Giá trị', right: true, render: row => money(row.amount) },
          { label: 'Đối soát quan hệ', render: row => row.reasons.map(reason => reasonLabels[reason] ?? 'Thông tin nguồn cần đối soát').join(' · ') },
          { label: 'Trạng thái', render: row => row.imported
            ? <Button component={Link} to={'/sales/' + (row.category === 'customer' ? 'customers/' : 'opportunities/') + row.id}>Đã chuyển</Button>
            : 'Chờ chuyển' },
        ]}/>
        {query.data.total > size && <Pager page={page} size={size} total={query.data.total} onPage={setPage}/>}
      </>}
    </Panel>
    <Dialog open={!!selected} onClose={() => setSelected(null)} fullWidth maxWidth="sm">
      <DialogTitle>{selected?.name || 'Hồ sơ thiếu tên'}</DialogTitle>
      <DialogContent>
        <Box component="dl" sx={{ display: 'grid', gap: 1.5, m: 0 }}>
          {Object.entries(selected?.details ?? {}).map(([label, value]) => <Box key={label}>
            <Typography component="dt" variant="caption" color="text.secondary">{label}</Typography>
            <Typography component="dd" sx={{ m: 0, whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{value}</Typography>
          </Box>)}
          {selected && Object.keys(selected.details).length === 0 && <Typography color="text.secondary">Hồ sơ thiếu thông tin chi tiết.</Typography>}
        </Box>
      </DialogContent>
      <DialogActions><Button onClick={() => setSelected(null)}>Đóng</Button></DialogActions>
    </Dialog>
  </Stack>;
}
