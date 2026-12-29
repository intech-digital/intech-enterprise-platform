import { createContext, useCallback, useContext, useMemo, useState, type ReactNode } from 'react';
import { Alert, Box, Button, Dialog, DialogActions, DialogContent, DialogTitle, Skeleton, Snackbar, Stack, Typography } from '@mui/material';
import { tones, type Tone } from './tokens';

/** Text always accompanies the colour, so state never depends on colour alone. */
export function StatusIndicator({ tone, children }: { tone: Tone; children: ReactNode }) {
  return <Box component="span" sx={{ display: 'inline-flex', width: 'fit-content', alignItems: 'center', gap: .75, px: 1, py: .25, borderRadius: 1.25, whiteSpace: 'nowrap',
    fontSize: 12.5, fontWeight: 600, lineHeight: 1.5, color: tones[tone].text, bgcolor: tones[tone].soft }}>
    <Box component="span" aria-hidden sx={{ width: 6, height: 6, borderRadius: '50%', bgcolor: 'currentColor', flex: 'none' }}/>{children}
  </Box>;
}

export function EmptyState({ title, children, action }: { title: string; children?: ReactNode; action?: ReactNode }) {
  return <Stack alignItems="center" gap={.5} sx={{ px: 3, py: 3, textAlign: 'center' }}>
    <Box aria-hidden sx={{ color: 'text.secondary', opacity: .7, display: 'flex', mb: .25 }}>
      <svg width="28" height="28" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.4" strokeLinecap="round" strokeLinejoin="round"><path d="M4 13l3-8h10l3 8v6H4zM4 13h5l1 2.5h4l1-2.5h5"/></svg></Box>
    <Typography variant="body2" fontWeight={600}>{title}</Typography>
    {children && <Typography variant="body2" color="text.secondary" sx={{ maxWidth: 520 }}>{children}</Typography>}
    {action && <Box mt={1}>{action}</Box>}
  </Stack>;
}

/** Placeholder rows keep the table height while the first page loads. */
export function TableSkeleton({ rows = 6, label = 'Đang tải dữ liệu' }: { rows?: number; label?: string }) {
  return <Stack role="progressbar" aria-label={label} gap={1.5} sx={{ px: 2, py: 2 }}>
    {Array.from({ length: rows }, (_, index) => <Skeleton key={index} variant="rounded" height={18} width={index % 3 === 2 ? '72%' : index % 3 ? '88%' : '100%'}
      sx={{ '@media (prefers-reduced-motion: reduce)': { animation: 'none' } }}/>)}
  </Stack>;
}

export function ErrorState({ message, retry }: { message: string; retry?: () => unknown }) {
  return <Alert severity="error" action={retry && <Button color="inherit" size="small" onClick={() => { void retry(); }}>Thử lại</Button>}>{message}</Alert>;
}

export function ConfirmDialog({ open, title, children, confirmLabel, danger, busy, disabled, onConfirm, onClose, wide }: {
  open: boolean; title: string; children?: ReactNode; confirmLabel: string; danger?: boolean; busy?: boolean; disabled?: boolean; wide?: boolean;
  onConfirm: () => void; onClose: () => void;
}) {
  return <Dialog open={open} onClose={() => { if (!busy) onClose(); }} fullWidth maxWidth={wide ? 'md' : 'sm'} aria-labelledby="erp-confirm-title">
    <DialogTitle id="erp-confirm-title">{title}</DialogTitle>
    <DialogContent><Stack gap={1.5} sx={{ pt: .5 }}>{children}</Stack></DialogContent>
    <DialogActions>
      <Button onClick={onClose} disabled={busy}>Quay lại</Button>
      <Button variant="contained" color={danger ? 'error' : 'primary'} loading={busy} disabled={disabled} onClick={onConfirm}>{confirmLabel}</Button>
    </DialogActions>
  </Dialog>;
}

type Notify = (message: string, severity?: 'success' | 'error' | 'info') => void;
const ToastContext = createContext<Notify>(() => undefined);
export const useToast = () => useContext(ToastContext);

export function ToastProvider({ children }: { children: ReactNode }) {
  const [toast, setToast] = useState<{ message: string; severity: 'success' | 'error' | 'info'; key: number }>();
  const [open, setOpen] = useState(false);
  const notify = useCallback<Notify>((message, severity = 'success') => { setToast({ message, severity, key: Date.now() }); setOpen(true); }, []);
  const value = useMemo(() => notify, [notify]);
  return <ToastContext.Provider value={value}>{children}
    <Snackbar key={toast?.key} open={open} autoHideDuration={toast?.severity === 'error' ? 9000 : 4500} onClose={(_, reason) => { if (reason !== 'clickaway') setOpen(false); }}
      anchorOrigin={{ vertical: 'bottom', horizontal: 'right' }}>
      <Alert severity={toast?.severity ?? 'success'} variant="filled" onClose={() => setOpen(false)} role="status">{toast?.message}</Alert>
    </Snackbar>
  </ToastContext.Provider>;
}
