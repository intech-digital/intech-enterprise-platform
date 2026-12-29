import { useState } from 'react';
import { Alert, Button, Stack, Tabs, Tab, TextField, Typography } from '@mui/material';
import { permits, query, useProcurement, type Choice, type Page, type Project } from './api';
import { useKept } from '../ui';
import { DetailDrawer, DetailButton, CommandForm, FormGrid, PageHeader, Pagination, Pending, Pick, Register, Section, date, money, number } from './shared';
import { useProcurementContext } from './Workspace';

interface Supplier extends Choice { fullName: string | null; taxCode: string | null; address: string | null; bankAccount: string | null; bank: string | null; version: number }
interface SupplierRow extends Supplier { projectIds: string[] }
interface SupplierProfile { supplier: Supplier; aliases: string[];
  ratings: { evaluationRevisionId: string; businessNumber: string; quality: number; schedule: number; ratedAt: string; note: string | null }[] }
interface Purchase { revisionId: string; proposalNumber: string; approvedAt: string; total: number; paid: number; remaining: number }

function SupplierForm({ project, existing, after }: { project: Project; existing?: Supplier; after?: (id: string) => void }) {
  const banking = permits(project, 'supplier.banking.read', true);
  const [profile, set] = useState({ name: existing?.name ?? '', fullName: existing?.fullName ?? '', taxCode: existing?.taxCode ?? '',
    address: existing?.address ?? '', bankAccount: existing?.bankAccount ?? '', bank: existing?.bank ?? '' });
  const list = { name: 'Tên nhà cung cấp', fullName: 'Tên pháp lý', taxCode: 'Mã số thuế', address: 'Địa chỉ', bankAccount: 'Số tài khoản', bank: 'Ngân hàng' };
  const path = '/projects/' + project.id + '/suppliers';
  return <CommandForm label={existing ? 'Lưu thông tin nhà cung cấp' : 'Thêm nhà cung cấp'} disabled={!profile.name.trim() || Boolean(existing && !banking)}
    request={() => existing ? { path: path + '/' + existing.id, method: 'PUT', body: { expectedVersion: existing.version, profile } } : { path, body: profile }}
    onDone={result => after?.(result.id)}>
    <FormGrid>
      {(Object.keys(list) as (keyof typeof list)[]).filter(key => banking || (key !== 'bank' && key !== 'bankAccount')).map(key =>
        <TextField key={key} size="small" label={list[key]} value={profile[key]} onChange={e => set({ ...profile, [key]: e.target.value })} required={key === 'name'}/>)}
    </FormGrid>
    {existing && !banking && <Alert severity="info">Cập nhật hồ sơ đầy đủ cần quyền xem thông tin thanh toán để bảo toàn dữ liệu ngân hàng.</Alert>}
  </CommandForm>;
}

export default function Suppliers() {
  const { project, projects, workspace, company, unit, projectType } = useProcurementContext();
  const [search, setSearch] = useKept('suppliers.search', '');
  const [offset, page] = useState(0);
  const [active, choose] = useState<{ projectId: string; supplier: string; projectIds: string[] } | null>(null);
  const [create, adding] = useState(false);
  const [tab, setTab] = useState('info');
  const canRead = (project ? [project] : projects).some(row => permits(row, 'supplier.read', true));
  const canWrite = permits(project, 'supplier.write', true);
  const rows = useProcurement<Page<SupplierRow>>(canRead ? '/suppliers' + query({ projectId: project?.id, companyId: company, unitId: unit, projectType, search, offset }) : null);
  const detailProject = active ? projects.find(row => row.id === active.projectId) : undefined;
  const detail = useProcurement<SupplierProfile>(active && detailProject ? `/projects/${detailProject.id}/suppliers/${active.supplier}/profile` : null);
  const detailWrite = permits(detailProject, 'supplier.write', true);
  const destinations = workspace.projects.filter(item => item.id !== detailProject?.id && item.companyId === detailProject?.companyId
    && item.businessUnitId === detailProject?.businessUnitId && permits(item, 'supplier.write', true));
  return <Stack gap={2}><PageHeader title="Thông tin NCC" actions={canWrite && <Button variant="contained" onClick={() => adding(!create)}>
    {create ? 'Hủy thêm' : 'Thêm nhà cung cấp'}
  </Button>}>
    {project?.name}
  </PageHeader>
    {!canRead && <Alert severity="info">Chưa có dự án được cấp quyền xem nhà cung cấp trong bộ lọc này.</Alert>}
    {canRead && <Section title="Danh sách nhà cung cấp">
      <TextField label="Tìm tên, tên cũ hoặc mã số thuế" size="small" value={search} onChange={e => { setSearch(e.target.value); page(0); }}/>
      <Pending loading={rows.isPending} error={rows.error}/>
      {rows.data && <><Register title="Nhà cung cấp" rows={rows.data.items} rowKey={row => row.id}
        headings={['Tên giao dịch', 'Tên pháp lý', 'Mã số thuế', 'Địa chỉ', 'Dự án', 'Thông tin']}
        render={row => [row.name, row.fullName, row.taxCode, row.address, row.projectIds.length, <DetailButton key="detail" onClick={() => {
          choose({ projectId: row.projectIds[0], supplier: row.id, projectIds: row.projectIds }); adding(false); setTab('info');
        }}>Xem hồ sơ</DetailButton>]}/>
        <Pagination offset={offset} count={rows.data.count} change={page}/></>}
    </Section>}
    <DetailDrawer open={Boolean(project && create && canWrite)} close={() => adding(false)} title="Nhà cung cấp mới">
      {project && create && <SupplierForm key={project.id} project={project}
      after={id => { choose({ projectId: project.id, supplier: id, projectIds: [project.id] }); adding(false); setTab('info'); }}/>}
    </DetailDrawer>
    <DetailDrawer open={Boolean(detailProject && !create)} close={() => choose(null)}
      title={detail.data?.supplier.name ?? 'Hồ sơ nhà cung cấp'} subtitle={detailProject?.name} wide>
      {active && active.projectIds.length > 1 && <Pick label="Dự án liên kết" value={active.projectId}
        set={projectId => { choose({ ...active, projectId }); setTab('info'); }} choices={projects.filter(row => active.projectIds.includes(row.id))}/>}
      <Pending loading={detail.isPending} error={detail.error} retry={() => void detail.refetch()}/>
    {detailProject && detail.data && !create && <>
      <Tabs value={tab} onChange={(_, value: string) => setTab(value)} variant="scrollable" aria-label="Hồ sơ nhà cung cấp">
        <Tab label="Thông tin" value="info"/><Tab label="Đánh giá" value="ratings"/>
        {['payment.read', 'price.read', 'report.read'].every(action => permits(detailProject, action, true)) && <Tab label="Giao dịch và công nợ" value="history"/>}
        {detailWrite && <Tab label="Chỉnh sửa" value="edit"/>}
      </Tabs>
      {tab === 'info' && <Register title="Hồ sơ nhà cung cấp" rows={[detail.data]} rowKey={row => row.supplier.id}
        headings={['Tên pháp lý', 'Mã số thuế', 'Địa chỉ', 'Tên cũ', ...(permits(detailProject, 'supplier.banking.read', true) ? ['Ngân hàng', 'Số tài khoản'] : [])]}
        render={row => [row.supplier.fullName, row.supplier.taxCode, row.supplier.address, row.aliases.join(', '),
          ...(permits(detailProject, 'supplier.banking.read', true) ? [row.supplier.bank, row.supplier.bankAccount] : [])]}/>}
      {tab === 'edit' && detailWrite && <SupplierForm key={detail.data.supplier.id + ':' + detail.data.supplier.version} project={detailProject} existing={detail.data.supplier} after={() => setTab('info')}/>}
      {tab === 'info' && destinations.length > 0 && <LinkSupplier key={detailProject.id + ':' + detail.data.supplier.id}
        source={detailProject.id} supplier={detail.data.supplier.id} destinations={destinations}/>}
      {tab === 'ratings' && <Typography variant="body2">{detail.data.ratings.length} lượt đánh giá trong hồ sơ</Typography>}
      {tab === 'ratings' && <Register sortable title="Đánh giá nhà cung cấp" rows={detail.data.ratings} rowKey={row => row.evaluationRevisionId}
        headings={['Đề xuất', 'Ngày đánh giá', 'Chất lượng / 5', 'Tiến độ / 5', 'Nhận xét']}
        render={row => [row.businessNumber, date(row.ratedAt), row.quality, row.schedule, row.note]}/>}
      {tab === 'history' && ['payment.read', 'price.read', 'report.read'].every(action => permits(detailProject, action, true)) &&
        <Purchases key={detailProject.id + ':' + detail.data.supplier.id} project={detailProject} supplier={detail.data.supplier.id}/>}
    </>}
    </DetailDrawer>
  </Stack>;
}

function Purchases({ project, supplier }: { project: Project; supplier: string }) {
  const [offset, page] = useState(0);
  const [revision, select] = useState('');
  const history = useProcurement<Page<Purchase>>('/reports/payment-control' + query({ projectId: project.id, supplierId: supplier, offset }));
  const prices = useProcurement<{ quotes: { id: string; selected: boolean }[]; lines: { quoteId: string; proposalLineId: string; description: string;
    unitSnapshot: string; quantity: number; unitPrice: number }[] }>(revision ? '/evaluation-revisions/' + revision + '/comparison' : null);
  const winner = prices.data?.quotes.find(row => row.selected);
  return <Stack gap={1}>
    <Pending loading={history.isPending} error={history.error ?? prices.error}/>
    {history.data && <>
      <Register title="Lịch sử mua và công nợ" rows={history.data.items} rowKey={row => row.revisionId}
        headings={['Đề xuất', 'Ngày duyệt', 'Giá trị', 'Đã trả', 'Còn nợ', 'Chi tiết']}
        render={row => [row.proposalNumber, date(row.approvedAt), money(row.total), money(row.paid), money(row.remaining),
          permits(project, 'evaluation.read') && <Button key="price" data-record-detail onClick={() => select(row.revisionId)}>Xem giá mua</Button>]}/>
      <Pagination count={history.data.count} offset={offset} change={value => { page(value); select(''); }}/>
    </>}
    {winner && prices.data && <Register title="Chi tiết giá mua" rows={prices.data.lines.filter(row => row.quoteId === winner.id)}
      rowKey={row => row.proposalLineId} headings={['Vật tư', 'Đơn vị', 'Số lượng', 'Đơn giá']}
      render={row => [row.description, row.unitSnapshot, number(row.quantity), money(row.unitPrice)]}/>}
  </Stack>;
}

function LinkSupplier({ source, supplier, destinations }: { source: string; supplier: string; destinations: Project[] }) {
  const [target, setTarget] = useState('');
  return <CommandForm label="Liên kết nhà cung cấp" inline disabled={!target}
    request={() => ({ path: '/projects/' + target + '/suppliers/' + supplier + '/link', body: { sourceProjectId: source } })}>
    <Pick label="Công trình nhận liên kết" value={target} set={setTarget} choices={destinations}/>
  </CommandForm>;
}
