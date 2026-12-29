/** File sizes read the same on every screen. */
export function bytes(value: number | null | undefined) {
  if (value == null) return '—';
  const units = ['B', 'KB', 'MB', 'GB', 'TB'];
  const power = value > 0 ? Math.min(units.length - 1, Math.floor(Math.log(value) / Math.log(1024))) : 0;
  return (value / 1024 ** power).toLocaleString('vi-VN', { maximumFractionDigits: power ? 1 : 0 }) + ' ' + units[power];
}

/** The business date, whatever the clock of the device says. */
export function vietnamToday(): string { return new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Ho_Chi_Minh', year: 'numeric', month: '2-digit', day: '2-digit' }).format(new Date()); }