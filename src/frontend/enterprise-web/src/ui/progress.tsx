import type { ReactNode } from 'react';
import { Box, Stack, Typography } from '@mui/material';
import { color, tones, type Tone } from './tokens';

export type StepState = 'done' | 'current' | 'rejected' | 'waiting';
const marks: Record<StepState, { bg: string; ink: string; mark?: string }> = {
  done: { bg: color.successSoft, ink: color.success, mark: 'm6 12 4 4 8-9' }, rejected: { bg: color.dangerSoft, ink: color.danger, mark: 'M7 7l10 10M17 7 7 17' },
  current: { bg: color.brand, ink: '#fff' }, waiting: { bg: color.neutralSoft, ink: color.textMuted },
};
export interface Step { key: string | number; title: ReactNode; status?: ReactNode; detail?: ReactNode; state: StepState }

/** Steps in order. The status text next to the marker always says the same as its colour. */
export function Stepper({ steps }: { steps: Step[] }) {
  return <Box component="ol" sx={{ m: 0, p: 0, listStyle: 'none' }}>
    {steps.map((step, index) => { const look = marks[step.state]; return <Stack component="li" key={step.key} direction="row" gap={1.25} aria-current={step.state === 'current' ? 'step' : undefined}
      sx={{ position: 'relative', pb: 1.75, '&:last-child': { pb: 0 }, '&:not(:last-child)::before': { content: '""', position: 'absolute', top: 26, bottom: 2, left: 11, borderLeft: 2, borderColor: step.state === 'done' ? color.successSoft : 'divider' } }}>
      <Box component="span" aria-hidden sx={{ display: 'grid', placeItems: 'center', borderRadius: '50%', flex: '0 0 24px', height: 24, bgcolor: look.bg, color: look.ink, fontSize: 12, fontWeight: 700 }}>
        {look.mark ? <svg width="16" height="16" viewBox="0 0 24 24"><path d={look.mark} fill="none" stroke="currentColor" strokeWidth="2.4" strokeLinecap="round" strokeLinejoin="round"/></svg> : index + 1}</Box>
      <Stack gap={.25} sx={{ flex: 1, minWidth: 0, overflowWrap: 'anywhere' }}>
        <Stack direction="row" gap={.75} flexWrap="wrap" alignItems="center"><Typography component="span" variant="body2" fontWeight={600}>{step.title}</Typography>{step.status}</Stack>
        {step.detail && <Typography component="div" variant="body2" color="text.secondary">{step.detail}</Typography>}
      </Stack>
    </Stack>; })}
  </Box>;
}

export interface Activity { key: string | number; title: ReactNode; time?: ReactNode; actor?: ReactNode; note?: ReactNode; tone?: Tone }

/** What happened, by whom and when. */
export function ActivityTimeline({ items, label }: { items: Activity[]; label: string }) {
  return <Box component="ol" aria-label={label} sx={{ listStyle: 'none', p: 0, pl: 2.25, ml: .75, my: 0, borderLeft: `2px solid ${color.line}` }}>
    {items.map(item => <Box component="li" key={item.key} sx={{ position: 'relative', pb: 1.75, '&:last-child': { pb: 0 }, overflowWrap: 'anywhere',
      '&::before': { content: '""', position: 'absolute', left: -24, top: 5, width: 10, height: 10, bgcolor: tones[item.tone ?? 'neutral'].fill, border: '2px solid white', borderRadius: '50%' } }}>
      <Stack direction="row" columnGap={1.25} flexWrap="wrap" alignItems="baseline">
        <Typography component="span" variant="body2" fontWeight={600}>{item.title}</Typography>
        {item.time && <Typography component="span" variant="caption" color="text.secondary" sx={{ fontVariantNumeric: 'tabular-nums' }}>{item.time}</Typography>}
      </Stack>
      {item.actor && <Typography component="div" variant="body2" color="text.secondary">{item.actor}</Typography>}
      {item.note && <Typography component="div" variant="body2" sx={{ mt: .25, whiteSpace: 'pre-wrap' }}>{item.note}</Typography>}
    </Box>)}
  </Box>;
}
