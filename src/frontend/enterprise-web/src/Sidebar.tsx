import { useEffect, useId, useRef, useState, type ReactNode } from 'react';
import { Link, type To } from 'react-router-dom';
import { Box, Chip, List, ListItemButton, ListItemText, Menu, MenuItem, Stack, Tooltip, Typography } from '@mui/material';
import { WorkspaceIcon } from './WorkspaceIcon';
import { useKept } from './ui/preferences';
import { color } from './ui/tokens';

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

const selectedStyle = { bgcolor: color.navActive, color: 'white', '& svg': { color: color.navAccent } };

export function Sidebar({ title, subtitle, sections, compact, onNavigate, sessionLinks, homeTo, footer }: {
  title: string; subtitle?: string; sections: SidebarSection[]; compact: boolean; onNavigate: () => void; sessionLinks?: ReactNode;
  homeTo?: To; footer?: string;
}) {
  const logo = <Box component="img" src="/intech-logo.png" alt="INTECH Group" sx={{ display: 'block', width: 138, maxWidth: '100%', height: 'auto', mb: compact ? 0 : 1.25 }}/>;
  return <Stack minHeight="100%" sx={{ p: 1.25, color: color.navText }}>
    <Box sx={{ px: compact ? 0 : 1, pt: .5, pb: 1.5, borderBottom: `1px solid ${color.navLine}` }}>
      {homeTo ? <Tooltip title="Tổng quan" disableHoverListener={!compact} placement="right" disableInteractive>
        <Box component={Link} to={homeTo} aria-label="Tổng quan" onClick={onNavigate}>{logo}</Box>
      </Tooltip> : logo}
      {!compact && <>
        <Typography fontSize={13.5} fontWeight={700} color="white">{title}</Typography>
        {subtitle && <Typography variant="caption" color={color.navMuted}>{subtitle}</Typography>}
      </>}
    </Box>
    <List component="div" sx={{ flex: 1 }}>
      {sections.map((section, index) => {
        const key = section.title ?? index;
        const items = compact && section.title && section.compactIcon
          ? [{ id: 'section-' + key, label: section.title, icon: section.compactIcon, children: section.items.flatMap(item => 'children' in item ? item.children : [item]) }]
          : section.items;
        return <Box key={key} sx={compact && index > 0 ? { borderTop: `1px solid ${color.navLine}`, mt: .5, pt: .5 } : undefined}>
          {!compact && section.title && <Typography sx={{ fontSize: 12, fontWeight: 600, color: color.navMuted, px: 1.25, pt: 1.25, pb: .25 }}>{section.title}</Typography>}
          {items.map(item => 'children' in item
            ? <SidebarBranch key={item.id} item={item} compact={compact} onNavigate={onNavigate}/>
            : <SidebarEntry key={item.id} item={item} compact={compact} onNavigate={onNavigate}/>)}
        </Box>;
      })}
    </List>
    {sessionLinks}
    {!compact && footer && <Typography variant="caption" sx={{ color: color.navMuted, px: 1, pt: 1.5, borderTop: `1px solid ${color.navLine}` }}>{footer}</Typography>}
  </Stack>;
}

function SidebarEntry({ item, compact, nested = false, onNavigate }: {
  item: SidebarLink; compact: boolean; nested?: boolean; onNavigate: () => void;
}) {
  const entry = useRef<HTMLAnchorElement>(null);
  useEffect(() => {
    // Bring the current page into view inside the menu only; the page itself does not move.
    const nav = item.active ? entry.current?.closest('nav') : undefined;
    if (!nav || !entry.current) return;
    const [box, row] = [nav.getBoundingClientRect(), entry.current.getBoundingClientRect()];
    if (row.top < box.top || row.bottom > box.bottom) nav.scrollTop += row.top - box.top - box.height / 2;
  }, [item.active]);
  const button = <ListItemButton ref={entry} component={Link} to={item.to} onClick={onNavigate}
    selected={item.active} aria-current={item.active ? 'page' : undefined} aria-label={compact ? item.label : undefined}
    sx={{ borderRadius: 1, px: compact ? .5 : 1.25, py: .25, gap: 1.1, mb: .25, minHeight: compact ? 40 : { xs: 44, lg: 34 },
      justifyContent: compact ? 'center' : undefined, ml: nested ? 1 : 0,
      '&:hover': { bgcolor: color.navHover, color: 'white' }, '&.Mui-selected, &.Mui-selected:hover': selectedStyle, '&.Mui-focusVisible': { outline: '2px solid ' + color.navAccent, outlineOffset: -2 } }}>
    <Box component="span" sx={{ position: 'relative', display: 'flex' }}>
      {item.icon}
      {compact && item.badge && <Box component="span" aria-label={item.badge.label} sx={{ position: 'absolute', top: -2, right: -3,
        bgcolor: 'error.main', width: 7, height: 7, borderRadius: '50%' }}/>}
    </Box>
    {!compact && <ListItemText primary={item.label} slotProps={{ primary: { fontSize: nested ? 13 : 13.5, fontWeight: item.active ? 600 : 500 } }}/>}
    {!compact && item.badge && <Chip size="small" color="error" label={item.badge.count} aria-label={item.badge.label} sx={{ height: 20 }}/>}
  </ListItemButton>;
  return compact ? <Tooltip title={item.badge ? item.label + ' · ' + item.badge.label : item.label} placement="right" disableInteractive describeChild>
    {button}
  </Tooltip> : button;
}

function SidebarBranch({ item, compact, onNavigate }: { item: SidebarGroup; compact: boolean; onNavigate: () => void }) {
  const id = useId();
  const [expanded, setExpanded] = useKept('menu:' + item.id, true);
  if (compact) return <SidebarMenu item={item} id={id} onNavigate={onNavigate}/>;
  return <Box>
    <ListItemButton component="button" type="button" aria-controls={id} aria-expanded={expanded} onClick={() => setExpanded(!expanded)}
      sx={{ width: '100%', px: 1.25, py: .25, gap: 1.1, mb: .25, minHeight: { xs: 44, lg: 34 }, '&:hover': { bgcolor: color.navHover }, '&.Mui-focusVisible': { outline: '2px solid ' + color.navAccent, outlineOffset: -2 }, color: 'inherit', borderRadius: 1 }}>
      {item.icon}<ListItemText primary={item.label} slotProps={{ primary: { fontSize: 13.5, fontWeight: 500 } }}/>
      <Box sx={{ display: 'flex', transform: expanded ? 'rotate(-90deg)' : 'rotate(90deg)' }}><WorkspaceIcon name="chevron"/></Box>
    </ListItemButton>
    <Box id={id} hidden={!expanded} sx={{ ml: 1.2, borderLeft: '1px solid ' + color.navLine }}>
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
          '&:hover': { bgcolor: color.navHover, color: 'white' }, '&.Mui-selected, &.Mui-selected:hover': selectedStyle }}>
        {item.icon}
      </ListItemButton>
    </Tooltip>
    <Menu anchorEl={anchor} open={open} onClose={() => setAnchor(null)} anchorOrigin={{ vertical: 'top', horizontal: 'right' }}
      transformOrigin={{ vertical: 'top', horizontal: 'left' }} slotProps={{ list: { id, 'aria-labelledby': id + '-button' } }}>
      {item.children.map(child => <MenuItem key={child.id} component={Link} to={child.to} selected={child.active}
        aria-current={child.active ? 'page' : undefined} onClick={() => { setAnchor(null); onNavigate(); }}
        sx={{ gap: 1, minHeight: 38, fontSize: 13 }}>{child.icon}{child.label}</MenuItem>)}
    </Menu>
  </>;
}
