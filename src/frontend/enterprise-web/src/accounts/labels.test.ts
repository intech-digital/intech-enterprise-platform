import { expect, test } from 'vitest';
import { actionLabel } from './audit-labels';
import { bytes, packageState, type BackupPackage } from './backup-model';
import { editorSection } from './model';
import { groupPermissions } from './permissions';

test('audit codes read as Vietnamese and unknown codes stay visible', () => {
  expect(actionLabel('proposal.submit')).toBe('Trình duyệt đề xuất mua hàng');
  expect(actionLabel('identity.login_locked')).toBe('Khóa đăng nhập');
  expect(actionLabel('future.unknown_code')).toBe('future.unknown_code');
});
test('a backup is only called recoverable after a real restore test', () => {
  const row = { state: 'available', restoreTestedAt: null } as BackupPackage;
  expect(packageState(row).tone).toBe('warning');
  expect(packageState({ ...row, restoreTestedAt: '2026-12-29T00:00:00Z' }).label).toBe('Khôi phục được');
  expect(packageState({ ...row, state: 'corrupt', restoreTestedAt: '2026-12-29T00:00:00Z' }).tone).toBe('danger');
  expect(bytes(1536)).toBe('1,5 KB');
});
test('permission groups keep every server permission', () => {
  const groups = groupPermissions([{ code: 'price.read', name: 'a' }, { code: 'new_area.read', name: 'b' }]);
  expect(groups.map(group => [group.label, group.items.length])).toEqual([['Xem giá', 1], ['Khác', 1]]);
});
test('unknown account sections open the overview', () => expect(editorSection('nope')).toBe('overview'));
