import { useState } from 'react';
import { useMutation } from '@tanstack/react-query';
import { Button, MenuItem, Stack, TextField, Typography } from '@mui/material';
import { salesApi } from '../api';
import { Panel, QueryState } from '../shared';

export default function SnapshotExport() {
  const [resource,setResource]=useState('opportunities'); const [page,setPage]=useState(1);
  const download=useMutation({mutationFn:async()=>{
    const data=await salesApi<{total:number}>('/transfer/snapshot?resource='+resource+'&page='+page+'&size=25');
    const url=URL.createObjectURL(new Blob([JSON.stringify(data,null,2)],{type:'application/json'})); const a=document.createElement('a');a.href=url;a.download=`intech-sales-${resource}-page-${page}.json`;a.click();URL.revokeObjectURL(url);return data;
  }});
  return <Panel title="Xuất dữ liệu kinh doanh và lịch sử"><Typography variant="body2" mb={2}>Bản chụp schemaVersion2 theo từng nhóm và trang, gồm hồ sơ lưu trữ, lịch sử, các lần báo giá/chăm sóc và metadata tệp. Giá trị tiền giữ dạng chuỗi chính xác. Không chứa mật khẩu hoặc nội dung tệp; không dùng để nhập lại bằng biểu mẫu khách hàng bên dưới.</Typography><Stack direction="row" gap={1} flexWrap="wrap" alignItems="center"><TextField id="snapshot-resource" select label="Nhóm dữ liệu xuất" value={resource} sx={{minWidth:200}} onChange={e=>{setResource(e.target.value);setPage(1);download.reset();}}>{[['customers','Khách hàng'],['opportunities','Cơ hội và lịch sử'],['targets','Chỉ tiêu']].map(([id,name])=><MenuItem key={id} value={id}>{name}</MenuItem>)}</TextField><Button disabled={page===1||download.isPending} onClick={()=>{setPage(p=>p-1);download.reset();}}>Trang trước</Button><Typography>Trang {page} · 25 hồ sơ</Typography><Button disabled={download.isPending||(download.data!=null&&page*25>=download.data.total)} onClick={()=>{setPage(p=>p+1);download.reset();}}>Trang sau</Button><Button variant="outlined" disabled={download.isPending} onClick={()=>download.mutate()}>Xuất nhóm dữ liệu JSON</Button></Stack><QueryState error={download.error}/>{download.isSuccess&&<Typography role="status" mt={1}>Đã xuất trang {page} trong tổng số {download.data.total} hồ sơ.</Typography>}</Panel>;
}
