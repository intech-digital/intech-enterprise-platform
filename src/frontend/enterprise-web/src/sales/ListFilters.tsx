import { classificationOptions } from './classification';
import { MenuItem, Stack, TextField } from '@mui/material';
import { useSearchParams } from 'react-router-dom';
import { useCatalogs, useLookups } from './api';

export default function ListFilters({ kind }: { kind: 'customers' | 'opportunities' }) {
  const [params, setParams] = useSearchParams(); const lookup = useLookups(); const catalogs = useCatalogs();
  const change = (key: string, value: string) => { const next = new URLSearchParams(params); if (value) next.set(key,value); else next.delete(key); if (key === 'companyId') { next.delete('businessUnitId'); next.delete('ownerId'); } next.set('page','1'); setParams(next); };
  const people = [...new Map((lookup.data?.people || []).filter(p => !params.get('companyId') || p.companyId === params.get('companyId')).map(p => [p.id,p])).values()];
  const options: { key: string; label: string; values: { id: string; name: string }[] }[] = [
    { key:'companyId', label:'Công ty', values:(lookup.data?.companies || []).map(c => ({id:c.id,name:c.code})) },
    { key:'businessUnitId', label:'Đơn vị kinh doanh', values:(lookup.data?.units || []).filter(u => !params.get('companyId') || u.companyId === params.get('companyId')) },
    { key:'ownerId', label:'Người phụ trách', values:people.map(p => ({id:p.id,name:p.displayName})) },
    ...(kind === 'customers' ? [ { key:'industry',label:'Lĩnh vực',values:(catalogs.data?.industries || []).map(s => ({id:s,name:s})) },{key:'region',label:'Khu vực',values:(catalogs.data?.regions || []).map(s => ({id:s,name:s}))} ] : [{key:'classification',label:'Phân loại',values:[...classificationOptions.map(o=>({id:o.value,name:o.label})),{id:'unclassified',name:'Chưa phân loại'}]},{key:'service',label:'Dịch vụ',values:(catalogs.data?.services || []).map(s => ({id:s,name:s}))}]),
  ];
  return <Stack direction="row" flexWrap="wrap" gap={1} mt={2}>{options.map(o => <TextField key={o.key} id={'list-filter-'+o.key} select label={o.label} value={params.get(o.key) || ''} sx={{minWidth:165,maxWidth:'100%'}} onChange={e => change(o.key,e.target.value)}><MenuItem value="">Tất cả</MenuItem>{o.values.map(v => <MenuItem key={v.id} value={v.id}>{v.name}</MenuItem>)}</TextField>)}{kind === 'opportunities' && [['closeFrom','Ngày chốt từ'],['closeTo','Ngày chốt đến']].map(([key,label]) => <TextField key={key} label={label} type="date" value={params.get(key)||''} slotProps={{inputLabel:{shrink:true}}} onChange={e => change(key,e.target.value)}/>)}</Stack>;
}
