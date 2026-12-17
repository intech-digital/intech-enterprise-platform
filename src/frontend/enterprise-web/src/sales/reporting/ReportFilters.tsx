import { MenuItem, Stack, TextField } from '@mui/material';
import { useSearchParams } from 'react-router-dom';
import { useLookups } from '../api';
import { vietnamToday } from '../money';

export default function ReportFilters() {
  const [params,setParams] = useSearchParams(); const lookup=useLookups(); const today=vietnamToday();
  const change=(key:string,value:string)=>{const next=new URLSearchParams(params);if(value)next.set(key,value);else next.delete(key);if(key==='companyId'){next.delete('businessUnitId');next.delete('ownerId');}setParams(next);};
  const people=[...new Map((lookup.data?.people || []).filter(p=>!params.get('companyId')||p.companyId===params.get('companyId')).map(p=>[p.id,p])).values()];
  return <Stack direction="row" gap={1} flexWrap="wrap" alignItems="center">
    <TextField id="report-month" label="Tháng kết quả" select value={String(Number(params.get('month')||today.slice(5,7)))} sx={{minWidth:140}} onChange={e=>change('month',e.target.value)}>{Array.from({length:12},(_,i)=><MenuItem key={i+1} value={String(i+1)}>Tháng {i+1}</MenuItem>)}</TextField>
    <TextField label="Năm kết quả" type="number" value={params.get('year')||today.slice(0,4)} sx={{width:125}} slotProps={{htmlInput:{min:2000,max:2200}}} onChange={e=>change('year',e.target.value)}/>
    <TextField id="report-company" label="Công ty" select value={params.get('companyId')||''} sx={{minWidth:140}} onChange={e=>change('companyId',e.target.value)}><MenuItem value="">Tất cả công ty</MenuItem>{lookup.data?.companies.map(c=><MenuItem key={c.id} value={c.id}>{c.code}</MenuItem>)}</TextField>
    <TextField id="report-unit" label="Đơn vị kinh doanh" select value={params.get('businessUnitId')||''} sx={{minWidth:180}} onChange={e=>change('businessUnitId',e.target.value)}><MenuItem value="">Tất cả đơn vị</MenuItem>{lookup.data?.units.filter(u=>!params.get('companyId')||u.companyId===params.get('companyId')).map(u=><MenuItem key={u.id} value={u.id}>{u.name}</MenuItem>)}</TextField>
    <TextField id="report-owner" label="Nhân viên" select value={params.get('ownerId')||''} sx={{minWidth:190,maxWidth:'100%'}} onChange={e=>change('ownerId',e.target.value)}><MenuItem value="">Tất cả nhân viên</MenuItem>{people.map(p=><MenuItem key={p.id} value={p.id}>{p.displayName}</MenuItem>)}</TextField>
  </Stack>;
}
