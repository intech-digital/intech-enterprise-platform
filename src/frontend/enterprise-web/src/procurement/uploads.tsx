import { Button, type ButtonProps } from '@mui/material';

const images = ['image/png', 'image/jpeg'];
export const fileTypes = [...images, 'application/pdf'];
export const maxFile = 3 * 1024 * 1024;

/** Phone photos are often larger than the server accepts. They are made smaller here; a PDF is never changed. */
export async function fitFile(file: File): Promise<File> {
  if (!fileTypes.includes(file.type)) throw new Error(file.name + ': chỉ nhận ảnh JPG, PNG hoặc PDF.');
  if (!file.size) throw new Error(file.name + ': tệp trống.');
  if (file.size <= maxFile) return file;
  if (!images.includes(file.type)) throw new Error(file.name + ': tệp PDF lớn hơn 3 MB. Hãy giảm dung lượng rồi tải lại.');
  const source = await createImageBitmap(file).catch(() => { throw new Error(file.name + ': không đọc được ảnh.'); });
  try {
    for (const side of [2600, 2000, 1500]) {
      const scale = Math.min(1, side / Math.max(source.width, source.height));
      const canvas = document.createElement('canvas');
      canvas.width = Math.round(source.width * scale);
      canvas.height = Math.round(source.height * scale);
      const context = canvas.getContext('2d');
      if (!context) break;
      context.fillStyle = '#fff';
      context.fillRect(0, 0, canvas.width, canvas.height);
      context.drawImage(source, 0, 0, canvas.width, canvas.height);
      const blob = await new Promise<Blob | null>(resolve => canvas.toBlob(resolve, 'image/jpeg', .85));
      if (blob && blob.size <= maxFile) return new File([blob], file.name.replace(/\.[^.]*$/, '') + '.jpg', { type: 'image/jpeg' });
    }
  } finally { source.close(); }
  throw new Error(file.name + ': không thu nhỏ được ảnh xuống dưới 3 MB.');
}

/** Opens the file picker, or the camera on a phone or tablet. The camera button is hidden on a computer, where it would only open the same picker. */
export function PickFiles({ camera, label, accept = fileTypes, multiple, pick, children, ...button }: Omit<ButtonProps, 'onClick'> & {
  camera?: boolean; label: string; accept?: string[]; multiple?: boolean; pick: (files: File[]) => void;
}) {
  return <Button component="label" variant="outlined" {...button} sx={{ whiteSpace: 'nowrap', ...(camera && { display: 'none', '@media (pointer: coarse)': { display: 'inline-flex' } }), ...button.sx }}>
    {children}
    <input type="file" hidden aria-label={label} accept={(camera ? images : accept).join(',')} capture={camera ? 'environment' : undefined} multiple={multiple && !camera} disabled={button.disabled}
      onChange={event => { const files = [...event.target.files ?? []]; event.target.value = ''; if (files.length) pick(files); }}/>
  </Button>;
}
