import { useState } from 'react';
import { Alert, Button, Stack, TextField } from '@mui/material';
import { permits, query, useProcurement, type Choice, type Page, type Project } from './api';
import { CommandForm, PageHeader, Pagination, Pending, Pick, Register, Section, date, money, number } from './shared';
import { useProcurementContext } from './Workspace';

interface Supplier extends Choice { fullName: string | null; taxCode: string | null; address: string | null; bankAccount: string | null; bank: string | null; version: number }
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
    {(Object.keys(list) as (keyof typeof list)[]).filter(key => banking || (key !== 'bank' && key !== 'bankAccount')).map(key =>
      <TextField key={key} size="small" label={list[key]} value={profile[key]} onChange={e => set({ ...profile, [key]: e.target.value })} required={key === 'name'}/>)}
    {existing && !banking && <Alert severity="info">Cập nhật hồ sơ đầy đủ cần quyền xem thông tin thanh toán để bảo toàn dữ liệu ngân hàng.</Alert>}
  </CommandForm>;
}

export default function Suppliers() {
  const { project, workspace } = useProcurementContext();
  const [search, setSearch] = useState('');
  const [offset, page] = useState(0);
  const [active, choose] = useState<{ projectId: string; supplier: string } | null>(null);
  const [create, adding] = useState(false);
  const canRead = permits(project, 'supplier.read', true);
  const canWrite = permits(project, 'supplier.write', true);
  const base = project ? '/projects/' + project.id + '/suppliers' : null;
  const rows = useProcurement<Page<Supplier>>(canRead ? base + query({ search, offset }) : null);
  const detail = useProcurement<SupplierProfile>(canRead && active && active.projectId === project?.id ? base + '/' + active.supplier + '/profile' : null);
  const destinations = workspace.projects.filter(item => item.id !== project?.id && item.companyId === project?.companyId
    && item.businessUnitId === project?.businessUnitId && permits(item, 'supplier.write', true));
  return <Stack gap={2}><PageHeader title="Thông tin NCC" actions={canWrite && <Button variant="contained" onClick={() => adding(!create)}>
    {create ? 'Hủy thêm' : 'Thêm nhà cung cấp'}
  </Button>}>
    {project?.name}
  </PageHeader>
    {!project && <Alert severity="info">Chọn công trình để xem nhà cung cấp đã liên kết.</Alert>}
    {project && canRead && <Section title="Danh sách nhà cung cấp">
      <TextField label="Tìm tên hoặc tên cũ" size="small" value={search} onChange={e => { setSearch(e.target.value); page(0); }}/>
      <Pending loading={rows.isPending} error={rows.error}/>
      {rows.data && <><Register title="Nhà cung cấp" rows={rows.data.items} rowKey={row => row.id}
        headings={['Tên giao dịch', 'Tên pháp lý', 'Thông tin']}
        render={row => [row.name, row.fullName, <Button key="detail" onClick={() => { choose({ projectId: project.id, supplier: row.id }); adding(false); }}>Xem hồ sơ</Button>]}/>
        <Pagination offset={offset} count={rows.data.count} change={page}/></>}
    </Section>}
    {project && create && canWrite && <Section title="Nhà cung cấp mới"><SupplierForm key={project.id} project={project}
      after={id => { choose({ projectId: project.id, supplier: id }); adding(false); }}/></Section>}
    {detail.error && <Pending error={detail.error}/>}
    {project && detail.data && !create && <Section title={detail.data.supplier.name}>
      <Register title="Hồ sơ nhà cung cấp" rows={[detail.data]} rowKey={row => row.supplier.id}
        headings={['Tên pháp lý', 'Mã số thuế', 'Địa chỉ', 'Tên cũ', 'Ngân hàng']}
        render={row => [row.supplier.fullName, row.supplier.taxCode, row.supplier.address, row.aliases.join(', '), row.supplier.bank]}/>
      {canWrite && <SupplierForm key={detail.data.supplier.id + ':' + detail.data.supplier.version} project={project} existing={detail.data.supplier}/>}
      {destinations.length > 0 && <LinkSupplier key={project.id + ':' + detail.data.supplier.id}
        source={project.id} supplier={detail.data.supplier.id} destinations={destinations}/>}
      {detail.data.ratings.length > 0 && <Register title="Đánh giá nhà cung cấp" rows={detail.data.ratings} rowKey={row => row.evaluationRevisionId}
        headings={['Đề xuất', 'Ngày đánh giá', 'Chất lượng / 5', 'Tiến độ / 5', 'Nhận xét']}
        render={row => [row.businessNumber, date(row.ratedAt), row.quality, row.schedule, row.note]}/>}
      {['payment.read', 'price.read', 'report.read'].every(action => permits(project, action, true)) &&
        <Purchases key={project.id + ':' + detail.data.supplier.id} project={project} supplier={detail.data.supplier.id}/>}
    </Section>}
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
          permits(project, 'evaluation.read') && <Button key="price" onClick={() => select(row.revisionId)}>Xem giá mua</Button>]}/>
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
