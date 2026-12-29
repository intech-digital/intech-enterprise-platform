import { Badge, IconButton, SvgIcon, Tooltip } from '@mui/material';
import { Link } from 'react-router-dom';
import { useNotificationQuery } from './api';

export default function NotificationEntry() {
  const count = useNotificationQuery<{ count: number }>(['unread-count'], '/unread-count', true, 5000).data?.count ?? 0;
  return <Tooltip title="Thông báo"><IconButton component={Link} to="/notifications" aria-label={`Thông báo, ${count > 99 ? '99+' : count} chưa đọc`} sx={{ color: 'text.primary' }}>
    <Badge badgeContent={count} color="error" max={99} overlap="circular" sx={{ '& .MuiBadge-badge': { fontSize: 10.5, height: 17, minWidth: 17, px: .5 } }}>
      <SvgIcon viewBox="0 0 24 24" sx={{ width: 21, height: 21 }}><path d="M6 9a6 6 0 0 1 12 0v7l2 2H4l2-2V9m4 12h4" fill="none" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round"/></SvgIcon>
    </Badge></IconButton></Tooltip>;
}
