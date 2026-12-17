import { opportunityPayload } from './OpportunityEditor';
import { useCallback, useEffect, useRef, useState } from 'react';
import { useBlocker, useSearchParams } from 'react-router-dom';
import { Alert, Button, Dialog, DialogActions, DialogContent, DialogTitle, Stack, Typography } from '@mui/material';
import { CoreError } from '../../core-api';
import { salesApi, salesError } from '../api';
import { businessDate } from '../money';

export interface DraftView { id:string; fields:Record<string,string>; version:number; updatedAt:string; promotedOpportunityId:string|null; discarded:boolean }
export function useDraftSession(values:Record<string,string>, restore:(v:Record<string,string>)=>void, enabled:boolean) {
  const [params,setParams]=useSearchParams();const requested=params.get('draft');
  const latest=useRef(values);latest.current=values;const restoreRef=useRef(restore);restoreRef.current=restore;const identity=useRef<{id:string;version:number}|null>(null);
  const saved=useRef(JSON.stringify(values));const conflict=useRef(false);const flight=useRef<Promise<DraftView|null>|null>(null);const mounted=useRef(true);
  const [online,setOnline]=useState(navigator.onLine);const [ready,setReady]=useState(!requested);const [saving,setSaving]=useState(false);const [error,setError]=useState<Error|null>(null);const [lastSaved,setLastSaved]=useState('');const [tick,setTick]=useState(0);const [dirty,setDirty]=useState(false);
  useEffect(()=>{mounted.current=true;return()=>{mounted.current=false;};},[]);
  useEffect(()=>{if(!enabled||!requested||identity.current)return;let active=true;salesApi<DraftView>('/drafts/'+requested).then(d=>{if(!active)return;if(d.promotedOpportunityId||d.discarded)throw new Error('Bản nháp đã kết thúc. Mở danh sách bản nháp để tiếp tục.');identity.current={id:d.id,version:d.version};saved.current=JSON.stringify(d.fields);restoreRef.current(d.fields);setLastSaved(d.updatedAt);setReady(true);}).catch(e=>{if(active)setError(e instanceof Error?e:new Error());});return()=>{active=false;};},[enabled,requested]);
  const save=useCallback(async():Promise<DraftView|null>=>{
    if(!enabled||!ready)return null;if(conflict.current)throw new Error('Bản nháp bị xung đột. Đối chiếu bản trên máy chủ trước khi lưu tiếp.');
    if(flight.current){await flight.current;return save();}
    const fields={...latest.current};const hash=JSON.stringify(fields);if(hash===saved.current)return null;
    setSaving(true);setError(null);
    const promise=(async()=>{try{
      const current=identity.current;const d=await salesApi<DraftView>('/drafts'+(current?'/'+current.id:''),current?'PUT':'POST',{companyId:fields.companyId||null,businessUnitId:fields.businessUnitId||null,fields},current?.version);
      identity.current={id:d.id,version:d.version};saved.current=hash;if(mounted.current){setLastSaved(d.updatedAt);setDirty(JSON.stringify(latest.current)!==hash);if(!current){setParams(old=>{const next=new URLSearchParams(old);next.set('draft',d.id);return next;},{replace:true});}}return d;
    }catch(e){const err=e instanceof Error?e:new Error('Không lưu được bản nháp');if(err instanceof CoreError&&err.status===412)conflict.current=true;if(mounted.current)setError(err);throw err;}finally{flight.current=null;if(mounted.current)setSaving(false);}})();flight.current=promise;const result=await promise;
    if(mounted.current&&JSON.stringify(latest.current)!==saved.current)return await save()??result;return result;
  },[enabled,ready,setParams]);
  useEffect(()=>{if(!enabled||!ready)return;const changed=JSON.stringify(values)!==saved.current;setDirty(changed);if(!changed||conflict.current)return;const timer=setTimeout(()=>{void save().catch(()=>{});},1000);return()=>clearTimeout(timer);},[values,enabled,ready,save,tick]);
  useEffect(()=>{const connected=()=>{setOnline(true);setTick(t=>t+1);};const disconnected=()=>setOnline(false);window.addEventListener('online',connected);window.addEventListener('offline',disconnected);return()=>{window.removeEventListener('online',connected);window.removeEventListener('offline',disconnected);};},[]);
  useEffect(()=>{if(!enabled||!dirty)return;const warn=(event:BeforeUnloadEvent)=>{event.preventDefault();event.returnValue='';};window.addEventListener('beforeunload',warn);return()=>window.removeEventListener('beforeunload',warn);},[enabled,dirty]);
  const blocker=useBlocker(({currentLocation,nextLocation})=>enabled&&JSON.stringify(latest.current)!==saved.current&&currentLocation.pathname!==nextLocation.pathname);
  const promote=async()=>{await save();const current=identity.current;if(!current)throw new Error('Lưu bản nháp trước khi tiếp nhận');const result=await salesApi<{id:string}>('/opportunities','POST',{...opportunityPayload(latest.current),draftId:current.id},current.version);saved.current=JSON.stringify(latest.current);setDirty(false);return result;};
  const reload=async()=>{if(!identity.current)return;const d=await salesApi<DraftView>('/drafts/'+identity.current.id);if(!window.confirm('Nạp bản trên máy chủ sẽ thay nội dung đang nhập. Bạn đã đối chiếu hoặc sao chép phần cần giữ?'))return;identity.current={id:d.id,version:d.version};saved.current=JSON.stringify(d.fields);conflict.current=false;restoreRef.current(d.fields);setError(null);setDirty(false);setLastSaved(d.updatedAt);};
  return {ready,saving,dirty,save,promote,markClean:()=>{saved.current=JSON.stringify(latest.current);setDirty(false);},ui:enabled&&<Stack gap={1}><Typography role="status" variant="body2" color={error?'error.main':'text.secondary'}>{!online?'Mất mạng — nội dung mới chỉ còn trong trang này':saving?'Đang lưu bản nháp…':dirty?'Chưa lưu lên máy chủ — giữ trang này mở':lastSaved?'Đã lưu bản nháp · '+businessDate(lastSaved)+' '+new Date(lastSaved).toLocaleTimeString('vi-VN'):'Nhập nội dung để tự lưu bản nháp'}</Typography>{error&&<Alert severity="error">{salesError(error)} {conflict.current?<Button onClick={()=>{void reload().catch(e=>setError(e as Error));}}>Nạp bản máy chủ sau đối chiếu</Button>:<Button onClick={()=>{void save().catch(()=>{});}}>Thử lưu lại</Button>}</Alert>}<Dialog open={blocker.state==='blocked'}><DialogTitle>Nội dung chưa được lưu lên máy chủ</DialogTitle><DialogContent>Ở lại để lưu. Rời trang lúc này có thể mất phần nội dung chưa được máy chủ xác nhận.</DialogContent><DialogActions><Button onClick={()=>blocker.reset?.()}>Ở lại</Button><Button color="error" onClick={()=>blocker.proceed?.()}>Rời trang, bỏ phần chưa lưu</Button></DialogActions></Dialog></Stack>};
}
