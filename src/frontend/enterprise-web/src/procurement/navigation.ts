import type { Workspace } from './api';
import { canCreateProposal } from './api';

const icons = {
  grid: 'M4 4h6v6H4zM14 4h6v6h-6zM4 14h6v6H4zM14 14h6v6h-6z',
  project: 'M3 21h18M5 21V5l12-2v18M9 9h1m-1 4h1m-1 4h1',
  list: 'M5 3h14v18H5zM8 8h8m-8 4h8m-8 4h6',
  check: 'M4 5h16v14H4zM8 12l3 3 5-6',
  inventory: 'M3 7h18v13H3zM5 3h14l2 4M9 11h6',
  finance: 'M3 6h18v13H3zM3 10h18M7 15h4',
  chart: 'M4 20h16M6 16v-5m6 5V8m6 8V4',
  document: 'M5 3h9l5 5v13H5zM14 3v6h5M8 13h8m-8 4h6',
  edit: 'm4 17 11-11 3 3L7 20H4v-3m11-11 2-2a2 2 0 0 1 3 3l-2 2M12 20h8',
  timeline: 'M5 6h6m2 6h6M7 18h6M5 5v2m8 4v2m-6 4v2',
  compare: 'M3 5h18v14H3zM12 5v14M6 9h3m6 0h3M6 14h3m6 0h3',
  import: 'M12 16V4m-4 8 4 4 4-4M4 16v4h16v-4',
  books: 'M4 4h4v16H4zm7 0h4v16h-4zm6 1 3-1 3 15-3 1z',
  key: 'M15.5 14a4.5 4.5 0 1 0-4.3-6L4 15v5h5v-3h3v-3zM16 9h.01',
  people: 'M15 20v-2a4 4 0 0 0-4-4H7a4 4 0 0 0-4 4v2m14-6a4 4 0 0 1 4 4v2M13 7a4 4 0 1 1-8 0 4 4 0 0 1 8 0m4-4a4 4 0 0 1 0 8',
  signature: 'M3 18c3 0 7-6 7-11 0-5-4-3-4 3 0 4 2 8 5 8 2 0 2-3 4-3 1 0 0 3 2 3h4M3 21h18',
  settings: 'M4 6h16M4 12h16M4 18h16M8 4v4m8 2v4m-6 2v4',
  company: 'M3 21h18M6 21V8l6-5 6 5v13M10 11h4m-4 4h4',
  access: 'M12 3l8 3v6c0 5-3.5 8-8 9-4.5-1-8-4-8-9V6zM9 12l2 2 4-4',
  norm: 'M4 4h16v16H4zM4 9h16M9 9v11M13 13h4m-4 4h4',
  request: 'M6 3h8l5 5v13H6zM14 3v5h5M12 11v6m-3-3h6',
  control: 'M9 6h11M9 12h11M9 18h11M3 6l1 1 2-2m-3 7 1 1 2-2m-3 7 1 1 2-2',
  cart: 'M3 4h2.5l2.4 11h9.8L20 7.5H6.3M8.5 19.5a1 1 0 1 0 2 0 1 1 0 1 0-2 0M15.5 19.5a1 1 0 1 0 2 0 1 1 0 1 0-2 0',
  sign: 'M4 20h16M5 16l1-4 9-9 3 3-9 9zM13 5l3 3',
  count: 'M9 4H6v17h12V4h-3M9 3h6v4H9zM9 14l2 2 4-5',
  tag: 'M3 12V4h8l10 10-8 8zM7.5 8h.01',
  price: 'M4 19V5m0 14h16M7 14l4-4 3 3 5-6m-4 0h4v4',
  site: 'M4 20h16M7 20l3-14h4l3 14M8.5 13h7',
  note: 'M4 5h16v11H9l-5 4zM9 10h6',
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

export const approvalSignActions = ['proposal.sign.controller', 'proposal.sign.site_lead', 'proposal.sign.director',
  'norm.approve', 'evaluation.approve', 'payment.approve', 'catalog.approve'];
export const approvalReadActions = ['proposal.read', 'evaluation.read', 'norm.read', 'payment.read', 'catalog.read'];
const menu: { title: string; items: Entry[] }[] = [
  { title: 'Tổng quan', items: [screen('tong-quan', 'Tổng quan', '', icons.grid)] },
  { title: 'Dự án & định mức', items: [
    group('Dự án', icons.project,
      screen('du-an', 'Dự án triển khai', '/projects', icons.project, ['project.read', 'project.configure'], { creation: true }),
      screen('cong-ty', 'Công ty', '/companies', icons.company, [], { coreAdmin: true, to: '/admin/organizations' }),
      screen('phan-du-an', 'Phân quyền dự án', '/projects', icons.access, ['project.access.manage'], { view: 'access' })),
    group('Định mức', icons.list,
      screen('dinh-muc', 'Định mức dự án', '/projects', icons.norm, ['norm.read', 'norm.write', 'norm.price'], { view: 'norm' }),
      screen('de-xuat-dm', 'Đề xuất định mức', '/projects', icons.request, ['norm.read', 'norm.write', 'norm.price'], { view: 'norm-request' })),
  ] },
  { title: 'Mua hàng', items: [
    screen('lap-de-xuat', 'Lập đề xuất', '/proposals', icons.edit, ['proposal.write'], { view: 'mine' }),
    group('Mua hàng', icons.cart,
      screen('de-xuat', 'Kiểm soát đề xuất MH', '/proposals', icons.control, ['proposal.read'], { view: 'control' }),
      screen('ncc', 'So sánh nhà cung cấp', '/proposals', icons.compare, ['proposal.read', 'evaluation.read', 'evaluation.write'], { view: 'quotes' })),
    screen('ky-duyet', 'Ký duyệt', '/approvals', icons.sign, [...approvalReadActions, ...approvalSignActions]),
    screen('timeline', 'Timeline', '/timeline', icons.timeline, ['report.read']),
    screen('chung-tu', 'Chứng từ', '/documents', icons.document, ['attachment.read']),
  ] },
  { title: 'Kho & công trình', items: [
    screen('cong-trinh', 'Vật tư công trình', '/inventory', icons.inventory, ['inventory.read', 'inventory.write', 'inspection.write', 'inspection.approve']),
    screen('kiem-ke', 'Kiểm kê kho', '/inventory', icons.count, ['inventory.read', 'inventory.write', 'inspection.write', 'inspection.approve'], { view: 'stocktake' }),
  ] },
  { title: 'Tài chính & dữ liệu', items: [
    group('Thanh toán NCC', icons.finance,
      screen('thanh-toan', 'Đề xuất thanh toán', '/payments', icons.finance, ['payment.read', 'payment.write', 'payment.post', 'payment.approve']),
      screen('nha-cung-cap', 'Thông tin NCC', '/suppliers', icons.people, ['supplier.read', 'supplier.write'])),
    group('Mã vật tư', icons.books,
      screen('thu-vien-ma', 'Thư viện mã hạng mục', '/projects', icons.books, ['catalog.read', 'catalog.maintain'], { view: 'catalog' }),
      screen('tao-ma', 'Tạo mã mới', '/projects', icons.tag, ['catalog.read', 'catalog.request'], { view: 'code-request' }),
      screen('quy-uoc', 'Thư viện quy ước', '/projects', icons.document, ['catalog.read', 'business_config.write'], { view: 'conventions' }),
      screen('nhap-file', 'Nhập file', '/projects', icons.import, ['norm.write', 'proposal.write', 'evaluation.write', 'catalog.request'], { view: 'import' }),
      screen('lich-su-gia', 'Lịch sử giá', '/reports', icons.price, ['price.read'], { view: 'prices' })),
  ] },
  { title: 'Phân tích', items: [
    group('Báo cáo', icons.chart,
      screen('bao-cao', 'Báo cáo mua hàng', '/reports', icons.chart, ['report.read']),
      screen('bao-cao-tc', 'Báo cáo thi công', '/construction-report', icons.site, ['report.read'])),
  ] },
  { title: 'Hệ thống', items: [
    group('Cài đặt', icons.settings,
      screen('cai-dat', 'Chữ ký của tôi', '/signatures', icons.signature),
      screen('nhan-vien', 'Tài khoản nhân viên', '/employees', icons.people, [], { coreAdmin: true, to: '/admin/users' }),
      screen('mat-khau', 'Đổi mật khẩu', '/password', icons.key, [], { to: '/account/password' }),
      screen('ly-do', 'Lý do phát sinh', '/projects', icons.note, ['business_config.write'], { view: 'reasons' })),
  ] },
];

export const procurementScreens = menu.flatMap(section => section.items.flatMap(item => 'children' in item ? item.children : [item]));

export function screenAllowed(item: ProcurementScreen, workspace: Workspace, admin: boolean) {
  if (item.coreAdmin) return admin;
  if (item.id === 'lap-de-xuat') return workspace.projects.some(canCreateProposal);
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
    const view = params.get('view');
    const id = view === 'quotes' ? 'ncc' : view === 'control' || view === 'revoked' || view === 'project' ? 'de-xuat'
      : view === 'mine' ? 'lap-de-xuat' : params.get('tab') === 'quote' ? 'ncc'
      : params.get('tab') === 'tracking' ? 'de-xuat' : 'lap-de-xuat';
    return procurementScreens.find(item => item.id === id);
  }
  if (path === '/procurement/proposals' && params.get('view') === 'project')
    return procurementScreens.find(item => item.id === 'de-xuat');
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
    if (value && !item.coreAdmin && !['cai-dat', 'ky-duyet', 'mat-khau'].includes(item.id)) search.set(key, value);
  }
  if (item.view) search.set('view', item.view);
  if (item.id === 'nhan-vien') search.set('module', 'procurement');
  return { pathname: item.to, search: search.toString() };
}
