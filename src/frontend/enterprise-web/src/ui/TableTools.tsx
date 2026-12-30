import { createContext, useContext, useState, type ReactNode } from 'react';
import { createPortal } from 'react-dom';
import { Box, Button, Checkbox, Divider, FormControlLabel, Menu, Radio, RadioGroup, Stack, SvgIcon, Typography } from '@mui/material';
import { setDensity, useDensity, type Density } from './preferences';

/** Row density, shared by the whole ERP, and the visible columns of one table. */
export function TableTools({ label, columns = [], hidden, onHidden, children }: {
  label?: string; columns?: { id: string; label: string }[]; hidden?: ReadonlySet<string>; onHidden?: (hidden: string[]) => void; children?: ReactNode;
}) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const density = useDensity();
  const visible = columns.filter(column => !hidden?.has(column.id)).length;
  return <>
    <Button size="small" color="inherit" aria-haspopup="menu" aria-expanded={Boolean(anchor)} aria-label={label ? 'Tùy chỉnh bảng ' + label : undefined} onClick={event => setAnchor(event.currentTarget)}
      startIcon={<SvgIcon sx={{ width: 16, height: 16 }}><path d="M4 5h16v14H4zM10 5v14M15 5v14" fill="none" stroke="currentColor" strokeWidth="1.7"/></SvgIcon>}
      sx={{ color: 'text.secondary', whiteSpace: 'nowrap', display: { xs: 'none', md: 'inline-flex' } }}>Tùy chỉnh bảng</Button>
    <Menu open={Boolean(anchor)} anchorEl={anchor} onClose={() => setAnchor(null)} slotProps={{ list: { 'aria-label': 'Tùy chỉnh bảng' } }}>
      <Box sx={{ px: 2, py: .5, minWidth: 210 }}>
        <Typography id="erp-density" variant="caption" color="text.secondary" fontWeight={600}>Mật độ dòng, áp dụng mọi bảng</Typography>
        <RadioGroup aria-labelledby="erp-density" value={density} onChange={(_, value) => setDensity(value as Density)}>
          <FormControlLabel value="standard" label="Tiêu chuẩn" control={<Radio size="small"/>}/>
          <FormControlLabel value="compact" label="Gọn" control={<Radio size="small"/>}/>
        </RadioGroup>
        {columns.length > 0 && <><Divider sx={{ my: .75 }}/>
          <Typography variant="caption" color="text.secondary" fontWeight={600}>Cột hiển thị</Typography>
          <Stack>{columns.map(column => <FormControlLabel key={column.id} label={column.label} control={<Checkbox size="small" checked={!hidden?.has(column.id)}
            disabled={visible === 1 && !hidden?.has(column.id)}
            onChange={event => onHidden?.(event.target.checked ? [...hidden ?? []].filter(id => id !== column.id) : [...hidden ?? [], column.id])}/>}/>)}</Stack></>}
        {children}
      </Box>
    </Menu>
  </>;
}

/** A card offers this place in its heading; the table inside puts its tools there instead of adding a row. */
const Slot = createContext<HTMLElement | null>(null);
export const TableToolsSlot = Slot.Provider;
export function InTableToolsSlot({ children }: { children: ReactNode }) {
  const slot = useContext(Slot);
  return slot && createPortal(children, slot);
}

export const readHidden = (key: string): string[] | undefined => {
  try { return (JSON.parse(window.localStorage.getItem('intech.erp.table.' + key) ?? '{}') as { hidden?: string[] }).hidden; } catch { return undefined; }
};
export const writeHidden = (key: string, hidden: string[]) => {
  try { window.localStorage.setItem('intech.erp.table.' + key, JSON.stringify({ hidden })); } catch { /* the choice still applies to this visit */ }
};
export const readWidths = (key: string): Record<string, number> => {
  try { return JSON.parse(window.localStorage.getItem('intech.erp.widths.' + key) ?? '{}') as Record<string, number>; } catch { return {}; }
};
export const writeWidths = (key: string, widths: Record<string, number>) => {
  try { window.localStorage.setItem('intech.erp.widths.' + key, JSON.stringify(widths)); } catch { /* the widths still apply to this visit */ }
};
