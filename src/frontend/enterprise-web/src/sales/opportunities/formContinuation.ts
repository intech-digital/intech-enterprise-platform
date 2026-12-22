import { useRef, useState, type SetStateAction } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import type { Session } from '../../core-api';

type FormValues = Record<string, string>;
interface ContinuedForm { values: FormValues; version?: number }

/** Keeps edits in the current login session, outside the sales query invalidation and browser storage. */
export function useFormContinuation(initial: FormValues, version?: number, formKey?: string) {
  const cache = useQueryClient();
  const userId = cache.getQueryData<Session>(['session'])?.user.id;
  const key = formKey && userId ? ['sales-form-input', userId, formKey] : undefined;
  const [restored] = useState(() => key && cache.getQueryData<ContinuedForm>(key));
  const [values, setCurrent] = useState(() => restored?.values ?? initial);
  const latest = useRef(values);
  const [baseVersion, setVersion] = useState(() => restored ? restored.version : version);

  const setValues = (update: SetStateAction<FormValues>) => {
    const next = typeof update === 'function' ? update(latest.current) : update;
    latest.current = next;
    if (key) {
      cache.setQueryDefaults(['sales-form-input'], { gcTime: Infinity });
      cache.setQueryData<ContinuedForm>(key, { values: next, version: baseVersion });
    }
    setCurrent(next);
  };
  const clear = () => { if (key) cache.removeQueries({ queryKey: key, exact: true }); };
  const reset = () => {
    clear();
    latest.current = initial;
    setCurrent(initial);
    setVersion(version);
  };

  return { values, setValues, baseVersion, clear, reset, key, changedOnServer: Boolean(restored && baseVersion !== version) };
}
