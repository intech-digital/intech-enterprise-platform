import { useEffect, useState, type ReactNode } from 'react';
import { Box, Button, ButtonBase, Dialog, DialogActions, DialogContent, DialogTitle, Typography } from '@mui/material';

export const isPreviewImage = (contentType: string) => contentType === 'image/png' || contentType === 'image/jpeg';

type PreviewProps = { src: string; alt: string; compact?: boolean };

export function ImagePreview(props: PreviewProps) {
  return <Preview key={props.src} {...props}/>;
}

function Preview({ src, alt, compact }: PreviewProps) {
  const [failed, setFailed] = useState(false);
  if (failed) return <Typography variant="caption" color="text.secondary" role="status">Không tải được ảnh xem trước.</Typography>;

  const image = <Box component="img" src={src} alt={alt} loading={compact ? 'lazy' : 'eager'} decoding="async"
    onError={() => setFailed(true)}
    sx={{
      display: 'block', maxWidth: '100%', width: compact ? 120 : 420, height: compact ? 64 : 'auto',
      maxHeight: compact ? 64 : 320, objectFit: 'contain', p: .5, border: 1, borderColor: 'divider',
      borderRadius: 1, bgcolor: 'background.paper',
    }}/>;
  return compact ? <EnlargeImage src={src} name={alt}>{image}</EnlargeImage> : image;
}

function EnlargeImage({ src, name, children }: { src: string; name: string; children: ReactNode }) {
  const [open, setOpen] = useState(false);
  return <>
    <ButtonBase type="button" aria-label={'Phóng to ' + name} onClick={() => setOpen(true)} sx={{ alignSelf: 'flex-start', borderRadius: 1 }}>
      {children}
    </ButtonBase>
    {open && <Dialog open onClose={() => setOpen(false)} aria-label={name} maxWidth="lg">
      <DialogTitle>{name}</DialogTitle>
      <DialogContent><Box component="img" src={src} alt={name}
        sx={{ display: 'block', maxWidth: '100%', maxHeight: '70vh', objectFit: 'contain' }}/></DialogContent>
      <DialogActions><Button onClick={() => setOpen(false)}>Đóng ảnh</Button></DialogActions>
    </Dialog>}
  </>;
}

export function LocalImagePreview({ file, alt }: { file: File | null; alt: string }) {
  return file && isPreviewImage(file.type) ? <LocalPreview file={file} alt={alt}/> : null;
}

function LocalPreview({ file, alt }: { file: File; alt: string }) {
  const [preview, setPreview] = useState<{ file: File; url: string }>();
  useEffect(() => {
    const url = URL.createObjectURL(file);
    setPreview({ file, url });
    return () => URL.revokeObjectURL(url);
  }, [file]);
  return preview?.file === file ? <ImagePreview src={preview.url} alt={alt}/> : null;
}
