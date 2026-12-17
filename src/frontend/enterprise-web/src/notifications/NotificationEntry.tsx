import {Badge,Button,SvgIcon} from '@mui/material';
import {Link} from 'react-router-dom';
import {useNotificationQuery} from './api';

export default function NotificationEntry(){
  const count=useNotificationQuery<{count:number}>(['unread-count'],'/unread-count',true,5000);
  return <Button component={Link} to="/notifications" aria-label={'Thông báo, '+(count.data?.count??0)+' chưa đọc'} sx={{gap:1,minWidth:40}}><Badge badgeContent={count.data?.count??0} color="error"><SvgIcon viewBox="0 0 24 24"><path d="M6 9a6 6 0 0 1 12 0v7l2 2H4l2-2V9m4 12h4" fill="none" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round"/></SvgIcon></Badge><span>Thông báo</span></Button>;
}
