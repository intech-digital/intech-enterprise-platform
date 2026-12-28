import { useId, useState, type ReactNode } from 'react';
import { Link, type To } from 'react-router-dom';
import { Box, Chip, List, ListItemButton, ListItemText, Menu, MenuItem, Stack, Tooltip, Typography } from '@mui/material';
import { WorkspaceIcon } from './WorkspaceIcon';

export interface SidebarLink {
  id: string;
  label: string;
  icon: ReactNode;
  to: To;
  active?: boolean;
  badge?: { count: number; label: string };
}
interface SidebarGroup {
  id: string;
  label: string;
  icon: ReactNode;
  children: SidebarLink[];
}
export interface SidebarSection {
  title?: string;
  items: (SidebarLink | SidebarGroup)[];
  compactIcon?: ReactNode;
}

const selectedStyle = { bgcolor: '#14312e', color: 'white', boxShadow: 'inset 3px 0 #2dd4bf', '& svg': { color: '#2dd4bf' } };

export function Sidebar({ title, subtitle, sections, compact, onNavigate, sessionLinks, homeTo, footer }: {
  title: string; subtitle?: string; sections: SidebarSection[]; compact: boolean; onNavigate: () => void; sessionLinks?: ReactNode;
  homeTo?: To; footer?: string;
}) {
  const logo = <Box component="img" src="/intech-logo.png" alt="INTECH Group" sx={{ width: 158, maxWidth: '100%', height: 'auto', mb: compact ? 0 : .5 }}/>;
  return <Stack minHeight="100%" sx={{ p: 1, color: '#d0dade' }}>
    <Box textAlign="center" sx={{ py: compact ? 1.25 : 1.5, borderBottom: '1px solid #233139' }}>
      {homeTo ? <Tooltip title="Tổng quan" disableHoverListener={!compact} placement="right" disableInteractive>
        <Box component={Link} to={homeTo} aria-label="Tổng quan" onClick={onNavigate}>{logo}</Box>
      </Tooltip> : logo}
      {!compact && <>
        <Typography fontSize={13} fontWeight={800} color="white">{title}</Typography>
        {subtitle && <Typography variant="caption" color="#a4b3ba">{subtitle}</Typography>}
      </>}
    </Box>
    <List component="div" sx={{ flex: 1 }}>
      {sections.map((section, index) => {
        const key = section.title ?? index;
        const items = compact && section.title && section.compactIcon
          ? [{ id: 'section-' + key, label: section.title, icon: section.compactIcon, children: section.items.flatMap(item => 'children' in item ? item.children : [item]) }]
          : section.items;
        return <Box key={key} sx={compact && index > 0 ? { borderTop: '1px solid #233139', mt: .5, pt: .5 } : undefined}>
          {!compact && section.title && <Typography sx={{ fontSize: 10, fontWeight: 700, letterSpacing: '.07em', color: '#b6c5ce',
            px: 1.25, pt: 1.5, pb: .6, textTransform: 'uppercase' }}>{section.title}</Typography>}
          {items.map(item => 'children' in item
            ? <SidebarBranch key={item.id} item={item} compact={compact} onNavigate={onNavigate}/>
            : <SidebarEntry key={item.id} item={item} compact={compact} onNavigate={onNavigate}/>)}
        </Box>;
      })}
    </List>
    {sessionLinks}
    {!compact && footer && <Typography variant="caption" sx={{ color: '#9baeb7', pt: 1.5, borderTop: '1px solid #233139' }}>{footer}</Typography>}
  </Stack>;
}

function SidebarEntry({ item, compact, nested = false, onNavigate }: {
  item: SidebarLink; compact: boolean; nested?: boolean; onNavigate: () => void;
}) {
  const button = <ListItemButton component={Link} to={item.to} onClick={onNavigate}
    selected={item.active} aria-current={item.active ? 'page' : undefined} aria-label={compact ? item.label : undefined}
    sx={{ borderRadius: 1, px: compact ? .5 : 1.25, py: .3, gap: .75, minHeight: compact ? 38 : 34,
      justifyContent: compact ? 'center' : undefined, ml: nested ? 1 : 0,
      '&:hover': { bgcolor: '#192a32', color: 'white' }, '&.Mui-selected, &.Mui-selected:hover': selectedStyle }}>
    <Box component="span" sx={{ position: 'relative', display: 'flex' }}>
      {item.icon}
      {compact && item.badge && <Box component="span" aria-label={item.badge.label} sx={{ position: 'absolute', top: -2, right: -3,
        bgcolor: 'error.main', width: 7, height: 7, borderRadius: '50%' }}/>}
    </Box>
    {!compact && <ListItemText primary={item.label} slotProps={{ primary: { fontSize: nested ? 12 : 13, fontWeight: 600 } }}/>}
    {!compact && item.badge && <Chip size="small" color="error" label={item.badge.count} aria-label={item.badge.label} sx={{ height: 20 }}/>}
  </ListItemButton>;
  return compact ? <Tooltip title={item.badge ? item.label + ' · ' + item.badge.label : item.label} placement="right" disableInteractive describeChild>
    {button}
  </Tooltip> : button;
}

function SidebarBranch({ item, compact, onNavigate }: { item: SidebarGroup; compact: boolean; onNavigate: () => void }) {
  const id = useId();
  const [expanded, setExpanded] = useState(true);
  if (compact) return <SidebarMenu item={item} id={id} onNavigate={onNavigate}/>;
  return <Box>
    <ListItemButton component="button" type="button" aria-controls={id} aria-expanded={expanded} onClick={() => setExpanded(!expanded)}
      sx={{ width: '100%', px: 1.25, py: .3, gap: .75, minHeight: 34, color: 'inherit', borderRadius: 1 }}>
      {item.icon}<ListItemText primary={item.label} slotProps={{ primary: { fontSize: 13, fontWeight: 600 } }}/>
      <Box sx={{ display: 'flex', transform: expanded ? 'rotate(-90deg)' : 'rotate(90deg)' }}><WorkspaceIcon name="chevron"/></Box>
    </ListItemButton>
    <Box id={id} hidden={!expanded} sx={{ ml: 1.2, borderLeft: '1px solid #264049' }}>
      {item.children.map(child => <SidebarEntry key={child.id} item={child} compact={false} nested onNavigate={onNavigate}/>)}
    </Box>
  </Box>;
}

function SidebarMenu({ item, id, onNavigate }: { item: SidebarGroup; id: string; onNavigate: () => void }) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const open = Boolean(anchor);
  return <>
    <Tooltip title={item.label} placement="right" disableInteractive>
      <ListItemButton component="button" type="button" id={id + '-button'} aria-label={item.label} aria-haspopup="menu"
        aria-expanded={open} aria-controls={open ? id : undefined} selected={item.children.some(child => child.active)}
        onClick={event => setAnchor(event.currentTarget)}
        sx={{ width: '100%', minHeight: 38, justifyContent: 'center', borderRadius: 1, color: 'inherit',
          '&:hover': { bgcolor: '#192a32', color: 'white' }, '&.Mui-selected, &.Mui-selected:hover': selectedStyle }}>
        {item.icon}
      </ListItemButton>
    </Tooltip>
    <Menu anchorEl={anchor} open={open} onClose={() => setAnchor(null)} anchorOrigin={{ vertical: 'top', horizontal: 'right' }}
      transformOrigin={{ vertical: 'top', horizontal: 'left' }} slotProps={{ list: { id, 'aria-labelledby': id + '-button' } }}>
      {item.children.map(child => <MenuItem key={child.id} component={Link} to={child.to} selected={child.active}
        aria-current={child.active ? 'page' : undefined} onClick={() => { setAnchor(null); onNavigate(); }}
        sx={{ gap: 1, minHeight: 36, fontSize: 13 }}>{child.icon}{child.label}</MenuItem>)}
    </Menu>
  </>;
}
