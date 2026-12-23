import SnapshotExport from './SnapshotExport';
import { useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Alert, Box, Button, Checkbox, FormControlLabel, Stack, Typography } from '@mui/material';
import { salesApi } from '../api';
import { DataTable, Heading, Panel, QueryState } from '../shared';
import type { CustomerInput } from '../contracts';

interface TransferInput { synthetic: boolean; schemaVersion: number; customers: CustomerInput[] }
interface Preview { valid: boolean; count: number; rows: { name: string; taxCode: string; companyId: string; ownerId: string }[]; warning: string }
export default function Transfer() {
  const [page, setPage] = useState(1); const [input, setInput] = useState<TransferInput | null>(null); const [readError, setReadError] = useState<Error | null>(null); const [consent, setConsent] = useState(false); const cache = useQueryClient();
  const preview = useMutation({ mutationFn: () => salesApi<Preview>('/transfer/preview', 'POST', input) });
  const apply = useMutation({ mutationFn: () => salesApi<{ imported: number }>('/transfer/import', 'POST', input), onSuccess: async () => { preview.reset(); setConsent(false); setInput(null); await cache.invalidateQueries({ queryKey: ['sales'] }); } });
  const download = useMutation({ mutationFn: async () => { const data = await salesApi<TransferInput & { total: number }>('/transfer/customers?page=' + page + '&size=50'); const blob = new Blob([JSON.stringify({ synthetic: data.synthetic, schemaVersion: data.schemaVersion, customers: data.customers }, null, 2)], { type: 'application/json' }); const url = URL.createObjectURL(blob); const anchor = document.createElement('a'); anchor.href = url; anchor.download = `intech-customers-page-${page}.json`; anchor.click(); URL.revokeObjectURL(url); return { count: data.customers.length, total: data.total }; } });
  return <Stack gap={2}>
    <Heading title="Xuất & nhập dữ liệu" description="Tải dữ liệu kinh doanh trong phạm vi bạn được cấp hoặc kiểm tra tệp khách hàng mẫu."/>
    <SnapshotExport/>
    <Panel title="Xuất khách hàng">
      <Stack direction="row" gap={1} alignItems="center" flexWrap="wrap">
        <Button disabled={page <= 1 || download.isPending} onClick={() => setPage(p => p - 1)}>Trang trước</Button>
        <Typography>Trang {page} · tối đa 50 khách hàng</Typography>
        <Button disabled={download.isPending} onClick={() => setPage(p => p + 1)}>Trang sau</Button>
        <Button variant="contained" disabled={download.isPending} onClick={() => download.mutate()}>Xuất trang JSON</Button>
      </Stack>
      <QueryState error={download.error}/>
      {download.data && <Typography role="status" mt={1}>Đã xuất {download.data.count}/{download.data.total} khách hàng trong phạm vi.</Typography>}
    </Panel>
    <Panel title="Nhập khách hàng giả lập">
      <Alert severity="info" sx={{ mb: 2 }}>Chỉ dùng dữ liệu mẫu trong môi trường thử nghiệm. Hệ thống sẽ báo nếu trùng tên hoặc mã số thuế.</Alert>
      <Typography variant="body2" mb={1}>Chọn tệp JSON chứa từ 1 đến 50 khách hàng thuộc công ty bạn được cấp quyền. Dung lượng tối đa 1 MB.</Typography>
      <Box component="label">Tệp khách hàng mẫu<input type="file" accept="application/json,.json"
        aria-label="Tệp khách hàng mẫu" style={{ display: 'block', marginTop: 8, maxWidth: '100%' }}
        onChange={async e => {
          setReadError(null); setInput(null); preview.reset(); apply.reset(); setConsent(false);
          const file = e.target.files?.[0];
          if (!file) return;
          if (file.size > 1024 * 1024) { setReadError(new Error('Tệp vượt quá 1 MB.')); return; }
          try { setInput(JSON.parse(await file.text()) as TransferInput); }
          catch { setReadError(new Error('Không đọc được tệp JSON. Hãy kiểm tra tệp và chọn lại.')); }
        }}/></Box>
      <Stack gap={2} mt={2}>
        <Button variant="outlined" disabled={!input || preview.isPending || apply.isPending} onClick={() => preview.mutate()}>Kiểm tra trước khi nhập</Button>
        <QueryState error={readError || preview.error || apply.error}/>
        {preview.data && <>
          <Typography>{preview.data.count} khách hàng đã qua kiểm tra sơ bộ.</Typography>
          <DataTable rows={preview.data.rows.map((r, i) => ({ ...r, key: String(i) }))}
            columns={[{ label: 'Khách hàng', render: r => r.name }, { label: 'Mã số thuế', render: r => r.taxCode }]}/>
          <FormControlLabel control={<Checkbox checked={consent} onChange={e => setConsent(e.target.checked)}/>}
            label="Tôi xác nhận đây là dữ liệu giả lập và đồng ý thêm các khách hàng đã kiểm tra"/>
          <Button variant="contained" disabled={!consent || apply.isPending} onClick={() => apply.mutate()}>Nhập khách hàng đã kiểm tra</Button>
        </>}
        {apply.data && <Alert severity="success">Đã nhập {apply.data.imported} khách hàng.</Alert>}
      </Stack>
    </Panel>
  </Stack>;
}
