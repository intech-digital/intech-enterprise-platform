import { useMemo, useRef, useState, type ReactNode } from 'react';
import { Alert, Box, Button, Checkbox, FormControlLabel, LinearProgress, MenuItem, Radio, RadioGroup, Stack, TextField, Typography } from '@mui/material';
import { useMutation } from '@tanstack/react-query';
import { color, tones } from '../ui';
import { previewFile, ProcurementError, query, type Outcome, type Project } from './api';
import { workbookProblem, type WorkbookProblem } from './workbookProblem';
import { DetailDrawer, ExportButton, number, Pending, ProcurementIcon } from './shared';
import { workbookSizeLimit } from './forms';
import { NormGrid, normColumns, type NormColumn } from './NormGrid';
import { lineSummary } from './NormView';
import { useNormCommand } from './NormDialogs';
import { NormCheck } from './NormCheck';
import { Figures, NormTree } from './NormWorkspace';
import { arrange, columnOf, describeIssue, groupCodes, issuesByLine, type NormContent, type NormIssue, type NormLine, isNewCode, mustFix } from './normModel';

interface Preview extends NormContent {
  sheet: string; sheets: string[]; hasPrices: boolean; canPrice: boolean; draftVersion: number | null; repeated: string | null; kept: number; added: number; removed: number; issues: NormIssue[];
  summary: { lines: number; sections: number; groups: number; codes: number; linked: number; repeatedCodes: number; different: number };
}
const steps = ['Chọn tệp', 'Đối soát', 'Xem trước', 'Xác nhận'];

function Steps({ at }: { at: number }) {
  return <Box component="ol" aria-label="Các bước nhập Excel" sx={{ display: 'flex', alignItems: 'center', gap: { xs: .5, sm: 1 }, m: 0, p: 0, listStyle: 'none', flex: 'none' }}>{steps.map((label, index) => <Box component="li" key={label} aria-current={index === at ? 'step' : undefined}
    sx={{ display: 'flex', alignItems: 'center', gap: .75, color: index === at ? 'text.primary' : 'text.secondary', fontWeight: index === at ? 700 : 500, fontSize: 13.5, '&:not(:first-of-type)::before': { content: '""', width: { xs: 8, sm: 36 }, height: 2, bgcolor: index <= at ? 'primary.main' : 'divider' } }}>
    <Box component="span" aria-hidden sx={{ display: 'grid', placeItems: 'center', width: 24, height: 24, borderRadius: '50%', fontSize: 12, fontWeight: 700, flex: 'none', '& svg': { width: 15, height: 15 },
      ...(index < at ? { bgcolor: 'success.light', color: 'success.main' } : index === at ? { bgcolor: 'primary.main', color: 'primary.contrastText' } : { bgcolor: color.neutralSoft }) }}>{index < at ? <ProcurementIcon path="m6 12 4 4 8-9"/> : index + 1}</Box>
    <Box component="span" sx={{ display: { xs: index === at ? 'inline' : 'none', sm: 'inline' } }}>{label}</Box></Box>)}</Box>;
}

/** Says what is wrong with the file and what to do in Excel, in order. */
function FileProblem({ problem, choose }: { problem: WorkbookProblem; choose: () => void }) {
  return <Alert severity="error" action={<Button color="inherit" onClick={choose} sx={{ whiteSpace: 'nowrap' }}>Chọn lại tệp</Button>}>
    <Typography variant="body2" fontWeight={700}>{problem.title}</Typography>
    <Typography variant="body2" sx={{ mt: .75 }}>Cách sửa:</Typography>
    <Box component="ol" sx={{ m: 0, pl: 2.5, '& li': { py: .25 } }}>{problem.steps.map(step => <Typography component="li" variant="body2" key={step}>{step}</Typography>)}</Box>
  </Alert>;
}

/** Four steps from file to draft. Nothing is written before the last one, and the import is one transaction. */
export function NormImport({ project, version, existing = 0, price, close, done }: { project: Project; version?: number; existing?: number; price: boolean; close: () => void; done: (outcome: Outcome) => void }) {
  const [step, go] = useState(0);
  const [file, setFile] = useState<File>();
  const [mode, setMode] = useState<'replace' | 'append'>('replace');
  const [problem, setProblem] = useState<WorkbookProblem>();
  const [accepted, accept] = useState(false);
  const [over, setOver] = useState(false);
  const [scope, setScope] = useState('');
  const [collapsed, setCollapsed] = useState<ReadonlySet<string>>(new Set());
  const [target, setTarget] = useState<{ key: string; column: string }>();
  const input = useRef<HTMLInputElement>(null);
  const root = '/projects/' + project.id + '/norm-draft/workbook';
  const preview = useMutation({ mutationFn: ({ source, how, sheet }: { source: File; how: string; sheet?: string }) => previewFile<Preview>(root + '/preview' + query({ fileName: source.name, mode: how, sheet }), source) });
  const send = useNormCommand();
  const data = preview.data;
  const issues = useMemo(() => issuesByLine(data?.issues ?? []), [data]);
  const codes = useMemo(() => data ? groupCodes(data.lines, issues) : [], [data, issues]);
  const columns = useMemo<NormColumn[]>(() => {
    const all = normColumns({ price: Boolean(data?.hasPrices && price) });
    return [{ id: 'row', label: 'Hàng', width: 52, align: 'right', fixed: true, text: line => line.sourceRow == null ? null : String(line.sourceRow) }, ...all.filter(column => !['category'].includes(column.id)),
      { id: 'check', label: 'Kiểm tra', width: 240, text: line => issues.get(line.key)?.map(describeIssue).join('; ') ?? null }];
  }, [data?.hasPrices, price, issues]);
  const rows = useMemo(() => data ? arrange(data, collapsed, undefined, scope || undefined) : [], [data, collapsed, scope]);
  const wrong = (line: NormLine) => Boolean(issues.get(line.key)?.some(mustFix));
  const fresh = (line: NormLine) => Boolean(issues.get(line.key)?.some(isNewCode));
  const errors = data?.lines.filter(wrong).length ?? 0;
  const fileErrors = data?.issues.filter(issue => !issue.key && issue.severity === 'error').length ?? 0;
  const mismatch = data?.issues.some(issue => issue.code === 'workbook_project_mismatch');
  const stale = Boolean(data) && data!.draftVersion !== (version ?? null);
  const replacing = mode === 'replace' && existing > 0;
  const risky = Boolean(data && (data.repeated || replacing));
  const blocked = !data || mismatch || !data.canPrice || stale || preview.isPending;
  const of = (state: string) => codes.filter(item => item.state === state).length;
  const refused = problem ?? (preview.error instanceof ProcurementError ? workbookProblem(preview.error.code, preview.error.detail) : undefined);
  const several = (data?.sheets.length ?? 0) > 1;
  function read(source: File | undefined, how = mode, sheet?: string) {
    if (!source) return;
    accept(false);
    send.reset();
    preview.reset();
    setFile(source);
    setScope('');
    const wrongFile = !/\.xlsx$/i.test(source.name) ? workbookProblem('workbook_wrong_extension') : !source.size ? workbookProblem('workbook_not_excel')
      : source.size > workbookSizeLimit ? workbookProblem('workbook_file_too_big', { value: (source.size / 1048576).toLocaleString('vi-VN', { maximumFractionDigits: 1 }) }) : undefined;
    setProblem(wrongFile);
    if (!wrongFile) preview.mutate({ source, how, sheet }, { onSuccess: () => go(current => Math.max(current, 1)), onError: () => go(0) });
  }
  const alerts = data && <>
    {several && <Alert severity="info" sx={{ alignItems: 'center' }}><Stack direction="row" alignItems="center" flexWrap="wrap" gap={1.5}><span>Tệp có {data.sheets.length} sheet chứa danh mục vật tư. Mỗi lần nhập một sheet.</span>
      <TextField select size="small" label="Sheet cần nhập" value={data.sheet} disabled={send.isPending} onChange={event => read(file, mode, event.target.value)} sx={{ minWidth: 220, bgcolor: 'background.paper' }}>{data.sheets.map(name => <MenuItem key={name} value={name}>{name}</MenuItem>)}</TextField></Stack></Alert>}
    {mismatch && <Alert severity="error">Mã dự án trong tệp khác dự án đang chọn. Kiểm tra lại tệp.</Alert>}
    {!data.canPrice && <Alert severity="error">Tệp có đơn giá nhưng bạn chưa có quyền áp giá. Xóa cột đơn giá hoặc nhờ người có quyền nhập.</Alert>}
    {stale && <Alert severity="warning">Bản nháp vừa thay đổi. Đóng cửa sổ này rồi mở lại.</Alert>}</>;
  const option = (value: 'replace' | 'append', title: string, text: string) => <FormControlLabel value={value} disabled={send.isPending || preview.isPending} control={<Radio size="small"/>} sx={{ m: 0, p: 1.25, pr: 2, alignItems: 'flex-start', border: 1, borderRadius: 1.5, flex: '1 1 260px', borderColor: mode === value ? 'primary.main' : 'divider', bgcolor: mode === value ? 'primary.light' : undefined }}
    label={<><Typography component="span" display="block" variant="body2" fontWeight={600}>{title}</Typography><Typography component="span" display="block" variant="caption" color="text.secondary">{text}</Typography></>}/>;
  const fact = (label: string, value: ReactNode, note?: string) => <Stack direction="row" justifyContent="space-between" gap={2} sx={{ py: .75, borderBottom: 1, borderColor: 'divider' }}><Box><Typography variant="body2">{label}</Typography>{note && <Typography variant="caption" color="text.secondary">{note}</Typography>}</Box><Typography variant="body2" fontWeight={700} sx={{ fontVariantNumeric: 'tabular-nums' }}>{value}</Typography></Stack>;
  const panel = { border: 1, borderColor: 'divider', borderRadius: 1.5, bgcolor: 'background.paper', overflow: 'hidden', display: 'flex', minHeight: 0 } as const;
  return <DetailDrawer open workspace title="Nhập định mức từ Excel" subtitle={project.code + ' · ' + project.name} close={() => { if (!send.isPending) close(); }}
    footer={<>{file && <Typography variant="body2" color="text.secondary" noWrap sx={{ mr: 'auto', alignSelf: 'center', maxWidth: { xs: '100%', md: 460 } }}>{file.name}{data && ' · sheet ' + data.sheet}</Typography>}
      {step ? <Button onClick={() => go(step - 1)} disabled={send.isPending}>Quay lại</Button> : <Button onClick={close}>Hủy</Button>}
      {step < 3 ? <Button variant="contained" disabled={!data || preview.isPending} onClick={() => go(step + 1)}>{['Đối soát', 'Xem trước nội dung', 'Tiếp tục'][step]}</Button>
        : <Button variant="contained" loading={send.isPending} disabled={blocked || risky && !accepted}
          onClick={() => send.mutate({ path: root + '/import' + query({ fileName: file!.name, mode, sheet: several ? data!.sheet : undefined, expectedVersion: version, repeat: data!.repeated ? true : undefined }), body: file }, { onSuccess: done })}>Nhập {number(data?.lines.length ?? 0)} dòng vào bản nháp</Button>}</>}>
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1.5, height: { md: 'calc(100dvh - 176px)' }, minHeight: 420 }}>
      <Steps at={step}/>
      <input ref={input} hidden type="file" accept=".xlsx" aria-label="Tệp định mức XLSX" onChange={event => { read(event.target.files?.[0]); event.target.value = ''; }}/>
      {preview.isPending && step > 0 && <LinearProgress aria-label="Đang đọc lại tệp"/>}
      {step === 0 && <Stack gap={2} sx={{ maxWidth: 860, width: '100%', mx: 'auto', pt: { md: 2 } }}>
        <Box onDragOver={event => { event.preventDefault(); setOver(true); }} onDragLeave={() => setOver(false)} onDrop={event => { event.preventDefault(); setOver(false); read(event.dataTransfer.files[0]); }}
          sx={{ display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 1, textAlign: 'center', p: { xs: 3, md: 5 }, border: '2px dashed', borderColor: over ? 'primary.main' : tones.neutral.fill, borderRadius: 2, bgcolor: over ? 'primary.light' : 'background.paper' }}>
          <Box aria-hidden sx={{ color: 'primary.main', '& svg': { width: 36, height: 36 } }}><ProcurementIcon path="M12 16V5M7 9l5-5 5 5M5 15v4h14v-4"/></Box>
          {preview.isPending ? <><Typography fontWeight={600}>Đang đọc {file?.name}</Typography><LinearProgress aria-label="Đang đọc tệp" sx={{ width: 240 }}/></>
            : <><Typography fontWeight={600}>{file ? file.name : 'Kéo tệp Excel vào đây'}</Typography><Typography variant="body2" color="text.secondary">Tệp XLSX tối đa 4 MB, theo mẫu Danh mục phê duyệt vật tư (sheet DMVT)</Typography>
              <Button variant={file ? 'outlined' : 'contained'} onClick={() => input.current?.click()} sx={{ mt: .5 }}>{file ? 'Chọn tệp khác' : 'Chọn tệp Excel'}</Button></>}
        </Box>
        {refused ? <FileProblem problem={refused} choose={() => input.current?.click()}/> : <Pending error={preview.error}/>}
        {existing > 0 && <Box><Typography variant="subtitle2" sx={{ mb: .75 }}>Bản nháp đang có {number(existing)} dòng</Typography>
          <RadioGroup row aria-label="Cách nhập" value={mode} onChange={(_, value) => { const next = value as typeof mode; setMode(next); if (file && !problem) read(file, next, several ? data!.sheet : undefined); }} sx={{ gap: 1.25 }}>
            {option('replace', 'Thay nội dung nháp theo tệp', 'Dòng khớp giữ liên kết cũ. Dòng không có trong tệp sẽ bị bỏ.')}{option('append', 'Thêm vào cuối bản nháp', 'Giữ mọi dòng đang có, thêm nội dung tệp vào sau.')}</RadioGroup></Box>}
        <Stack direction="row" alignItems="center" flexWrap="wrap" gap={1.5} sx={{ p: 1.5, border: 1, borderColor: 'divider', borderRadius: 1.5, bgcolor: 'background.paper' }}><Box sx={{ flex: '1 1 320px' }}><Typography variant="body2" fontWeight={600}>Hệ thống giữ nguyên nội dung tệp</Typography>
          <Typography variant="body2" color="text.secondary">Mã, thứ tự, hạng mục, nhóm con, hai cột khối lượng và mọi dòng trùng mã. Chưa có gì được ghi trước bước Xác nhận.</Typography></Box><ExportButton path={root + '?template=true'} name="Mau dinh muc.xlsx">Tải Excel mẫu</ExportButton></Stack>
      </Stack>}
      {step > 0 && data && <>{alerts}
        {step < 3 && <Figures label="Kết quả đọc tệp" items={[{ value: number(data.summary.lines), label: 'dòng vật tư' }, { value: number(data.summary.sections), label: 'hạng mục' }, { value: number(data.summary.groups - data.summary.sections), label: 'nhóm con' },
          { value: number(data.summary.codes), label: 'mã khác nhau' }, { value: number(data.summary.repeatedCodes), label: 'mã ở nhiều dòng, giữ nguyên' }, { value: number(data.summary.different), label: 'dòng KL hợp đồng khác BVTC' },
          { value: number(errors + fileErrors), label: 'dòng cần sửa', tone: errors + fileErrors ? 'danger' : 'success' }]}/>}
        {step === 1 && <><Figures label="Đối soát mã" items={[{ value: number(of('linked')), label: 'mã đã có trong danh mục', tone: 'success' }, { value: number(of('missing') + of('pending')), label: 'mã mới, tạo được ngay sau khi nhập', tone: of('missing') + of('pending') ? 'warning' : undefined },
          { value: number(of('conflict')), label: 'mã có ĐVT khác thư viện', tone: of('conflict') ? 'danger' : undefined }, { value: number(of('incomplete')), label: 'mã thiếu thông tin', tone: of('incomplete') ? 'danger' : undefined }]}/>
          <Typography variant="body2" color="text.secondary">Vẫn nhập được ngay. Sau khi nhập, bấm Tạo mã để tạo mọi mã mới một lần, rồi sửa các dòng còn lại trong bản nháp.</Typography>
          <Box sx={{ ...panel, flex: 1 }}><NormCheck content={data} issues={data.issues} show={(key, column) => { setScope(''); setCollapsed(new Set()); setTarget({ key, column }); go(2); }}/></Box></>}
        {step === 2 && <Box sx={{ ...panel, flex: 1, flexDirection: { xs: 'column', md: 'row' } }}><NormTree content={data} scope={scope} choose={setScope} wrong={wrong} fresh={fresh}/>
          <NormGrid fill title="Xem trước định mức" rows={rows} columns={columns} collapsed={collapsed} summary={lineSummary(false)} target={target} arrived={() => setTarget(undefined)}
            flag={line => { const own = issues.get(line.key)?.filter(issue => issue.severity === 'error' && columnOf(issue.code) !== 'code'); return own?.length ? new Map(own.map(issue => [columnOf(issue.code), describeIssue(issue)])) : undefined; }}
            toggle={key => setCollapsed(current => { const next = new Set(current); if (!next.delete(key)) next.add(key); return next; })}/></Box>}
        {step === 3 && <Stack gap={2} sx={{ maxWidth: 720, width: '100%', mx: 'auto' }}>
          <Box sx={{ ...panel, display: 'block', px: 2, py: 1 }}><Typography component="h3" variant="subtitle2" sx={{ py: .5 }}>{replacing ? 'Thay nội dung bản nháp' : mode === 'append' && existing > 0 ? 'Thêm vào cuối bản nháp' : 'Nhập vào bản nháp mới'}</Typography>
            {existing > 0 && fact('Bản nháp hiện tại', number(existing) + ' dòng')}
            {fact('Nội dung trong tệp', number(data.summary.lines) + ' dòng', number(data.summary.sections) + ' hạng mục, ' + number(data.summary.groups - data.summary.sections) + ' nhóm con, giữ đúng thứ tự')}
            {replacing && <>{fact('Dòng khớp với bản nháp', number(data.kept), 'giữ liên kết với phiên bản trước và mua hàng')}{fact('Dòng thêm mới', number(data.added))}{fact('Dòng bị bỏ', number(data.removed), 'có trong bản nháp nhưng không có trong tệp')}</>}
            {fact('Sau khi nhập', number(mode === 'append' ? existing + data.summary.lines : data.summary.lines) + ' dòng')}
            {fact('Mã mới, tạo sau khi nhập', number(of('missing') + of('pending')))}
            {fact('Dòng cần sửa sau khi nhập', number(errors + fileErrors))}</Box>
          {risky && !mismatch && <Alert severity="warning" sx={{ alignItems: 'center' }}><FormControlLabel control={<Checkbox checked={accepted} onChange={event => accept(event.target.checked)}/>}
            label={[data.repeated && 'Tệp này đã được nhập trước đó, tôi muốn nhập lại', replacing && 'Tôi đồng ý thay ' + number(existing) + ' dòng của bản nháp bằng nội dung trong tệp' + (data.removed ? ', bỏ ' + number(data.removed) + ' dòng' : '')].filter(Boolean).join('. ') + '.'}/></Alert>}
          <Pending error={send.error}/>
        </Stack>}
      </>}
    </Box>
  </DetailDrawer>;
}
