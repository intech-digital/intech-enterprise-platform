import { useState } from 'react';
import { useLocation, useSearchParams } from 'react-router-dom';
import { Alert, Button, LinearProgress, Link, Stack, Tab, Tabs, TextField, Typography } from '@mui/material';
import { documentBytes, permits, query, useProcurement, type Page } from './api';
import { choice, date, DetailButton, DetailDrawer, ExportButton, number, PageHeader, Pagination, Pending, Pick, procLink, RecordFacts, Register, Section, Status } from './shared';
import { useProcurementContext } from './Workspace';
import { ProposalReference } from './Proposals';
import { StatTile, TileGrid, useKept } from '../ui';
import { bytes } from '../ui/format';
import { PdfPreview } from '../FilePreview';
import { ImagePreview, isPreviewImage } from '../ImagePreview';

const kinds = { proposal: 'Đề xuất', quotation: 'Báo giá', receipt: 'Biên bản giao nhận' };
interface Evidence {
  id: string; projectId: string; targetId: string; proposalId: string; proposalRevision: string; projectName: string;
  businessNumber: string | null; kind: keyof typeof kinds; name: string; contentType: string; bytes: number; createdAt: string;
}
const contentPath = (file: Evidence) => `/projects/${file.projectId}/documents/${file.kind}/${file.targetId}/${file.id}/content`;

export default function OrderDocuments() {
  const { project, projects } = useProcurementContext();
  const [params, setParams] = useSearchParams();
  const { hash } = useLocation();
  const selected = params.get('documentsTab');
  const tab = selected === 'missing' || selected === 'library' || selected === 'projects' ? selected
    : hash === '#project-order-documents' ? 'library' : 'projects';
  const canRead = (project ? [project] : projects).some(row => permits(row, 'attachment.read'));
  return <Stack gap={2}>
    <PageHeader title="Chứng từ"/>
    {canRead ? <>
      <Tabs value={tab} onChange={(_, value: typeof tab) => {
        const next = new URLSearchParams(params);
        next.set('documentsTab', value);
        setParams(next, { replace: true, preventScrollReset: true });
      }} aria-label="Kiểm soát chứng từ" variant="scrollable" scrollButtons="auto">
        <Tab value="projects" label="Theo dự án"/><Tab value="missing" label="Chứng từ còn thiếu"/><Tab value="library" label="Kho chứng từ"/>
      </Tabs>
      {tab === 'library' ? <DocumentLibrary/> : <CoverageSection missing={tab === 'missing'}/>}
    </> : <Alert severity="info">Chưa có công trình được cấp quyền xem chứng từ.</Alert>}
  </Stack>;
}

function DocumentLibrary() {
  const { project, company, unit, projectType, projects } = useProcurementContext();
  const [filterProject, setProject] = useKept('documents.filterProject', '');
  const [kind, setKind] = useKept('documents.0.kind', '');
  const [search, setSearch] = useKept('documents.1.search', '');
  const [term, setTerm] = useKept('documents.term', '');
  const [offset, paginate] = useState(0);
  const [fileId, setFile] = useState('');
  const documents = useProcurement<Page<Evidence>>('/documents/order-register' + query({
    projectId: project?.id || filterProject, companyId: company, unitId: unit, projectType, kind, search: term, offset,
  }));

  const file = documents.data?.items.find(row => row.id === fileId);
  const path = file && contentPath(file);
  return <Stack gap={2}>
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
        {!project && <Pick label="Dự án lưu chứng từ" value={filterProject} set={value => { setProject(value); paginate(0); }}
          choices={projects.filter(row => permits(row, 'attachment.read'))} all="Tất cả dự án"/>}
      </Stack>
      <Pending loading={documents.isPending} error={documents.error} retry={() => void documents.refetch()}/>
      {documents.data && <>
        <Register title="Chứng từ mua hàng" sticky compact rows={documents.data.items} rowKey={row => row.id}
          headings={['Tên tệp', 'Loại', 'Đề xuất', 'Dự án', 'Ngày ghi nhận', 'Dung lượng', 'Thao tác']}
          render={row => [
            <Link href={'/api/procurement' + contentPath(row)}>{row.name}</Link>,
            kinds[row.kind],
            <ProposalReference key="proposal" id={row.proposalId} revision={row.proposalRevision} label={row.businessNumber ?? 'Xem đề xuất'}
              rowAction={false}
              tab={row.kind === 'receipt' ? 'tracking' : row.kind === 'quotation' ? 'quote' : undefined}/>,
            row.projectName, date(row.createdAt.slice(0, 10)), bytes(row.bytes),
            <DetailButton onClick={() => setFile(row.id)}>Xem tệp</DetailButton>,
          ]}/>
        <Pagination count={documents.data.count} offset={offset} change={paginate}/>
      </>}
      </Section>
      <DetailDrawer title={file?.name ?? 'Thông tin tệp'} subtitle={file?.projectName} open={Boolean(file)} close={() => setFile('')}
        footer={file && path && <ExportButton path={path} name={file.name}>Tải về</ExportButton>}>
        {file && <>
          {isPreviewImage(file.contentType) && <ImagePreview alt={file.name} src={'/api/procurement' + contentPath(file) + '?inline=true'}/>}
          {file.contentType === 'application/pdf' && path && <PdfPreview name={file.name} load={() => documentBytes(path)}/>}
          <RecordFacts fields={[['Loại chứng từ', kinds[file.kind]], ['Đề xuất', file.businessNumber ?? 'Chưa có số đề xuất'],
            ['Ngày ghi nhận', new Date(file.createdAt).toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh' })], ['Dung lượng', bytes(file.bytes)]]}/>
          <ProposalReference id={file.proposalId} revision={file.proposalRevision} label="Xem hồ sơ nguồn"
            tab={file.kind === 'receipt' ? 'tracking' : file.kind === 'quotation' ? 'quote' : undefined}/>
        </>}
      </DetailDrawer>
  </Stack>;
}

interface Coverage { needed: number; completed: number }
interface ProjectCoverage extends Coverage {
  id: string; code: string; name: string; quotation: Coverage; invoice: Coverage; handover: Coverage; affected: number;
  orders: { id: string; revisionId: string; number: string | null; missingLines: number;
    lines: { id: string; code: string | null; description: string; quotation: boolean; invoice: boolean | null; handover: boolean | null }[] }[];
}
const evidenceState = (value: boolean | null) => value == null ? 'Chưa cần' : value ? 'Đã có' : 'Còn thiếu';
const coverage = (row: Coverage) => row.needed ? `${row.completed}/${row.needed}` : 'Chưa cần';

const coverageKinds = [['quotation', 'Báo giá có dấu'], ['invoice', 'Hóa đơn'], ['handover', 'Biên bản bàn giao']] as const;
const missingCount = (row: Coverage) => row.needed - row.completed;
const ratio = (row: Coverage) => row.needed ? 100 * row.completed / row.needed : null;
const lastPageStart = (count: number) => Math.floor(Math.max(0, count - 1) / 25) * 25;

function Completion({ row }: { row: Coverage }) {
  const value = ratio(row);
  return value == null ? 'Chưa phát sinh' : <Stack gap={.4} sx={{ minWidth: 96 }}>
    <Typography variant="caption">{number(Math.floor(value * 10) / 10)}% · {coverage(row)}</Typography>
    <LinearProgress aria-label="Tỷ lệ hoàn thành chứng từ" variant="determinate" value={value}/>
  </Stack>;
}

function CoverageSection({ missing }: { missing: boolean }) {
  const { project, company, unit, projectType } = useProcurementContext();
  const [view, setView] = useKept('documents.view', '');
  const [filter, setFilter] = useKept('documents.filter', '');
  const [open, setOpen] = useState('');
  const [sort, setSort] = useKept('documents.sort', 'code');
  const [offset, page] = useState(0);
  const result = useProcurement<ProjectCoverage[]>('/reports/dashboard' + query({ documentControl: true, projectId: project?.id,
    companyId: company, unitId: unit, projectType }));
  const all = result.data ?? [];
  const term = filter.trim().toLocaleLowerCase('vi');
  const items = all.filter(row => (!view || (view === 'miss' ? missingCount(row) > 0 : row.needed > 0 && missingCount(row) === 0))
    && (row.code + ' ' + row.name).toLocaleLowerCase('vi').includes(term)).sort((a, b) =>
      (sort === 'missing' ? missingCount(b) - missingCount(a) : sort === 'ratio' ? (ratio(b) ?? -1) - (ratio(a) ?? -1) : 0)
      || a.code.localeCompare(b.code, 'vi'));
  const current = items.find(row => row.id === open);
  const start = Math.min(offset, lastPageStart(items.length));
  const totals = all.reduce((sum, row) => ({ needed: sum.needed + row.needed, completed: sum.completed + row.completed }), { needed: 0, completed: 0 });
  return <Section title={missing ? 'Chứng từ còn thiếu' : 'Theo dự án'}>
    <Pending loading={result.isPending} error={result.error} retry={() => void result.refetch()}/>
    {result.data && <>
      <TileGrid label="Tình hình chứng từ">
        {([
          ['Chứng từ đã có', totals.completed], ['Chứng từ còn thiếu', totals.needed - totals.completed],
          ['Dự án còn thiếu chứng từ', all.filter(row => row.completed < row.needed).length],
          ['Dự án hoàn thành', all.filter(row => row.needed > 0 && row.completed === row.needed).length],
        ] as const).map(([label, value]) => <StatTile minor key={label} label={label} value={value}/>)}
      </TileGrid>
      <Stack direction="row" flexWrap="wrap" gap={2}>
        {coverageKinds.map(([key, label]) =>
          <Typography key={key} variant="body2">{label} · Còn thiếu {number(all.reduce((sum, row) => sum + row[key].needed - row[key].completed, 0))}</Typography>)}
      </Stack>
      <Completion row={totals}/>
      {missing ? <MissingDocuments projects={all}/> : <>
        <Stack direction={{ xs: 'column', sm: 'row' }} flexWrap="wrap" gap={1}>
          <TextField label="Tìm mã / tên dự án" type="search" value={filter} onChange={event => { setFilter(event.target.value); page(0); }}/>
          <Pick label="Tình trạng chứng từ" value={view} set={value => { setView(value); page(0); }}
            choices={[choice('miss', 'Chưa hoàn thành'), choice('done', 'Hoàn thành')]} all="Tất cả tình trạng"/>
          <Pick label="Sắp xếp dự án" value={sort} set={value => { setSort(value || 'code'); page(0); }}
            choices={[choice('code', 'Mã dự án'), choice('missing', 'Thiếu nhiều nhất'), choice('ratio', 'Tỷ lệ cao nhất')]}/>
        </Stack>
        <Register title="Chứng từ theo dự án" sticky compact rows={items.slice(start, start + 25)} rowKey={row => row.id}
          headings={['Mã dự án', 'Tên dự án', 'Báo giá có dấu', 'Hóa đơn', 'Biên bản bàn giao', 'Còn thiếu', 'Tỷ lệ', 'Trạng thái', '']}
          render={row => [row.code, row.name, coverage(row.quotation), coverage(row.invoice), coverage(row.handover), missingCount(row),
            <Completion row={row}/>, <Status value={!row.needed ? 'Chưa phát sinh' : missingCount(row) ? 'Chưa hoàn thành' : 'done'}/>,
            row.needed > 0 ? <DetailButton onClick={() => setOpen(row.id)}>Chi tiết</DetailButton> : null]}/>
        <Pagination count={items.length} offset={start} change={page}/>
        <DetailDrawer open={Boolean(current)} title={current?.name ?? 'Chứng từ dự án'} subtitle={current?.code} wide close={() => setOpen('')}>
          {current?.orders.map(order => <details key={order.id}>
            <summary>{order.number ?? 'Đề xuất'} · {order.missingLines} dòng còn thiếu chứng từ</summary>
            <Register title="Chứng từ theo dòng vật tư" compact rows={order.lines} rowKey={row => row.id}
              headings={['Mã vật tư', 'Vật tư', 'Báo giá có dấu', 'Hóa đơn', 'Biên bản bàn giao']}
              render={row => [row.code, row.description, evidenceState(row.quotation), evidenceState(row.invoice), evidenceState(row.handover)]}/>
            <ProposalReference id={order.id} revision={order.revisionId} tab="tracking" label="Mở đề xuất"/>
          </details>)}
        </DetailDrawer>
      </>}
    </>}
  </Section>;
}

function MissingDocuments({ projects }: { projects: ProjectCoverage[] }) {
  const [project, setProject] = useState('');
  const [kind, setKind] = useKept('documents.2.kind', '');
  const [search, setSearch] = useKept('documents.3.search', '');
  const [offset, setOffset] = useState(0);
  const term = search.trim().toLocaleLowerCase('vi');
  const rows = projects.filter(item => !project || project === item.id).flatMap(item => item.orders.flatMap(order =>
    order.lines.filter(line => [order.number, line.code, line.description].join(' ').toLocaleLowerCase('vi').includes(term))
      .flatMap(line => coverageKinds.filter(([key]) => line[key] === false && (!kind || kind === key))
        .map(([key, label]) => ({ item, order, line, key, label })))));
  const start = Math.min(offset, lastPageStart(rows.length));
  return <>
    <Stack direction={{ xs: 'column', sm: 'row' }} flexWrap="wrap" gap={1}>
      <TextField label="Tìm mã đề xuất hoặc vật tư" type="search" value={search} onChange={e => { setSearch(e.target.value); setOffset(0); }}/>
      <Pick label="Dự án còn thiếu" value={project} set={value => { setProject(value); setOffset(0); }}
        choices={projects.filter(row => missingCount(row) > 0)} all="Tất cả dự án"/>
      <Pick label="Loại chứng từ còn thiếu" value={kind} set={value => { setKind(value); setOffset(0); }}
        choices={coverageKinds.map(([key, label]) => choice(key, label))} all="Tất cả loại chứng từ"/>
    </Stack>
    <Register title="Chứng từ cần bổ sung" sticky compact rows={rows.slice(start, start + 25)} rowKey={row => row.line.id + ':' + row.key}
      headings={['Dự án', 'Đề xuất', 'Mã vật tư', 'Vật tư', 'Chứng từ cần bổ sung', '']}
      render={row => [row.item.code, row.order.number, row.line.code, row.line.description, row.label,
        procLink('/procurement/proposals/' + row.order.id + query({ project: row.item.id, revision: row.order.revisionId, tab: 'tracking' }),
          'Mở đề xuất', true)]}/>
    <Pagination count={rows.length} offset={start} change={setOffset}/>
  </>;
}
