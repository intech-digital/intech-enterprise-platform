import { Stack } from '@mui/material';
import { Pick } from './shared';
import type { Project } from './api';

export interface WorkspaceScope { company: string; unit: string; projectId: string; projectType: string; projects: Project[] }
const types = [{ id: 'xay-lap', name: 'Xây lắp' }, { id: 'bao-tri', name: 'Bảo trì' },
  { id: 'do-kiem', name: 'Đo kiểm' }, { id: 'bao-hanh', name: 'Bảo hành' }];

export function ChoiceFilters({ allProjects, scope, set }: { allProjects: Project[]; scope: WorkspaceScope; set: (key: string, value: string) => void }) {
  const companies = [...new Map(allProjects.map(row => [row.companyId, { id: row.companyId, name: row.company ?? 'Công ty' }])).values()];
  const units = [...new Map(allProjects.filter(row => row.businessUnitId && (!scope.company || scope.company === row.companyId))
    .map(row => [row.businessUnitId!, { id: row.businessUnitId!, name: row.unit ?? 'Đơn vị' }])).values()];
  return <Stack direction={{ xs: 'column', sm: 'row' }} gap={1} flexWrap="wrap" sx={{ flex: 1 }}>
    <Pick label="Công ty" value={companies.some(row => row.id === scope.company) ? scope.company : ''} set={value => set('company', value)} choices={companies} all="Tất cả công ty"/>
    <Pick label="Đơn vị" value={units.some(row => row.id === scope.unit) ? scope.unit : ''} set={value => set('unit', value)} choices={units} all="Tất cả đơn vị"/>
    <Pick label="Loại dự án" value={scope.projectType} set={value => set('projectType', value)} choices={types} all="Mọi loại dự án"/>
    <Pick label="Dự án" value={scope.projects.some(row => row.id === scope.projectId) ? scope.projectId : ''} set={value => set('project', value)}
      choices={scope.projects} all={`Tất cả dự án (${scope.projects.length})`}/>
  </Stack>;
}
