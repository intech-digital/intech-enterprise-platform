import { useEffect, useRef, useState, type RefObject } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Link as RouterLink } from 'react-router-dom';
import {
  Alert, Box, Button, Checkbox, Chip, FormControlLabel, IconButton,
  MenuItem, Paper, Stack, TextField, Typography,
} from '@mui/material';
import { useSession } from '../../session';
import { WorkspaceIcon } from '../../WorkspaceIcon';
import { queryString, salesApi, useLookups, useSalesQuery } from '../api';
import type { Page } from '../contracts';
import { businessDate } from '../money';
import { DataTable, DetailLink, Heading, Pager, Panel, QueryState, useNames } from '../shared';

interface Summary { id: string; userId: string; companyId: string; text: string; consentedAt: string }
type Topic = 'projects' | 'alerts' | 'help' | 'feedback';
const topics: Record<Topic, string> = {
  projects: 'Dự án của tôi', alerts: 'Việc cần xử lý', help: 'Cách dùng phần mềm', feedback: 'Tôi đang gặp khó khăn',
};

function identifyTopic(message: string): Topic | null {
  const text = message.toLocaleLowerCase('vi').normalize('NFD').replace(/\p{M}/gu, '').replace(/đ/g, 'd');
  if (/kho khan|gop y|ban giam doc|\bbgd\b/.test(text)) return 'feedback';
  if (/canh bao|qua han|viec can|den han/.test(text)) return 'alerts';
  if (/cach|huong dan|tao co hoi|nhap co hoi/.test(text)) return 'help';
  if (/du an|co hoi/.test(text)) return 'projects';
  return null;
}

function AssistantConversation({ onNavigate }: { onNavigate?: () => void }) {
  const session = useSession();
  const owner = session.data?.user.id;
  const [topic, setTopic] = useState<Topic | null>(null);
  const [message, setMessage] = useState('');
  const [lastQuestion, setLastQuestion] = useState('');
  const [reviewing, setReviewing] = useState(false);
  const projects = useSalesQuery<Page<{ id: string; name: string }>>(['assistant-projects', owner],
    '/opportunities' + queryString({ ownerId: owner, activeOnly: true, size: 5 }), topic === 'projects' && !!owner);
  const alerts = useSalesQuery<Page<{ id: string; name: string; nextAction: string }>>(['assistant-alerts', owner],
    '/actions' + queryString({ ownerId: owner, kind: 'all', size: 5 }), topic === 'alerts' && !!owner);
  return <Stack gap={2}>
    <Stack direction="row" gap={1} justifyContent="space-between" flexWrap="wrap">
      <Button size="small" variant="outlined" onClick={() => setReviewing(!reviewing)}>Soạn bản gửi BGĐ</Button>
      <Button size="small" onClick={() => { setTopic(null); setMessage(''); setLastQuestion(''); setReviewing(false); }}>Trao đổi mới</Button>
    </Stack>
    {reviewing ? <SummaryForm onClose={() => setReviewing(false)}/> : <>
      <Box sx={{ bgcolor: '#f3f8f6', border: '1px solid', borderColor: '#dcebe5', p: { xs: 1.5, sm: 2 }, borderRadius: 2, minHeight: 155, overflowWrap: 'anywhere' }} aria-live="polite">
        {lastQuestion && <Typography variant="body2" mb={1.5} sx={{ bgcolor: '#dcefe8', color: 'primary.dark', ml: 'auto', width: 'fit-content', p: 1, borderRadius: 1.5 }}><strong>Bạn</strong> · {lastQuestion}</Typography>}
        {!topic && <Typography variant="body2">{lastQuestion ? 'Tôi có thể giúp bạn tra cứu dự án, việc cần xử lý và hướng dẫn sử dụng. Hãy chọn một chủ đề bên dưới.' : `Xin chào ${session.data?.user.displayName ?? 'bạn'}. Bạn muốn xem dự án, việc cần xử lý hay hướng dẫn sử dụng?`}</Typography>}
        {topic === 'projects' && <>
          <QueryState pending={projects.isPending} error={projects.error} retry={projects.refetch}/>
          {projects.data && <><Typography fontWeight={600}>{projects.data.total} cơ hội đang theo dõi do bạn phụ trách</Typography>
            {projects.data.items.map(row => <Box key={row.id}><DetailLink to={'/sales/opportunities/' + row.id} onNavigate={onNavigate}>{row.name}</DetailLink></Box>)}
            {!!projects.data.total && <Button component={RouterLink} to={'/sales/opportunities' + queryString({ ownerId: owner })} onClick={onNavigate}>Mở danh sách</Button>}
          </>}
        </>}
        {topic === 'alerts' && <>
          <QueryState pending={alerts.isPending} error={alerts.error} retry={alerts.refetch}/>
          {alerts.data && <><Typography fontWeight={600}>{alerts.data.total} cơ hội của bạn cần xử lý</Typography>
            {alerts.data.items.map(row => <Box key={row.id}><DetailLink to={'/sales/opportunities/' + row.id} onNavigate={onNavigate}>{row.name}</DetailLink>{row.nextAction && <Typography variant="caption" display="block">{row.nextAction}</Typography>}</Box>)}
            {!!alerts.data.total && <Button component={RouterLink} to={'/sales/alerts' + queryString({ ownerId: owner })} onClick={onNavigate}>Mở cảnh báo</Button>}
          </>}
        </>}
        {topic === 'help' && <>
          <Typography variant="body2">Vào Cơ hội &amp; chăm sóc, chọn Thêm cơ hội rồi điền thông tin tiếp nhận. Hệ thống tự giữ phần đang nhập. Chọn Tạo cơ hội khi đã điền đủ thông tin.</Typography>
          <Button component={RouterLink} to="/sales/opportunities" onClick={onNavigate}>Mở Cơ hội &amp; chăm sóc</Button>
        </>}
        {topic === 'feedback' && <Typography variant="body2">Dùng nút Soạn bản gửi BGĐ để trình bày khó khăn, xem lại nội dung và xác nhận chia sẻ với cấp quản trị trong phạm vi.</Typography>}
      </Box>
      <Stack direction="row" flexWrap="wrap" gap={.75} aria-label="Chủ đề tra cứu">
        {(Object.keys(topics) as Topic[]).map(value => <Chip key={value} label={topics[value]} aria-pressed={topic === value} variant={topic === value ? 'filled' : 'outlined'} color={topic === value ? 'primary' : 'default'} onClick={() => { setTopic(value); setLastQuestion(''); }}/>) }
      </Stack>
      <Stack component="form" direction="row" gap={1} onSubmit={event => {
        event.preventDefault();
        const text = message.trim();
        if (!text) return;
        setTopic(identifyTopic(text));
        setLastQuestion(text);
        setMessage('');
      }}>
        <TextField label="Hỏi trợ lý" fullWidth value={message} onChange={event => setMessage(event.target.value)} slotProps={{ htmlInput: { maxLength: 300 } }} sx={{ '& .MuiInputBase-root': { borderRadius: 2 } }}/>
        <Button variant="contained" color="success" type="submit" disabled={!message.trim()} sx={{ flexShrink: 0, whiteSpace: 'nowrap' }}>Tra cứu</Button>
      </Stack>
      <Typography variant="caption" color="text.secondary">Tra cứu nội bộ. Câu hỏi chỉ hiện trong cửa sổ này.</Typography>
    </>}
  </Stack>;
}

function SummaryForm({ onClose }: { onClose: () => void }) {
  const [summary, setSummary] = useState('');
  const [consent, setConsent] = useState(false);
  const [company, setCompany] = useState('');
  const [unit, setUnit] = useState('');
  const session = useSession();
  const lookup = useLookups();
  const cache = useQueryClient();
  const grants = session.data?.memberships ?? [];
  const director = session.data?.user.role === 'director';
  const wide = director || grants.some(grant => grant.companyId === company && !grant.businessUnitId);
  const companies = lookup.data?.companies.filter(row => director || grants.some(grant => grant.companyId === row.id));
  const units = lookup.data?.units.filter(row => row.companyId === company && (wide || grants.some(grant => grant.businessUnitId === row.id)));
  const canSend = !!company && (wide || !!unit) && consent && !!summary.trim();
  const send = useMutation({
    mutationFn: () => salesApi('/assistant/summaries', 'POST', { companyId: company, businessUnitId: unit || null, text: summary, consent }),
    onSuccess: async () => { setSummary(''); setConsent(false); await cache.invalidateQueries({ queryKey: ['sales', session.data?.user.id, 'care-summaries'] }); },
  });
  return <Stack component="form" gap={1.5} onSubmit={event => { event.preventDefault(); if (canSend && !send.isPending) send.mutate(); }}>
    <Typography variant="body2">Chỉ nội dung dưới đây được chia sẻ sau khi bạn xác nhận.</Typography>
    <QueryState error={lookup.error}/>
    <TextField select required label="Công ty nhận bản tóm tắt" value={company} disabled={send.isPending} onChange={event => { setCompany(event.target.value); setUnit(''); setConsent(false); }}>
      <MenuItem value="">Chọn công ty</MenuItem>{companies?.map(row => <MenuItem key={row.id} value={row.id}>{row.code}</MenuItem>)}
    </TextField>
    {!!units?.length && <TextField select required={!wide} label="Đơn vị nhận" value={unit} disabled={send.isPending} onChange={event => { setUnit(event.target.value); setConsent(false); }}>
      <MenuItem value="">{wide ? 'Toàn công ty' : 'Chọn đơn vị'}</MenuItem>{units.map(row => <MenuItem key={row.id} value={row.id}>{row.name}</MenuItem>)}
    </TextField>}
    <TextField required label="Bản tóm tắt đã duyệt" multiline minRows={3} value={summary} disabled={send.isPending} onChange={event => { setSummary(event.target.value); setConsent(false); }} slotProps={{ htmlInput: { maxLength: 3000 } }}/>
    <FormControlLabel label="Tôi đã xem nội dung và đồng ý chia sẻ bản tóm tắt với cấp quản trị trong phạm vi" control={<Checkbox checked={consent} disabled={send.isPending} onChange={event => setConsent(event.target.checked)}/>}/>
    <Stack direction="row" gap={1} flexWrap="wrap"><Button variant="contained" color="success" type="submit" disabled={!canSend || send.isPending}>Gửi bản tóm tắt đã duyệt</Button><Button onClick={onClose} disabled={send.isPending}>Quay lại</Button></Stack>
    <QueryState error={send.error}/>
    {send.isSuccess && <Alert severity="success">Bản tóm tắt đã được lưu.</Alert>}
  </Stack>;
}

function SummaryList({ personal = false }: { personal?: boolean }) {
  const [page, setPage] = useState(1);
  const names = useNames();
  const summaries = useSalesQuery<Page<Summary>>(['care-summaries', page], '/assistant/summaries' + queryString({ page, size: 20 }));
  return <Panel title={personal ? 'Bản tóm tắt được phép xem' : 'Chia sẻ đã được nhân viên duyệt'}>
    <QueryState pending={summaries.isPending} error={summaries.error} retry={summaries.refetch}/>
    {summaries.data && <>
      <DataTable label="Bản tóm tắt nhân sự" empty="Chưa có chia sẻ trong phạm vi của bạn." rows={summaries.data.items} columns={[
        { label: 'Ngày duyệt', render: row => businessDate(row.consentedAt) },
        { label: 'Người gửi', render: row => names.person(row.userId) },
        { label: 'Công ty', render: row => names.company(row.companyId) },
        { label: 'Nội dung', render: row => <Typography variant="body2" sx={{ whiteSpace: 'pre-wrap' }}>{row.text}</Typography> },
      ]}/>
      {summaries.data.total > 20 && <Pager page={page} size={20} total={summaries.data.total} onPage={setPage}/>}
    </>}
  </Panel>;
}

export function PersonnelCare() {
  return <Stack gap={2}><Heading title="Chăm sóc nhân sự" description="Xem các bản tóm tắt nhân viên đã duyệt chia sẻ."/><SummaryList/></Stack>;
}

type PanelPosition = { left: number; top: number };
const panelMargin = 8;
const clampPosition = ({ left, top }: PanelPosition, panel: HTMLElement): PanelPosition => ({
  left: Math.max(panelMargin, Math.min(left, document.documentElement.clientWidth - panel.offsetWidth - panelMargin)),
  top: Math.max(panelMargin, Math.min(top, document.documentElement.clientHeight - panel.offsetHeight - panelMargin)),
});
const moveKeys: Record<string, [number, number]> = {
  ArrowUp: [0, -1], ArrowRight: [1, 0], ArrowDown: [0, 1], ArrowLeft: [-1, 0],
};

export function AssistantWidget({ anchor, onClose }: { anchor: RefObject<HTMLElement | null>; onClose: (restoreFocus?: boolean) => void }) {
  const panel = useRef<HTMLElement>(null);
  const drag = useRef<{ pointer: number; offsetX: number; offsetY: number } | null>(null);
  const [position, setPosition] = useState<PanelPosition | null>(null);
  const [dragging, setDragging] = useState(false);
  const [anchorBottom, setAnchorBottom] = useState(0);
  useEffect(() => {
    const element = panel.current;
    if (!element) return;
    element.focus({ preventScroll: true });
    const fit = () => {
      setAnchorBottom(anchor.current?.getBoundingClientRect().bottom ?? 0);
      setPosition(current => {
        if (!current) return null;
        const next = clampPosition(current, element);
        return next.left === current.left && next.top === current.top ? current : next;
      });
    };
    window.addEventListener('resize', fit);
    const observer = new ResizeObserver(fit);
    observer.observe(element);
    if (anchor.current) observer.observe(anchor.current);
    return () => {
      window.removeEventListener('resize', fit);
      observer.disconnect();
    };
  }, [anchor]);
  return <Paper component="section" ref={panel} id="intech-assistant" tabIndex={-1}
    aria-labelledby="assistant-title" elevation={10} onKeyDown={event => {
      if (event.key !== 'Escape' || event.defaultPrevented) return;
      event.stopPropagation();
      onClose(true);
    }} style={position ? { top: position.top, left: position.left, right: 'auto' }
      : anchorBottom ? { top: anchorBottom + 8, maxHeight: `min(calc(100dvh - ${anchorBottom + 16}px), 690px)` } : undefined} sx={{
      position: 'fixed', top: { xs: 94, md: 74 }, right: { xs: 10, md: 20 }, zIndex: 12,
      width: { xs: 'min(calc(100% - 20px), 520px)', md: 'clamp(430px, 37vw, 620px)' },
      maxHeight: 'min(calc(100dvh - 104px), 690px)',
      display: 'flex', flexDirection: 'column', overflow: 'hidden', borderRadius: 2.5,
      border: '1px solid', borderColor: 'divider', outline: 0,
      '@keyframes revealAssistant': { from: { opacity: 0 }, to: { opacity: 1 } },
      animation: 'revealAssistant 140ms ease-out',
      '@media (prefers-reduced-motion: reduce)': { animation: 'none' },
    }}>
    <Stack direction="row" justifyContent="space-between" alignItems="center" gap={1}
      onPointerDown={event => {
        if (event.button !== 0 || !event.isPrimary || !panel.current ||
          (event.target instanceof Element && event.target.closest('button:not([data-assistant-move])'))) return;
        const bounds = panel.current.getBoundingClientRect();
        drag.current = { pointer: event.pointerId, offsetX: event.clientX - bounds.left, offsetY: event.clientY - bounds.top };
        event.currentTarget.setPointerCapture(event.pointerId);
        setDragging(true);
      }}
      onPointerMove={event => {
        const current = drag.current;
        if (!current || current.pointer !== event.pointerId || !panel.current) return;
        setPosition(clampPosition({ left: event.clientX - current.offsetX, top: event.clientY - current.offsetY }, panel.current));
      }}
      onLostPointerCapture={event => {
        if (drag.current?.pointer === event.pointerId) {
          drag.current = null;
          setDragging(false);
        }
      }}
      sx={{ background: 'linear-gradient(110deg, #112b34, #145045)', color: 'white', px: { xs: 1.25, sm: 1.5 }, py: .75,
        flexShrink: 0, cursor: dragging ? 'grabbing' : 'grab', touchAction: 'none', userSelect: 'none' }}>
      <Stack direction="row" gap={.75} alignItems="center">
        <Box sx={{ display: 'flex', p: .75, borderRadius: 1, bgcolor: '#ffffff24' }}><WorkspaceIcon name="chat"/></Box>
        <Typography id="assistant-title" component="h2" variant="h6">Trợ lý INTECH</Typography>
      </Stack>
      <Stack direction="row" spacing={.5}>
        <IconButton data-assistant-move color="inherit" aria-label="Di chuyển Trợ lý"
          title="Kéo tiêu đề để di chuyển. Dùng phím mũi tên hoặc Home để về vị trí ban đầu."
          sx={{ cursor: 'inherit' }} onDoubleClick={() => setPosition(null)} onKeyDown={event => {
            if (event.key === 'Home') {
              event.preventDefault();
              setPosition(null);
              return;
            }
            const move = moveKeys[event.key];
            if (!move || !panel.current) return;
            event.preventDefault();
            const bounds = panel.current.getBoundingClientRect();
            setPosition(clampPosition({ left: bounds.left + move[0] * 24, top: bounds.top + move[1] * 24 }, panel.current));
          }}><WorkspaceIcon name="move"/></IconButton>
        <IconButton onClick={() => onClose(true)} color="inherit" aria-label="Đóng"><WorkspaceIcon name="close"/></IconButton>
      </Stack>
    </Stack>
    <Box sx={{ overflowY: 'auto', overscrollBehavior: 'contain', p: { xs: 1.5, sm: 2 } }}>
      <AssistantConversation onNavigate={() => onClose()}/>
    </Box>
  </Paper>;
}

export default function Assistant() {
  return <Stack gap={2}><Heading title="Trợ lý INTECH"/><Panel><AssistantConversation/></Panel><SummaryList personal/></Stack>;
}
