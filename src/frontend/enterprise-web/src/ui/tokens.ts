// INTECH ERP design tokens. Every shared component and the MUI theme read from this file.
// Text steps are darker than the matching fills so that 13px labels keep a 4.5:1 contrast on their soft background.
export const color = {
  brand: '#0f766e', brandDark: '#115e59', brandSoft: '#e6f4f1', brandTint: '#f3faf8',
  canvas: '#f5f7fa', surface: '#ffffff', sunken: '#f8fafc', hover: '#f1f5f9', line: '#e2e8f0', lineStrong: '#c3cedb',
  text: '#1e293b', textMuted: '#56657a',
  danger: '#c01c1c', dangerFill: '#dc2626', dangerSoft: '#fdecec', warning: '#9a4a06', warningFill: '#d97706', warningSoft: '#fdf3e1',
  success: '#166f36', successFill: '#15803d', successSoft: '#e7f5ec', info: '#1d55d0', infoFill: '#2563eb', infoSoft: '#eaf1fe', neutralSoft: '#eef2f6',
  /** The goal beside a result: quieter than the result itself. */
  chartTarget: '#b4c0ce',
  // Module cards on the home page: a quiet edge and icon tint per module.
  moduleBrand: '#6fae9f', moduleBlue: '#8fabc4', moduleBlueSoft: '#e8f0f8', moduleBlueInk: '#2f5f8a', moduleSlate: '#a5b4bb',
  nav: '#14262b', navHover: '#1e363c', navActive: '#1c4742', navText: '#d3dee1', navMuted: '#94a9af', navAccent: '#4fd1c0', navLine: '#263d43',
} as const;

/** Fixed categorical order for charts, checked for colour-vision deficiency. A series keeps its slot when others are filtered out. */
export const series = ['#0f8f80', '#d97706', '#2f6fe0', '#d1558f', '#4d9221', '#7a5bd0', '#d4552a', '#0f86b8'] as const;

export const layout = { header: 56, sidebar: 248, sidebarCompact: 64, content: 1680, radius: 8 } as const;

export type Tone = 'success' | 'warning' | 'danger' | 'info' | 'neutral';
export const tones: Record<Tone, { text: string; soft: string; fill: string }> = {
  success: { text: color.success, soft: color.successSoft, fill: color.successFill }, warning: { text: color.warning, soft: color.warningSoft, fill: color.warningFill },
  danger: { text: color.danger, soft: color.dangerSoft, fill: color.dangerFill }, info: { text: color.info, soft: color.infoSoft, fill: color.infoFill },
  neutral: { text: color.textMuted, soft: color.neutralSoft, fill: '#8795a8' },
};

/** Kept for assistive technology, not drawn. */
export const srOnly = { position: 'absolute', width: '1px', height: '1px', m: '-1px', p: 0, overflow: 'hidden', clip: 'rect(0 0 0 0)', whiteSpace: 'nowrap', border: 0 } as const;
