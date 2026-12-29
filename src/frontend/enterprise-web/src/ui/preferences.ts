import { useEffect, useState, useSyncExternalStore } from 'react';

/** One row density for every table. The theme reads it from the document element, so no table re-renders. */
export type Density = 'standard' | 'compact';
const densityKey = 'intech.erp.density';
const listeners = new Set<() => void>();
const readDensity = (): Density => {
  try { return window.localStorage.getItem(densityKey) === 'compact' ? 'compact' : 'standard'; } catch { return 'standard'; }
};
let density = readDensity();
const show = () => { document.documentElement.dataset.density = density; };
show();

export function setDensity(next: Density) {
  density = next;
  show();
  try { window.localStorage.setItem(densityKey, next); } catch { /* the choice still applies to this visit */ }
  listeners.forEach(listener => listener());
}
export const useDensity = () => useSyncExternalStore(listener => { listeners.add(listener); return () => { listeners.delete(listener); }; }, () => density);

/** List filters survive moving between pages. Memory only: a reload, a sign-in or a sign-out starts fresh. */
const kept = new Map<string, unknown>();
export const forgetKept = () => { kept.clear(); reports = {}; showReports(); };
export const recall = <T>(key: string, initial: T) => kept.has(key) ? kept.get(key) as T : initial;
export const remember = (key: string, value: unknown) => { kept.set(key, value); };
/** `linked` is the value a dashboard link asks for; it wins over the kept one so that the list shows the records the figure counted. */
export function useKept<T>(key: string, initial: T, linked?: T) {
  const state = useState<T>(() => linked !== undefined ? linked : recall(key, initial));
  const [value] = state;
  useEffect(() => { kept.set(key, value); }, [key, value]);
  return state;
}

/** Links from a dashboard carry this mark: the list then ignores filters kept from an earlier visit. */
export const fromDashboard = { from: 'dashboard' } as const;
export const isFromDashboard = (params: URLSearchParams) => params.get('from') === fromDashboard.from;

/** Which reports are open, for this browser session. A sign-out forgets it. */
const reportKey = 'intech.erp.reports';
const reportListeners = new Set<() => void>();
const readReports = (): Record<string, boolean> => {
  try { return JSON.parse(window.sessionStorage.getItem(reportKey) ?? '{}') as Record<string, boolean>; } catch { return {}; }
};
let reports = readReports();
function showReports() {
  try { window.sessionStorage.setItem(reportKey, JSON.stringify(reports)); } catch { /* the choice still applies to this visit */ }
  reportListeners.forEach(listener => listener());
}
export const setReportOpen = (id: string, open: boolean) => { reports = { ...reports, [id]: open }; showReports(); };
export function useReportSection(id: string, initial = false) {
  const open = useSyncExternalStore(listener => { reportListeners.add(listener); return () => { reportListeners.delete(listener); }; }, () => reports[id] ?? initial);
  return [open, (value: boolean) => setReportOpen(id, value)] as const;
}
