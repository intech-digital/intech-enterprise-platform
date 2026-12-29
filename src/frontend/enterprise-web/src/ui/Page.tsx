import { createContext, useContext, useState, type ReactNode } from 'react';
import { createPortal } from 'react-dom';
import { Box, Stack } from '@mui/material';

type Slots = { title: HTMLElement | null; actions: HTMLElement | null };
const HeaderSlots = createContext<Slots | null>(null);

/** One heading row: page title, data scope, actions. The scope keeps its place and focus while the page below it reloads. */
export function ScopedPage({ scope, children }: { scope?: ReactNode; children: ReactNode }) {
  const [title, setTitle] = useState<HTMLElement | null>(null);
  const [actions, setActions] = useState<HTMLElement | null>(null);
  return <HeaderSlots.Provider value={{ title, actions }}>
    <Stack direction="row" flexWrap="wrap" alignItems="center" columnGap={2} rowGap={1.25} sx={{ mb: 1.75, minWidth: 0, '&:not(:has(> :not(:empty)))': { display: 'none' } }}>
      <Box ref={setTitle} sx={{ flex: { xs: '1 1 100%', md: '1 1 200px' }, minWidth: 0, '&:empty': { display: 'none' } }}/>
      {scope}
      <Box ref={setActions} sx={{ minWidth: 0, maxWidth: '100%', '&:empty': { display: 'none' } }}/>
    </Stack>
    {children}
  </HeaderSlots.Provider>;
}
/** Pages outside a scoped module draw their own heading in place. */
export const PlainPage = ({ children }: { children: ReactNode }) => <HeaderSlots.Provider value={null}>{children}</HeaderSlots.Provider>;

export function HeaderLayout({ title, actions }: { title: ReactNode; actions?: ReactNode }) {
  const slots = useContext(HeaderSlots);
  if (slots) return <>{slots.title && createPortal(title, slots.title)}{slots.actions && actions && createPortal(actions, slots.actions)}</>;
  return <Stack direction={{ xs: 'column', sm: 'row' }} flexWrap="wrap" gap={1.25} justifyContent="space-between" alignItems={{ sm: 'center' }} sx={{ minWidth: 0 }}>
    <Box sx={{ minWidth: 0, flex: { sm: '1 1 180px' } }}>{title}</Box>{actions}
  </Stack>;
}
