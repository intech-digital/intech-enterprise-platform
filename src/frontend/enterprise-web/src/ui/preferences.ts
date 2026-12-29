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
export const forgetKept = () => kept.clear();
export function useKept<T>(key: string, initial: T) {
  const state = useState<T>(() => kept.has(key) ? kept.get(key) as T : initial);
  const [value] = state;
  useEffect(() => { kept.set(key, value); }, [key, value]);
  return state;
}
