import type { MouseEvent } from 'react';

const detail = '[data-record-detail]:not([disabled]):not([aria-disabled="true"])';
const interactive = 'a,button,input,select,textarea,label,summary,[role="button"],[role="link"],[role="checkbox"],[role="combobox"],[role="switch"],[contenteditable]';

export function openRecordDetails(event: MouseEvent<HTMLElement>) {
  const target = event.target;
  if (event.defaultPrevented || event.button !== 0 || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey ||
      !(target instanceof Element) || !event.currentTarget.contains(target) || target.closest(interactive) ||
      event.currentTarget.ownerDocument.getSelection()?.type === 'Range') return;
  const action = event.currentTarget.querySelector<HTMLElement>(detail);
  action?.focus({ preventScroll: true });
  action?.click();
}

export const recordDetailsStyle = {
  [`&:has(${detail})`]: {
    cursor: 'pointer',
    transition: 'background-color 120ms ease',
    '&:hover, &:focus-within': { bgcolor: 'action.hover' },
    '@media (prefers-reduced-motion: reduce)': { transition: 'none' },
  },
};
