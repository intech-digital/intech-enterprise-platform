import { SvgIcon } from '@mui/material';

const paths = {
  home: 'M3 10l9-7 9 7v10H3zM9 20v-6h6v6',
  sales: 'M4 20h16M6 16v-5m6 5V8m6 8V4',
  account: 'M8 7a4 4 0 1 0 8 0 4 4 0 1 0-8 0M4 21v-2c0-6 16-6 16 0v2',
  organization: 'M3 21h18M6 21V5l12-2v18M10 8h1m2 0h1m-4 4h1m2 0h1m-4 4h1m2 0h1',
  data: 'M3 7h18v13H3zM5 3h14l2 4M9 11h6',
  arrow: 'M4 12h15m-5-5 5 5-5 5',
  chevron: 'M9 5l7 7-7 7',
  chat: 'M4 4h16v12H9l-5 4zM8 8h8m-8 4h5',
  move: 'M12 3v18M3 12h18M9 6l3-3 3 3M9 18l3 3 3-3M6 9l-3 3 3 3M18 9l3 3-3 3',
  close: 'M6 6l12 12M18 6 6 18',
} as const;

export type WorkspaceIconName = keyof typeof paths;

export function WorkspaceIcon({ name }: { name: WorkspaceIconName }) {
  return <SvgIcon fontSize="small" aria-hidden="true"><path d={paths[name]} stroke="currentColor" strokeWidth="1.7" fill="none" strokeLinecap="round" strokeLinejoin="round"/></SvgIcon>;
}
