import { useEffect, useRef, useState, type KeyboardEvent, type ReactNode } from 'react';
import { Box, ButtonBase, Stack, Typography } from '@mui/material';
import { Link as RouterLink } from 'react-router-dom';
import { color, tones, type Tone } from './tokens';

/** `null` is a value that does not exist yet, for example a month to come. Zero is a real value and is drawn as one. */
export interface Series { key: string; name: string; color: string; values: (number | null)[]; texts?: (string | undefined)[] }
type Format = (value: number) => string;
const plain: Format = value => value.toLocaleString('vi-VN', { maximumFractionDigits: 2 });

/** Two to five clean steps from zero that cover the largest value. */
export function axisTicks(max: number, whole = false): number[] {
  if (!(max > 0)) return [0];
  const rough = max / 3;
  const power = 10 ** Math.floor(Math.log10(rough));
  const step = Math.max((([1, 2, 2.5, 5, 10].find(factor => factor * power >= rough) ?? 10) * power), whole ? 1 : 0);
  const clean = whole ? Math.ceil(step) : step;
  return Array.from({ length: Math.ceil(max / clean - 1e-9) + 1 }, (_, index) => index * clean);
}

function useWidth(initial = 480) {
  const [box, ref] = useState<HTMLDivElement | null>(null);
  const [width, setWidth] = useState(initial);
  useEffect(() => {
    if (!box || typeof ResizeObserver === 'undefined') return;
    const observer = new ResizeObserver(([entry]) => setWidth(Math.max(120, Math.floor(entry.contentRect.width))));
    observer.observe(box);
    return () => observer.disconnect();
  }, [box]);
  return { ref, width };
}

const Swatch = ({ fill }: { fill: string }) => <Box component="span" aria-hidden sx={{ display: 'block', width: 10, height: 10, borderRadius: .5, bgcolor: fill, flex: 'none' }}/>;

export function ChartLegend({ items }: { items: { key: string; name: string; color: string; value?: ReactNode; onClick?: () => void }[] }) {
  return <Stack direction="row" flexWrap="wrap" columnGap={1.5} rowGap={.25} sx={{ minWidth: 0 }}>{items.map(item => {
    const body = <><Swatch fill={item.color}/><Typography component="span" variant="caption" color="text.secondary">{item.name}</Typography>
      {item.value != null && <Typography component="span" variant="caption" fontWeight={700} sx={{ fontVariantNumeric: 'tabular-nums' }}>{item.value}</Typography>}</>;
    const look = { display: 'inline-flex', alignItems: 'center', gap: .6, font: 'inherit', borderRadius: 1, minHeight: { xs: item.onClick ? 36 : 22, md: 22 } } as const;
    return item.onClick ? <ButtonBase key={item.key} onClick={item.onClick} sx={{ ...look, px: .5, mx: -.5, '&:hover': { bgcolor: 'action.hover' } }}>{body}</ButtonBase> : <Box key={item.key} component="span" sx={look}>{body}</Box>;
  })}</Stack>;
}

interface PlotProps {
  label: string; categories: string[]; series: Series[]; format?: Format; axis?: Format; whole?: boolean; height?: number;
  /** Names a category in the tooltip when its axis label is too short. */
  title?: (index: number) => string;
  highlight?: number; onSelect?: (index: number) => void; legend?: boolean;
}
interface Frame { x: (index: number) => number; y: (value: number) => number; band: number; base: number; active: number | undefined }

/** Axes, tooltip, pointer and keyboard shared by the charts with a horizontal scale. Arrow keys move along it. */
function Plot({ label, categories, series, format = plain, axis = format, whole, height = 168, title, highlight, onSelect, legend = true, max, draw }: PlotProps & { max: number; draw: (frame: Frame) => ReactNode }) {
  const { ref, width } = useWidth();
  const bands = useRef<(HTMLElement | null)[]>([]);
  const [active, setActive] = useState<number>();
  const [reached, setReached] = useState<number>();
  const ticks = axisTicks(max, whole);
  const top = ticks[ticks.length - 1] || 1;
  const left = Math.max(...ticks.map(tick => axis(tick).length)) * 6.4 + 8;
  const base = height - 20;
  const band = (width - left - 4) / Math.max(1, categories.length);
  const x = (index: number) => left + band * (index + .5);
  const y = (value: number) => base - value / top * (base - 8);
  const longest = Math.max(...categories.map(name => name.length)) * 6.4 + 6;
  const every = Math.max(1, Math.ceil(longest / band));
  const last = Math.max(0, ...series.map(row => row.values.reduce<number>((found, value, index) => value == null ? found : index, 0)));
  const stop = reached ?? highlight ?? last;
  const text = (row: Series, index: number) => row.values[index] == null ? 'chưa có' : row.texts?.[index] ?? format(row.values[index]);
  const name = (index: number) => title?.(index) ?? categories[index];
  const move = (event: KeyboardEvent) => {
    const next = event.key === 'ArrowRight' ? stop + 1 : event.key === 'ArrowLeft' ? stop - 1 : event.key === 'Home' ? 0 : event.key === 'End' ? categories.length - 1 : undefined;
    if (next == null || next < 0 || next >= categories.length) return;
    event.preventDefault(); setReached(next); bands.current[next]?.focus();
  };
  return <Stack gap={.75} sx={{ minWidth: 0 }}>
    {legend && series.length > 1 && <ChartLegend items={series}/>}
    <Box ref={ref} role="group" aria-label={label} onKeyDown={move} onPointerLeave={() => setActive(undefined)} sx={{ position: 'relative', height, minWidth: 0 }}>
      <svg aria-hidden width={width} height={height} style={{ display: 'block', position: 'absolute', inset: 0, overflow: 'visible' }}>
        {ticks.map(tick => <g key={tick}><line x1={left} x2={width} y1={y(tick)} y2={y(tick)} stroke={tick ? color.line : color.lineStrong}/>
          <text x={left - 6} y={y(tick) + 3.5} textAnchor="end" fontSize={11} fill={color.textMuted}>{axis(tick)}</text></g>)}
        {active != null && <rect x={left + band * active} y={4} width={band} height={base - 4} fill={color.hover}/>}
        {draw({ x, y, band, base, active })}
        {categories.map((category, index) => (index % every === 0 || index === highlight) && !(highlight != null && index !== highlight && Math.abs(index - highlight) < every) &&
          <text key={index} x={x(index)} y={height - 5} textAnchor="middle" fontSize={11} fontWeight={index === highlight ? 700 : 400} fill={index === highlight ? color.text : color.textMuted}>{category}</text>)}
      </svg>
      {categories.map((_, index) => <Box key={index} ref={(element: HTMLElement | null) => { bands.current[index] = element; }} {...(onSelect ? { component: 'button', type: 'button', onClick: () => onSelect(index) } : { role: 'img' })}
        tabIndex={index === stop ? 0 : -1} aria-label={name(index) + ': ' + series.map(row => row.name + ' ' + text(row, index)).join(', ')}
        onPointerEnter={() => setActive(index)} onFocus={() => { setActive(index); setReached(index); }} onBlur={() => setActive(undefined)}
        sx={{ position: 'absolute', top: 0, height: '100%', left: left + band * index, width: band, p: 0, border: 0, bgcolor: 'transparent', cursor: onSelect ? 'pointer' : 'default', '&:focus-visible': { outlineOffset: -2 } }}/>)}
      {active != null && <Box aria-hidden sx={{ position: 'absolute', zIndex: 3, top: -4, left: Math.min(Math.max(x(active), 84), Math.max(84, width - 84)), transform: 'translateX(-50%)', pointerEvents: 'none', width: 'max-content', maxWidth: 240,
        px: 1.25, py: .75, bgcolor: 'background.paper', border: 1, borderColor: 'divider', borderRadius: 1, boxShadow: '0 6px 18px rgba(15,23,42,.14)' }}>
        <Typography variant="caption" color="text.secondary" display="block">{name(active)}</Typography>
        {series.map(row => <Stack key={row.key} direction="row" alignItems="center" gap={.75}><Box sx={{ width: 10, height: 3, borderRadius: 1, bgcolor: row.color, flex: 'none' }}/>
          <Typography variant="body2" fontWeight={700} noWrap>{text(row, active)}</Typography><Typography variant="caption" color="text.secondary" noWrap>{row.name}</Typography></Stack>)}
      </Box>}
    </Box>
  </Stack>;
}

const largest = (series: Series[]) => Math.max(0, ...series.flatMap(row => row.values.map(value => value ?? 0)));

/** Grouped columns, for amounts next to each other at the same moment. */
export function ColumnChart(props: PlotProps) {
  return <Plot {...props} max={largest(props.series)} draw={({ x, y, band, base }) => {
    const size = Math.min(16, Math.max(2, (band * .74 - 2 * (props.series.length - 1)) / props.series.length));
    const group = size * props.series.length + 2 * (props.series.length - 1);
    return props.series.flatMap((row, slot) => row.values.map((value, index) => {
      if (!value) return null;
      const from = x(index) - group / 2 + slot * (size + 2);
      const head = y(value);
      const round = Math.min(4, size / 2, base - head);
      return <path key={row.key + index} fill={row.color} d={`M${from} ${base}V${head + round}q0 ${-round} ${round} ${-round}h${size - 2 * round}q${round} 0 ${round} ${round}V${base}z`}/>;
    }));
  }}/>;
}

/** Change over time. Stacked areas add up; the others share one baseline. */
export function AreaChart({ stacked, ...props }: PlotProps & { stacked?: boolean }) {
  const lower = props.categories.map(() => 0);
  const layers = props.series.map(row => ({ row, points: row.values.flatMap((value, index) => {
    if (value == null) return [];
    const from = stacked ? lower[index] : 0;
    if (stacked) lower[index] += value;
    return [{ index, from, to: from + value }];
  }) }));
  return <Plot {...props} max={stacked ? Math.max(0, ...lower) : largest(props.series)} draw={({ x, y, active }) => layers.map(({ row, points }) => {
    if (!points.length) return null;
    const upper = points.map(point => `${x(point.index)} ${y(point.to)}`).join('L');
    const shape = `M${upper}L${[...points].reverse().map(point => `${x(point.index)} ${y(point.from)}`).join('L')}z`;
    const end = points.find(point => point.index === active) ?? points[points.length - 1];
    return <g key={row.key}>
      <path d={shape} fill={row.color} fillOpacity={stacked ? .8 : .12} stroke={stacked ? color.surface : 'none'} strokeWidth={stacked ? 1.5 : 0}/>
      {!stacked && <><path d={'M' + upper} fill="none" stroke={row.color} strokeWidth={2} strokeLinejoin="round" strokeLinecap="round"/>
        <circle cx={x(end.index)} cy={y(end.to)} r={4} fill={row.color} stroke={color.surface} strokeWidth={2}/></>}
    </g>;
  })}/>;
}

export interface Bar { key: string; label: string; value: number; text: ReactNode; detail?: ReactNode; title?: string; tone?: Tone; to?: string; onClick?: () => void;
  /** The amount this bar is measured against, such as a budget. Without it all bars share one scale. */
  of?: number | null }
const pressable = (item: { to?: string; onClick?: () => void }) => ({
  Line: (item.to || item.onClick ? ButtonBase : Box) as typeof ButtonBase,
  props: item.to ? { component: RouterLink, to: item.to } : item.onClick ? { onClick: item.onClick } : { component: 'div' },
  hover: (item.to || item.onClick) ? { '&:hover': { bgcolor: 'action.hover' }, '&:active': { bgcolor: 'action.selected' } } : {},
});

/** Ranked amounts, or amounts against a reference. Each line opens its own records. */
export function HorizontalBarChart({ label, bars }: { label: string; bars: Bar[] }) {
  const max = Math.max(1, ...bars.map(bar => bar.value));
  return <Box component="ul" aria-label={label} sx={{ listStyle: 'none', m: 0, p: 0, mx: -1, flex: 1, alignContent: 'space-evenly', display: 'grid', gridTemplateColumns: 'fit-content(56%) minmax(24px,1fr) auto', columnGap: 1.25, '& > li': { gridColumn: '1 / -1', display: 'grid', gridTemplateColumns: 'subgrid' } }}>
    {bars.map(bar => {
      const { Line, props, hover } = pressable(bar);
      const share = bar.of === undefined ? bar.value / max : bar.of ? bar.value / bar.of : 0;
      const fill = bar.tone ? tones[bar.tone].fill : color.brand;
      return <li key={bar.key}><Line {...props} title={bar.title} sx={{ width: '100%', gridColumn: '1 / -1', display: 'grid', gridTemplateColumns: 'subgrid', alignItems: 'center', textAlign: 'left', px: 1, py: .4, minHeight: { xs: 40, md: 29 }, borderRadius: 1, ...hover }}>
        <Typography component="span" variant="body2" sx={{ lineHeight: 1.3, minWidth: 0, overflowWrap: 'anywhere' }}>{bar.label}
          {bar.detail && <Typography component="span" variant="caption" color="text.secondary"> · {bar.detail}</Typography>}</Typography>
        <Box component="span" aria-hidden sx={{ height: 9, borderRadius: 1, bgcolor: bar.of === null ? 'transparent' : 'action.hover', overflow: 'hidden' }}>
          <Box component="span" sx={{ display: 'block', height: '100%', borderRadius: 1, width: Math.min(1, share) * 100 + '%', minWidth: bar.value > 0 && share > 0 ? 3 : 0, bgcolor: fill }}/></Box>
        <Typography component="span" variant="body2" fontWeight={600} sx={{ minWidth: 28, textAlign: 'right', fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}>{bar.text}</Typography>
      </Line></li>;
    })}
  </Box>;
}

export interface Part { key: string; name: string; color: string }
/** Parts of a whole, one bar per row. The parts must not overlap. With `tall` a single bar carries its numbers. */
export function StackedBarChart({ label, parts, rows, tall, onSelect }: {
  label: string; parts: Part[]; rows: { key: string; label?: string; values: number[]; note?: ReactNode }[]; tall?: boolean; onSelect?: (part: string) => void;
}) {
  const totals = rows.map(row => row.values.reduce((sum, value) => sum + value, 0));
  const max = Math.max(1, ...totals);
  return <Stack gap={1} role="group" aria-label={label}>
    <ChartLegend items={parts.map((part, index) => ({ ...part, value: rows.reduce((sum, row) => sum + row.values[index], 0), onClick: onSelect && (() => onSelect(part.key)) }))}/>
    {rows.map((row, index) => <Stack key={row.key} gap={.4}>
      {row.label && <Stack direction="row" justifyContent="space-between" gap={1}><Typography variant="body2" noWrap title={row.label}>{row.label}</Typography>
        <Typography variant="caption" color="text.secondary" noWrap>{row.note ?? totals[index]}</Typography></Stack>}
      <Box role="img" aria-label={(row.label ?? label) + ': ' + parts.map((part, slot) => part.name + ' ' + row.values[slot]).join(', ')} sx={{ display: 'flex', gap: '2px', height: tall ? 26 : 10, width: totals[index] / max * 100 + '%', borderRadius: 1, overflow: 'hidden', ...(!totals[index] && { width: '100%', bgcolor: 'action.hover' }) }}>
        {parts.map((part, slot) => row.values[slot] > 0 && <Box key={part.key} title={part.name + ': ' + row.values[slot]} onClick={onSelect && (() => onSelect(part.key))} sx={{ flex: row.values[slot], minWidth: 3, bgcolor: part.color, borderRadius: .5, display: 'flex', alignItems: 'center', px: tall ? .75 : 0, color: '#fff', fontSize: 12, fontWeight: 700, cursor: onSelect ? 'pointer' : 'default', '&:hover': { filter: 'brightness(1.08)' } }}>
          {tall && row.values[slot] / totals[index] > .08 ? row.values[slot] : null}</Box>)}
      </Box>
    </Stack>)}
  </Stack>;
}

const point = (center: number, radius: number, turn: number) => `${center + radius * Math.sin(turn * 2 * Math.PI)} ${center - radius * Math.cos(turn * 2 * Math.PI)}`;
const arc = (center: number, radius: number, from: number, to: number) => `M${point(center, radius, from)}A${radius} ${radius} 0 ${to - from > .5 ? 1 : 0} 1 ${point(center, radius, to)}`;

export interface Slice { key: string; name: string; value: number; text?: ReactNode; color: string; to?: string; onClick?: () => void }
/** Shares of one whole. Only for groups that do not overlap; overlapping warnings belong in bars. */
export function DonutChart({ label, slices, center, caption, size = 108 }: { label: string; slices: Slice[]; center: ReactNode; caption?: string; size?: number }) {
  const total = slices.reduce((sum, slice) => sum + slice.value, 0);
  const share = (value: number) => total ? Math.round(value / total * 100) + '%' : '—';
  const middle = size / 2;
  const radius = middle - 9;
  const gap = slices.filter(slice => slice.value > 0).length > 1 ? 1.5 / (2 * Math.PI * radius) : 0;
  const starts = slices.map((_, index) => slices.slice(0, index).reduce((sum, slice) => sum + slice.value, 0) / (total || 1));
  return <Stack direction="row" flexWrap="wrap" alignItems="center" justifyContent="center" columnGap={1.5} rowGap={1} role="group" aria-label={label} sx={{ minWidth: 0, flex: 1 }}>
    <Box sx={{ position: 'relative', width: size, height: size, flex: 'none' }}>
      <svg aria-hidden width={size} height={size}>
        <circle cx={middle} cy={middle} r={radius} fill="none" stroke={color.neutralSoft} strokeWidth={15}/>
        {slices.map((slice, index) => { const part = slice.value / (total || 1); return part > 0 && (part >= .9999
          ? <circle key={slice.key} cx={middle} cy={middle} r={radius} fill="none" stroke={slice.color} strokeWidth={15}/>
          : <path key={slice.key} d={arc(middle, radius, starts[index] + gap, Math.max(starts[index] + gap + .004, starts[index] + part - gap))} fill="none" stroke={slice.color} strokeWidth={15}><title>{slice.name + ': ' + share(slice.value)}</title></path>); })}
      </svg>
      <Center value={center} caption={caption}/>
    </Box>
    <Stack component="ul" sx={{ listStyle: 'none', m: 0, p: 0, flex: '1 1 104px', maxWidth: 190, minWidth: 0 }}>{slices.map(slice => {
      const { Line, props, hover } = pressable(slice);
      return <li key={slice.key}><Line {...props} sx={{ width: '100%', display: 'flex', alignItems: 'flex-start', justifyContent: 'flex-start', textAlign: 'left', gap: .9, px: .75, py: .5, minHeight: { xs: 40, md: 32 }, borderRadius: 1, ...hover }}>
        <Box component="span" sx={{ pt: .5 }}><Swatch fill={slice.color}/></Box><Box component="span" sx={{ minWidth: 0 }}>
          <Typography component="span" display="block" variant="caption" color="text.secondary">{slice.name} <b>{share(slice.value)}</b></Typography>
          <Typography component="span" display="block" variant="body2" fontWeight={700}>{slice.text ?? slice.value.toLocaleString('vi-VN')}</Typography></Box>
      </Line></li>;
    })}</Stack>
  </Stack>;
}

const Center = ({ value, caption, bottom }: { value: ReactNode; caption?: string; bottom?: boolean }) => <Stack alignItems="center" justifyContent={bottom ? 'flex-end' : 'center'} sx={{ position: 'absolute', inset: 0, textAlign: 'center', pointerEvents: 'none' }}>
  <Typography component="span" sx={{ fontSize: 19, fontWeight: 700, lineHeight: 1.15, letterSpacing: '-.02em' }}>{value}</Typography>
  {caption && <Typography component="span" variant="caption" color="text.secondary" sx={{ maxWidth: 84, lineHeight: 1.25 }}>{caption}</Typography>}
</Stack>;
const percent = (value: number) => value.toLocaleString('vi-VN', { maximumFractionDigits: 1 }) + '%';

/** Progress towards one goal. `null` means there is no goal to measure against. */
export function RadialProgress({ label, value, caption, size = 124 }: { label: string; value: number | null; caption?: string; size?: number }) {
  const middle = size / 2;
  const radius = middle - 8;
  return <Box role="img" aria-label={label + ': ' + (value == null ? 'chưa có' : percent(value))} sx={{ position: 'relative', width: size, height: size, flex: 'none' }}>
    <svg aria-hidden width={size} height={size}><circle cx={middle} cy={middle} r={radius} fill="none" stroke={color.brandSoft} strokeWidth={12}/>
      {value != null && value > 0 && (value >= 100 ? <circle cx={middle} cy={middle} r={radius} fill="none" stroke={tones.success.fill} strokeWidth={12}/>
        : <path d={arc(middle, radius, 0, value / 100)} fill="none" stroke={color.brand} strokeWidth={12} strokeLinecap="round"/>)}</svg>
    <Center value={value == null ? '—' : percent(value)} caption={caption}/>
  </Box>;
}

/** How much of a limit is used. Past the limit the scale grows and the limit stays marked. */
export function GaugeChart({ label, value, caption, size = 176 }: { label: string; value: number | null; caption?: string; size?: number }) {
  const middle = size / 2;
  const radius = middle - 9;
  const top = value != null && value > 100 ? Math.ceil(value / 25) * 25 : 100;
  const turn = (amount: number) => -.25 + Math.min(1, amount / top) / 2;
  const over = value != null && value > 100;
  return <Box role="img" aria-label={label + ': ' + (value == null ? 'chưa có' : percent(value))} sx={{ position: 'relative', width: size, height: middle + 8, flex: 'none' }}>
    <svg aria-hidden width={size} height={middle + 8}><path d={arc(middle, radius, -.25, .25)} fill="none" stroke={over ? color.dangerSoft : color.brandSoft} strokeWidth={15} strokeLinecap="round"/>
      {value != null && value > 0 && <path d={arc(middle, radius, -.25, Math.max(-.249, turn(value)))} fill="none" stroke={over ? tones.danger.fill : color.brand} strokeWidth={15} strokeLinecap="round"/>}
      {over && <path d={`M${point(middle, radius - 10, turn(100))}L${point(middle, radius + 9, turn(100))}`} stroke={color.text} strokeWidth={2}/>}</svg>
    <Center bottom value={value == null ? '—' : percent(value)} caption={caption}/>
  </Box>;
}

/** The shape of recent values beside a headline figure. The last one is emphasised; the exact numbers are in the chart or report the card opens. */
export function Sparkline({ values, width = 84, height = 26 }: { values: (number | null)[]; width?: number; height?: number }) {
  const known = values.flatMap(value => value == null ? [] : [value]);
  const max = Math.max(...known, 0);
  if (known.length < 2 || !max) return null;
  const size = width / values.length;
  return <svg aria-hidden width={width} height={height} style={{ display: 'block' }}>{values.map((value, index) => value != null &&
    <rect key={index} x={index * size} width={Math.max(2, size - 2)} y={height - Math.max(1.5, value / max * height)} height={Math.max(1.5, value / max * height)} rx={1.5} fill={color.brand} fillOpacity={index === known.length - 1 ? 1 : .36}/>)}</svg>;
}
