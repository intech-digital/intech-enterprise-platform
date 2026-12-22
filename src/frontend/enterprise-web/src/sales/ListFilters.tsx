import { classificationOptions } from './classification';
import { MenuItem, Stack, TextField } from '@mui/material';
import { useSearchParams } from 'react-router-dom';
import { useCatalogs, useLookups } from './api';

export default function ListFilters({ kind }: { kind: 'customer-scope' | 'opportunities' }) {
  const [params, setParams] = useSearchParams(); const lookup = useLookups(); const catalogs = useCatalogs();
  const change = (key: string, value: string) => { const next = new URLSearchParams(params); if (value) next.set(key,value); else next.delete(key); next.delete('page'); setParams(next); };
  const options: { key: string; label: string; values: { id: string; name: string }[] }[] = [
    { key:'businessUnitId', label:'Đơn vị kinh doanh', values:(lookup.data?.units || []).filter(u => !params.get('companyId') || u.companyId === params.get('companyId')) },
    ...(kind === 'opportunities' ? [{key:'classification',label:'Phân loại',values:[...classificationOptions.map(o=>({id:o.value,name:o.label})),{id:'unclassified',name:'Chưa phân loại'}]},{key:'service',label:'Dịch vụ',values:(catalogs.data?.services || []).map(s => ({id:s,name:s}))}] : []),
  ];
  return <Stack direction="row" flexWrap="wrap" gap={1}>{options.map(o => <TextField key={o.key} id={'list-filter-'+o.key} select label={o.label} value={params.get(o.key) || ''} sx={{minWidth:165,maxWidth:'100%'}} onChange={e => change(o.key,e.target.value)}><MenuItem value="">Tất cả</MenuItem>{o.values.map(v => <MenuItem key={v.id} value={v.id}>{v.name}</MenuItem>)}</TextField>)}{kind === 'opportunities' && [['closeFrom','Ngày chốt từ'],['closeTo','Ngày chốt đến']].map(([key,label]) => <TextField key={key} label={label} type="date" value={params.get(key)||''} slotProps={{inputLabel:{shrink:true}}} onChange={e => change(key,e.target.value)}/>)}</Stack>;
}
