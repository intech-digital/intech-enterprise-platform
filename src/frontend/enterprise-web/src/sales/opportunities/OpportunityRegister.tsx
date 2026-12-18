import { Box, Button, Chip, Stack, Typography } from '@mui/material';
import type { Group, Opportunity, Page } from '../contracts';
import { businessDate, compactMoney, money } from '../money';
import { DataTable, DetailLink, sourceLabels, Stage, stageLabels, useNames } from '../shared';
import { classificationLabel } from '../classification';

interface AlertRow { issueId: string; opportunityId: string; category: string; action: string }
export type RegisterPage = Page<Opportunity & { customerName: string | null }> & { stages: Group[]; totalValue: string; alerts: AlertRow[] };
const stages = ['moi', 'khao_sat', 'bao_gia', 'cham_soc', 'thuong_thao', 'ket_thuc'];
const results = ['trung', 'mat', 'khong_cs'];

export function StageNavigation({ groups, selected, onSelect }: { groups: Group[]; selected: string; onSelect: (stage: string) => void }) {
  const label = (stage: string) => `${stageLabels[stage]} (${groups.find(row => row.key === stage)?.count ?? 0})`;
  const button = (stage: string, text: string) => <Button key={stage} aria-pressed={selected === stage} onClick={() => onSelect(stage)}
    variant={selected === stage ? 'contained' : 'outlined'} size="small" sx={{ minHeight: 34 }}>{text}</Button>;
  return <Stack gap={1} aria-label="Lọc nhanh theo giai đoạn">
    <Box sx={{ display: 'grid', gridTemplateColumns: { xs: 'repeat(2,minmax(0,1fr))', sm: 'repeat(3,minmax(0,1fr))', lg: 'repeat(6,minmax(0,1fr))' }, gap: .75 }}>
      {stages.map((stage, index) => button(stage, `${index + 1}. ${label(stage)}`))}
    </Box>
    <Stack direction="row" gap={.75} flexWrap="wrap">
      {button('', 'Tất cả')}{results.map(stage => button(stage, label(stage)))}
    </Stack>
  </Stack>;
}

export function OpportunityRegister({ data }: { data: RegisterPage }) {
  const names = useNames();
  return <Stack gap={1}>
    <Typography variant="body2" color="text.secondary">
      {data.total} cơ hội · <Box component="span" title={money(data.totalValue)}>{compactMoney(data.totalValue)}</Box>
    </Typography>
    <DataTable rows={data.items} label="Danh sách cơ hội" columns={[
      { label: 'Dự án / cơ hội', render: row => <>
        <DetailLink to={row.id}>{row.name}</DetailLink>
        <Typography display="block" variant="caption" color="text.secondary">{[names.company(row.companyId), row.team, row.service, sourceLabels[row.source] || row.source, row.sourceDetail].filter(Boolean).join(' · ')}</Typography>
      </> },
      { label: 'Khách hàng', render: row => <>{row.customerName || '—'}
        <Typography display="block" variant="caption" color="text.secondary">{[row.contactName, row.contactPosition, row.contactPhone, row.contactEmail].filter(Boolean).join(' · ')}</Typography>
      </> },
      { label: 'Giai đoạn', render: row => <><Stage value={row.stage}/><Typography display="block" variant="caption">{classificationLabel(row.classification)}</Typography></> },
      { label: 'Sale', render: row => names.person(row.ownerId) },
      { label: 'Giá trị', right: true, render: row => {
        const value = row.stage === 'trung' && row.contractValue && !/^0(?:\.0+)?$/.test(row.contractValue) ? row.contractValue : row.value;
        return <Box component="span" title={money(value)} sx={{ whiteSpace: 'nowrap', fontVariantNumeric: 'tabular-nums' }}>{compactMoney(value)}</Box>;
      } },
      { label: 'Việc tiếp theo', render: row => <>{businessDate(row.nextDate || row.closeDate)}
        <Typography display="block" variant="caption" color="text.secondary">{row.nextAction || '—'}</Typography>
      </> },
      { label: 'Cảnh báo', render: row => <Stack direction="row" flexWrap="wrap" gap={.5}>
        {data.alerts.filter(alert => alert.opportunityId === row.id).map(alert => <Chip size="small" key={alert.issueId}
          color={alert.category === 'over' ? 'error' : alert.category === 'due' ? 'warning' : 'default'}
          label={alert.action} sx={{ height: 'auto', '& .MuiChip-label': { whiteSpace: 'normal', py: .25 } }}/>)}</Stack> },
    ]}/>
  </Stack>;
}
