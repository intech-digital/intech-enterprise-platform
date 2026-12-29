import { useState } from 'react';
import { Alert, Button, Checkbox, FormControlLabel, Stack, TextField, Typography } from '@mui/material';
import { Link as RouterLink, useSearchParams } from 'react-router-dom';
import { permits, query, useProcurement, type Choice, type Page, type Project } from './api';
import { EvidenceField } from './forms';
import { Documents } from './Documents';
import Stocktake, { StocktakeProjects } from './Stocktake';
import { useKept } from '../ui';
import { DecimalField, CommandForm, DetailButton, DetailDrawer, ExportButton, PageHeader, Pagination, Pending, Pick, Register, Section, Status, choice, date, number, procLink } from './shared';
import { useProcurementContext } from './Workspace';

interface Stock extends Choice { received: number; used: number; onHand: number; unit: string; threshold: number; available: boolean; orderBy: string | null;
  status: string; norm: number | null; incoming: number | null; unrequested: number | null }
interface StockPage extends Page<Stock> { summary: { onSite: number; outOfStock: number; low: number; unrequested: number | null } }
interface Movement { id: string; kind: string; quantity: number; businessDate: string; reversesMovementId: string | null }
interface Balance { received: number; used: number; onHand: number; threshold: number; orderBy: string | null;
  version: number; isAvailableFromStock: boolean | null; lowStockThreshold: number | null }
interface Inspection { id: string; recordedAt: string | null; finding: string; evidenceCount: number | null }
const moves = [choice('in', 'Nhập từ kho'), choice('use', 'Xuất dùng'), choice('count', 'Kiểm kê')];
export default function Inventory() {
  const { project, projects } = useProcurementContext();
  const [params] = useSearchParams();
  const stocktake = params.get('view') === 'stocktake';
  if (stocktake) return project ? <Stocktake key={project.id} project={project}/> : <StocktakeProjects/>;
  if (project) return <StockProject key={project.id + ':' + (params.get('open') ?? '')} project={project} startWithLedger={params.get('open') === 'ledger'}/>;
  const visible = projects.filter(row => ['inventory.read', 'inventory.write', 'inspection.write', 'inspection.approve']
    .some(action => permits(row, action, true)));
  return <Stack gap={2}><PageHeader title="Vật tư công trình"/>
    <Section title="Kho theo dự án">
      <Register sortable title="Kho theo dự án" rows={visible} rowKey={row => row.id} headings={['Mã dự án', 'Dự án', 'Công ty', 'Đơn vị']}
        render={row => [row.code, procLink('/procurement/inventory?' + new URLSearchParams([...params, ['project', row.id]]), row.name, true), row.company, row.unit]}/>
    </Section>
  </Stack>;
}
function StockProject({ project, startWithLedger }: { project: Project; startWithLedger: boolean }) {
  const id = project.id;
  const root = '/projects/' + id;
  const [search, searchBy] = useKept('inventory.search', '');
  const [status, setStatus] = useKept('inventory.status', '');
  const [offset, page] = useState(0);
  const [material, setMaterial] = useState('');
  const [showLedger, openLedger] = useState(startWithLedger);
  const [warehouse, setWarehouse] = useState('');
  const [kind, setKind] = useState('in');
  const [qty, setQty] = useState('');
  const [day, setDay] = useState('');
  const [note, setNote] = useState('');
  const [confirmVariance, setConfirmVariance] = useState(false);
  const [movement, reverse] = useState('');
  const [evidence, setEvidence] = useState('');
  const [finding, setFinding] = useState('');
  const [inspectionOffset, changeInspectionPage] = useState(0);
  const read = permits(project, 'inventory.read', true);
  const report = read && permits(project, 'report.read', true);
  const write = permits(project, 'inventory.write', true);
  const inspect = permits(project, 'inspection.write', true);
  const inspectHistory = inspect || permits(project, 'inspection.approve', true);
  const register = useProcurement<StockPage>(report ? root + '/inventory-register' + query({ search, status, offset }) : null);
  const items = useProcurement<Page<Choice>>(write || permits(project, 'catalog.read', true) ? root + '/materials?limit=100' : null);
  const warehouses = useProcurement<Page<Choice>>(read ? root + '/warehouses' : null);
  const ledger = useProcurement<Page<Movement>>(read && material ? root + '/inventory/' + material + '/movements' : null);
  const balance = useProcurement<Balance>(read && material ? root + '/inventory/' + material + query({ warehouseId: warehouse }) : null);
  const inspections = useProcurement<Page<Inspection>>(inspectHistory ? root + '/inspections' + query({ offset: inspectionOffset }) : null);
  const choices = [...new Map([...(items.data?.items ?? []), ...(register.data?.items ?? [])].map(row => [row.id, row])).values()];
  const actions = <>
    {(read || write) && <Button variant="contained" onClick={() => openLedger(true)}>Mở sổ vật tư</Button>}
    {report && permits(project, 'report.export', true) && <ExportButton path={root + '/inventory-register/export' + query({ search, status })} name="Ton vat tu.xlsx"/>}
  </>;
  return <Stack gap={2}>
    <PageHeader title="Vật tư công trình" actions={actions}>{project.name}</PageHeader>
    {report && <Section title="Tồn vật tư công trình">
      {register.data?.summary && <Stack direction="row" flexWrap="wrap" gap={2}>
        <Typography>Đã có phát sinh kho <strong>{number(register.data.summary.onSite)}</strong></Typography>
        <Typography>Hết hàng <strong>{number(register.data.summary.outOfStock)}</strong></Typography>
        <Typography>Sắp hết <strong>{number(register.data.summary.low)}</strong></Typography>
        {register.data.summary.unrequested != null && <Typography>Còn định mức chưa đề xuất <strong>{number(register.data.summary.unrequested)}</strong></Typography>}
      </Stack>}
      <TextField label="Tìm vật tư" size="small" value={search} onChange={e => { searchBy(e.target.value); page(0); }}/>
      <Pick label="Tình trạng tồn" value={status} set={value => { setStatus(value); page(0); }}
        choices={[choice('available', 'Có sẵn'), choice('low', 'Sắp hết'), choice('out', 'Hết hàng'), choice('ok', 'Đủ tồn'),
          ...(permits(project, 'norm.read', true) ? [choice('over-norm', 'Đã dùng vượt định mức')] : []),
          ...(permits(project, 'norm.read', true) && permits(project, 'proposal.read', true) ? [choice('not-proposed', 'Định mức chưa đề xuất')] : [])]} all="Tất cả"/>
      <Pending loading={register.isPending} error={register.error}/>
      {register.data && <><Register sticky title="Tồn vật tư" rows={register.data.items} rowKey={row => row.id} headings={['Mã vật tư', 'Vật tư', 'ĐVT', 'Định mức', 'Đã nhận', 'Đang về', 'Đã dùng', 'Còn tồn', 'Định mức chưa đề xuất', 'Ngưỡng', 'Hạn đặt', 'Trạng thái', 'Thao tác']}
        render={row => [row.code, <DetailButton key="material" onClick={() => { setMaterial(row.id); reverse(''); openLedger(true); }}>{row.name}</DetailButton>,
          row.unit, number(row.norm), number(row.received), number(row.incoming), number(row.used), number(row.onHand), number(row.unrequested), number(row.threshold), date(row.orderBy),
          <Status key="state" value={row.status}/>,
          permits(project, 'proposal.write', true) && row.unrequested != null && row.unrequested > 0 &&
            <Button component={RouterLink} to={'/procurement/proposals' + query({ project: id, view: 'mine' })}
              state={{ stock: { projectId: id, material: row, quantity: row.unrequested } }}>Lập đề xuất</Button>
        ]}/><Pagination count={register.data.count} offset={offset} change={page}/></>}
    </Section>}
    <DetailDrawer open={showLedger && (read || write)} close={() => openLedger(false)} title="Sổ vật tư" subtitle={project.name} wide>
      {startWithLedger && !material && <Typography variant="body2" color="text.secondary">Chọn vật tư để xem lịch sử xuất nhập của dự án.</Typography>}
      <Pick label="Vật tư trong kho" value={material} set={value => { setMaterial(value); reverse(''); }} choices={choices}/>
      <Pick label="Kho" value={warehouse} set={setWarehouse} choices={warehouses.data?.items ?? []} all={write ? 'Kho công trình chung' : 'Tất cả kho'}/>
      {balance.data && <Alert severity="info">Đã nhận {number(balance.data.received)} · Đã dùng {number(balance.data.used)} · Còn tồn {number(balance.data.onHand)}</Alert>}
      {write && balance.data && <StockPolicy key={material + ':' + balance.data.version} balance={balance.data}
        path={root + '/inventory-policy/' + material}/>}
      {ledger.data && <Register title="Lịch sử xuất nhập" rows={ledger.data.items} rowKey={row => row.id} headings={['Loại bút toán', 'Ngày', 'Số lượng', 'Đảo bút toán']}
        render={row => [moves.find(kind => kind.id === row.kind)?.name ?? (row.kind === 'reversal' ? 'Hoàn tác' : row.kind),
          date(row.businessDate), number(row.quantity), row.reversesMovementId ? 'Bút toán đối ứng' : '']}/>}
      <Pending error={ledger.error ?? balance.error}/>
      {write && <CommandForm label="Ghi bút toán kho" disabled={!material || qty === '' || Number(qty) <= 0}
        request={() => ({ path: root + '/inventory/movements', body: { materialId: material, warehouseId: warehouse || null, kind, quantity: Number(qty),
          businessDate: day || null, confirmVariance: kind === 'use' && confirmVariance, note } })}>
        <Pick label="Loại bút toán" value={kind} set={setKind} choices={moves.filter(row => row.id !== 'count')}/>
        <DecimalField label="Số lượng ghi kho" size="small" value={qty} change={value => setQty(value)} min={0}/>
        <TextField label="Ngày nghiệp vụ" size="small" type="date" value={day} onChange={e => setDay(e.target.value)} slotProps={{ inputLabel: { shrink: true } }}/>
        <TextField label="Ghi chú kho" size="small" value={note} onChange={e => setNote(e.target.value)}/>
        {kind === 'use' && <FormControlLabel label="Xác nhận chênh lệch tồn"
          control={<Checkbox checked={confirmVariance} onChange={event => setConfirmVariance(event.target.checked)}/>}/>}
      </CommandForm>}
      {write && ledger.data && <CommandForm label="Đảo bút toán" disabled={!movement} confirm="Hệ thống sẽ ghi bút toán đối ứng và giữ lại dòng gốc."
        request={() => ({ path: root + '/inventory/movements/' + movement + '/reverse', body: { confirm: true, reason: note } })}>
        <Pick label="Bút toán cần đảo" value={movement} set={reverse} choices={ledger.data.items.filter(row => !row.reversesMovementId)
          .map(row => choice(row.id, date(row.businessDate) + ' · ' + number(row.quantity)))}/>
      </CommandForm>}
    </DetailDrawer>
    {inspectHistory && <Section title="Biên bản kiểm tra" anchor="project-inspections">
      <Pending error={inspections.error} loading={inspections.isPending}/>
      {inspections.data && <>
        <Register title="Lịch sử kiểm tra" rows={inspections.data.items} rowKey={row => row.id}
          headings={['Ngày ghi', 'Kết quả', 'Số tham chiếu']}
          render={row => [date(row.recordedAt), row.finding, row.evidenceCount]}/>
        <Pagination count={inspections.data.count} offset={inspectionOffset} change={changeInspectionPage}/>
      </>}
      {inspect && <CommandForm label="Lưu biên bản kiểm tra" disabled={!finding.trim()}
      request={() => ({ path: root + '/inspections', body: { finding, assetIds: evidence ? [evidence] : null } })}>
      <TextField size="small" label="Kết quả kiểm tra" multiline value={finding} onChange={e => setFinding(e.target.value)} required/>
      {permits(project, 'attachment.write') && <EvidenceField project={id} kind="inspection" targetId={id} label="Tham chiếu biên bản hoặc ảnh" value={evidence} set={setEvidence} required={false}/>}
    </CommandForm>}
      {inspectHistory && <Documents project={id} targetId={id} kind="inspection" readOnly={!inspect}/>}
    </Section>}
  </Stack>;
}

function StockPolicy({ balance, path }: { balance: Balance; path: string }) {
  const [available, setAvailable] = useState(balance.isAvailableFromStock === null ? 'auto' : String(balance.isAvailableFromStock));
  const [threshold, setThreshold] = useState(balance.lowStockThreshold?.toString() ?? '');
  const [orderBy, setOrderBy] = useState(balance.orderBy ?? '');
  return <CommandForm label="Lưu ngưỡng và hạn đặt" inline
    disabled={threshold !== '' && (!Number.isFinite(Number(threshold)) || Number(threshold) < 0)}
    request={() => ({ path, method: 'PUT', body: { expectedVersion: balance.version,
      available: available === 'auto' ? null : available === 'true', lowThreshold: threshold === '' ? null : Number(threshold), orderBy: orderBy || null } })}>
    <Pick label="Chỉ báo có sẵn" value={available} set={setAvailable}
      choices={[choice('auto', 'Theo tồn kho'), choice('true', 'Có sẵn'), choice('false', 'Không có sẵn')]}/>
    <DecimalField label="Ngưỡng tồn thấp" size="small" value={threshold} change={value => setThreshold(value)}
      min={0} helperText="Để trống để tính theo lượng đã nhận"/>
    <TextField label="Hạn đặt thêm" size="small" type="date" value={orderBy} onChange={event => setOrderBy(event.target.value)}
      slotProps={{ inputLabel: { shrink: true } }}/>
  </CommandForm>;
}
