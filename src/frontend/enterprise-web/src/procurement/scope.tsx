import { useId, useState } from 'react';
import { Button, Chip, Collapse, Stack } from '@mui/material';
import { Pick, ProcurementIcon } from './shared';
import type { Project } from './api';

export interface WorkspaceScope { company: string; unit: string; projectId: string; projectType: string; projects: Project[] }
export const projectTypes = [{ id: 'xay-lap', name: 'Xây lắp' }, { id: 'bao-tri', name: 'Bảo trì' },
  { id: 'do-kiem', name: 'Đo kiểm' }, { id: 'bao-hanh', name: 'Bảo hành' }];

export function ChoiceFilters({ allProjects, scope, set }: { allProjects: Project[]; scope: WorkspaceScope; set: (key: string, value: string) => void }) {
  const [expanded, expand] = useState(false);
  const id = useId();
  const companies = [...new Map(allProjects.map(row => [row.companyId, { id: row.companyId, name: row.company ?? 'Công ty' }])).values()];
  const units = [...new Map(allProjects.filter(row => row.businessUnitId && (!scope.company || scope.company === row.companyId))
    .map(row => [row.businessUnitId!, { id: row.businessUnitId!, name: row.unit ?? 'Đơn vị' }])).values()];
  const filters = [
    { key: 'company', label: 'Công ty', value: scope.company, choices: companies, all: 'Tất cả công ty' },
    { key: 'unit', label: 'Đơn vị', value: scope.unit, choices: units, all: 'Tất cả đơn vị' },
    { key: 'projectType', label: 'Loại dự án', value: scope.projectType, choices: projectTypes, all: 'Mọi loại dự án' },
  ];
  const applied = filters.filter(filter => filter.value);
  return <Stack gap={expanded ? 2 : 0} sx={{ flex: 1, minWidth: 0 }}>
    <Stack direction={{ xs: 'column', sm: 'row' }} alignItems={{ sm: 'center' }} gap={2} flexWrap="wrap">
      <Pick label="Dự án" value={scope.projects.some(row => row.id === scope.projectId) ? scope.projectId : ''} set={value => set('project', value)}
        choices={scope.projects} all={`Tất cả dự án (${scope.projects.length})`}/>
      <Button variant="outlined" size="small" aria-expanded={expanded} aria-controls={id} onClick={() => expand(!expanded)}
        startIcon={<ProcurementIcon path="M4 6h16M7 12h10m-7 6h4"/>} sx={{ alignSelf: { xs: 'flex-start', sm: 'center' } }}>Bộ lọc</Button>
      {applied.map(filter => <Chip key={filter.key} size="small" variant="outlined" onDelete={() => set(filter.key, '')}
        label={filter.choices.find(choice => choice.id === filter.value)?.name ?? filter.label}/>)}
    </Stack>
    <Collapse id={id} in={expanded} unmountOnExit>
      <Stack direction={{ xs: 'column', sm: 'row' }} gap={2} flexWrap="wrap" sx={{ pt: 1 }}>
        {filters.map(filter => <Pick key={filter.key} label={filter.label} value={filter.choices.some(row => row.id === filter.value) ? filter.value : ''}
          set={value => set(filter.key, value)} choices={filter.choices} all={filter.all}/>)}
      </Stack>
    </Collapse>
  </Stack>;
}
