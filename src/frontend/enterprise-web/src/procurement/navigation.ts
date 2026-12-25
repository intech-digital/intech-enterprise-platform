import type { Workspace } from './api';

const icons = {
  grid: 'M4 4h6v6H4zM14 4h6v6h-6zM4 14h6v6H4zM14 14h6v6h-6z',
  project: 'M3 21h18M5 21V5l12-2v18M9 9h1m-1 4h1m-1 4h1',
  list: 'M5 3h14v18H5zM8 8h8m-8 4h8m-8 4h6',
  check: 'M4 5h16v14H4zM8 12l3 3 5-6',
  inventory: 'M3 7h18v13H3zM5 3h14l2 4M9 11h6',
  finance: 'M3 6h18v13H3zM3 10h18M7 15h4',
  chart: 'M4 20h16M6 16v-5m6 5V8m6 8V4',
};

export interface ProcurementScreen {
  id: string; label: string; to: string; icon: string; actions: string[];
  view?: string; coreAdmin?: boolean; creation?: boolean;
}
interface MenuGroup { label: string; icon: string; children: ProcurementScreen[] }
type Entry = ProcurementScreen | MenuGroup;
const screen = (id: string, label: string, path: string, icon: string, actions: string[] = [], options: Partial<ProcurementScreen> = {}): ProcurementScreen =>
  ({ id, label, to: '/procurement' + path, icon, actions, ...options });
const group = (label: string, icon: string, ...children: ProcurementScreen[]): MenuGroup => ({ label, icon, children });

const approvals = ['proposal.sign.controller', 'proposal.sign.site_lead', 'proposal.sign.director',
  'norm.approve', 'evaluation.approve', 'payment.approve', 'catalog.approve'];
const menu: { title: string; items: Entry[] }[] = [
  { title: 'Tổng quan', items: [screen('tong-quan', 'Tổng quan', '', icons.grid)] },
  { title: 'Dự án & định mức', items: [
    group('Dự án', icons.project,
      screen('du-an', 'Dự án triển khai', '/projects', icons.project, ['project.read', 'project.configure'], { creation: true }),
      screen('cong-ty', 'Công ty', '/companies', icons.project, [], { coreAdmin: true }),
      screen('phan-du-an', 'Phân quyền dự án', '/projects', icons.check, ['project.access.manage'], { view: 'access' })),
    group('Định mức', icons.list,
      screen('dinh-muc', 'Định mức dự án', '/projects', icons.list, ['norm.read', 'norm.write', 'norm.price'], { view: 'norm' }),
      screen('de-xuat-dm', 'Đề xuất định mức', '/projects', icons.list, ['norm.read', 'norm.write', 'norm.price'], { view: 'norm-request' })),
  ] },
  { title: 'Mua hàng', items: [
    screen('lap-de-xuat', 'Lập đề xuất', '/proposals', icons.list, ['proposal.write'], { view: 'mine' }),
    group('Mua hàng', icons.list,
      screen('de-xuat', 'Kiểm soát đề xuất MH', '/proposals', icons.list, ['proposal.read'], { view: 'control' }),
      screen('ncc', 'So sánh nhà cung cấp', '/proposals', icons.list, ['evaluation.read', 'evaluation.write'], { view: 'quotes' })),
    screen('ky-duyet', 'Ký duyệt', '/approvals', icons.check, approvals),
    screen('timeline', 'Timeline', '/timeline', icons.chart, ['report.read']),
    screen('chung-tu', 'Chứng từ', '/documents', icons.list, ['attachment.read']),
  ] },
  { title: 'Kho & công trình', items: [
    screen('cong-trinh', 'Vật tư công trình', '/inventory', icons.inventory, ['inventory.read', 'inventory.write']),
    screen('kiem-ke', 'Kiểm kê kho', '/inventory', icons.check, ['inventory.read', 'inventory.write', 'inspection.write', 'inspection.approve'], { view: 'stocktake' }),
  ] },
  { title: 'Tài chính & dữ liệu', items: [
    group('Thanh toán NCC', icons.finance,
      screen('thanh-toan', 'Đề xuất thanh toán', '/payments', icons.finance, ['payment.read', 'payment.write', 'payment.post', 'payment.approve']),
      screen('nha-cung-cap', 'Thông tin NCC', '/suppliers', icons.project, ['supplier.read', 'supplier.write'])),
    group('Mã vật tư', icons.inventory,
      screen('thu-vien-ma', 'Thư viện mã hạng mục', '/projects', icons.inventory, ['catalog.read', 'catalog.maintain'], { view: 'catalog' }),
      screen('tao-ma', 'Tạo mã mới', '/projects', icons.list, ['catalog.read', 'catalog.request'], { view: 'code-request' }),
      screen('quy-uoc', 'Thư viện quy ước', '/projects', icons.list, ['catalog.read', 'business_config.write'], { view: 'conventions' }),
      screen('nhap-file', 'Nhập file', '/projects', icons.inventory, ['norm.write', 'proposal.write', 'evaluation.write', 'catalog.request'], { view: 'import' }),
      screen('lich-su-gia', 'Lịch sử giá', '/reports', icons.chart, ['price.read'], { view: 'prices' })),
  ] },
  { title: 'Phân tích', items: [
    group('Báo cáo', icons.chart,
      screen('bao-cao', 'Báo cáo mua hàng', '/reports', icons.chart, ['report.read']),
      screen('bao-cao-tc', 'Báo cáo thi công', '/construction-report', icons.chart, ['report.read'])),
  ] },
  { title: 'Hệ thống', items: [
    group('Cài đặt', icons.check,
      screen('cai-dat', 'Chữ ký của tôi', '/signatures', icons.check, ['signature.write']),
      screen('nhan-vien', 'Tài khoản nhân viên', '/employees', icons.project, [], { coreAdmin: true }),
      screen('mat-khau', 'Đổi mật khẩu', '/password', icons.check),
      screen('ly-do', 'Lý do phát sinh', '/projects', icons.list, ['business_config.write'], { view: 'reasons' })),
  ] },
];

export const procurementScreens = menu.flatMap(section => section.items.flatMap(item => 'children' in item ? item.children : [item]));

export function screenAllowed(item: ProcurementScreen, workspace: Workspace, admin: boolean) {
  if (item.coreAdmin) return admin;
  return !item.actions.length || Boolean(item.creation && workspace.creation.length)
    || workspace.projects.some(project => project.grants.some(grant => item.actions.includes(grant.key)));
}

export function procurementMenu(workspace: Workspace | undefined, admin: boolean) {
  if (!workspace) return [];
  const visible = (item: ProcurementScreen) => screenAllowed(item, workspace, admin);
  return menu.map(section => ({ ...section, items: section.items.flatMap<Entry>(item =>
    'children' in item ? (item.children.some(visible) ? [{ ...item, children: item.children.filter(visible) }] : [])
      : visible(item) ? [item] : []) })).filter(section => section.items.length);
}

export function procurementPage(path: string, params: URLSearchParams) {
  if (path.startsWith('/procurement/proposals/')) {
    const id = params.get('tab') === 'quote' ? 'ncc'
      : params.get('tab') === 'tracking' || params.get('view') === 'control' ? 'de-xuat' : 'lap-de-xuat';
    return procurementScreens.find(item => item.id === id);
  }
  const legacyTab = path.endsWith('/projects') ? params.get('tab') : null;
  const view = params.get('view') ?? (legacyTab && ['norm', 'access', 'catalog'].includes(legacyTab) ? legacyTab : undefined);
  const screens = procurementScreens.filter(item => path === item.to);
  if (path === '/procurement/proposals' && !view) return undefined;
  return screens.find(item => item.view === view) ?? screens.find(item => !item.view);
}

export function procurementTarget(item: ProcurementScreen, params: URLSearchParams) {
  const search = new URLSearchParams();
  for (const key of ['company', 'unit', 'project', 'projectType']) {
    const value = params.get(key);
    if (value) search.set(key, value);
  }
  if (item.view) search.set('view', item.view);
  return { pathname: item.to, search: search.toString() };
}
