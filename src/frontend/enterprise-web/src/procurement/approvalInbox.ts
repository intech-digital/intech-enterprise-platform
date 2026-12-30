import { useQuery } from '@tanstack/react-query';
import { useSession } from '../session';
import { query, readProcurement, type Page, type Project } from './api';

export type InboxTab = 'pending' | 'submitted' | 'active' | 'approved' | 'returned' | 'scope' | 'processed';
export type ViewMode = 'record' | 'project';
export type SortField = 'waiting' | 'submitted' | 'amount' | 'project' | 'company' | 'workflow' | 'author' | 'supplier';

export interface ApprovalRecord {
  roundId: string;
  revisionId: string;
  workflow: string;
  submittedAt: string | null;
  waitingSince: string | null;
  projectIds: string[];
  proposalId: string | null;
  evaluationId: string | null;
  title?: string | null;
  proposalNumber?: string | null;
  submittedByName?: string | null;
  /** Chosen supplier; for a payment, every supplier it pays. */
  supplierSummary?: string | null;
  /** Name the author gave to a price comparison. */
  subject?: string | null;
  totalAmount?: number | null;
  status?: string;
  urgent?: boolean | null;
  engineerName?: string | null;
  deliveryAddress?: string | null;
}

export interface ApprovalStep {
  position: number;
  role: string | null;
  name: string | null;
  outcome: string | null;
  at: string | null;
  current: boolean;
  reason: string | null;
}

export interface Task extends ApprovalRecord {
  stepId: string;
  version: number;
  position: number;
  roleSnapshot: string | null;
  timeline: ApprovalStep[] | null;
}

export const names: Record<string, string> = {
  proposal: 'Đề xuất mua hàng',
  evaluation: 'Bảng duyệt giá',
  payment: 'Đề nghị thanh toán',
  norm: 'Định mức',
  'norm.price': 'Áp giá định mức',
  'norm.price-first': 'Định mức áp giá trước',
  'norm.supplement': 'Bổ sung định mức',
  catalog: 'Yêu cầu cấp mã',
};

export const normPaths: Record<string, string> = {
  norm: 'norms',
  'norm.price': 'norms/pricing',
  'norm.price-first': 'norms/pricing-first',
  'norm.supplement': 'norms/supplements',
};

const vietnamDate = new Intl.DateTimeFormat('sv-SE', { timeZone: 'Asia/Ho_Chi_Minh', dateStyle: 'short' });
const collator = new Intl.Collator('vi', { numeric: true });
const hour = 3_600_000;
export const canonicalWorkflow = (workflow: string) => workflow === 'legacy_proposal' ? 'proposal' : workflow === 'legacy_evaluation' ? 'evaluation' : workflow;
export const workflowLabel = (workflow: string) => names[canonicalWorkflow(workflow)] ?? workflow;
export const approvalTitle = (row: ApprovalRecord) => row.title ?? workflowLabel(row.workflow);
/** A price comparison is told apart by its supplier, so a missing choice is stated. Other records have no supplier line. */
export const supplierLabel = (row: ApprovalRecord) => row.supplierSummary ? 'NCC: ' + row.supplierSummary : canonicalWorkflow(row.workflow) === 'evaluation' ? 'Chưa chọn NCC' : null;
export const projectLabel = (project: Project) => [project.code, project.name].filter(Boolean).join(' · ');
const localDay = (submittedAt: string) => vietnamDate.format(new Date(submittedAt));
export const approvalDate = (submittedAt: string | null) => submittedAt ? localDay(submittedAt).split('-').reverse().join('/') : '—';
const searchable = (value: string) => value.normalize('NFD').replace(/\p{Mark}/gu, '').toLocaleLowerCase('vi').replace(/đ/g, 'd');
export const waitingHours = (row: ApprovalRecord, now: number) =>
  row.waitingSince ? Math.max(0, (now - Date.parse(row.waitingSince)) / hour) : null;

export function waitLabel(row: ApprovalRecord, now: number) {
  const hours = waitingHours(row, now);
  if (hours == null) return '—';
  if (hours < 1) return 'Dưới 1 giờ';
  const days = Math.floor(hours / 24);
  return days ? days + ' ngày ' + Math.floor(hours % 24) + ' giờ' : Math.floor(hours) + ' giờ';
}

export const emptyFilters = {
  search: '', workflow: '', author: '', supplier: '', from: '', to: '', minAmount: '', maxAmount: '', minWait: '',
};
export type Filters = typeof emptyFilters;

export function filterAndSort(rows: ApprovalRecord[], projects: Map<string, Project>, scope: {
  projectId: string; company: string; unit: string; projectType: string;
}, filters: Filters, sort: SortField, desc: boolean, now: number) {
  const terms = searchable(filters.search).trim().split(/\s+/).filter(Boolean);
  const scoped = Boolean(scope.projectId || scope.company || scope.unit || scope.projectType);
  function metadata(row: ApprovalRecord) {
    return row.projectIds.flatMap(id => {
      const project = projects.get(id);
      return project ? [project] : [];
    });
  }
  function sortValue(row: ApprovalRecord): string | number | null {
    switch (sort) {
      case 'project': return metadata(row).map(projectLabel).sort(collator.compare)[0] ?? null;
      case 'company': return metadata(row).flatMap(project => project.company ?? []).sort(collator.compare)[0] ?? null;
      case 'workflow': return workflowLabel(row.workflow);
      case 'supplier': return row.supplierSummary ?? null;
      case 'author': return row.submittedByName ?? null;
      case 'submitted': return row.submittedAt ? Date.parse(row.submittedAt) : null;
      case 'amount': return row.totalAmount ?? null;
      case 'waiting': return waitingHours(row, now);
    }
  }
  return rows.filter(row => {
    const rowProjects = metadata(row);
    if (scoped && !rowProjects.some(project => (!scope.projectId || project.id === scope.projectId) &&
      (!scope.company || project.companyId === scope.company) && (!scope.unit || project.businessUnitId === scope.unit) &&
      (!scope.projectType || project.projectType === scope.projectType))) return false;
    if (filters.workflow && canonicalWorkflow(row.workflow) !== filters.workflow) return false;
    if (filters.supplier && !(', ' + (row.supplierSummary ?? '') + ', ').includes(', ' + filters.supplier + ', ')) return false;
    if (filters.author && row.submittedByName !== filters.author) return false;
    const day = row.submittedAt ? localDay(row.submittedAt) : null;
    if (filters.from && (!day || day < filters.from) || filters.to && (!day || day > filters.to)) return false;
    if (filters.minAmount && (row.totalAmount == null || row.totalAmount < Number(filters.minAmount)) ||
        filters.maxAmount && (row.totalAmount == null || row.totalAmount > Number(filters.maxAmount))) return false;
    if (filters.minWait && (waitingHours(row, now) ?? -1) < Number(filters.minWait)) return false;
    const searchableRow = searchable([approvalTitle(row), workflowLabel(row.workflow), row.proposalNumber, row.submittedByName,
      row.supplierSummary, row.subject, row.engineerName, row.deliveryAddress, ...rowProjects.map(project => projectLabel(project) + ' ' + (project.company ?? ''))].join(' '));
    return terms.every(term => searchableRow.includes(term));
  }).map(row => ({ row, value: sortValue(row) })).sort((a, b) => {
    if (a.value == null) return b.value == null ? a.row.roundId.localeCompare(b.row.roundId) : 1;
    if (b.value == null) return -1;
    const order = typeof a.value === 'number' && typeof b.value === 'number'
      ? a.value - b.value : collator.compare(String(a.value), String(b.value));
    return order * (desc ? -1 : 1) || a.row.roundId.localeCompare(b.row.roundId);
  }).map(item => item.row);
}

const historyPath = '/reports/signing-timeline';
export const legacyQuotationPath = historyPath + '/legacy-quotations';
const historyPageSize = 100;
const legacyViews: Partial<Record<InboxTab, string>> = { submitted: 'submitted', active: 'open', approved: 'closed', returned: 'rejected', scope: 'all' };

export function useApprovalCounts(enabled: boolean) {
  const session = useSession();
  type Counts = Partial<Record<InboxTab, number>>;
  return useQuery({
    queryKey: ['procurement', session.data?.user.id, historyPath, 'counts'],
    enabled: enabled && Boolean(session.data && !session.data.user.mustChangePassword),
    retry: false,
    queryFn: async ({ signal }): Promise<Counts> => {
      const [current, legacy] = await Promise.all([
        readProcurement<Counts>(historyPath + query({ view: 'scope', counts: true }), signal),
        readProcurement<Counts>(legacyQuotationPath + query({ view: 'all', inbox: true, counts: true }), signal),
      ]);
      for (const key of Object.keys(legacy) as InboxTab[]) current[key] = (current[key] ?? 0) + (legacy[key] ?? 0);
      return current;
    },
  });
}

export function useApprovalHistory(view: InboxTab, enabled: boolean) {
  const session = useSession();
  return useQuery({
    queryKey: ['procurement', session.data?.user.id, historyPath, 'inbox', view],
    enabled: enabled && view !== 'pending' && Boolean(session.data && !session.data.user.mustChangePassword),
    retry: false,
    queryFn: async ({ signal }): Promise<Page<ApprovalRecord>> => {
      const items = new Map<string, ApprovalRecord>();
      async function read(path: string, view: string) {
        const first = await readProcurement<Page<ApprovalRecord>>(path + query({ view, inbox: true }), signal);
        for (const item of first.items) items.set(item.roundId, item);
        for (let offset = historyPageSize; offset < first.count; offset += historyPageSize) {
          const page = await readProcurement<Page<ApprovalRecord>>(path + query({ view, inbox: true, offset }), signal);
          for (const item of page.items) items.set(item.roundId, item);
          if (page.items.length < historyPageSize) break;
        }
        return first.count;
      }
      const legacyView = legacyViews[view];
      const counts = await Promise.all([read(historyPath, view), ...(legacyView ? [read(legacyQuotationPath, legacyView)] : [])]);
      return { count: counts.reduce((sum, count) => sum + count, 0), items: [...items.values()] };
    },
  });
}
