import { useEffect } from 'react';
import { Alert, Stack } from '@mui/material';
import { Outlet, useLocation, useNavigate, useOutletContext, useSearchParams } from 'react-router-dom';
import { quotationWorkspace } from './quotationWorkspace';
import { query, useWorkspace, type Project, type Workspace } from './api';
import { ScopedPage } from '../ui/Page';
import { ChoiceFilters, type WorkspaceScope } from './scope';
import { PageHeader, Pending } from './shared';
import { procurementPage, screenAllowed } from './navigation';
import { useSession } from '../session';

export interface WorkspaceContext extends WorkspaceScope {
  workspace: Workspace; project: Project | undefined; availableProjects: Project[]; recentProjects: string[];
  /** Changes one part of the project scope; '' clears it. */
  setScope: (key: 'company' | 'unit' | 'projectType' | 'project', value: string) => void;
  clearScope: () => void;
  chooseProject: (id: string, values?: Record<string, string>, replace?: boolean) => void;
}
export const useProcurementContext = () => useOutletContext<WorkspaceContext>();

function recentProjects(key: string): string[] {
  try {
    const value: unknown = JSON.parse(sessionStorage.getItem(key) ?? '[]');
    return Array.isArray(value) ? value.filter((id): id is string => typeof id === 'string').slice(0, 5) : [];
  } catch { return []; }
}

export default function ProcurementWorkspace() {
  const workspace = useWorkspace();
  const user = useSession().data?.user;
  const role = user?.role;
  const location = useLocation();
  const navigate = useNavigate();
  const [params, change] = useSearchParams();
  const requested = params.get('project');
  const recentKey = user ? 'procurement-recent:' + user.id : '';
  const remembered = recentKey ? recentProjects(recentKey) : [];
  const canRemember = Boolean(recentKey && requested && workspace.data?.projects.some(row => row.id === requested));
  useEffect(() => {
    if (!canRemember || !requested) return;
    try {
      const recent = recentProjects(recentKey).filter(id => id !== requested);
      sessionStorage.setItem(recentKey, JSON.stringify([requested, ...recent].slice(0, 5)));
    } catch { /* project scope remains available in the URL */ }
  }, [canRemember, recentKey, requested]);
  if (workspace.isPending) return <Pending loading/>;
  if (workspace.isError) return <Pending error={workspace.error} retry={() => { void workspace.refetch(); }}/>;
  if (!workspace.data) return <Alert severity="error">Bạn không có quyền vào phân hệ mua hàng.</Alert>;
  const page = procurementPage(location.pathname, params);
  if (page && !location.pathname.startsWith('/procurement/proposals/') && !screenAllowed(page, workspace.data, role === 'director' || role === 'admin'))
    return <Alert severity="warning">Trang này cần quyền nghiệp vụ mua hàng phù hợp.</Alert>;

  const accountSignature = page?.id === 'cai-dat';
  const approvalInbox = page?.id === 'ky-duyet';
  const company = accountSignature ? '' : params.get('company') ?? '';
  const unit = accountSignature ? '' : params.get('unit') ?? '';
  const projectId = accountSignature ? '' : params.get('project') ?? '';
  const projectType = accountSignature ? '' : params.get('projectType') ?? '';
  const availableProjects = page?.id === 'du-an' ? workspace.data.projects : workspace.data.projects.filter(project => project.grants.length > 0);
  const projects = availableProjects.filter(project => (!company || project.companyId === company) && (!unit || project.businessUnitId === unit)
    && (!projectType || project.projectType === projectType));
  const project = projects.find(item => item.id === projectId);
  const scope = { company, unit, projectId, projectType, projects };
  function select(key: string, value: string) {
    if ((params.get(key) ?? '') === value) return;
    const next = new URLSearchParams(params);
    if (value) next.set(key, value); else next.delete(key);
    if (key === 'company') next.delete('unit');
    if (key !== 'project') next.delete('project');
    if (!next.has('project')) next.delete('draft');
    if (location.pathname.startsWith('/procurement/proposals/')) {
      for (const detailKey of ['revision', 'evaluation', 'evaluationRevision', 'tab', 'draft']) next.delete(detailKey);
      next.set('view', page?.view ?? 'mine');
      void navigate({ pathname: '/procurement/proposals', search: next.toString() });
      return;
    }
    change(next, { replace: true });
  }
  function clearScope() {
    const next = new URLSearchParams(params);
    for (const key of ['company', 'unit', 'projectType', 'project']) next.delete(key);
    change(next, { replace: true });
  }
  function chooseProject(id: string, values: Record<string, string> = {}, replace = false) {
    const picked = availableProjects.find(row => row.id === id);
    if (!picked) return;
    const next = new URLSearchParams(params);
    if (company && picked.companyId !== company) next.delete('company');
    if (unit && picked.businessUnitId !== unit) next.delete('unit');
    if (projectType && picked.projectType !== projectType) next.delete('projectType');
    next.set('project', id);
    for (const [key, value] of Object.entries(values)) next.set(key, value);
    change(next, { replace });
  }
  if (!approvalInbox && projectId && !project && !location.pathname.startsWith('/procurement/proposals/'))
    return <Stack gap={2}><PageHeader title="Kiểm soát mua hàng"/>
    <ChoiceFilters allProjects={availableProjects} scope={scope} set={select} recent={remembered}/>
    <Alert severity="warning">Công trình này không nằm trong phạm vi hiện tại. Chọn công trình khác để tiếp tục.</Alert></Stack>;

  const quotation = quotationWorkspace(location.pathname, params);
  // These two pages carry the project scope in their own filter bar.
  const dashboard = page?.id === 'tong-quan' || page?.id === 'bao-cao';
  const showScope = !dashboard && !quotation && !approvalInbox && !accountSignature && !page?.coreAdmin && page?.id !== 'mat-khau';
  return <Stack sx={{ pb: approvalInbox || quotation ? 0 : 4, minWidth: 0, ...((approvalInbox || quotation) && { flex: 1, minHeight: 0 }) }}>
    <ScopedPage scope={showScope && <Stack component="section" className="no-print" aria-label="Phạm vi mua hàng" sx={{ minWidth: 0, width: { xs: '100%', sm: 'auto' } }}>
      <ChoiceFilters allProjects={availableProjects} scope={scope} set={select} recent={remembered}/>
    </Stack>}><Outlet key={[user?.id, approvalInbox ? 'approvals' : dashboard ? page?.id : [company, unit, projectType, projectId].join('/')].join('/')}
      context={{ workspace: workspace.data, ...scope, project, availableProjects, recentProjects: remembered, setScope: select, clearScope, chooseProject } satisfies WorkspaceContext}/></ScopedPage>
  </Stack>;
}

export const projectSearch = (project: Project | undefined) => query({ project: project?.id });
