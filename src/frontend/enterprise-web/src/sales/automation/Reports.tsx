import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, Box, Button, Checkbox, Chip, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel, MenuItem, Stack, TextField, Typography } from '@mui/material';
import { useCapabilities, useLookups, useSalesQuery, salesApi, queryString } from '../api';
import { DataTable, Heading, Pager, Panel, QueryState, useNames } from '../shared';
import type { Page } from '../contracts';
import { businessDate, money, vietnamToday } from '../money';
import { useDebouncedValue } from '../liveFilters';
import { useSession } from '../../session';
import Dashboard from '../reporting/Dashboard';
import ReportEditor from './ReportEditor';
import { deliveryLabels, type ReportConfig, type ReportDelivery, type ReportRun } from './contracts';

export default function Reports(){
  const caps = useCapabilities();
  const [selection, setSelected] = useState<string | null>(null);
  const [editing, setEditing] = useState(false);
  const [creating, setCreating] = useState(false);
  const lookup = useLookups();
  const status = useSalesQuery<{transport:string;workerEnabled:boolean}>(['reporting-status'], '/reporting/status');
  const list = useSalesQuery<ReportConfig[]>(['report-configurations'], '/reporting/configurations', !!caps.data?.canManageTargets);
  const selected = selection ?? (list.data?.length === 1 ? list.data[0].id : '');
  const detail = useSalesQuery<ReportConfig>(['report-configuration', selected], '/reporting/configurations/' + selected, !!selected);
  const cache = useQueryClient();
  if (caps.data && !caps.data.canManageTargets) return <Dashboard mode="reports"/>;
  const row = detail.data;
  const dayName = (day: number) => day === 7 ? 'Chủ nhật' : `Thứ ${day + 1}`;
  const transport = status.data?.transport;
  return <Stack gap={2}>
    <Heading title="Báo cáo kinh doanh" actions={caps.data?.canManageTargets && !editing && !creating && <Button variant="contained" color="success" onClick={() => setCreating(true)}>Tạo cấu hình báo cáo</Button>}/>
    <QueryState pending={caps.isPending || status.isPending || (!!caps.data?.canManageTargets && list.isPending)} error={caps.error || status.error || list.error}/>
    {status.data && <Alert severity={transport === 'Disabled' ? 'warning' : 'info'}>{transport === 'SyntheticFake' ? 'Báo cáo gửi thử chỉ xuất hiện trong môi trường kiểm thử.' : transport === 'LocalSmtpSink' ? 'Báo cáo gửi thử được chuyển tới hộp thư thử nghiệm.' : 'Tính năng gửi báo cáo chưa bật. Bạn vẫn có thể xem trước tại đây.'}</Alert>}
    {(creating || editing && row) ? <ReportEditor key={creating ? 'new' : row!.id + ':' + row!.version} existing={creating ? undefined : row}
      onCancel={() => { setEditing(false); setCreating(false); }}
      onSaved={id => { setEditing(false); setCreating(false); setSelected(id); void cache.invalidateQueries({ queryKey: ['sales'] }); }}/>
      : <>
        <Panel title="Cấu hình báo cáo">
          <Stack direction="row" gap={1} flexWrap="wrap">
            <TextField select label="Chọn cấu hình báo cáo" value={selected} sx={{ minWidth: 220, maxWidth: '100%' }} onChange={event => setSelected(event.target.value)}>
              <MenuItem value="">Chọn cấu hình</MenuItem>{list.data?.map(config => <MenuItem key={config.id} value={config.id}>{config.definition.name}</MenuItem>)}
            </TextField>
            {row && <Button variant="outlined" onClick={() => setEditing(true)}>Sửa cấu hình báo cáo</Button>}
          </Stack>
          {list.data?.length === 0 && <Typography mt={1.5} color="text.secondary">Chưa có cấu hình báo cáo.</Typography>}
          <QueryState pending={!!selected && detail.isPending} error={detail.error}/>
          {row && <Stack direction="row" gap={1.5} flexWrap="wrap" mt={1.5} alignItems="center">
            <Chip label={row.definition.enabled ? 'Lịch tự động đang bật' : 'Lịch tự động đang tắt'} color={row.definition.enabled ? 'success' : 'default'} size="small"/>
            <Typography variant="body2">{lookup.data?.companies.find(company => company.id === row.definition.companyId)?.code} · {row.definition.hours.map(hour => `${String(hour).padStart(2, '0')}:00`).join(', ')} · {row.definition.days.map(dayName).join(', ')} (giờ Việt Nam)</Typography>
          </Stack>}
        </Panel>
        {row && <ReportExecution key={row.id} configuration={row} disabled={!status.data || transport === 'Disabled' || !status.data.workerEnabled}/>}
      </>}
  </Stack>;
}
function ReportExecution({configuration,disabled}:{configuration:ReportConfig;disabled:boolean}){
  const [recipient,setRecipient]=useState('');const [year,setYear]=useState(vietnamToday().slice(0,4));const [month,setMonth]=useState(String(Number(vietnamToday().slice(5,7))));const [confirm,setConfirm]=useState(false);const [request,setRequest]=useState(()=>crypto.randomUUID());const cache=useQueryClient();
  const options=useSalesQuery<{id:string;displayName:string;role:string}[]>(['report-recipient-options',configuration.definition.companyId,configuration.definition.businessUnitId],'/reporting/recipient-options'+queryString({companyId:configuration.definition.companyId,businessUnitId:configuration.definition.businessUnitId}));
  const people=(options.data||[]).filter(p=>configuration.definition.recipientIds.includes(p.id)||configuration.definition.ccIds.includes(p.id)||configuration.definition.recipientRoles.includes(p.role));
  const session=useSession().data;
  const settledYear=useDebouncedValue(year);
  const validYear=/^\d{4}$/.test(year)&&Number(year)>=2000&&Number(year)<=2200;
  const canPreview=!!session&&!session.user.mustChangePassword&&validYear&&settledYear===year&&people.some(person=>person.id===recipient);
  const preview=useQuery({
    queryKey:['sales',session?.user.id,'report-preview',configuration.id,configuration.version,recipient,settledYear,month],
    queryFn:({signal})=>salesApi<{rendered:{subject:string;html:string}}>('/reporting/configurations/'+configuration.id+'/preview','POST',
      {recipientId:recipient,year:Number(settledYear),month:Number(month)},undefined,signal),
    enabled:canPreview,retry:false,refetchOnWindowFocus:false,
  });
  const send=useMutation({mutationFn:()=>salesApi<ReportRun>('/reporting/configurations/'+configuration.id+'/execute','POST',{requestId:request}),onSuccess:()=>{setConfirm(false);setRequest(crypto.randomUUID());void cache.invalidateQueries({queryKey:['sales']});}});
  const roles: Record<string, string> = { director: 'Giám đốc', admin: 'Quản trị', manager: 'Quản lý', sale: 'Nhân viên kinh doanh' };
  return <>
    <Panel title="Người nhận báo cáo" action={<Chip label={`${people.length} người nhận`} size="small"/>}>
      <QueryState pending={options.isPending} error={options.error} retry={options.refetch}/>
      {options.data && <DataTable rows={people} label="Người nhận đã cấu hình" empty="Chưa có người nhận trong cấu hình này." columns={[
        { label: 'Nhân sự', render: person => person.displayName },
        { label: 'Vai trò', render: person => roles[person.role] || person.role },
        { label: 'Hình thức nhận', render: person => configuration.definition.ccIds.includes(person.id) ? 'Bản sao' : 'Người nhận chính' },
        { label: 'Xem theo người nhận', render: person => <Button onClick={() => setRecipient(person.id)}>Chọn {person.displayName}</Button> },
      ]}/>}
    </Panel>
    <Panel title="Xem trước báo cáo">
      <Stack direction="row" gap={1} flexWrap="wrap" mb={2}>
        <TextField select label="Người nhận xem trước" value={recipient} sx={{ minWidth: 220, maxWidth: '100%' }} onChange={event => setRecipient(event.target.value)}>
          <MenuItem value="">Chọn người nhận</MenuItem>{people.map(person => <MenuItem key={person.id} value={person.id}>{person.displayName}</MenuItem>)}
        </TextField>
        <TextField label="Năm báo cáo" type="number" value={year} error={!validYear} onChange={event => setYear(event.target.value)} sx={{ width: 120 }}/>
        <TextField label="Tháng báo cáo" select value={month} onChange={event => setMonth(event.target.value)} sx={{ minWidth: 125 }}>
          {Array.from({ length: 12 }, (_, i) => <MenuItem key={i + 1} value={String(i + 1)}>Tháng {i + 1}</MenuItem>)}
        </TextField>
      </Stack>
      {!recipient && <Typography color="text.secondary" variant="body2">Chọn người nhận để xem báo cáo.</Typography>}
      {!validYear && <Typography color="error" variant="body2">Nhập năm từ 2000 đến 2200.</Typography>}
      {canPreview && <QueryState pending={preview.isPending} error={preview.error} retry={preview.refetch}/>}
      {canPreview && preview.data && <><Typography fontWeight={600} mb={1}>{preview.data.rendered.subject}</Typography><Box component="iframe" title="Nội dung xem trước báo cáo" sandbox="" srcDoc={preview.data.rendered.html} sx={{ width: '100%', height: 650, border: '1px solid', borderColor: 'divider', bgcolor: 'white' }}/></>}
    </Panel>
    <Panel title="Thực thi thủ công">
      <Button variant="contained" disabled={disabled || send.isPending || !people.length} onClick={() => setConfirm(true)}>Tạo lượt gửi báo cáo kiểm thử</Button>
      <QueryState error={send.error}/>{send.data && <Alert severity="info" sx={{ mt: 2 }}>Đã ghi yêu cầu vào hàng đợi. Theo dõi kết quả từng người nhận trong lịch sử bên dưới.</Alert>}
    </Panel>
    <RunHistory configurationId={configuration.id}/>
    <Dialog open={confirm} onClose={() => { if (!send.isPending) setConfirm(false); }}>
      <DialogTitle>Tạo lượt gửi báo cáo kiểm thử?</DialogTitle><DialogContent>Worker tạo báo cáo cho từng người nhận còn quyền và xử lý qua vận chuyển kiểm thử đã cấu hình.</DialogContent>
      <DialogActions><Button onClick={() => setConfirm(false)} disabled={send.isPending}>Hủy</Button><Button disabled={disabled || send.isPending} onClick={() => send.mutate()}>Xác nhận tạo lượt gửi</Button></DialogActions>
    </Dialog>
  </>;
}
function RunHistory({configurationId}:{configurationId:string}){
  const [page,setPage]=useState(1);const [selected,setSelected]=useState('');const [retry,setRetry]=useState<ReportDelivery|null>(null);const [ack,setAck]=useState(false);const names=useNames();const cache=useQueryClient();
  const runs=useSalesQuery<Page<ReportRun>>(['report-runs',configurationId,page],'/reporting/runs?configurationId='+configurationId+'&page='+page+'&size=10',true,3000);const deliveries=useSalesQuery<ReportDelivery[]>(['report-deliveries',selected],'/reporting/runs/'+selected+'/deliveries',!!selected,3000);
  const [snapshot,setSnapshot]=useState<string|null>(null);const report=useSalesQuery<{people:Record<string,string>;metrics:{salespeople:{ownerId:string;monthActual:string;ytdActual:string;monthTarget:string;ytdTarget:string}[]};alerts:{issueId:string;name:string;action:string}[];year:number;month:number}>(['report-snapshot',snapshot],'/reporting/snapshots/'+snapshot,!!snapshot);const [attemptId,setAttemptId]=useState('');const attempts=useSalesQuery<{id:string;number:number;outcome:string;errorCode:string|null;startedAt:string}[]>(['delivery-attempts',attemptId],'/reporting/deliveries/'+attemptId+'/attempts',!!attemptId,3000);
  const command=useMutation({mutationFn:()=>salesApi('/reporting/deliveries/'+retry!.id+'/retry','POST',{acknowledgePossibleDuplicate:ack},retry!.version),onSuccess:()=>{setRetry(null);setAck(false);void cache.invalidateQueries({queryKey:['sales']});}});
  return <><Panel title="Lịch sử thực thi"><QueryState pending={runs.isPending} error={runs.error}/>{runs.data&&<><DataTable label="Lịch sử chạy báo cáo" rows={runs.data.items} columns={[{label:'Khung giờ / lượt',render:r=>r.kind==='manual'?'Thủ công · '+businessDate(r.createdAt):r.slot},{label:'Trạng thái',render:r=>deliveryLabels[r.state]||r.state},{label:'Lần tạo',render:r=>r.attempts},{label:'Chi tiết',render:r=><Button data-record-detail onClick={()=>setSelected(r.id)}>Xem người nhận</Button>}]}/><Pager page={page} size={10} total={runs.data.total} onPage={setPage}/></>}</Panel>{selected&&<Panel title="Kết quả từng người nhận"><QueryState pending={deliveries.isPending} error={deliveries.error}/>{deliveries.data&&<DataTable label="Trạng thái gửi báo cáo" rows={deliveries.data} columns={[{label:'Người nhận',render:d=>names.person(d.recipientId)+(d.copy?' · Bản sao':'')},{label:'Kết quả',render:d=>deliveryLabels[d.state]||d.state},{label:'Số lần thử',render:d=>d.attemptCount},{label:'Lỗi / lần tới',render:d=>d.errorCode||'—'},{label:'Thao tác',render:d=><Stack><Button data-record-detail onClick={()=>setSnapshot(d.snapshotId)}>Mở dữ liệu báo cáo</Button><Button onClick={()=>setAttemptId(d.id)}>Xem lần vận chuyển</Button>{['Failed','RetryScheduled','Ambiguous'].includes(d.state)&&<Button onClick={()=>{command.reset();setAck(false);setRetry(d);}}>Thử gửi lại</Button>}</Stack>}]}/>}</Panel>}{attemptId&&<Panel title="Các lần vận chuyển"><QueryState error={attempts.error}/>{attempts.data&&<DataTable rows={attempts.data} columns={[{label:'Lần',render:a=>a.number},{label:'Kết quả',render:a=>deliveryLabels[a.outcome]||a.outcome},{label:'Mã lỗi an toàn',render:a=>a.errorCode||'—'}]}/>}</Panel>}{snapshot&&<Panel title="Dữ liệu snapshot đã lưu"><QueryState error={report.error}/>{report.data&&<Stack gap={2}><Typography>Kỳ {report.data.month}/{report.data.year}</Typography><DataTable rows={report.data.metrics.salespeople.map(p=>({...p,id:p.ownerId}))} columns={[{label:'Nhân viên',render:p=>report.data!.people[p.ownerId]||'Nhân viên'},{label:'Tháng: đạt / chỉ tiêu',render:p=>money(p.monthActual)+' / '+money(p.monthTarget)},{label:'Lũy kế: đạt / chỉ tiêu',render:p=>money(p.ytdActual)+' / '+money(p.ytdTarget)}]}/><DataTable rows={report.data.alerts.map(a=>({...a,id:a.issueId}))} columns={[{label:'Cơ hội',render:a=>a.name},{label:'Cần làm',render:a=>a.action}]}/></Stack>}<Button onClick={()=>setSnapshot(null)}>Đóng dữ liệu báo cáo</Button></Panel>}<Dialog open={!!retry} onClose={()=>setRetry(null)}><DialogTitle>Thử vận chuyển lại?</DialogTitle><DialogContent><Typography>Quyền người nhận sẽ được kiểm tra lại trước khi gửi.</Typography>{retry?.state==='Ambiguous'&&<FormControlLabel label="Tôi hiểu lượt trước có thể đã được chấp nhận; thử lại có thể gửi trùng" control={<Checkbox checked={ack} onChange={e=>setAck(e.target.checked)}/>}/>}<QueryState error={command.error}/></DialogContent><DialogActions><Button onClick={()=>setRetry(null)}>Hủy</Button><Button disabled={command.isPending||retry?.state==='Ambiguous'&&!ack} onClick={()=>command.mutate()}>Xác nhận thử lại</Button></DialogActions></Dialog></>;
}
