import { Alert, Stack, Typography } from '@mui/material';
import { Outlet, useLocation, useOutletContext, useSearchParams } from 'react-router-dom';
import { query, useWorkspace, type Project, type Workspace } from './api';
import { ChoiceFilters, type WorkspaceScope } from './scope';
import { PageHeader, Pending } from './shared';
import { procurementPage, screenAllowed } from './navigation';
import { useSession } from '../session';

export interface WorkspaceContext extends WorkspaceScope { workspace: Workspace; project: Project | undefined }
export const useProcurementContext = () => useOutletContext<WorkspaceContext>();

export default function ProcurementWorkspace() {
  const workspace = useWorkspace();
  const role = useSession().data?.user.role;
  const location = useLocation();
  const [params, change] = useSearchParams();
  if (workspace.isPending) return <Pending loading/>;
  if (workspace.isError) return <Pending error={workspace.error} retry={() => { void workspace.refetch(); }}/>;
  if (!workspace.data) return <Alert severity="error">Bạn không có quyền vào phân hệ mua hàng.</Alert>;
  const page = procurementPage(location.pathname, params);
  if (page && !location.pathname.startsWith('/procurement/proposals/') && !screenAllowed(page, workspace.data, role === 'director' || role === 'admin'))
    return <Alert severity="warning">Trang này cần quyền nghiệp vụ mua hàng phù hợp.</Alert>;

  const company = params.get('company') ?? '';
  const unit = params.get('unit') ?? '';
  const projectId = params.get('project') ?? '';
  const projectType = params.get('projectType') ?? '';
  const projects = workspace.data.projects.filter(project => (!company || project.companyId === company) && (!unit || project.businessUnitId === unit)
    && (!projectType || project.projectType === projectType));
  const project = projects.find(item => item.id === projectId);
  const scope = { company, unit, projectId, projectType, projects };
  function select(key: string, value: string) {
    const next = new URLSearchParams(params);
    if (value) next.set(key, value); else next.delete(key);
    if (key === 'company') next.delete('unit');
    if (key !== 'project') next.delete('project');
    change(next, { replace: true });
  }
  if (projectId && !project) return <Stack gap={2}><PageHeader title="Kiểm soát mua hàng"/>
    <ChoiceFilters allProjects={workspace.data.projects} scope={scope} set={select}/>
    <Alert severity="warning">Công trình này không nằm trong phạm vi hiện tại. Chọn công trình khác để tiếp tục.</Alert></Stack>;

  const showScope = !page?.coreAdmin && page?.id !== 'mat-khau';
  return <Stack gap={2} sx={{ pb: 4, minWidth: 0 }}>
    {showScope && <Stack component="section" className="no-print" aria-label="Phạm vi mua hàng" direction={{ xs: 'column', lg: 'row' }} alignItems={{ lg: 'center' }} gap={1}
      sx={{ pl: { lg: 2 }, p: { xs: 1.25, lg: 1.5 }, border: 1, borderColor: 'divider', borderRadius: 2, bgcolor: 'background.paper' }}>
      <Typography variant="subtitle2" fontWeight={750}>{project ? project.name : `Tất cả dự án (${projects.length})`}</Typography>
      <ChoiceFilters allProjects={workspace.data.projects} scope={scope} set={select}/>
    </Stack>}
    <Outlet context={{ workspace: workspace.data, ...scope, project } satisfies WorkspaceContext}/>
  </Stack>;
}

export const projectSearch = (project: Project | undefined) => query({ project: project?.id });
