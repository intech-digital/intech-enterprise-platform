import {useState} from 'react';
import {Link as RouterLink} from 'react-router-dom';
import {useMutation,useQueryClient} from '@tanstack/react-query';
import {Alert,Box,Button,Checkbox,Chip,Dialog,DialogActions,DialogContent,DialogTitle,FormControlLabel,MenuItem,Stack,TextField,Typography} from '@mui/material';
import {Heading,Panel,DataTable,QueryState,Pager} from '../sales/shared';
import {useLookups} from '../sales/api';
import {businessDate} from '../sales/money';
import {categories,notificationApi,useNotificationQuery,type Status,type Device,type Preferences,type Policy,type Page} from './api';
import {syntheticSubscription,registerBrowserPush,usePwa} from './pwa';

export default function Settings(){
  const status=useNotificationQuery<Status>(['status'],'/status');const preferences=useNotificationQuery<Preferences>(['preferences'],'/preferences');const devices=useNotificationQuery<Device[]>(['devices'],'/devices');const publicKey=useNotificationQuery<{publicKey:string|null;externalPushAuthorized:boolean}>(['public-key'],'/public-key');const cache=useQueryClient();const pwa=usePwa();const [name,setName]=useState('Trình duyệt này');const [editing,setEditing]=useState(false);const [revoke,setRevoke]=useState<Device|null>(null);
  const registered=useMutation({mutationFn:async()=>{await notificationApi('/devices/browser','POST');return notificationApi('/devices','POST',await syntheticSubscription(name));},onSuccess:()=>cache.invalidateQueries({queryKey:['notifications']})});
  const currentDevice=devices.data?.find(row=>row.currentBrowser&&!row.revokedAt);
  const readyDevice=currentDevice?.currentSession&&currentDevice.pushEnabled?currentDevice:null;
  const pilot=!!publicKey.data?.externalPushAuthorized && !!publicKey.data.publicKey;
  const canRegister=pilot && pwa.appleMobile && pwa.standalone && pwa.supported;
  const browser=useMutation({mutationFn:(registration:Promise<unknown>)=>registration,onSuccess:()=>cache.invalidateQueries({queryKey:['notifications']})});
  const test=useMutation({mutationFn:(deviceId:string)=>notificationApi('/devices/'+deviceId+'/test','POST')});
  const deviceAction=useMutation({
    mutationFn:async({row,remove}:{row:Device;remove:boolean})=>{
      await notificationApi('/devices/'+row.id,remove?'DELETE':'PUT',remove?undefined:{pushEnabled:!row.pushEnabled},row.version);
      if(remove&&row.currentBrowser&&pilot){
        const subscription=await pwa.registration?.pushManager.getSubscription();
        await subscription?.unsubscribe();
      }
    },
    onSettled:()=>{setRevoke(null);void cache.invalidateQueries({queryKey:['notifications']});}
  });
  const fake=status.data?.status.synthetic&&status.data.status.transport==='SyntheticFake';
  return <Stack gap={2.5}>
    <Heading title="Cài đặt thông báo" description="Chọn những việc cần được nhắc và nơi bạn muốn nhận thông báo."
      actions={<Button component={RouterLink} to="/sales/settings">Về Cài đặt</Button>}/>
    {!pwa.online && <Alert severity="warning">Hãy kết nối Internet để lưu lựa chọn hoặc quản lý thiết bị.</Alert>}
    <QueryState pending={status.isPending || preferences.isPending || publicKey.isPending} error={status.error || preferences.error || publicKey.error || devices.error || registered.error || deviceAction.error}/>
    <Box sx={{display:'grid',gridTemplateColumns:{xs:'minmax(0,1fr)',lg:'minmax(0,1.3fr) minmax(0,1fr)'},gap:2,alignItems:'start'}}>
      <Panel title="Lựa chọn nhận của tôi" action={preferences.data && !editing && <Button variant="outlined" onClick={()=>setEditing(true)}>Sửa lựa chọn nhận</Button>}>
        {preferences.data && (editing ? <PreferenceEditor value={preferences.data} onSaved={()=>setEditing(false)}/> : <Stack gap={1.5}>
          <Stack direction="row" gap={.75} flexWrap="wrap">
            <Chip label={`Trong ERP · ${preferences.data.inboxEnabled ? 'Bật' : 'Tắt'}`} color={preferences.data.inboxEnabled ? 'primary' : 'default'} variant="outlined"/>
            <Chip label={`Trên thiết bị · ${preferences.data.pushEnabled ? 'Bật' : 'Tắt'}`} color={preferences.data.pushEnabled ? 'primary' : 'default'} variant="outlined"/>
          </Stack>
          <Typography variant="body2" color="text.secondary">Nhắc về {categories.filter(([id])=>preferences.data!.categories.includes(id)).map(([,label])=>label.toLocaleLowerCase('vi')).join(', ')}.</Typography>
        </Stack>)}
      </Panel>
      <Panel title="Nhận thông báo trên thiết bị">
        <Stack gap={1.25} alignItems="flex-start">
          {pilot&&<Typography variant="body2" color="text.secondary">Gửi một thông báo thử tới iPhone hoặc iPad bạn đã đăng ký.</Typography>}
          {pilot&&!canRegister&&<Alert severity="info">Trên iOS hoặc iPadOS 16.4 trở lên, hãy thêm ERP vào màn hình chính từ Safari rồi mở bằng biểu tượng vừa thêm.</Alert>}
          {!pilot&&!pwa.supported&&<Typography color="text.secondary">Trình duyệt này không hỗ trợ thông báo trên thiết bị.</Typography>}
          {canRegister&&pwa.permission==='denied'&&<Alert severity="warning">Mở Cài đặt trên iPhone, chọn Thông báo, tìm ERP rồi bật Cho phép thông báo.</Alert>}
          {fake&&pwa.permission==='denied'&&<Alert severity="warning">Quyền thông báo đang bị từ chối trong trình duyệt.</Alert>}
          {canRegister&&pwa.permission==='default'&&<Button variant="contained" onClick={()=>{void pwa.requestPermission();}}>Cho phép thông báo</Button>}
          {(fake||(canRegister&&pwa.permission==='granted'&&!readyDevice))&&
            <TextField fullWidth label="Tên thiết bị" value={name} onChange={e=>setName(e.target.value)} slotProps={{htmlInput:{maxLength:100}}}/>}
          {!pilot&&!fake&&!publicKey.isPending&&<Typography variant="body2" color="text.secondary">Bạn có thể đọc thông báo trong ERP. Tính năng gửi tới thiết bị hiện chưa bật.</Typography>}
          {canRegister&&pwa.permission==='granted'&&!readyDevice&&
            <Button variant="contained" loading={browser.isPending} disabled={!name.trim()||!pwa.online||!pwa.registration||devices.isPending}
              onClick={()=>browser.mutate(registerBrowserPush(pwa.registration!,publicKey.data!.publicKey!,pilot,name,currentDevice?.version))}>
              Bật nhận trên thiết bị này
            </Button>}
          {canRegister&&pwa.permission==='granted'&&readyDevice&&
            <Button variant="contained" loading={test.isPending} disabled={!pwa.online} onClick={()=>test.mutate(readyDevice.id)}>
              Gửi thông báo thử
            </Button>}
          {test.isSuccess&&<Alert severity="success" role="status">Apple đã nhận tin gửi thử. Hãy xem Trung tâm thông báo trên iPhone hoặc iPad.</Alert>}
          <QueryState error={browser.error || test.error}/>
          {fake && <Stack gap={.75} alignItems="flex-start">
            <Typography variant="caption" color="text.secondary">Môi trường thử nghiệm chỉ mô phỏng việc gửi thông báo.</Typography>
            <Button variant="outlined" disabled={!name.trim()||registered.isPending||!pwa.online} onClick={()=>registered.mutate()}>Đăng ký thiết bị kiểm thử</Button>
          </Stack>}
          {registered.isSuccess&&<Typography role="status">Đã lưu thiết bị kiểm thử trên máy chủ.</Typography>}
        </Stack>
      </Panel>
    </Box>
    <Panel title="Thiết bị của tôi">{devices.data?.length===0&&<Typography color="text.secondary" variant="body2">Chưa có thiết bị đăng ký.</Typography>}{!!devices.data?.length&&<DataTable label="Thiết bị nhận thông báo của tôi" rows={devices.data} columns={[{label:'Thiết bị',render:d=>d.name+(d.currentBrowser?' · Trình duyệt này':'')},{label:'Trạng thái',render:d=>d.revokedAt?'Đã gỡ':d.pushEnabled?'Đang nhận':'Đã tắt'},{label:'Ngày đăng ký',render:d=>businessDate(d.createdAt)},{label:'Thao tác',render:d=>!d.revokedAt&&<Stack direction="row" flexWrap="wrap"><Button disabled={deviceAction.isPending} onClick={()=>deviceAction.mutate({row:d,remove:false})}>{d.pushEnabled?'Tắt nhận':'Bật nhận'}</Button><Button color="error" onClick={()=>setRevoke(d)}>Gỡ thiết bị</Button></Stack>}]}/>}</Panel>
    <Panel title="Thêm thông báo ERP vào màn hình chính">
      <Stack gap={1} alignItems="flex-start">
        {pwa.prompt && <Button variant="contained" onClick={()=>{void pwa.install();}}>Cài ứng dụng thông báo</Button>}
        <Typography variant="body2"><strong>Android/Chrome</strong> · Mở menu trình duyệt và chọn Cài ứng dụng hoặc Thêm vào màn hình chính.</Typography>
        <Typography variant="body2"><strong>iPhone/iPad</strong> · Mở trong Safari, chọn Chia sẻ rồi Thêm vào màn hình chính.</Typography>
        {pwa.error && <Alert severity="warning">{pwa.error}</Alert>}
      </Stack>
    </Panel>
    {status.data?.canManage && <PolicySettings synthetic={!!fake}/>}
    <Dialog open={!!revoke} onClose={()=>setRevoke(null)}><DialogTitle>Gỡ thiết bị nhận thông báo?</DialogTitle><DialogContent>Thiết bị sẽ ngừng nhận thông báo mới. Các thông báo trong ERP vẫn còn.</DialogContent><DialogActions><Button onClick={()=>setRevoke(null)}>Hủy</Button><Button color="error" disabled={deviceAction.isPending} onClick={()=>{if(revoke)deviceAction.mutate({row:revoke,remove:true});}}>Xác nhận gỡ thiết bị</Button></DialogActions></Dialog>
  </Stack>;
}
function PreferenceEditor({value,onSaved}:{value:Preferences;onSaved:()=>void}){
  const [input,set]=useState(value);const cache=useQueryClient();const save=useMutation({mutationFn:()=>notificationApi('/preferences','PUT',{inboxEnabled:input.inboxEnabled,pushEnabled:input.pushEnabled,categories:input.categories},value.version),onSuccess:()=>{void cache.invalidateQueries({queryKey:['notifications']});onSaved();}});
  return <Stack gap={1}><FormControlLabel label="Nhận thông báo trong ERP" control={<Checkbox checked={input.inboxEnabled} onChange={e=>set({...input,inboxEnabled:e.target.checked})}/>}/><FormControlLabel label="Nhận thông báo trên thiết bị đã đăng ký" control={<Checkbox checked={input.pushEnabled} onChange={e=>set({...input,pushEnabled:e.target.checked})}/>}/><CheckOptions title="Nhóm tôi muốn nhận" options={categories} values={input.categories} onChange={categories=>set({...input,categories})}/><QueryState error={save.error}/><Stack direction="row" gap={1}><Button disabled={save.isPending||!input.categories.length} onClick={()=>save.mutate()}>Lưu lựa chọn nhận</Button><Button onClick={onSaved}>Hủy sửa lựa chọn</Button></Stack></Stack>;
}
function CheckOptions({title,options,values,onChange}:{title:string;options:readonly(readonly[string,string])[];values:string[];onChange:(v:string[])=>void}){return <Stack><Typography fontWeight={600}>{title}</Typography><Stack direction="row" flexWrap="wrap">{options.map(([id,label])=><FormControlLabel key={id} label={label} control={<Checkbox checked={values.includes(id)} onChange={e=>onChange(e.target.checked?[...values,id]:values.filter(v=>v!==id))}/>}/>)}</Stack></Stack>;}
function PolicySettings({synthetic}:{synthetic:boolean}){
  const lookup=useLookups();const policies=useNotificationQuery<Policy[]>(['policies'],'/policies',true,5000);const [selected,setSelected]=useState('');const [editing,setEditing]=useState(false);const [initialize,setInitialize]=useState(false);const [include,setInclude]=useState(false);const cache=useQueryClient();const row=policies.data?.find(p=>p.id===selected);const [creating,setCreating]=useState(false);
  const baseline=useMutation({mutationFn:()=>notificationApi('/policies/'+selected+'/initialize','POST',{includeCurrent:include,includePush:false,limit:200,confirmSynthetic:true}),onSuccess:()=>{setInitialize(false);void cache.invalidateQueries({queryKey:['notifications']});}});const scan=useMutation({mutationFn:()=>notificationApi<{created:number}>('/policies/'+selected+'/scan','POST'),onSuccess:()=>cache.invalidateQueries({queryKey:['notifications']})});
  const [eventPage,setEventPage]=useState(1);const events=useNotificationQuery<Page<{id:string;sourceId:string;occurrence:number;state:string;attempts:number;errorCode:string|null;createdAt:string}>>(['policy-events',selected,eventPage],'/policies/'+selected+'/events?page='+eventPage+'&size=20',!!selected,5000);
  return <><Panel title="Thông báo cho công ty và đơn vị"><Alert severity="info" sx={{mb:2}}>Chọn nhóm cảnh báo và người được nhận trong công ty hoặc đơn vị bạn quản lý.</Alert><QueryState error={policies.error||lookup.error||scan.error}/>{creating||editing&&row?<PolicyEditor key={creating?'new':row!.id+':'+row!.version} existing={creating?undefined:row} onSaved={id=>{setSelected(id);setCreating(false);setEditing(false);void cache.invalidateQueries({queryKey:['notifications']});}} onCancel={()=>{setCreating(false);setEditing(false);}}/>:<Stack gap={2}><Stack direction="row" gap={1} flexWrap="wrap"><TextField select label="Chọn công ty hoặc đơn vị" value={selected} sx={{minWidth:230,maxWidth:'100%'}} onChange={e=>{setSelected(e.target.value);setEventPage(1);}}><MenuItem value="">Chọn chính sách</MenuItem>{policies.data?.map(p=><MenuItem key={p.id} value={p.id}>{lookup.data?.companies.find(c=>c.id===p.companyId)?.code||'Công ty'} · {p.businessUnitId?lookup.data?.units.find(u=>u.id===p.businessUnitId)?.name:'Toàn công ty'}</MenuItem>)}</TextField><Button onClick={()=>{setCreating(true);setEditing(false);}}>Tạo chính sách thông báo</Button>{row&&<Button onClick={()=>setEditing(true)}>Sửa chính sách thông báo</Button>}</Stack>{row&&<><Typography>{row.enabled?'Đang bật':'Đang tắt'} · Chu kỳ {row.scanSeconds} giây · {row.initializedAt?'Sẵn sàng gửi cảnh báo':'Chưa sẵn sàng gửi cảnh báo'}</Typography>{synthetic && <Stack direction="row" gap={1} flexWrap="wrap"><Button disabled={!!row.initializedAt} onClick={()=>{setInclude(false);setInitialize(true);}}>Ghi nhận cảnh báo hiện có</Button><Button disabled={!row.enabled||!row.initializedAt||scan.isPending} onClick={()=>scan.mutate()}>Kiểm tra cảnh báo ngay</Button></Stack>}{scan.data&&<Typography role="status">Lần kiểm tra vừa ghi nhận {scan.data.created} cảnh báo mới.</Typography>}</>}</Stack>}</Panel>
    {selected&&<Panel title="Lịch sử sự kiện của chính sách"><QueryState error={events.error}/>{events.data&&<><DataTable rows={events.data.items} columns={[{label:'Ghi nhận',render:e=>businessDate(e.createdAt)},{label:'Lần xuất hiện',render:e=>e.occurrence},{label:'Xử lý inbox',render:e=>({Pending:'Đang chờ',Processing:'Đang xử lý',Completed:'Đã xử lý',Failed:'Lỗi',Cancelled:'Đã hủy'}[e.state]||e.state)},{label:'Lần thử',render:e=>e.attempts},{label:'Mã lỗi',render:e=>e.errorCode||'—'}]}/><Pager page={eventPage} size={20} total={events.data.total} onPage={setEventPage}/></>}</Panel>}
    <Dialog open={initialize} onClose={()=>setInitialize(false)}><DialogTitle>Ghi nhận cảnh báo đang có?</DialogTitle><DialogContent><Typography>Sau khi ghi nhận, hệ thống sẽ theo dõi các cảnh báo phát sinh từ thời điểm này.</Typography><FormControlLabel label="Thêm cảnh báo hiện có vào hộp thông báo thử nghiệm" control={<Checkbox checked={include} onChange={e=>setInclude(e.target.checked)}/>}/><QueryState error={baseline.error}/></DialogContent><DialogActions><Button onClick={()=>setInitialize(false)}>Hủy</Button><Button disabled={baseline.isPending} onClick={()=>baseline.mutate()}>Xác nhận ghi nhận</Button></DialogActions></Dialog></>;
}
function PolicyEditor({existing,onSaved,onCancel}:{existing?:Policy;onSaved:(id:string)=>void;onCancel:()=>void}){
  const lookup=useLookups();const [company,setCompany]=useState(existing?.companyId||'');const [unit,setUnit]=useState(existing?.businessUnitId||'');const [enabled,setEnabled]=useState(existing?.enabled??false);const [push,setPush]=useState(existing?.pushEnabled??false);const [seconds,setSeconds]=useState(String(existing?.scanSeconds??60));const [kinds,setKinds]=useState(existing?.categories||['over']);const [roles,setRoles]=useState(existing?.roles||['sale','manager','director']);
  const save=useMutation({mutationFn:()=>notificationApi<Policy>('/policies'+(existing?'/'+existing.id:''),existing?'PUT':'POST',{companyId:company,businessUnitId:unit||null,enabled,scanSeconds:Number(seconds),categories:kinds,roles,pushEnabled:push},existing?.version),onSuccess:r=>onSaved(r.id)});
  return <Stack gap={2}><TextField select label="Công ty thông báo" disabled={!!existing} value={company} onChange={e=>{setCompany(e.target.value);setUnit('');}}><MenuItem value="">Chọn công ty</MenuItem>{lookup.data?.companies.map(c=><MenuItem key={c.id} value={c.id}>{c.code}</MenuItem>)}</TextField><TextField select label="Đơn vị thông báo" value={unit} disabled={!!existing} onChange={e=>setUnit(e.target.value)}><MenuItem value="">Toàn công ty</MenuItem>{lookup.data?.units.filter(u=>u.companyId===company).map(u=><MenuItem key={u.id} value={u.id}>{u.name}</MenuItem>)}</TextField><TextField type="number" label="Kiểm tra mỗi (giây)" value={seconds} onChange={e=>setSeconds(e.target.value)} slotProps={{htmlInput:{min:30,max:3600}}}/><FormControlLabel label="Bật theo dõi tự động" control={<Checkbox checked={enabled} onChange={e=>setEnabled(e.target.checked)}/>}/><FormControlLabel label="Cho phép gửi thông báo tới thiết bị đã đăng ký" control={<Checkbox checked={push} onChange={e=>setPush(e.target.checked)}/>}/><CheckOptions title="Nhóm cảnh báo của chính sách" options={categories} values={kinds} onChange={setKinds}/><CheckOptions title="Ai có thể nhận cảnh báo" options={[['sale','Nhân viên phụ trách'],['manager','Quản lý công ty hoặc đơn vị'],['director','Giám đốc được cấp quyền']]} values={roles} onChange={setRoles}/><QueryState error={save.error}/><Stack direction="row" gap={1}><Button variant="contained" disabled={save.isPending||!company||!kinds.length||!roles.length} onClick={()=>save.mutate()}>Lưu chính sách thông báo</Button><Button onClick={onCancel}>Đóng chính sách</Button></Stack></Stack>;
}
