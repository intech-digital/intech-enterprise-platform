import { useState } from 'react';
import { useLocation, useSearchParams } from 'react-router-dom';
import { Alert, Button, LinearProgress, Link, Stack, Tab, Tabs, TextField, Typography } from '@mui/material';
import { documentBytes, permits, query, useProcurement, type Page } from './api';
import { choice, date, DetailButton, DetailDrawer, ExportButton, number, PageHeader, Pagination, Pending, Pick, procLink, RecordFacts, Register, Section } from './shared';
import { useProcurementContext } from './Workspace';
import { ProposalReference } from './Proposals';
import { StatTile, StatusIndicator, TileGrid, useKept } from '../ui';
import { bytes } from '../ui/format';
import { PdfPreview } from '../FilePreview';
import { ImagePreview, isPreviewImage } from '../ImagePreview';
import SupplierOrders, { Papers } from './SupplierOrders';
import { opensOrders, orderLink, orderName, shortName, type SupplierOrder } from './orderModel';

const kinds = { proposal: 'Đề xuất', quotation: 'Báo giá', receipt: 'Biên bản giao nhận', order: 'Chứng từ đơn hàng' };
interface Evidence {
  id: string; projectId: string; targetId: string; proposalId: string; proposalRevision: string; projectName: string;
  paper: string | null; paperNumber: string | null; supplierId: string | null; businessNumber: string | null; kind: keyof typeof kinds; name: string; contentType: string; bytes: number; createdAt: string;
}
const contentPath = (file: Evidence) => `/projects/${file.projectId}/documents/${file.kind}/${file.targetId}/${file.id}/content`;

export default function OrderDocuments() {
  const { project, projects } = useProcurementContext();
  const [params, setParams] = useSearchParams();
  const { hash } = useLocation();
  const selected = params.get('documentsTab');
  const showOrders = (project ? [project] : projects).some(opensOrders);
  const tab = selected === 'missing' || selected === 'library' || selected === 'projects' || selected === 'orders' && showOrders ? selected
    : hash === '#project-order-documents' ? 'library' : showOrders ? 'orders' : 'projects';
  const canRead = (project ? [project] : projects).some(row => permits(row, 'attachment.read'));
  return <Stack gap={2}>
    <PageHeader title="Chứng từ"/>
    {canRead ? <>
      <Tabs value={tab} onChange={(_, value: typeof tab) => {
        const next = new URLSearchParams(params);
        next.set('documentsTab', value);
        setParams(next, { replace: true, preventScrollReset: true });
      }} aria-label="Kiểm soát chứng từ" variant="scrollable" scrollButtons="auto">
        {showOrders && <Tab value="orders" label="Theo đơn hàng"/>}<Tab value="missing" label="Chứng từ còn thiếu"/><Tab value="projects" label="Theo dự án"/><Tab value="library" label="Kho chứng từ"/>
      </Tabs>
      {tab === 'library' ? <DocumentLibrary/> : tab === 'orders' ? <SupplierOrders/> : <CoverageSection missing={tab === 'missing'}/>}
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
            row.paper ? [row.paper, row.paperNumber].filter(Boolean).join(' · ') : kinds[row.kind],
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
          <RecordFacts fields={[['Loại chứng từ', file.paper ?? kinds[file.kind]], ...(file.paper ? [['Số chứng từ', file.paperNumber] as [string, string | null]] : []), ['Đề xuất', file.businessNumber ?? 'Chưa có số đề xuất'],
            ['Ngày ghi nhận', new Date(file.createdAt).toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh' })], ['Dung lượng', bytes(file.bytes)]]}/>
          {file.supplierId && opensOrders(projects.find(row => row.id === file.projectId)) && procLink(orderLink({ ...file, supplierId: file.supplierId }), 'Mở bảng kiểm đơn hàng')}
          <ProposalReference id={file.proposalId} revision={file.proposalRevision} label="Xem hồ sơ nguồn"
            tab={file.kind === 'receipt' ? 'tracking' : file.kind === 'quotation' ? 'quote' : undefined}/>
        </>}
      </DetailDrawer>
  </Stack>;
}

interface Coverage { needed: number; completed: number }
type KindCoverage = Coverage & { key: string; name: string };
interface CoverageOrder extends Pick<SupplierOrder, 'projectId' | 'proposalId' | 'revisionId' | 'code' | 'orderNumber' | 'proposalNumber' | 'checklist' | 'missing'> {
  supplierId: string | null; supplier: string | null;
}
interface ProjectCoverage extends Coverage { id: string; code: string; name: string; kinds: KindCoverage[]; orders: CoverageOrder[] }

const coverage = (row: Coverage) => row.needed ? `${row.completed}/${row.needed}` : 'Chưa cần';
const kindText = (row: KindCoverage | undefined) => row?.needed ? coverage(row) : null;
const missingCount = (row: Coverage) => row.needed - row.completed;
const ratio = (row: Coverage) => row.needed ? 100 * row.completed / row.needed : null;
const lastPageStart = (count: number) => Math.floor(Math.max(0, count - 1) / 25) * 25;
const coverageKey = (row: CoverageOrder) => row.proposalId + ':' + (row.supplierId ?? row.supplier ?? '');
const coverageName = (row: CoverageOrder) => row.supplier ? orderName({ ...row, supplier: row.supplier }) : row.orderNumber ?? row.proposalNumber ?? 'Đề xuất';
/** The five usual kinds, then any other kind that an order really asks for. */
const usualKinds = ['contract', 'quotation', 'invoice', 'delivery_note', 'quality'];
const shownKinds = (projects: ProjectCoverage[]) => (projects[0]?.kinds ?? []).filter(kind =>
  usualKinds.includes(kind.key) || projects.some(row => row.kinds.some(item => item.key === kind.key && item.needed > 0)));

function Completion({ row }: { row: Coverage }) {
  const value = ratio(row);
  return value == null ? 'Chưa phát sinh' : <Stack gap={.4} sx={{ minWidth: 96 }}>
    <Typography variant="caption">{number(Math.floor(value * 10) / 10)}% · {coverage(row)}</Typography>
    <LinearProgress aria-label="Tỷ lệ hoàn thành chứng từ" variant="determinate" value={value}/>
  </Stack>;
}

function OrderRows({ title, rows, project }: { title: string; rows: { order: CoverageOrder; project: ProjectCoverage }[]; project?: boolean }) {
  const { projects } = useProcurementContext();
  return <Register title={title} sticky={project} compact rows={rows} rowKey={row => coverageKey(row.order)}
    headings={[...(project ? ['Dự án'] : []), 'Đơn hàng', 'Chứng từ', '']}
    render={({ order, project: owner }) => [...(project ? [owner.code] : []),
      <Stack key="order" sx={{ minWidth: 170 }}><Typography variant="body2" fontWeight={650}>{coverageName(order)}</Typography>
        <Typography variant="caption" color="text.secondary">{[order.code && order.supplier, order.proposalNumber && 'Đề xuất ' + order.proposalNumber].filter(Boolean).join(' · ')}</Typography></Stack>,
      <Papers key="papers" order={order}/>,
      order.supplierId && opensOrders(projects.find(row => row.id === order.projectId)) ? procLink(orderLink({ ...order, supplierId: order.supplierId }), 'Mở bảng kiểm', true)
        : procLink('/procurement/proposals/' + order.proposalId + query({ project: order.projectId, revision: order.revisionId, tab: 'tracking' }), 'Mở đề xuất', true)]}/>;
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
  const kinds = shownKinds(all);
  const term = filter.trim().toLocaleLowerCase('vi');
  const items = all.filter(row => (!view || (view === 'miss' ? missingCount(row) > 0 : row.needed > 0 && missingCount(row) === 0))
    && (row.code + ' ' + row.name).toLocaleLowerCase('vi').includes(term)).sort((a, b) =>
      (sort === 'missing' ? missingCount(b) - missingCount(a) : sort === 'ratio' ? (ratio(b) ?? -1) - (ratio(a) ?? -1) : 0)
      || a.code.localeCompare(b.code, 'vi'));
  const current = items.find(row => row.id === open);
  const start = Math.min(offset, lastPageStart(items.length));
  const totals = all.reduce((sum, row) => ({ needed: sum.needed + row.needed, completed: sum.completed + row.completed }), { needed: 0, completed: 0 });
  const orders = all.flatMap(row => row.orders);
  return <Section title={missing ? 'Chứng từ còn thiếu' : 'Theo dự án'}>
    <Pending loading={result.isPending} error={result.error} retry={() => void result.refetch()}/>
    {result.data && <>
      <TileGrid label="Tình hình chứng từ">
        {([
          ['Chứng từ đã có', totals.completed], ['Chứng từ còn thiếu', totals.needed - totals.completed],
          ['Đơn hàng còn thiếu', orders.filter(row => row.missing.length > 0).length], ['Dự án còn thiếu', all.filter(row => missingCount(row) > 0).length],
        ] as const).map(([label, value]) => <StatTile minor key={label} label={label} value={value}/>)}
      </TileGrid>
      <Completion row={totals}/>
      <Typography variant="body2" color="text.secondary">Mỗi đơn hàng tính một lần cho từng loại chứng từ đang tích “Cần” và đã đến hạn. Dấu — là chưa có đơn nào cần theo dõi loại đó.</Typography>
      {missing ? <MissingDocuments projects={all} kinds={kinds}/> : <>
        <Stack direction={{ xs: 'column', sm: 'row' }} flexWrap="wrap" gap={1}>
          <TextField label="Tìm mã / tên dự án" type="search" value={filter} onChange={event => { setFilter(event.target.value); page(0); }}/>
          <Pick label="Tình trạng chứng từ" value={view} set={value => { setView(value); page(0); }}
            choices={[choice('miss', 'Còn thiếu'), choice('done', 'Không còn thiếu')]} all="Tất cả tình trạng"/>
          <Pick label="Sắp xếp dự án" value={sort} set={value => { setSort(value || 'code'); page(0); }}
            choices={[choice('code', 'Mã dự án'), choice('missing', 'Thiếu nhiều nhất'), choice('ratio', 'Tỷ lệ cao nhất')]}/>
        </Stack>
        <Register title="Chứng từ theo dự án" sticky compact rows={items.slice(start, start + 25)} rowKey={row => row.id}
          headings={['Mã dự án', 'Tên dự án', ...kinds.map(kind => shortName({ kind: kind.key, name: kind.name })), 'Còn thiếu', 'Tỷ lệ', 'Trạng thái', '']}
          render={row => [row.code, row.name, ...kinds.map(kind => kindText(row.kinds.find(item => item.key === kind.key))), missingCount(row),
            <Completion row={row}/>, <StatusIndicator tone={missingCount(row) ? 'warning' : row.needed ? 'success' : 'neutral'}>{missingCount(row) ? 'Còn thiếu' : row.needed ? 'Không còn thiếu' : 'Chưa phát sinh'}</StatusIndicator>,
            row.orders.length > 0 ? <DetailButton onClick={() => setOpen(row.id)}>Chi tiết</DetailButton> : null]}/>
        <Pagination count={items.length} offset={start} change={page}/>
        <DetailDrawer open={Boolean(current)} title={current?.name ?? 'Chứng từ dự án'} subtitle={current?.code} wide close={() => setOpen('')}>
          {current && <OrderRows title="Chứng từ theo đơn hàng" rows={current.orders.map(order => ({ order, project: current })).sort((a, b) => b.order.missing.length - a.order.missing.length)}/>}
        </DetailDrawer>
      </>}
    </>}
  </Section>;
}

function MissingDocuments({ projects, kinds }: { projects: ProjectCoverage[]; kinds: KindCoverage[] }) {
  const [project, setProject] = useState('');
  const [kind, setKind] = useKept('documents.2.kind', '');
  const [search, setSearch] = useKept('documents.3.search', '');
  const [offset, setOffset] = useState(0);
  const term = search.trim().toLocaleLowerCase('vi');
  const lacking = projects.flatMap(item => item.orders.filter(order => order.missing.length > 0).map(order => ({ order, project: item })));
  const rows = lacking.filter(row => (!project || project === row.project.id) && (!kind || row.order.missing.includes(kind))
    && [row.project.code, row.order.code, row.order.orderNumber, row.order.proposalNumber, row.order.supplier].join(' ').toLocaleLowerCase('vi').includes(term));
  const start = Math.min(offset, lastPageStart(rows.length));
  const choices = kinds.map(row => ({ row, count: lacking.filter(item => item.order.missing.includes(row.key)).length })).filter(({ row, count }) => count > 0 || row.key === kind)
    .map(({ row, count }) => choice(row.key, `${row.name} (${number(count)})`));
  if (kind && !choices.some(row => row.id === kind)) choices.push(choice(kind, 'Loại đã chọn (0)'));
  return <>
    <Stack direction={{ xs: 'column', sm: 'row' }} flexWrap="wrap" gap={1}>
      <TextField label="Tìm mã đơn, đề xuất hoặc NCC" type="search" value={search} onChange={e => { setSearch(e.target.value); setOffset(0); }}/>
      <Pick label="Dự án còn thiếu" value={project} set={value => { setProject(value); setOffset(0); }}
        choices={projects.filter(row => missingCount(row) > 0)} all="Tất cả dự án"/>
      <Pick label="Loại chứng từ còn thiếu" value={kind} set={value => { setKind(value); setOffset(0); }} choices={choices} all="Tất cả loại chứng từ"/>
    </Stack>
    <OrderRows title="Đơn hàng cần bổ sung chứng từ" project rows={rows.slice(start, start + 25)}/>
    <Pagination count={rows.length} offset={start} change={setOffset}/>
  </>;
}
