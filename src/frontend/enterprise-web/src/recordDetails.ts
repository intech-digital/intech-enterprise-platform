import type { MouseEvent } from 'react';

const detail = '[data-record-detail]:not([disabled]):not([aria-disabled="true"])';
const interactive = 'a,button,input,select,textarea,label,summary,[role="button"],[role="link"],[role="checkbox"],[role="combobox"],[role="switch"],[role="tab"],[role="menuitem"],[contenteditable],[data-row-ignore]';

/** A plain click on the record itself: not on a control inside it, not in a portal such as a menu, not the end of a text selection. */
export function isRecordClick(event: MouseEvent<HTMLElement>) {
  const target = event.target;
  return !(event.defaultPrevented || event.button !== 0 || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey ||
    !(target instanceof Element) || !event.currentTarget.contains(target) || target.closest(interactive) ||
    event.currentTarget.ownerDocument.getSelection()?.type === 'Range');
}

/** Rows without a `data-record-detail` control stay read-only: no pointer, no hover and no action. */
export function openRecordDetails(event: MouseEvent<HTMLElement>) {
  if (!isRecordClick(event)) return;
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
