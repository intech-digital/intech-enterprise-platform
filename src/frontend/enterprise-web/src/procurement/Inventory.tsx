import { useState } from 'react';
import { Alert, Checkbox, FormControlLabel, Stack, TextField } from '@mui/material';
import { useSearchParams } from 'react-router-dom';
import { permits, query, useProcurement, type Choice, type Page } from './api';
import { EvidenceField } from './forms';
import { Documents } from './Documents';
import Stocktake, { StocktakeProjects } from './Stocktake';
import { CommandForm, ExportButton, PageHeader, Pagination, Pending, Pick, Register, Section, Status, choice, date, number } from './shared';
import { useProcurementContext } from './Workspace';

interface Stock extends Choice { received: number; used: number; onHand: number; unit: string; threshold: number; available: boolean; orderBy: string | null; status: string }
interface Movement { id: string; kind: string; quantity: number; businessDate: string; reversesMovementId: string | null }
interface Balance { received: number; used: number; onHand: number; threshold: number; orderBy: string | null;
  version: number; isAvailableFromStock: boolean | null; lowStockThreshold: number | null }
interface Inspection { id: string; recordedAt: string | null; finding: string; evidenceCount: number | null }
const moves = [choice('in', 'Nhập từ kho'), choice('use', 'Xuất dùng'), choice('count', 'Kiểm kê')];
export default function Inventory() {
  const { project } = useProcurementContext();
  const [params] = useSearchParams();
  const stocktake = params.get('view') === 'stocktake';
  if (!project) return stocktake ? <StocktakeProjects/> : <Stack gap={2}><PageHeader title="Vật tư công trình"/>
    <Alert severity="info">Chọn dự án để xem kho và tồn vật tư.</Alert></Stack>;
  return stocktake ? <Stocktake key={project.id} project={project}/> : <StockProject key={project.id}/>;
}
function StockProject() {
  const { project } = useProcurementContext();
  const id = project!.id;
  const root = '/projects/' + id;
  const [search, searchBy] = useState('');
  const [status, setStatus] = useState('');
  const [offset, page] = useState(0);
  const [material, setMaterial] = useState('');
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
  const register = useProcurement<Page<Stock>>(report ? root + '/inventory-register' + query({ search, status, offset }) : null);
  const items = useProcurement<Page<Choice>>(write || permits(project, 'catalog.read', true) ? root + '/materials?limit=100' : null);
  const warehouses = useProcurement<Page<Choice>>(read ? root + '/warehouses' : null);
  const ledger = useProcurement<Page<Movement>>(read && material ? root + '/inventory/' + material + '/movements' : null);
  const balance = useProcurement<Balance>(read && material ? root + '/inventory/' + material + query({ warehouseId: warehouse }) : null);
  const inspections = useProcurement<Page<Inspection>>(inspectHistory ? root + '/inspections' + query({ offset: inspectionOffset }) : null);
  const choices = items.data?.items ?? register.data?.items ?? [];
  return <Stack gap={2}>
    <PageHeader title="Vật tư công trình" actions={report && permits(project, 'report.export', true) &&
      <ExportButton path={root + '/inventory-register/export' + query({ search, status })} name="Ton vat tu.xlsx"/>}>{project?.name}</PageHeader>
    {report && <Section title="Tồn vật tư công trình">
      <TextField label="Tìm vật tư" size="small" value={search} onChange={e => { searchBy(e.target.value); page(0); }}/>
      <Pick label="Tình trạng tồn" value={status} set={value => { setStatus(value); page(0); }}
        choices={[choice('available', 'Có sẵn'), choice('low', 'Sắp hết'), choice('out', 'Hết hàng'), choice('ok', 'Đủ tồn')]} all="Tất cả"/>
      <Pending loading={register.isPending} error={register.error}/>
      {register.data && <><Register title="Tồn vật tư" rows={register.data.items} rowKey={row => row.id} headings={['Vật tư', 'ĐVT', 'Đã nhận', 'Đã dùng', 'Còn tồn', 'Ngưỡng', 'Hạn đặt', 'Trạng thái']}
        render={row => [row.name, row.unit, number(row.received), number(row.used), number(row.onHand), number(row.threshold), date(row.orderBy),
          <Status key="state" value={row.status}/>]}/><Pagination count={register.data.count} offset={offset} change={page}/></>}
    </Section>}
    {(read || write) && <Section title="Sổ vật tư">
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
        <TextField label="Số lượng ghi kho" size="small" type="number" value={qty} onChange={e => setQty(e.target.value)} slotProps={{ htmlInput: { min: 0, step: 'any' } }}/>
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
    </Section>}
    {inspectHistory && <Section title="Biên bản kiểm tra">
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
    <TextField label="Ngưỡng tồn thấp" size="small" type="number" value={threshold} onChange={event => setThreshold(event.target.value)}
      slotProps={{ htmlInput: { min: 0, step: 'any' } }} helperText="Để trống để tính theo lượng đã nhận"/>
    <TextField label="Hạn đặt thêm" size="small" type="date" value={orderBy} onChange={event => setOrderBy(event.target.value)}
      slotProps={{ inputLabel: { shrink: true } }}/>
  </CommandForm>;
}
