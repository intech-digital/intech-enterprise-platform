import { useId, type ReactNode } from 'react';
import { Box, Drawer, GlobalStyles, IconButton, Stack, SvgIcon, Typography } from '@mui/material';

export function DetailDrawer({ title, subtitle, badge, open, close, wide, workspace, printable, footer, navigation, children }: {
  title: string; subtitle?: string; badge?: ReactNode; open: boolean; close: () => void; wide?: boolean; workspace?: boolean; printable?: boolean;
  footer?: ReactNode; navigation?: ReactNode; children: ReactNode;
}) {
  const id = useId();
  return <Drawer anchor="right" open={open} onClose={close} slotProps={{ backdrop: { sx: { bgcolor: 'rgba(15, 23, 42, .34)' } },
    root: { className: printable ? 'procurement-print-drawer' : undefined }, paper: {
    role: 'dialog', 'aria-modal': true, 'aria-labelledby': id, sx: { width: { xs: '100%', sm: navigation || workspace ? '100%' : wide ? 860 : 620,
        md: workspace ? 1360 : navigation ? 1040 : wide ? 860 : 620 },
      '--erp-sticky-top': navigation ? '0px' : subtitle ? '71px' : '59px', maxWidth: { sm: navigation ? '100vw' : '92vw', md: '94vw' }, bgcolor: 'background.default', ...(navigation && { overflow: 'hidden' }) },
  } }}>
    {printable && open && <GlobalStyles styles={{ '@media print': {
      'body': { overflow: 'visible !important' },
      'body > :not(.procurement-print-drawer)': { display: 'none !important' },
      '.procurement-print-drawer, .procurement-print-drawer .MuiDrawer-paper': {
        position: 'static', width: '100%', maxWidth: 'none', overflow: 'visible', boxShadow: 'none', background: 'white',
      },
      '.procurement-print-drawer .MuiBackdrop-root, .procurement-print-drawer .no-print, .procurement-print-drawer button': { display: 'none' },
    } }}/>}
    <Stack component="header" direction="row" gap={1} justifyContent="space-between" alignItems="flex-start"
      sx={{ position: 'sticky', top: 0, zIndex: 4, px: { xs: 2, md: 3 }, py: 1.5, bgcolor: 'background.paper', borderBottom: 1, borderColor: 'divider' }}>
      <Box>
        <Stack direction="row" alignItems="center" gap={1} flexWrap="wrap">
          <Typography component="h2" id={id} variant="h6" fontWeight={800} sx={{ overflowWrap: 'anywhere' }}>{title}</Typography>{badge}
        </Stack>
        {subtitle && <Typography variant="body2" color="text.secondary">{subtitle}</Typography>}
      </Box>
      <IconButton aria-label="Đóng chi tiết" onClick={close}><SvgIcon aria-hidden sx={{ width: 20, height: 20 }}><path d="M6 6l12 12M18 6 6 18" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round"/></SvgIcon></IconButton>
    </Stack>
    {navigation ? <Box sx={{ display: 'grid', gridTemplateColumns: { xs: 'minmax(0,1fr)', md: '214px minmax(0,1fr)' },
      gridTemplateRows: { xs: 'auto minmax(0,1fr)', md: 'minmax(0,1fr)' }, flex: 1, minHeight: 0 }}>
      <Box sx={{ overflow: 'auto', bgcolor: 'background.paper', borderColor: 'divider', borderBottom: { xs: 1, md: 0 },
        borderRight: { md: 1 } }}>{navigation}</Box>
      <Stack gap={2} sx={{ overflow: 'auto', p: { xs: 2, md: 3 }, minWidth: 0, minHeight: 0 }}>{children}</Stack>
    </Box> : <Stack gap={2} sx={{ px: { xs: 2, md: 3 }, py: 2, minWidth: 0 }}>{children}</Stack>}
    {footer && <Stack component="footer" className="no-print" direction="row" flexWrap="wrap" gap={1.5} justifyContent="flex-end"
      sx={{ position: 'sticky', bottom: 0, mt: 'auto', px: { xs: 2, md: 3 }, py: 1.5, bgcolor: 'background.paper', borderTop: 1, borderColor: 'divider' }}>
      {footer}
    </Stack>}
  </Drawer>;
}
