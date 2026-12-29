import { useEffect, useState } from 'react';
import { Alert, Box, Button, Dialog, DialogActions, DialogContent, DialogTitle, Skeleton } from '@mui/material';

/** Opens a PDF inside the ERP. The file is only read when someone asks for it, with the same access check as a download. */
export function PdfPreview({ name, load }: { name: string; load: () => Promise<Blob> }) {
  const [open, setOpen] = useState(false);
  return <>
    <Button size="small" onClick={() => setOpen(true)} aria-label={'Xem trước ' + name} sx={{ alignSelf: 'flex-start' }}>Xem trước</Button>
    {open && <PdfDialog name={name} load={load} close={() => setOpen(false)}/>}
  </>;
}

function PdfDialog({ name, load, close }: { name: string; load: () => Promise<Blob>; close: () => void }) {
  const [url, setUrl] = useState('');
  const [failed, setFailed] = useState(false);
  const [read] = useState(() => load);
  useEffect(() => {
    let current = true, href = '';
    read().then(file => {
      if (!current) return;
      href = URL.createObjectURL(new Blob([file], { type: 'application/pdf' }));
      setUrl(href);
    }, () => { if (current) setFailed(true); });
    return () => { current = false; if (href) URL.revokeObjectURL(href); };
  }, [read]);
  return <Dialog open fullWidth maxWidth="lg" onClose={close} aria-label={name}>
    <DialogTitle sx={{ overflowWrap: 'anywhere' }}>{name}</DialogTitle>
    <DialogContent dividers sx={{ p: 0, height: '76vh' }}>
      {failed ? <Alert severity="error" sx={{ m: 2 }}>Không mở được tệp. Hãy thử tải về.</Alert>
        : url ? <Box component="iframe" src={url} title={name} sx={{ display: 'block', width: '100%', height: '100%', border: 0 }}/>
          : <Skeleton variant="rectangular" height="100%"/>}
    </DialogContent>
    <DialogActions><Button onClick={close}>Đóng xem trước</Button></DialogActions>
  </Dialog>;
}
