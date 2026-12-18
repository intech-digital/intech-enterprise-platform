import { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useBlocker, useSearchParams } from 'react-router-dom';
import { Alert, Button, Dialog, DialogActions, DialogContent, DialogTitle, Stack, Typography } from '@mui/material';
import { CoreError } from '../../core-api';
import { queryString, salesApi, salesError } from '../api';

export interface DraftView {
  id: string;
  fields: Record<string, string>;
  version: number;
  updatedAt: string;
  promotedOpportunityId: string | null;
  discarded: boolean;
}

type Fields = Record<string, string>;
const signature = (fields: Fields) => JSON.stringify(Object.keys(fields).sort().map(key => [key, fields[key]]));
const payload = (fields: Fields) => ({ companyId: fields.companyId || null, businessUnitId: fields.businessUnitId || null, fields });
const transient = (error: Error) => error instanceof TypeError || error.name === 'TimeoutError' || error instanceof CoreError && (error.status === 429 || error.status >= 500);

function creationId() {
  const bytes = crypto.getRandomValues(new Uint8Array(16));
  bytes[6] = (bytes[6] & 0x0f) | 0x40;
  bytes[8] = (bytes[8] & 0x3f) | 0x80;
  const hex = Array.from(bytes, value => value.toString(16).padStart(2, '0')).join('');
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
}

export function useDraftSession(values: Fields, restore: (fields: Fields) => void, enabled: boolean) {
  const [params, setParams] = useSearchParams();
  const requested = params.get('draft');
  const fresh = params.has('fresh');
  const company = params.get('companyId');
  const unit = params.get('businessUnitId');
  const initial = useRef(values);
  const latest = useRef(values);
  latest.current = values;
  const restoreRef = useRef(restore);
  restoreRef.current = restore;
  const identity = useRef<DraftView | null>(null);
  const firstWrite = useRef<{ key: string; fields: Fields } | null>(null);
  const confirmed = useRef(signature(values));
  const conflict = useRef(false);
  const flight = useRef<Promise<DraftView | null> | null>(null);
  const mounted = useRef(true);
  const finished = useRef(false);
  const promoting = useRef(false);
  const discarding = useRef(false);
  const leaving = useRef(false);
  const [ready, setReady] = useState(!enabled || fresh && !requested);
  const [saving, setSaving] = useState(false);
  const [online, setOnline] = useState(navigator.onLine);
  const [error, setError] = useState<Error | null>(null);
  const [savedAt, setSavedAt] = useState('');
  const [restored, setRestored] = useState(false);
  const [retryLoad, setRetryLoad] = useState(0);
  const [discard, setDiscard] = useState(false);
  const [retry, setRetry] = useState(0);
  const currentSignature = signature(values);
  const dirty = enabled && ready && (currentSignature !== confirmed.current || firstWrite.current != null);

  useEffect(() => { mounted.current = true; return () => { mounted.current = false; }; }, []);

  useEffect(() => {
    if (!enabled || identity.current || (fresh && !requested)) return;
    let active = true;
    const path = requested ? '/drafts/' + requested : '/drafts/latest' + queryString({ companyId: company, businessUnitId: unit });
    void salesApi<DraftView | undefined>(path, 'GET', undefined, undefined, AbortSignal.timeout(15000)).then(draft => {
      if (!active) return;
      if (draft?.promotedOpportunityId || draft?.discarded) throw new Error('Bản nháp đã kết thúc.');
      if (draft) {
        const fields = { ...initial.current, ...draft.fields };
        identity.current = draft;
        confirmed.current = signature(fields);
        latest.current = fields;
        restoreRef.current(fields);
        setSavedAt(draft.updatedAt);
        setRestored(true);
        if (!requested) setParams(old => {
          const next = new URLSearchParams(old);
          next.set('draft', draft.id);
          return next;
        }, { replace: true });
      }
      setError(null);
      setReady(true);
    }).catch((reason: unknown) => { if (active) setError(reason instanceof Error ? reason : new Error('Không mở được bản nháp')); });
    return () => { active = false; };
  }, [company, enabled, fresh, requested, retryLoad, setParams, unit]);

  const save = useCallback(async (): Promise<DraftView | null> => {
    if (!enabled || !ready || finished.current || discarding.current) return identity.current;
    if (conflict.current) throw new Error('Hãy đối chiếu bản nháp trên máy chủ trước khi lưu tiếp.');
    if (!navigator.onLine) throw new TypeError('Mất kết nối');
    if (flight.current) return flight.current;
    const operation = async () => {
      while (signature(latest.current) !== confirmed.current || firstWrite.current) {
        const current = identity.current;
        const fields = { ...latest.current };
        if (!current && !firstWrite.current) firstWrite.current = { key: creationId(), fields };
        const creation = current ? null : firstWrite.current;
        const sent = creation?.fields ?? fields;
        let result: DraftView;
        try {
          result = current
            ? await salesApi<DraftView>('/drafts/' + current.id, 'PUT', payload(sent), current.version, AbortSignal.timeout(15000))
            : await salesApi<DraftView>('/drafts', 'POST', { ...payload(sent), creationId: creation!.key }, undefined, AbortSignal.timeout(15000));
        } catch (reason) {
          // A rejected request never created a draft. An interrupted response may have committed.
          if (creation && reason instanceof CoreError && [400, 401, 403].includes(reason.status)) firstWrite.current = null;
          throw reason;
        }
        identity.current = result;
        firstWrite.current = null;
        confirmed.current = signature(sent);
        if (mounted.current) {
          setSavedAt(result.updatedAt);
          if (!current && !leaving.current) setParams(old => {
            const next = new URLSearchParams(old);
            next.set('draft', result.id);
            return next;
          }, { replace: true });
        }
      }
      return identity.current;
    };
    setSaving(true);
    setError(null);
    const request = operation().catch((reason: unknown) => {
      const failure = reason instanceof Error ? reason : new Error('Không lưu được bản nháp');
      if (failure instanceof CoreError && [409, 412].includes(failure.status)) conflict.current = true;
      if (mounted.current) setError(failure);
      throw failure;
    }).finally(() => {
      flight.current = null;
      if (mounted.current) setSaving(false);
    });
    flight.current = request;
    return request;
  }, [enabled, ready, setParams]);

  useEffect(() => {
    if (!dirty || !online || error || conflict.current || promoting.current) return;
    const timeout = window.setTimeout(() => { void save().catch(() => {}); }, 1000);
    return () => window.clearTimeout(timeout);
  }, [currentSignature, dirty, error, online, save]);

  useEffect(() => {
    if (!dirty || !online || !error || !transient(error) || retry >= 3) return;
    const timeout = window.setTimeout(() => {
      setRetry(count => count + 1);
      void save().catch(() => {});
    }, 1500 * 2 ** retry);
    return () => window.clearTimeout(timeout);
  }, [dirty, error, online, retry, save]);

  useEffect(() => {
    const connected = () => { setOnline(true); setRetry(0); };
    const disconnected = () => setOnline(false);
    window.addEventListener('online', connected);
    window.addEventListener('offline', disconnected);
    return () => { window.removeEventListener('online', connected); window.removeEventListener('offline', disconnected); };
  }, []);

  useEffect(() => {
    if (!dirty && !saving) return;
    const warn = (event: BeforeUnloadEvent) => { event.preventDefault(); event.returnValue = ''; };
    window.addEventListener('beforeunload', warn);
    return () => window.removeEventListener('beforeunload', warn);
  }, [dirty, saving]);

  const blocker = useBlocker(({ currentLocation, nextLocation }) => {
    if (!enabled || finished.current) return false;
    if (currentLocation.pathname === nextLocation.pathname) {
      const next = new URLSearchParams(nextLocation.search);
      if (next.get('draft') === identity.current?.id || nextLocation.search === currentLocation.search) return false;
    }
    const shouldFlush = promoting.current || discarding.current || Boolean(flight.current) || firstWrite.current != null || signature(latest.current) !== confirmed.current;
    leaving.current = shouldFlush;
    return shouldFlush;
  });
  const [leaveError, setLeaveError] = useState<Error | null>(null);
  useEffect(() => {
    if (blocker.state !== 'blocked' || promoting.current || discarding.current) return;
    let active = true;
    void save().then(() => { if (active) blocker.proceed(); }).catch((reason: unknown) => {
      if (active) setLeaveError(reason instanceof Error ? reason : new Error('Không lưu được bản nháp'));
    });
    return () => { active = false; };
  }, [blocker, save]);

  const markClean = () => { finished.current = true; confirmed.current = signature(latest.current); };
  const promote = async () => {
    if (promoting.current) return;
    promoting.current = true;
    try {
      const current = await save();
      if (!current) throw new Error('Nhập thông tin cơ hội trước khi tiếp nhận.');
      await salesApi('/drafts/' + current.id + '/promote', 'POST', {}, current.version, AbortSignal.timeout(20000));
      markClean();
    } finally { promoting.current = false; }
  };
  const reload = async () => {
    const id = identity.current?.id ?? firstWrite.current?.key;
    if (!id || !window.confirm('Nạp bản máy chủ sẽ thay phần đang nhập. Bạn đã sao chép nội dung cần giữ?')) return;
    const draft = await salesApi<DraftView>('/drafts/' + id);
    if (draft.discarded || draft.promotedOpportunityId) throw new Error('Bản nháp đã kết thúc.');
    const fields = { ...initial.current, ...draft.fields };
    identity.current = draft;
    firstWrite.current = null;
    latest.current = fields;
    confirmed.current = signature(fields);
    conflict.current = false;
    restoreRef.current(fields);
    setSavedAt(draft.updatedAt);
    setError(null);
  };
  const changeDraft = () => {
    const next = new URLSearchParams(params);
    next.delete('draft');
    next.set('fresh', creationId());
    setParams(next);
  };
  const ui = enabled && <Stack gap={1}>
    <Typography role="status" variant="body2" color={error ? 'error.main' : 'text.secondary'}>
      {!ready ? error ? 'Chưa mở được bản nháp' : 'Đang tìm bản đang nhập…'
        : !online ? 'Mất mạng — thay đổi mới chưa được lưu'
        : saving ? 'Đang lưu bản nháp…'
        : conflict.current ? 'Có thay đổi từ phiên khác'
        : error ? 'Không thể lưu thay đổi mới'
        : dirty ? 'Đang chờ tự lưu…'
        : savedAt ? 'Đã lưu bản nháp lúc ' + new Date(savedAt).toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' })
        : 'Thay đổi sẽ được lưu tự động'}
    </Typography>
    {restored && <Typography variant="caption">Đã khôi phục bản đang nhập.</Typography>}
    {error && <Alert severity="error">{salesError(error)} {conflict.current
      ? <Button onClick={() => { void reload().catch(setError); }}>Nạp bản máy chủ sau đối chiếu</Button>
      : <Button onClick={() => { if (ready) { setRetry(0); void save().catch(() => {}); } else setRetryLoad(n => n + 1); }}>Thử lại</Button>}</Alert>}
    {(restored || requested || savedAt || !ready && error) && <Stack direction="row" flexWrap="wrap" gap={1}>
      <Button component={Link} to="/sales/drafts">Chọn bản nháp khác</Button>
      {(!fresh || requested) && <Button onClick={changeDraft}>Tạo bản mới</Button>}
      {identity.current && <Button color="error" disabled={saving} onClick={() => setDiscard(true)}>Bỏ bản nháp</Button>}
    </Stack>}
    <Dialog open={discard} onClose={() => setDiscard(false)}>
      <DialogTitle>Bỏ bản nháp?</DialogTitle>
      <DialogContent>Dữ liệu đang nhập trong bản nháp này sẽ bị bỏ.</DialogContent>
      <DialogActions>
        <Button onClick={() => setDiscard(false)}>Giữ lại</Button>
        <Button color="error" disabled={saving} onClick={() => {
          const current = identity.current;
          if (!current || flight.current || discarding.current) return;
          discarding.current = true;
          setSaving(true);
          void salesApi('/drafts/' + current.id, 'DELETE', undefined, current.version).then(() => {
            markClean();
            changeDraft();
          }).catch((reason: unknown) => {
            if (reason instanceof CoreError && reason.status === 412) conflict.current = true;
            setError(reason instanceof Error ? reason : new Error('Không bỏ được bản nháp'));
          }).finally(() => { discarding.current = false; setSaving(false); setDiscard(false); });
        }}>Xác nhận bỏ</Button>
      </DialogActions>
    </Dialog>
    <Dialog open={blocker.state === 'blocked' && Boolean(leaveError)}>
      <DialogTitle>Chưa lưu được thay đổi mới</DialogTitle>
      <DialogContent>{salesError(leaveError)} Nội dung vẫn còn trong biểu mẫu.</DialogContent>
      <DialogActions>
        <Button onClick={() => { leaving.current = false; setLeaveError(null); blocker.reset?.(); }}>Ở lại</Button>
        <Button color="error" onClick={() => { setLeaveError(null); blocker.proceed?.(); }}>Rời trang, bỏ phần chưa lưu</Button>
      </DialogActions>
    </Dialog>
  </Stack>;
  return { ready, ui, save, promote, markClean };
}
