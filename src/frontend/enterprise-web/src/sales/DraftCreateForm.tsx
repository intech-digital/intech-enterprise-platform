import { useState } from 'react';
import { Box, Button, Stack } from '@mui/material';
import { useQueryClient } from '@tanstack/react-query';
import { Fields, QueryState, type FieldSpec } from './shared';
import { useDraftSession } from './opportunities/DraftSession';

type Values = Record<string, string>;

export default function DraftCreateForm({ initial, fields, base, label, submit, parentVersion, onSaved, onClose }: {
  initial: Values;
  fields: FieldSpec[] | ((values: Values) => FieldSpec[]);
  base: string;
  label: string;
  submit: string;
  parentVersion?: number;
  onSaved: () => void;
  onClose?: () => void;
}) {
  const [values, setValues] = useState(initial);
  const [pending, setPending] = useState(false);
  const [error, setError] = useState<Error | null>(null);
  const cache = useQueryClient();
  const draft = useDraftSession(values, setValues, true, { base, label, linkDraft: parentVersion == null });

  const run = async (action: () => Promise<void>) => {
    setPending(true);
    setError(null);
    try { await action(); }
    catch (reason) { setError(reason instanceof Error ? reason : new Error('Không lưu được dữ liệu')); }
    finally { setPending(false); }
  };

  return <Stack component="form" gap={2} onSubmit={event => {
    event.preventDefault();
    if (!draft.ready || pending) return;
    void run(async () => {
      await draft.promote({ parentVersion }, parentVersion != null);
      await cache.invalidateQueries({ queryKey: ['sales'] });
      onSaved();
    });
  }}>
    {draft.ui}
    {draft.ready && <Box component="fieldset" disabled={pending} sx={{ border: 0, p: 0, m: 0, minWidth: 0 }}>
      <Fields specs={typeof fields === 'function' ? fields(values) : fields} values={values} onChange={(key, value) =>
        setValues(old => ({ ...old, [key]: value, ...(key === 'companyId' ? { businessUnitId: '' } : {}) }))}/>
    </Box>}
    <QueryState error={error}/>
    <Stack direction="row" gap={1} flexWrap="wrap">
      {draft.ready && <Button type="submit" variant="contained" color="success" disabled={pending}>{pending ? 'Đang lưu…' : submit}</Button>}
      {onClose && <Button type="button" disabled={pending} onClick={() => {
        if (!draft.dirty) { onClose(); return; }
        void run(async () => { await draft.save(); onClose(); });
      }}>Đóng biểu mẫu {label}</Button>}
    </Stack>
  </Stack>;
}
