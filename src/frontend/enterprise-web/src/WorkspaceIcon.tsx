import { SvgIcon } from '@mui/material';

const paths = {
  home: 'M3 10l9-7 9 7v10H3zM9 20v-6h6v6',
  sales: 'M6 20v-4m4 4v-6m4 6v-5m4 5v-8M4 12l5-4 4 3 7-6m-4 0h4v4',
  account: 'M8 7a4 4 0 1 0 8 0 4 4 0 1 0-8 0M4 21v-2c0-6 16-6 16 0v2',
  organization: 'M3 21h18M6 21V5l12-2v18M10 8h1m2 0h1m-4 4h1m2 0h1m-4 4h1m2 0h1',
  data: 'M3 7h18v13H3zM5 3h14l2 4M9 11h6',
  cart: 'M3 4h2.5l2.4 11h9.8L20 7.5H6.3M8.5 19.5a1 1 0 1 0 2 0 1 1 0 1 0-2 0M15.5 19.5a1 1 0 1 0 2 0 1 1 0 1 0-2 0',
  tasks: 'M9 4H6v17h12V4h-3M9 3h6v4H9zM9 11h1m2 0h3m-6 4h1m2 0h3',
  bell: 'M6 17V10a6 6 0 0 1 12 0v7l2 1H4zM10 21h4',
  package: 'M12 3l8 4.5v9L12 21l-8-4.5v-9zM4 7.5l8 4.5 8-4.5M12 12v9M8 5.2l8 4.6',
  arrow: 'M4 12h15m-5-5 5 5-5 5',
  chevron: 'M9 5l7 7-7 7',
  chat: 'M4 4h16v12H9l-5 4zM8 8h8m-8 4h5',
  move: 'M12 3v18M3 12h18M9 6l3-3 3 3M9 18l3 3 3-3M6 9l-3 3 3 3M18 9l3 3-3 3',
  close: 'M6 6l12 12M18 6 6 18',
  shield: 'M12 3l8 3v6c0 5-3.5 8-8 9-4.5-1-8-4-8-9V6zM9 12l2 2 4-4',
  settings: 'M4 7h10m4 0h2M4 17h2m4 0h10M14 7a2 2 0 1 0 4 0 2 2 0 1 0-4 0M6 17a2 2 0 1 0 4 0 2 2 0 1 0-4 0',
  backup: 'M4 6c0-4 16-4 16 0v12c0 4-16 4-16 0zM4 6c0 4 16 4 16 0M4 12c0 4 16 4 16 0',
  compare: 'M7 4v13m-3-3 3 3 3-3M17 20V7m-3 3 3-3 3 3',
  file: 'M6 3h8l5 5v13H6zM14 3v5h5M9 13h7m-7 4h5',
  lock: 'M6 11h12v9H6zM8 11V8a4 4 0 0 1 8 0v3M12 15v2',
  target: 'M3 12a9 9 0 1 0 18 0 9 9 0 1 0-18 0M8 12a4 4 0 1 0 8 0 4 4 0 1 0-8 0M12 12h.01',
  trophy: 'M8 4h8v6a4 4 0 0 1-8 0zM8 6H4c0 3 1.5 5 4 5m8-5h4c0 3-1.5 5-4 5M12 14v4M8 20h8',
  clock: 'M3 12a9 9 0 1 0 18 0 9 9 0 1 0-18 0M12 7v5l3 2',
  alert: 'M12 4 2.8 20h18.4zM12 10v4m0 3h.01',
  wallet: 'M4 7h14a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2H4zM4 7l11-3v3M16 13.5h.01',
  pen: 'M4 20l1-4L16.5 4.5l3 3L8 19zM14 7l3 3',
  truck: 'M2 6h12v10H2zM14 10h4l4 3v3h-8M5 18.5a1.5 1.5 0 1 0 3 0 1.5 1.5 0 1 0-3 0M16 18.5a1.5 1.5 0 1 0 3 0 1.5 1.5 0 1 0-3 0',
  calendar: 'M4 6h16v14H4zM4 10h16M8 3v5m8-5v5',
  users: 'M5.5 8a3.5 3.5 0 1 0 7 0 3.5 3.5 0 1 0-7 0M2 20c0-7 14-7 14 0M16 5a3.5 3.5 0 0 1 0 6.5M18 14.5c2.5.7 4 2.5 4 5.5',
  chart: 'M4 4v16h16M8 16v-4m4 4V8m4 8v-6',
  table: 'M4 5h16v14H4zM4 10h16M4 14.5h16M10 5v14',
  layers: 'M12 4l9 4.5-9 4.5-9-4.5zM3 13l9 4.5 9-4.5',
  history: 'M4 12a8 8 0 1 0 3-6.2L4 8M4 4v4h4M12 8v4l3 2',
} as const;

export type WorkspaceIconName = keyof typeof paths;

export function WorkspaceIcon({ name, size = 20 }: { name: WorkspaceIconName; size?: number }) {
  return <SvgIcon aria-hidden="true" sx={{ width: size, height: size }}><path d={paths[name]} stroke="currentColor" strokeWidth="1.7" fill="none" strokeLinecap="round" strokeLinejoin="round"/></SvgIcon>;
}
