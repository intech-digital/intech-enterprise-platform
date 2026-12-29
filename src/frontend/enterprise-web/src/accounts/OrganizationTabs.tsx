import { RouteTabs } from '../ui';

const items = [{ value: 'tree', label: 'Sơ đồ', to: '/admin/organizations' }, { value: 'companies', label: 'Công ty', to: '/admin/organizations?view=companies' }, { value: 'units', label: 'Đơn vị', to: '/admin/organizations?view=units' },
  { value: 'departments', label: 'Phòng ban', to: '/admin/departments' }, { value: 'positions', label: 'Chức vụ', to: '/admin/positions' }];
export const OrganizationTabs = ({ value }: { value: string }) => <RouteTabs label="Cơ cấu tổ chức" value={value} items={items}/>;
