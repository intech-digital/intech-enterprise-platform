import { useEffect, useState } from 'react';
import { useLocation, useSearchParams } from 'react-router-dom';

const delay = 300;
export const normalizeVietnamese = (text: string) => text.toLocaleLowerCase('vi').normalize('NFD').replace(/\p{M}/gu, '').replace(/đ/g, 'd').trim();

export function useDebouncedValue(value: string) {
  const [settled, setSettled] = useState(value);
  useEffect(() => {
    const timer = window.setTimeout(() => setSettled(value), delay);
    return () => window.clearTimeout(timer);
  }, [value]);
  return settled;
}

const trim = (value: string) => value.trim();

export function useUrlFilter(key: string, fallback = '', normalize: (value: string) => string | null = trim) {
  const [params, setParams] = useSearchParams();
  const { pathname } = useLocation();
  const applied = params.get(key) ?? fallback;
  const [draft, setDraft] = useState<{ path: string; from: string; value: string }>();
  const typedHere = draft?.path === pathname && draft.from === applied;
  const value = typedHere ? draft.value : applied;
  const nextValue = normalize(value);
  useEffect(() => {
    if (!typedHere || nextValue === null || nextValue === applied) return;
    const timer = window.setTimeout(() => {
      setDraft({ path: pathname, from: nextValue, value });
      setParams(current => {
        const next = new URLSearchParams(current);
        if (nextValue && nextValue !== fallback) next.set(key, nextValue); else next.delete(key);
        next.delete('page');
        return next;
      }, { replace: true });
    }, delay);
    return () => window.clearTimeout(timer);
  }, [applied, fallback, key, nextValue, pathname, setParams, typedHere, value]);
  return { value, setValue: (value: string) => setDraft({ path: pathname, from: applied, value }) };
}
