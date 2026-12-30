import { useMemo, useState } from 'react';
import { Alert, Box, Button, ButtonBase, Checkbox, Dialog, DialogActions, DialogContent, DialogTitle, MenuItem, Stack, Table, TableBody, TableCell, TableHead, TableRow, TextField, Typography } from '@mui/material';
import { EmptyState, tones } from '../ui';
import type { Outcome, Project } from './api';
import { number, Pagination, Pending } from './shared';
import { useNormCommand } from './NormDialogs';
import { Figures } from './NormWorkspace';
import { columnOf, fixLabel, groupCodes, groupPaths, isNewCode, isOtherUnit, issuesByLine, issueText, plain, unclassified, unitKey, type CodeGroup, type NormContent, type NormIssue, type NormLine } from './normModel';

/** What to do about each problem that has a clear next step. */
const advice: Record<string, string> = {
  missing_code: 'Bấm Chọn mã để tìm trong thư viện, hoặc nhập mã mới.', missing_unit: 'Điền đơn vị tính cho từng dòng, hoặc chọn nhiều dòng rồi Sửa hàng loạt.',
  unknown_unit: 'Bấm Tạo mã là dùng được ngay, không cần duyệt. Đơn vị tính mới được tạo cùng mã.',
  unit_mismatch: 'Đổi sang ĐVT đang dùng nếu ghi nhầm. Nếu đúng là quy cách đóng gói khác, tạo mã riêng cho ĐVT này.', library_unit_mismatch: 'Đổi sang ĐVT của thư viện nếu ghi nhầm. Nếu đúng là quy cách đóng gói khác, tạo mã riêng cho ĐVT này.',
  ambiguous_material: 'Danh mục có nhiều vật tư cùng mã và đơn vị. Bấm vào ô mã để chọn đúng vật tư.',
  unknown_material: 'Bấm Tạo mã là dùng được ngay, không cần duyệt. Các dòng cùng mã và ĐVT dùng chung một mã.',
  code_pending: 'Mã đã được đề nghị trước đây. Có thể tạo luôn, không cần chờ duyệt.',
  code_name_conflict: 'Được phép trình duyệt. Kiểm tra lại nếu các dòng thực ra là hai vật tư khác nhau.',
  code_specification_conflict: 'Được phép trình duyệt. Mỗi dòng giữ quy cách riêng.', code_unit_conflict: 'Được phép trình duyệt. Khối lượng khác đơn vị không được cộng chung.',
  text_quantity: 'Được phép trình duyệt. Giá trị là chữ, ví dụ Lot, không cộng vào tổng và không tính hạn mức.', missing_quantity: 'Được phép trình duyệt. Dòng không có hạn mức mua.',
};
const order = ['unknown_material', 'unknown_unit', 'code_pending', 'library_unit_mismatch', 'unit_mismatch', 'ambiguous_material', 'missing_code', 'missing_unit'];
const rank = (code: string) => order.indexOf(code) < 0 ? order.length : order.indexOf(code);
const size = 100;
const codeKey = (line: NormLine) => line.code.trim().toUpperCase() + '|' + unitKey(line.unit);

/** Problems by kind on the left, the lines they affect on the right. New codes and errors stop submission; notes do not. */
export function NormCheck({ content, issues, show, showCode, create, fix }: {
  content: NormContent; issues: NormIssue[]; show?: (key: string, column: string) => void; showCode?: (code: string) => void;
  /** Opens the window that creates codes. */ create?: () => void; /** Settles one problem for the given lines at once. */ fix?: (keys: string[], issue: NormIssue) => void;
}) {
  const [chosen, choose] = useState('');
  const [merged, merge] = useState(true);
  const [offset, page] = useState(0);
  const lines = useMemo(() => new Map(content.lines.map(line => [line.key, line])), [content.lines]);
  const paths = useMemo(() => groupPaths(content.groups), [content.groups]);
  const kinds = useMemo(() => {
    const map = new Map<string, NormIssue[]>();
    for (const issue of issues) map.set(issue.severity + issue.code, [...map.get(issue.severity + issue.code) ?? [], issue]);
    return [...map].map(([id, rows]) => ({ id, code: rows[0].code, part: isNewCode(rows[0]) ? 0 : rows[0].severity === 'error' ? 1 : 2, rows, lines: new Set(rows.map(row => row.key ?? 'row' + row.row)).size,
      codes: new Set(rows.flatMap(row => { const line = row.key ? lines.get(row.key) : undefined; return line?.code ? [codeKey(line)] : []; })).size }))
      .sort((a, b) => a.part - b.part || rank(a.code) - rank(b.code));
  }, [issues, lines]);
  if (!issues.length) return <Box sx={{ p: 3 }}><Alert severity="success">Không còn gì cần xử lý. Bản này trình duyệt được.</Alert></Box>;
  const kind = kinds.find(item => item.id === chosen) ?? kinds[0];
  const mergeable = kind.codes > 0 && kind.codes < kind.rows.length;
  const detail = (issue: NormIssue) => issue.value && !isNewCode(issue) && !issue.code.startsWith('code_') ? issue.value : null;
  const detailed = kind.rows.some(detail);
  const rows = !(mergeable && merged) ? kind.rows.map(issue => ({ issue, keys: issue.key ? [issue.key] : [] }))
    : [...kind.rows.reduce((map, issue) => { const line = issue.key ? lines.get(issue.key) : undefined; const id = line?.code ? codeKey(line) : issue.key ?? String(issue.row);
      const known = map.get(id); if (known) known.keys.push(issue.key!); else map.set(id, { issue, keys: issue.key ? [issue.key] : [] }); return map; }, new Map<string, { issue: NormIssue; keys: string[] }>()).values()];
  const partTones = ['warning', 'danger', 'neutral'] as const;
  const part = (at: 0 | 1 | 2, title: string) => { const own = kinds.filter(item => item.part === at); return own.length > 0 && <Box component="li" sx={{ listStyle: 'none' }}>
    <Typography component="h3" sx={{ fontSize: 12.5, fontWeight: 700, color: tones[partTones[at]].text, px: 1, pt: 1, pb: .5 }}>{title}</Typography>
    <Box component="ul" sx={{ m: 0, p: 0, listStyle: 'none' }}>{own.map(item => <Box component="li" key={item.id}><ButtonBase aria-current={item === kind || undefined} onClick={() => { choose(item.id); page(0); }}
      sx={{ width: '100%', display: 'flex', alignItems: 'flex-start', gap: 1, textAlign: 'left', px: 1, py: .875, borderRadius: 1, bgcolor: item === kind ? 'primary.light' : undefined, '&:hover': { bgcolor: item === kind ? 'primary.light' : 'action.hover' } }}>
      <Box aria-hidden component="span" sx={{ width: 7, height: 7, mt: .75, borderRadius: '50%', flex: 'none', bgcolor: tones[partTones[at]].fill }}/>
      <Box component="span" sx={{ flex: 1, minWidth: 0 }}><Typography component="span" display="block" variant="body2" fontWeight={600}>{issueText[item.code] ?? item.code}</Typography>
        <Typography component="span" display="block" variant="caption" color="text.secondary">{number(item.lines)} dòng{item.codes > 0 && item.codes < item.lines && ' · ' + number(item.codes) + ' mã'}</Typography></Box>
    </ButtonBase></Box>)}</Box></Box>; };
  return <Box sx={{ display: 'flex', flexDirection: { xs: 'column', md: 'row' }, flex: 1, minHeight: 0, minWidth: 0 }}>
    <Box component="ul" aria-label="Loại vấn đề" sx={{ m: 0, p: .75, width: { md: 300 }, maxHeight: { xs: 220, md: 'none' }, flex: 'none', overflow: 'auto', borderRight: { md: 1 }, borderBottom: { xs: 1, md: 0 }, borderColor: { xs: 'divider', md: 'divider' } }}>
      {part(0, 'Mã mới, cần tạo trước khi trình duyệt')}{part(1, 'Cần sửa trước khi trình duyệt')}{part(2, 'Lưu ý, không chặn trình duyệt')}</Box>
    <Stack sx={{ flex: 1, minWidth: 0, minHeight: 0 }}>
      <Stack direction="row" alignItems="center" flexWrap="wrap" gap={1} sx={{ px: 1.5, py: 1, borderBottom: 1, borderColor: 'divider' }}>
        <Box sx={{ flex: '1 1 320px', minWidth: 0 }}><Typography component="h4" variant="subtitle2">{issueText[kind.code] ?? kind.code}: {number(kind.lines)} dòng{kind.codes > 0 && ', ' + number(kind.codes) + ' mã khác nhau'}</Typography>
          {advice[kind.code] && <Typography variant="body2" color="text.secondary">{advice[kind.code]}</Typography>}</Box>
        {mergeable && <Button size="small" onClick={() => { merge(!merged); page(0); }}>{merged ? 'Xem từng dòng' : 'Gộp theo mã'}</Button>}
        {create && (isNewCode(kind.rows[0]) || isOtherUnit(kind.rows[0])) && <Button size="small" variant={kind.part ? 'outlined' : 'contained'} onClick={create}>{kind.part ? 'Tạo mã riêng…' : 'Tạo mã mới…'}</Button>}
      </Stack>
      <Box sx={{ overflow: 'auto', flex: 1, minHeight: 0 }} role="region" tabIndex={0} aria-label="Dòng bị ảnh hưởng"><Table size="small" stickyHeader aria-label="Dòng bị ảnh hưởng">
        <TableHead><TableRow>{[mergeable && merged ? 'Số dòng' : 'Hàng Excel', 'Mã vật tư', 'Nội dung', 'ĐVT', 'Hạng mục', ...(detailed ? ['Giá trị'] : []), ...(show ? [''] : [])].map((label, index) => <TableCell key={index} align={index ? undefined : 'right'} sx={{ whiteSpace: 'nowrap' }}>{label}</TableCell>)}</TableRow></TableHead>
        <TableBody>{rows.slice(offset, offset + size).map(({ issue, keys }, index) => { const count = keys.length; const line = issue.key ? lines.get(issue.key) : undefined; return <TableRow key={index} hover sx={{ '& td': { verticalAlign: 'middle' } }}>
          <TableCell align="right" sx={{ width: 84 }}>{mergeable && merged ? number(count) : issue.row ?? '—'}</TableCell>
          <TableCell sx={{ fontWeight: 600, fontFeatureSettings: '"calt" 0', minWidth: 150, overflowWrap: 'anywhere' }}>{line?.code || '—'}</TableCell>
          <TableCell sx={{ minWidth: 240 }}><Clip text={line?.description}/></TableCell><TableCell>{line?.unit ?? '—'}</TableCell>
          <TableCell sx={{ minWidth: 150, color: 'text.secondary' }}><Clip text={line && (line.group ? paths.get(line.group) : unclassified)}/></TableCell>
          {detailed && <TableCell sx={{ minWidth: 110 }}><Clip text={detail(issue)}/></TableCell>}
          {show && <TableCell align="right" sx={{ whiteSpace: 'nowrap' }}>{line && fix && fixLabel(issue) && <Button size="small" variant="outlined" aria-label={fixLabel(issue) + ' · ' + (line.code || 'dòng chưa có mã')} onClick={() => fix(keys, issue)} sx={{ mr: .5 }}>{fixLabel(issue)}</Button>}{line && (count > 1 && showCode ? <Button size="small" onClick={() => showCode(line.code)}>Xem {number(count)} dòng</Button> : <Button size="small" onClick={() => show(line.key, columnOf(issue.code))}>Đến dòng</Button>)}</TableCell>}
        </TableRow>; })}</TableBody></Table></Box>
      {rows.length > size && <Box sx={{ px: 1, py: .5, borderTop: 1, borderColor: 'divider' }}><Pagination size={size} offset={offset} count={rows.length} change={page}/></Box>}
    </Stack>
  </Box>;
}
export function Clip({ text, lines = 2 }: { text?: string | null; lines?: number }) {
  return <Box component="span" title={text && text.length > 40 ? text : undefined} sx={{ display: '-webkit-box', WebkitLineClamp: lines, WebkitBoxOrient: 'vertical', overflow: 'hidden', overflowWrap: 'anywhere', lineHeight: 1.4 }}>{text || '—'}</Box>;
}

/** Creates the codes that the catalog does not have yet: one per code and unit, however many lines use it. They can be used at once. */
export function CodeDialog({ project, lines, issues, version, close, done }: {
  project: Project; lines: NormLine[]; issues: NormIssue[]; version: number; close: () => void; done: (outcome: Outcome, count: number) => void;
}) {
  const [search, setSearch] = useState('');
  const [picks, setPicks] = useState<ReadonlyMap<string, boolean>>(new Map());
  const [wording, setWording] = useState<Record<string, string>>({});
  const [offset, page] = useState(0);
  const send = useNormCommand();
  const byLine = useMemo(() => issuesByLine(issues), [issues]);
  const codes = useMemo(() => groupCodes(lines, byLine), [lines, byLine]);
  const of = (state: CodeGroup['state']) => codes.filter(item => item.state === state);
  const available = [...of('missing'), ...of('pending'), ...of('conflict')];
  const text = plain(search.trim());
  const visible = available.filter(item => !text || plain(item.code + ' ' + item.names.map(line => line.description ?? '').join(' ')).includes(text));
  // A code that exists with another unit is usually a slip, so it is created only when somebody asks for it.
  const taken = (item: CodeGroup) => picks.get(item.key) ?? item.state !== 'conflict';
  const picked = available.filter(taken);
  const all = visible.length > 0 && visible.every(taken);
  const count = (rows: CodeGroup[]) => rows.reduce((total, item) => total + item.lines.length, 0);
  const remark = (item: CodeGroup) => { const issue = byLine.get(item.lines[0].key)?.find(row => isOtherUnit(row) || isNewCode(row));
    return !issue ? null : isOtherUnit(issue) ? 'Thư viện đang dùng ĐVT ' + (issue.value ?? 'khác') + '. Chọn nếu muốn tạo mã riêng cho ĐVT ' + item.unit + '.' : issue.code === 'unknown_unit' ? 'ĐVT mới, tạo cùng mã' : issue.code === 'code_pending' ? 'Đã đề nghị cấp trước đây, tạo luôn được' : null; };
  return <Dialog open onClose={() => { if (!send.isPending) close(); }} fullWidth maxWidth="lg" aria-labelledby="norm-codes-title" slotProps={{ paper: { sx: { height: 'min(780px, calc(100dvh - 48px))' } } }}>
    <DialogTitle id="norm-codes-title">Tạo mã vật tư</DialogTitle>
    <DialogContent sx={{ display: 'flex', flexDirection: 'column', gap: 1.25, overflow: 'hidden', pb: 1 }}>
      <Figures label="Tình trạng mã" items={[{ value: number(of('missing').length + of('pending').length), label: 'mã mới, dùng cho ' + number(count([...of('missing'), ...of('pending')])) + ' dòng', tone: available.length ? 'warning' : undefined },
        { value: number(of('linked').length), label: 'mã đã có, dùng được ngay' }, ...(of('conflict').length ? [{ value: number(of('conflict').length), label: 'mã có ĐVT khác thư viện' }] : []),
        ...(of('incomplete').length ? [{ value: number(count(of('incomplete'))), label: 'dòng thiếu mã, ĐVT hoặc cần chọn mã', tone: 'danger' as const }] : [])]}/>
      {!available.length ? <EmptyState title="Không còn mã nào cần tạo.">{of('incomplete').length > 0 && 'Bổ sung mã và đơn vị tính cho các dòng còn thiếu trước.'}</EmptyState> : <>
        <Stack direction="row" alignItems="center" gap={1} flexWrap="wrap"><TextField type="search" label="Tìm mã hoặc nội dung" value={search} onChange={event => { setSearch(event.target.value); page(0); }} sx={{ width: { xs: '100%', sm: 300 } }} slotProps={{ htmlInput: { maxLength: 120 } }}/>
          <Typography variant="body2" color="text.secondary" sx={{ flex: '1 1 280px' }}>Mã được tạo ngay trong danh mục dự án và dùng chung trong công ty, không cần xin duyệt.</Typography></Stack>
        <Box role="region" tabIndex={0} aria-label="Mã sẽ tạo" sx={{ flex: 1, minHeight: 120, overflow: 'auto', border: 1, borderColor: 'divider', borderRadius: 1.5 }}><Table size="small" stickyHeader aria-label="Mã sẽ tạo">
          <TableHead><TableRow><TableCell padding="checkbox"><Checkbox size="small" checked={all} indeterminate={!all && visible.some(taken)} slotProps={{ input: { 'aria-label': 'Chọn mọi mã đang hiện' } }}
            onChange={() => setPicks(current => { const next = new Map(current); visible.forEach(item => next.set(item.key, !all)); return next; })}/></TableCell>
            {['Mã vật tư', 'Tên trong danh mục', 'ĐVT', 'Số dòng'].map((label, index) => <TableCell key={label} align={index === 3 ? 'right' : undefined} sx={{ whiteSpace: 'nowrap' }}>{label}</TableCell>)}</TableRow></TableHead>
          <TableBody>{visible.slice(offset, offset + size).map(item => <TableRow key={item.key} hover sx={{ '& td': { verticalAlign: 'middle' } }}>
            <TableCell padding="checkbox"><Checkbox size="small" checked={taken(item)} slotProps={{ input: { 'aria-label': 'Tạo mã ' + item.code + ' ' + (item.unit ?? '') } }} onChange={() => setPicks(current => new Map(current).set(item.key, !taken(item)))}/></TableCell>
            <TableCell sx={{ fontWeight: 600, fontFeatureSettings: '"calt" 0', width: 270, overflowWrap: 'anywhere' }}>{item.code}{remark(item) && <Typography component="span" display="block" variant="caption" color={item.state === 'conflict' ? 'warning.main' : 'text.secondary'}>{remark(item)}</Typography>}</TableCell>
            <TableCell sx={{ minWidth: 300 }}>{item.names.length === 1 ? <Clip text={item.names[0].description ?? item.code}/> : <><TextField select fullWidth value={wording[item.key] ?? item.names[0].key} onChange={event => setWording(current => ({ ...current, [item.key]: event.target.value }))}
              slotProps={{ select: { SelectDisplayProps: { 'aria-label': 'Nội dung của ' + item.code } }, input: { notched: false } }}>{item.names.map(line => <MenuItem key={line.key} value={line.key} sx={{ whiteSpace: 'normal', maxWidth: 760 }}><Clip text={line.description ?? item.code}/></MenuItem>)}</TextField>
              <Typography variant="caption" color="warning.main">{item.names.length} dòng ghi nội dung khác nhau. Chọn tên dùng cho danh mục.</Typography></>}</TableCell>
            <TableCell>{item.unit}</TableCell><TableCell align="right">{number(item.lines.length)}</TableCell>
          </TableRow>)}</TableBody></Table></Box>
        <Pagination size={size} offset={offset} count={visible.length} change={page}/></>}
      <Pending error={send.error}/>
    </DialogContent>
    <DialogActions sx={{ borderTop: 1, borderColor: 'divider', pt: 1.5 }}>{available.length > 0 && <Typography variant="body2" color="text.secondary" sx={{ mr: 'auto' }} role="status">Đã chọn {number(picked.length)}/{number(available.length)} mã, áp dụng cho {number(count(picked))} dòng</Typography>}
      <Button onClick={close} disabled={send.isPending}>Đóng</Button>
      {available.length > 0 && <Button variant="contained" loading={send.isPending} disabled={!picked.length}
        onClick={() => send.mutate({ path: '/projects/' + project.id + '/norm-draft/codes', body: { expectedVersion: version, keys: picked.map(item => wording[item.key] ?? item.lines[0].key) } }, { onSuccess: outcome => done(outcome, picked.length) })}>Tạo {number(picked.length)} mã</Button>}</DialogActions>
  </Dialog>;
}
