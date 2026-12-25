import { useState } from 'react';
import { Alert, Button, Link, Stack, Tab, Tabs, TextField, Typography } from '@mui/material';
import { permits, query, useProcurement, type Page } from './api';
import { choice, date, PageHeader, Pagination, Pending, Pick, procLink, Register, Section } from './shared';
import { useProcurementContext } from './Workspace';

const kinds = { proposal: 'Đề xuất', quotation: 'Báo giá', receipt: 'Biên bản giao nhận' };
interface Evidence {
  id: string; projectId: string; targetId: string; proposalId: string; proposalRevision: string; projectName: string;
  businessNumber: string | null; kind: keyof typeof kinds; name: string; bytes: number; createdAt: string;
}

export default function OrderDocuments() {
  const { project, company, unit, projectType, projects } = useProcurementContext();
  const canRead = (project ? [project] : projects).some(row => permits(row, 'attachment.read'));
  const [kind, setKind] = useState('');
  const [search, setSearch] = useState('');
  const [term, setTerm] = useState('');
  const [offset, paginate] = useState(0);
  const documents = useProcurement<Page<Evidence>>(canRead ? '/documents/order-register' + query({
    projectId: project?.id, companyId: company, unitId: unit, projectType, kind, search: term, offset,
  }) : null);

  return <Stack gap={2}>
    <PageHeader title="Chứng từ"/>
    {canRead ? <>
      <CoverageSection/>
      <Section title="Tệp chứng từ">
      <Stack component="form" direction={{ xs: 'column', sm: 'row' }} gap={1.25} onSubmit={event => {
        event.preventDefault();
        setTerm(search.trim());
        paginate(0);
      }}>
        <TextField label="Tên tệp, số đề xuất hoặc công trình" type="search" size="small" value={search}
          onChange={event => { setSearch(event.target.value); if (!event.target.value) { setTerm(''); paginate(0); } }}
          slotProps={{ htmlInput: { maxLength: 120 } }}/>
        <Button type="submit" variant="outlined">Tìm kiếm</Button>
        <Pick label="Loại chứng từ" value={kind} set={value => { setKind(value); paginate(0); }}
          choices={Object.entries(kinds).map(([key, label]) => choice(key, label))} all="Tất cả chứng từ"/>
      </Stack>
      <Pending loading={documents.isPending} error={documents.error} retry={() => void documents.refetch()}/>
      {documents.data && <>
        <Register title="Chứng từ mua hàng" rows={documents.data.items} rowKey={row => row.id}
          headings={['Tên tệp', 'Loại', 'Đề xuất', 'Công trình', 'Ngày ghi nhận', 'Dung lượng']}
          render={row => [
            <Link key="file" href={`/api/procurement/projects/${row.projectId}/documents/${row.kind}/${row.targetId}/${row.id}/content`}>{row.name}</Link>,
            kinds[row.kind],
            procLink('/procurement/proposals/' + row.proposalId + query({ project: row.projectId, revision: row.proposalRevision,
              tab: row.kind === 'receipt' ? 'tracking' : row.kind === 'quotation' ? 'quote' : undefined }), row.businessNumber ?? 'Xem đề xuất'),
            row.projectName, date(row.createdAt.slice(0, 10)), row.bytes.toLocaleString('vi-VN') + ' byte',
          ]}/>
        <Pagination count={documents.data.count} offset={offset} change={paginate}/>
      </>}
      </Section>
    </> : <Alert severity="info">Chưa có công trình được cấp quyền xem chứng từ.</Alert>}
  </Stack>;
}

interface Coverage { needed: number; completed: number }
interface ProjectCoverage extends Coverage {
  id: string; code: string; name: string; quotation: Coverage; invoice: Coverage; handover: Coverage; affected: number;
  orders: { id: string; revisionId: string; number: string | null; missingLines: number }[];
}
const coverage = (row: Coverage) => row.needed ? `${row.completed}/${row.needed}` : 'Chưa cần';

function CoverageSection() {
  const { project, company, unit, projectType } = useProcurementContext();
  const [view, setView] = useState('miss');
  const [filter, setFilter] = useState('');
  const [open, setOpen] = useState('');
  const result = useProcurement<ProjectCoverage[]>('/reports/dashboard' + query({ documentControl: true, projectId: project?.id,
    companyId: company, unitId: unit, projectType }));
  const all = result.data ?? [];
  const term = filter.trim().toLocaleLowerCase('vi');
  const items = all.filter(row => (view === 'all' || (view === 'miss' ? row.completed < row.needed : row.needed > 0 && row.completed === row.needed))
    && (row.code + ' ' + row.name).toLocaleLowerCase('vi').includes(term));
  const current = items.find(row => row.id === open || row.id === project?.id);
  const totals = all.reduce((sum, row) => ({ needed: sum.needed + row.needed, completed: sum.completed + row.completed }), { needed: 0, completed: 0 });
  return <Section title="Theo dự án">
    <Pending loading={result.isPending} error={result.error} retry={() => void result.refetch()}/>
    {result.data && <>
      <Typography variant="body2">Hoàn thành chứng từ {totals.needed ? Math.round(100 * totals.completed / totals.needed) : 100}% · {totals.completed}/{totals.needed} chứng từ cần có</Typography>
      <Tabs value={view} onChange={(_, value: string) => { setView(value); setOpen(''); }} aria-label="Tình trạng chứng từ" variant="scrollable">
        <Tab value="miss" label="Chưa hoàn thành"/><Tab value="done" label="Hoàn thành"/><Tab value="all" label="Tất cả"/>
      </Tabs>
      <TextField label="Tìm mã / tên dự án" type="search" size="small" value={filter} onChange={event => setFilter(event.target.value)}/>
      <Register title="Chứng từ theo dự án" rows={items} rowKey={row => row.id}
        headings={['Dự án', 'Báo giá có dấu', 'Hóa đơn', 'Biên bản bàn giao', 'Tổng', 'Trạng thái', '']}
        render={row => [`${row.code} · ${row.name}`, coverage(row.quotation), coverage(row.invoice), coverage(row.handover), coverage(row),
          !row.needed ? 'Chưa phát sinh' : row.needed === row.completed ? 'Hoàn thành' : 'Chưa hoàn thành',
          row.affected > 0 ? <Button key="open" onClick={() => setOpen(open === row.id ? '' : row.id)}>{open === row.id ? 'Thu gọn' : 'Chi tiết'}</Button> : null]}/>
      {current && <Register title="Dòng vật tư thiếu chứng từ theo đề xuất" rows={current.orders} rowKey={row => row.id}
        headings={['Đề xuất', 'Dòng thiếu chứng từ']} render={row => [procLink('/procurement/proposals/' + row.id + query({
          project: current.id, revision: row.revisionId, tab: 'tracking',
        }), row.number ?? 'Xem đề xuất'), row.missingLines]}/>}
    </>}
  </Section>;
}
