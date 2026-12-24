import { Box, Button, Chip, Stack, Typography } from '@mui/material';
import type { Group, Opportunity, Page } from '../contracts';
import { businessDate, compactMoney, money } from '../money';
import { DataTable, DetailLink, Stage, stageLabels, useNames } from '../shared';
import { classificationLabel } from '../classification';

export interface AlertRow { issueId: string; opportunityId: string; category: string; action: string }
export type RegisterPage = Page<Opportunity & { customerName: string | null }> & { stages: Group[]; totalValue: string; alerts: AlertRow[] };
const stages = ['moi', 'khao_sat', 'bao_gia', 'cham_soc', 'thuong_thao', 'ket_thuc'];
const results = ['trung', 'mat', 'khong_cs'];
const alertPriority = ['over', 'due', 'stale', 'none'];
const alertLabels: Record<string, string> = { over: 'Cần xử lý', due: 'Sắp đến hạn', stale: 'Chậm tiến độ', none: 'Cần rà soát' };
const alertColors: Record<string, 'error' | 'warning' | 'default'> = { over: 'error', due: 'warning' };

export function StageNavigation({ groups, selected, onSelect }: { groups: Group[]; selected: string; onSelect: (stage: string) => void }) {
  const label = (stage: string) => `${stageLabels[stage]} (${groups.find(row => row.key === stage)?.count ?? 0})`;
  return <Stack gap={1.25} role="group" aria-label="Lọc nhanh theo giai đoạn">
    <Box sx={{ display: 'grid', gridTemplateColumns: { xs: 'repeat(2,minmax(0,1fr))', sm: 'repeat(3,minmax(0,1fr))', lg: 'repeat(6,minmax(0,1fr))' }, gap: .65 }}>
      {stages.map((stage, index) => {
        const active = selected === stage;
        return <Button key={stage} aria-pressed={active} onClick={() => onSelect(stage)} aria-label={label(stage)} sx={{
          position: 'relative', isolation: 'isolate', minHeight: 48, minWidth: 0, px: { xs: 1.25, lg: 1.6 }, gap: .75,
          justifyContent: { xs: 'flex-start', lg: 'center' }, textAlign: 'left', lineHeight: 1.3,
          color: active ? '#fff' : 'text.primary', '&:hover': { bgcolor: 'transparent' },
          '&::before': {
            content: '""', position: 'absolute', inset: 0, zIndex: -1, borderRadius: 1,
            bgcolor: active ? '#173641' : '#e9eff2',
            transition: 'background-color 140ms ease',
            '@media (prefers-reduced-motion: reduce)': { transition: 'none' },
            clipPath: { xs: 'none', lg: index === 0
              ? 'polygon(0 0, calc(100% - 10px) 0, 100% 50%, calc(100% - 10px) 100%, 0 100%)'
              : 'polygon(0 0, calc(100% - 10px) 0, 100% 50%, calc(100% - 10px) 100%, 0 100%, 10px 50%)' },
          },
          '&:hover::before': { bgcolor: active ? '#204954' : '#dbe9e9' },
          '&.Mui-focusVisible': { outline: '2px solid', outlineColor: 'primary.main', outlineOffset: 1 },
        }}>
          <Box component="span" aria-hidden="true" sx={{ display: 'grid', placeItems: 'center', flexShrink: 0, borderRadius: '50%', width: 21, height: 21, fontSize: 12, bgcolor: active ? '#d5f5e8' : '#fff', color: '#173641' }}>{index + 1}</Box>
          {label(stage)}
        </Button>;
      })}
    </Box>
    <Stack direction="row" gap={.75} flexWrap="wrap" alignItems="center">
      <Typography variant="body2" color="text.secondary" mr={.5}>Kết quả</Typography>
      {results.map(stage => <Button key={stage} aria-pressed={selected === stage} onClick={() => onSelect(stage)}
        variant={selected === stage ? 'contained' : 'outlined'} color={stage === 'trung' ? 'success' : stage === 'mat' ? 'error' : 'primary'} size="small" sx={{ gap: .75, borderRadius: 8 }}>
        <Box component="span" aria-hidden="true" sx={{ width: 7, height: 7, borderRadius: '50%', bgcolor: selected === stage ? '#fff' : 'currentColor' }}/>
        {label(stage)}
      </Button>)}
      <Button aria-pressed={!selected} onClick={() => onSelect('')} variant={selected ? 'outlined' : 'contained'} size="small" sx={{ ml: { sm: 'auto' }, borderRadius: 8 }}>Tất cả</Button>
    </Stack>
  </Stack>;
}

export function OpportunityRegister({ data, search }: { data: RegisterPage; search: string }) {
  const names = useNames();
  const alertsByOpportunity = new Map<string, AlertRow[]>();
  for (const alert of data.alerts) {
    const alerts = alertsByOpportunity.get(alert.opportunityId);
    if (alerts) alerts.push(alert); else alertsByOpportunity.set(alert.opportunityId, [alert]);
  }
  return <Stack gap={1}>
    <Typography variant="body2" color="text.secondary">
      {data.total} cơ hội · <Box component="span" title={money(data.totalValue)}>{compactMoney(data.totalValue)}</Box>
    </Typography>
    <DataTable rows={data.items} label="Danh sách cơ hội" columns={[
      { label: 'Dự án / cơ hội', width: '26%', render: row => <DetailLink to={row.id + search}>{row.name}</DetailLink> },
      { label: 'Khách hàng', width: '20%', render: row => row.customerName || '—' },
      { label: 'Giai đoạn', width: '12%', render: row => <Stack gap={.3} alignItems="flex-start">
        <Stage value={row.stage}/>
        {row.classification && <Typography variant="caption" color={row.classification === 'urgent' ? 'error.dark' : 'text.secondary'}>{classificationLabel(row.classification)}</Typography>}
      </Stack> },
      { label: 'Phụ trách', width: '13%', render: row => names.person(row.ownerId) },
      { label: 'Việc tiếp theo', width: '20%', render: row => {
        const alerts = alertsByOpportunity.get(row.id) ?? [];
        const priority = alertPriority.find(category => alerts.some(alert => alert.category === category)) ?? 'none';
        return <Stack gap={.35} alignItems="flex-start">
          {(row.nextDate || row.nextAction) ? <>
            {row.nextDate && <Box component="time" dateTime={row.nextDate} sx={{ whiteSpace: 'nowrap', fontVariantNumeric: 'tabular-nums' }}>{businessDate(row.nextDate)}</Box>}
            {row.nextAction && <Typography variant="caption" color="text.secondary" title={row.nextAction} sx={{
              overflow: 'hidden', display: '-webkit-box', WebkitLineClamp: 2, WebkitBoxOrient: 'vertical',
            }}>{row.nextAction}</Typography>}
          </> : !alerts.length && '—'}
          {!!alerts.length && <Chip size="small" variant="outlined" color={alertColors[priority] ?? 'default'}
            sx={{ height: 'auto', minHeight: 22, '& .MuiChip-label': { whiteSpace: 'normal', py: .25 } }}
            title={alerts.map(alert => alert.action).join('\n')}
            label={alertLabels[priority] + (alerts.length > 1 ? ` · ${alerts.length}` : '')}/>}
        </Stack>;
      } },
      { label: 'Giá trị', width: '9%', right: true, render: row => {
        const value = row.stage === 'trung' && row.contractValue && !/^0(?:\.0+)?$/.test(row.contractValue) ? row.contractValue : row.value;
        return <Box component="span" title={money(value)} sx={{ fontVariantNumeric: 'tabular-nums' }}>{compactMoney(value)}</Box>;
      } },
    ]}/>
  </Stack>;
}
