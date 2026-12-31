import { useId, type ReactNode } from 'react';
import { Box, ButtonBase, Divider, Paper, Stack, Tab, Tabs, Typography } from '@mui/material';
import { Link } from 'react-router-dom';
import { HeaderLayout } from './Page';
import { tones, type Tone } from './tokens';

export function PageHeader({ title, children, actions, status }: { title: string; children?: ReactNode; actions?: ReactNode; status?: ReactNode }) {
  return <HeaderLayout title={<Stack component="header" gap={.25} sx={{ minWidth: 0 }}>
      <Stack direction="row" gap={1.25} alignItems="center" flexWrap="wrap">
        <Typography component="h1" variant="h4" sx={{ overflowWrap: 'anywhere' }}>{title}</Typography>{status}
      </Stack>
      {children && <Typography component="div" variant="body2" color="text.secondary" sx={{ maxWidth: '78ch' }}>{children}</Typography>}
    </Stack>}
    actions={actions && <Stack direction="row" flexWrap="wrap" gap={1} sx={{ minWidth: 0, maxWidth: '100%' }}>{actions}</Stack>}/>;
}

export function Card({ title, icon, description, action, children, flush, dense, sx }: { title?: string; icon?: ReactNode; description?: ReactNode; action?: ReactNode; children: ReactNode; flush?: boolean; dense?: boolean; sx?: object }) {
  const id = useId();
  return <Paper component="section" aria-labelledby={title ? id : undefined} variant="outlined" sx={{ minWidth: 0, borderRadius: 2, ...(dense && { display: 'flex', flexDirection: 'column' }), ...sx }}>
    {(title || action) && <><Stack direction="row" justifyContent="space-between" alignItems="center" gap={1.5} flexWrap="wrap" sx={dense ? { px: 1.75, py: .5, minHeight: 40 } : { px: 2, py: 1.25, minHeight: 50 }}>
      <Box sx={{ minWidth: 0, ...(icon && { display: 'flex', alignItems: 'center', gap: 1.25, '& > svg': { color: 'primary.main' } }) }}>{icon}{title && <Typography id={id} component="h2" variant="h6">{title}</Typography>}
        {description && <Typography component="div" variant="body2" color="text.secondary">{description}</Typography>}</Box>
      {action}
    </Stack><Divider/></>}
    <Box sx={{ p: flush ? 0 : dense ? 1.75 : 2, ...(dense && { flex: 1, display: 'flex', flexDirection: 'column' }), ...(dense && !flush && { pt: 1, pb: 1.25 }), minWidth: 0 }}>{children}</Box>
  </Paper>;
}

/** One number and what it counts. With `to` or `onClick` it filters or opens the underlying list. `minor` is for supporting figures; `exact` is the unrounded value. */
export function StatTile({ label, value, hint, tone, to, onClick, selected, minor, exact }: { label: string; value: ReactNode; hint?: ReactNode; tone?: Tone; to?: string;
  onClick?: () => void; selected?: boolean; minor?: boolean; exact?: string }) {
  const interactive = to ? { component: Link, to } : onClick ? { onClick, 'aria-pressed': selected } : { role: 'group' };
  const Tile = (to || onClick ? ButtonBase : Box) as typeof ButtonBase;
  return <Tile {...interactive} aria-label={to || onClick ? undefined : label}
    sx={{ minWidth: 0, textAlign: 'left', display: 'flex', flexDirection: 'column', alignItems: 'stretch', justifyContent: 'flex-start', px: 1.75, py: minor ? 1.1 : 1.5, border: 1, borderColor: selected ? 'primary.main' : 'divider', borderRadius: 2,
      bgcolor: selected ? 'primary.light' : 'background.paper', ...((to || onClick) && { '&:hover': { borderColor: 'primary.main' }, '&:active': { bgcolor: 'action.hover' } }) }}>
    <Typography component="span" variant="body2" color="text.secondary" sx={{ display: 'flex', alignItems: 'baseline', gap: .75 }}>
      {tone && tone !== 'neutral' && <Box component="span" aria-hidden sx={{ width: 7, height: 7, borderRadius: '50%', bgcolor: tones[tone].fill, flex: 'none', transform: 'translateY(-1px)' }}/>}{label}</Typography>
    <Typography component="span" display="block" title={exact} sx={{ fontSize: minor ? 18 : 24, overflowWrap: 'anywhere', fontWeight: 700, lineHeight: 1.35, fontVariantNumeric: 'tabular-nums', letterSpacing: '-.02em',
      color: tone ? tones[tone].text : 'text.primary' }}>{typeof value === 'number' ? value.toLocaleString('vi-VN') : value}</Typography>
    {hint && <Typography component="span" variant="caption" color="text.secondary" display="block">{hint}</Typography>}
  </Tile>;
}

/** A list line whose whole width opens `to` or runs `onClick`. For lines that also hold their own buttons use `recordDetails` instead. */
export function LinkRow({ to, onClick, children, label, inset = 2, dense }: { to?: string; onClick?: () => void; children: ReactNode; label?: string; inset?: number; dense?: boolean }) {
  return <ButtonBase {...(to ? { component: Link, to } : { onClick })} aria-label={label} sx={{ width: '100%', minHeight: 44, display: 'flex', justifyContent: 'flex-start', alignItems: 'center', gap: 1.5, px: inset, py: dense ? .5 : 1, textAlign: 'left', color: 'inherit',
    font: 'inherit', transition: 'background-color 120ms ease', '&:hover': { bgcolor: 'action.hover' }, '&:active': { bgcolor: 'action.selected' }, '&.Mui-focusVisible': { outline: 2, outlineColor: 'primary.main', outlineOffset: -2 },
    '@media (prefers-reduced-motion: reduce)': { transition: 'none' } }}>{children}</ButtonBase>;
}

/** `columns` keeps every row full: that many tiles on a wide screen, half as many on a smaller one. */
export function TileGrid({ children, label, min = 165, columns }: { children: ReactNode; label: string; min?: number; columns?: 6 | 8 }) {
  return <Box component="section" aria-label={label} sx={{ display: 'grid', gap: 1.25,
    gridTemplateColumns: { xs: 'repeat(2,minmax(0,1fr))', sm: columns ? `repeat(${columns / 2},minmax(0,1fr))` : `repeat(auto-fit,minmax(${min}px,1fr))`,
      ...(columns && { xl: `repeat(${columns},minmax(0,1fr))` }) } }}>{children}</Box>;
}

/** Related commands kept together at the end of a toolbar, such as template, import and export. */
export function ToolbarGroup({ label, children }: { label: string; children: ReactNode }) {
  return <Stack role="group" aria-label={label} direction="row" flexWrap="wrap" alignItems="center" gap={1} sx={{ minWidth: 0, flex: { md: '1 1 auto' }, justifyContent: { md: 'flex-end' } }}>{children}</Stack>;
}

export function Facts({ items, columns = 220 }: { items: [string, ReactNode][]; columns?: number }) {
  return <Box component="dl" sx={{ m: 0, display: 'grid', columnGap: 3, rowGap: 1.25, gridTemplateColumns: { xs: 'repeat(2,minmax(0,1fr))', sm: `repeat(auto-fill,minmax(min(100%,${columns}px),1fr))` } }}>
    {items.map(([label, value]) => <Box key={label} sx={{ minWidth: 0 }}>
      <Typography component="dt" variant="body2" color="text.secondary">{label}</Typography>
      <Typography component="dd" sx={{ m: 0, mt: .2, fontWeight: 600, overflowWrap: 'anywhere' }}>{value ?? '—'}</Typography>
    </Box>)}
  </Box>;
}

export function RouteTabs({ items, value, label }: { items: { value: string; label: string; to: string }[]; value: string; label: string }) {
  return <Box sx={{ borderBottom: 1, borderColor: 'divider' }}><Tabs value={value} variant="scrollable" scrollButtons="auto" allowScrollButtonsMobile aria-label={label}>
    {items.map(item => <Tab key={item.value} value={item.value} label={item.label} component={Link} to={item.to}/>)}
  </Tabs></Box>;
}
