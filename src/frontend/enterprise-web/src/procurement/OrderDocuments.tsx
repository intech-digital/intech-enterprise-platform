import { useState } from 'react';
import { Alert, Button, LinearProgress, Link, Paper, Stack, Tab, Tabs, TextField, Typography } from '@mui/material';
import { permits, query, useProcurement, type Page } from './api';
import { choice, date, DetailDrawer, ExportButton, number, PageHeader, Pagination, Pending, Pick, Register, Section } from './shared';
import { useProcurementContext } from './Workspace';
import { ProposalReference } from './Proposals';
import { ImagePreview, isPreviewImage } from '../ImagePreview';

const kinds = { proposal: 'Đề xuất', quotation: 'Báo giá', receipt: 'Biên bản giao nhận' };
interface Evidence {
  id: string; projectId: string; targetId: string; proposalId: string; proposalRevision: string; projectName: string;
  businessNumber: string | null; kind: keyof typeof kinds; name: string; contentType: string; bytes: number; createdAt: string;
}
const contentPath = (file: Evidence) => `/projects/${file.projectId}/documents/${file.kind}/${file.targetId}/${file.id}/content`;

export default function OrderDocuments() {
  const { project, company, unit, projectType, projects } = useProcurementContext();
  const canRead = (project ? [project] : projects).some(row => permits(row, 'attachment.read'));
  const [kind, setKind] = useState('');
  const [search, setSearch] = useState('');
  const [term, setTerm] = useState('');
  const [offset, paginate] = useState(0);
  const [fileId, setFile] = useState('');
  const documents = useProcurement<Page<Evidence>>(canRead ? '/documents/order-register' + query({
    projectId: project?.id, companyId: company, unitId: unit, projectType, kind, search: term, offset,
  }) : null);

  const file = documents.data?.items.find(row => row.id === fileId);
  const path = file && contentPath(file);
  return <Stack gap={2}>
    <PageHeader title="Chứng từ"/>
    {canRead ? <>
      <CoverageSection/>
      <Section title="Tệp chứng từ" anchor="project-order-documents">
      <Stack component="form" direction={{ xs: 'column', sm: 'row' }} gap={2} flexWrap="wrap" onSubmit={event => {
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
          headings={['Tên tệp', 'Loại', 'Đề xuất', 'Dự án', 'Ngày ghi nhận', 'Dung lượng', 'Thao tác']}
          render={row => [
            <Stack gap={.75}><Link href={'/api/procurement' + contentPath(row)}>{row.name}</Link>
              {isPreviewImage(row.contentType) && <ImagePreview compact alt={row.name}
                src={'/api/procurement' + contentPath(row) + '?inline=true'}/>}
            </Stack>,
            kinds[row.kind],
            <ProposalReference key="proposal" id={row.proposalId} revision={row.proposalRevision} label={row.businessNumber ?? 'Xem đề xuất'}
              rowAction={false}
              tab={row.kind === 'receipt' ? 'tracking' : row.kind === 'quotation' ? 'quote' : undefined}/>,
            row.projectName, date(row.createdAt.slice(0, 10)), row.bytes.toLocaleString('vi-VN') + ' byte',
            <Button data-record-detail size="small" onClick={() => setFile(row.id)}>Thông tin tệp</Button>,
          ]}/>
        <Pagination count={documents.data.count} offset={offset} change={paginate}/>
      </>}
      </Section>
      <DetailDrawer title={file?.name ?? 'Thông tin tệp'} subtitle={file?.projectName} open={Boolean(file)} close={() => setFile('')}
        footer={file && path && <ExportButton path={path} name={file.name}>Tải về</ExportButton>}>
        {file && <>
          {isPreviewImage(file.contentType) && <ImagePreview alt={file.name} src={'/api/procurement' + contentPath(file) + '?inline=true'}/>}
          <Typography>{kinds[file.kind]} · {file.businessNumber ?? 'Chưa có số đề xuất'}</Typography>
          <Typography>Ngày ghi nhận {new Date(file.createdAt).toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh' })}</Typography>
          <Typography>Dung lượng {number(file.bytes)} byte</Typography>
          <ProposalReference id={file.proposalId} revision={file.proposalRevision} label="Xem hồ sơ nguồn"
            tab={file.kind === 'receipt' ? 'tracking' : file.kind === 'quotation' ? 'quote' : undefined}/>
        </>}
      </DetailDrawer>
    </> : <Alert severity="info">Chưa có công trình được cấp quyền xem chứng từ.</Alert>}
  </Stack>;
}

interface Coverage { needed: number; completed: number }
interface ProjectCoverage extends Coverage {
  id: string; code: string; name: string; quotation: Coverage; invoice: Coverage; handover: Coverage; affected: number;
  orders: { id: string; revisionId: string; number: string | null; missingLines: number;
    lines: { id: string; description: string; quotation: boolean; invoice: boolean | null; handover: boolean | null }[] }[];
}
const evidenceState = (value: boolean | null) => value == null ? 'Chưa cần' : value ? 'Đã có' : 'Còn thiếu';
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
  const current = items.find(row => row.id === open);
  const totals = all.reduce((sum, row) => ({ needed: sum.needed + row.needed, completed: sum.completed + row.completed }), { needed: 0, completed: 0 });
  return <Section title="Theo dự án">
    <Pending loading={result.isPending} error={result.error} retry={() => void result.refetch()}/>
    {result.data && <>
      <Stack direction={{ xs: 'column', sm: 'row' }} gap={2} flexWrap="wrap">
        {([
          ['Chứng từ đã có', totals.completed], ['Chứng từ còn thiếu', totals.needed - totals.completed],
          ['Dự án còn thiếu chứng từ', all.filter(row => row.completed < row.needed).length],
          ['Dự án hoàn thành', all.filter(row => row.needed > 0 && row.completed === row.needed).length],
        ] as const).map(([label, value]) => <Paper key={label} variant="outlined" sx={{ p: 1.5, flex: 1 }}>
          <Typography variant="body2" color="text.secondary">{label}</Typography>
          <Typography variant="h6" fontWeight={800}>{number(value)}</Typography>
        </Paper>)}
      </Stack>
      <Stack direction="row" flexWrap="wrap" gap={2}>
        {([['quotation', 'Báo giá có dấu'], ['invoice', 'Hóa đơn'], ['handover', 'Biên bản bàn giao']] as const).map(([key, label]) =>
          <Typography key={key} variant="body2">{label} · Còn thiếu {number(all.reduce((sum, row) => sum + row[key].needed - row[key].completed, 0))}</Typography>)}
      </Stack>
      {totals.needed > 0 && <LinearProgress aria-label="Tỷ lệ hoàn thành chứng từ" variant="determinate" value={100 * totals.completed / totals.needed}/>}
      <Tabs value={view} onChange={(_, value: string) => { setView(value); setOpen(''); }} aria-label="Tình trạng chứng từ" variant="scrollable">
        <Tab value="miss" label="Chưa hoàn thành"/><Tab value="done" label="Hoàn thành"/><Tab value="all" label="Tất cả"/>
      </Tabs>
      <TextField label="Tìm mã / tên dự án" type="search" size="small" value={filter} onChange={event => setFilter(event.target.value)}/>
      <Register title="Chứng từ theo dự án" rows={items} rowKey={row => row.id}
        headings={['Dự án', 'Báo giá có dấu', 'Hóa đơn', 'Biên bản bàn giao', 'Tổng', 'Trạng thái', '']}
        render={row => [`${row.code} · ${row.name}`, coverage(row.quotation), coverage(row.invoice), coverage(row.handover), coverage(row),
          !row.needed ? 'Chưa phát sinh' : row.needed === row.completed ? 'Hoàn thành' : 'Chưa hoàn thành',
          row.needed > 0 ? <Button data-record-detail size="small" aria-expanded={open === row.id} onClick={() => setOpen(open === row.id ? '' : row.id)}>
            {open === row.id ? 'Thu gọn' : 'Chi tiết'}</Button> : null]}/>
      {current && <Stack gap={1.5}>
        <Typography variant="subtitle1" fontWeight={700}>{current.name}</Typography>
        {current.orders.map(order => <details key={order.id}>
          <summary>{order.number ?? 'Đề xuất'} · {order.missingLines} dòng còn thiếu chứng từ</summary>
          <Register title="Chứng từ theo dòng vật tư" rows={order.lines ?? []} rowKey={row => row.id}
            headings={['Vật tư', 'Báo giá có dấu', 'Hóa đơn', 'Biên bản bàn giao']}
            render={row => [row.description, evidenceState(row.quotation), evidenceState(row.invoice), evidenceState(row.handover)]}/>
          <ProposalReference id={order.id} revision={order.revisionId} tab="tracking" label="Mở đề xuất"/>
        </details>)}
      </Stack>}
    </>}
  </Section>;
}
