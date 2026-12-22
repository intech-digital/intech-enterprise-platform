import { useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Link as RouterLink } from 'react-router-dom';
import {
  Alert, Box, Button, Checkbox, Chip, Dialog, DialogContent, DialogTitle, FormControlLabel,
  MenuItem, Stack, TextField, Typography,
} from '@mui/material';
import { useSession } from '../../session';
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
  return <Stack gap={1.5}>
    <Stack direction="row" gap={1} justifyContent="flex-end" flexWrap="wrap">
      <Button size="small" variant="outlined" onClick={() => setReviewing(!reviewing)}>Soạn bản gửi BGĐ</Button>
      <Button size="small" onClick={() => { setTopic(null); setMessage(''); setLastQuestion(''); setReviewing(false); }}>Trao đổi mới</Button>
    </Stack>
    {reviewing ? <SummaryForm onClose={() => setReviewing(false)}/> : <>
      <Box sx={{ bgcolor: 'background.default', border: '1px solid', borderColor: 'divider', p: 1.5, borderRadius: 1, minHeight: 135 }} aria-live="polite">
        {lastQuestion && <Typography variant="body2" mb={1} sx={{ overflowWrap: 'anywhere' }}><strong>Bạn:</strong> {lastQuestion}</Typography>}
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
      <Stack direction="row" flexWrap="wrap" gap={.5}>
        {(Object.keys(topics) as Topic[]).map(value => <Chip key={value} label={topics[value]} variant={topic === value ? 'filled' : 'outlined'} color={topic === value ? 'primary' : 'default'} onClick={() => { setTopic(value); setLastQuestion(''); }}/>) }
      </Stack>
      <Stack component="form" direction="row" gap={1} onSubmit={event => {
        event.preventDefault();
        const text = message.trim();
        if (!text) return;
        setTopic(identifyTopic(text));
        setLastQuestion(text);
        setMessage('');
      }}>
        <TextField label="Hỏi trợ lý" fullWidth value={message} onChange={event => setMessage(event.target.value)} slotProps={{ htmlInput: { maxLength: 300 } }}/>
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

export function AssistantWidget({ onClose }: { onClose: () => void }) {
  return <Dialog open onClose={onClose} aria-labelledby="assistant-dialog-title" slotProps={{ paper: { sx: {
    position: 'absolute', bottom: { xs: 8, sm: 20 }, right: { xs: 8, sm: 20 }, m: 0,
    maxWidth: 470, width: 'calc(100% - 16px)', maxHeight: 'calc(100% - 24px)',
  } } }}>
    <Stack direction="row" justifyContent="space-between" alignItems="center" gap={1} sx={{ bgcolor: '#111d25', color: 'white', px: 2, py: 1 }}>
      <DialogTitle id="assistant-dialog-title" sx={{ p: 0 }}>Trợ lý INTECH</DialogTitle>
      <Button onClick={onClose} color="inherit" variant="outlined">Đóng</Button>
    </Stack>
    <DialogContent sx={{ '&.MuiDialogContent-root': { p: 1.5 } }}><AssistantConversation onNavigate={onClose}/></DialogContent>
  </Dialog>;
}

export default function Assistant() {
  return <Stack gap={2}><Heading title="Trợ lý INTECH"/><Panel><AssistantConversation/></Panel><SummaryList personal/></Stack>;
}
