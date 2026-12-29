import { useId, useState } from 'react';
import { Alert, Autocomplete, Button, Chip, Dialog, DialogActions, DialogContent, DialogTitle, Popover, Stack, TextField, Typography } from '@mui/material';
import { Pick, ProcurementIcon } from './shared';
import type { Project } from './api';

export interface WorkspaceScope { company: string; unit: string; projectId: string; projectType: string; projects: Project[] }
export const projectTypes = [{ id: 'xay-lap', name: 'Xây lắp' }, { id: 'bao-tri', name: 'Bảo trì' },
  { id: 'do-kiem', name: 'Đo kiểm' }, { id: 'bao-hanh', name: 'Bảo hành' }];

const searchText = (text: string) => text.toLowerCase().normalize('NFD').replace(/\p{Mark}/gu, '').replaceAll('đ', 'd');
const projectLabel = (project: Project) => [project.code, project.name].filter(Boolean).join(' · ');

export function ProjectPicker({ projects, selected = '', recent = [], choose, all, label = 'Dự án' }: {
  projects: Project[]; selected?: string; recent?: string[]; choose: (projectId: string) => void; all?: boolean; label?: string;
}) {
  const ordered = [...projects].sort((left, right) => {
    const rank = (id: string) => recent.includes(id) ? recent.indexOf(id) : recent.length;
    return rank(left.id) - rank(right.id);
  });
  const overall = { id: '', name: `Tất cả dự án (${projects.length})`, grants: [], company: null, unit: null, companyId: '', businessUnitId: null };
  const options: Project[] = all ? [overall, ...ordered] : ordered;
  return <Autocomplete size="small" openOnFocus fullWidth options={options}
    value={options.find(row => row.id === selected) ?? null}
    isOptionEqualToValue={(left, right) => left.id === right.id}
    getOptionLabel={projectLabel} getOptionKey={row => row.id}
    filterOptions={(items, { inputValue }) => {
      const term = searchText(inputValue.trim());
      const value = options.find(row => row.id === selected);
      return !term || value && searchText(projectLabel(value)) === term ? items
        : items.filter(row => searchText([projectLabel(row), row.company, row.unit].join(' ')).includes(term));
    }}
    onChange={(_, value) => { if (value || all) choose(value?.id ?? ''); }}
    noOptionsText="Không tìm thấy dự án phù hợp"
    renderOption={(props, row) => {
      const { key, ...item } = props;
      const scope = [row.company, row.unit, recent.includes(row.id) ? 'Gần đây' : null].filter(Boolean).join(' · ');
      return <li key={key} {...item}><Stack gap={.25}><Typography variant="body2">{projectLabel(row)}</Typography>
        {scope && <Typography variant="caption" color="text.secondary">{scope}</Typography>}</Stack></li>;
    }}
    renderInput={params => <TextField {...params} label={label} placeholder="Tìm theo mã hoặc tên dự án"/>}/>;
}

export function ProjectPickerDialog({ title, projects, selected, recent, choose, close }: {
  title: string; projects: Project[]; selected?: string; recent: string[]; choose: (id: string) => void; close: () => void;
}) {
  const id = useId();
  const [projectId, select] = useState(selected ?? '');
  return <Dialog open fullWidth maxWidth="sm" onClose={close} aria-labelledby={id}>
    <DialogTitle id={id}>{title}</DialogTitle>
    <DialogContent sx={{ pt: '1rem !important' }}>
      <Stack gap={1}>
        <ProjectPicker projects={projects} selected={projectId} recent={recent} choose={select} label="Dự án thực hiện"/>
        <Typography variant="caption" color="text.secondary">{projects.length} dự án phù hợp với quyền của bạn</Typography>
      </Stack>
    </DialogContent>
    <DialogActions>
      <Button onClick={close}>Hủy</Button>
      <Button variant="contained" disabled={!projects.some(row => row.id === projectId)} onClick={() => choose(projectId)}>Tiếp tục</Button>
    </DialogActions>
  </Dialog>;
}

export function RequiredProject({ projects, recent, choose, description }: {
  projects: Project[]; recent: string[]; choose: (id: string) => void; description: string;
}) {
  return <Stack component="section" gap={1.5} sx={{ border: 1, borderColor: 'divider', borderRadius: 2, p: 2, bgcolor: 'background.paper' }}>
    <Typography component="h2" variant="h6">Chọn dự án để tiếp tục</Typography>
    <Typography variant="body2" color="text.secondary">{description}</Typography>
    {projects.length ? <Stack sx={{ maxWidth: 640 }}>
      <ProjectPicker projects={projects} recent={recent} choose={choose} label="Chọn dự án"/>
    </Stack> : <Alert severity="info">Không có dự án phù hợp với quyền hoặc bộ lọc hiện tại.</Alert>}
  </Stack>;
}

/** Company, unit and project type with only the choices that lead to a project the person can see. */
export function scopeFilters(allProjects: Project[], scope: Pick<WorkspaceScope, 'company' | 'unit' | 'projectType'>) {
  const companies = [...new Map(allProjects.map(row => [row.companyId, { id: row.companyId, name: row.company ?? 'Công ty' }])).values()];
  const units = [...new Map(allProjects.filter(row => row.businessUnitId && (!scope.company || scope.company === row.companyId))
    .map(row => [row.businessUnitId!, { id: row.businessUnitId!, name: row.unit ?? 'Đơn vị' }])).values()];
  return [
    { key: 'company' as const, label: 'Công ty', value: scope.company, choices: companies, all: 'Tất cả công ty' },
    { key: 'unit' as const, label: 'Đơn vị', value: scope.unit, choices: units, all: 'Tất cả đơn vị' },
    { key: 'projectType' as const, label: 'Loại dự án', value: scope.projectType, choices: projectTypes, all: 'Mọi loại dự án' },
  ];
}

export function ChoiceFilters({ allProjects, scope, set, recent }: {
  allProjects: Project[]; scope: WorkspaceScope; set: (key: string, value: string) => void; recent: string[];
}) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const filters = scopeFilters(allProjects, scope);
  const applied = filters.filter(filter => filter.value);
  return <Stack direction="row" alignItems="center" gap={1} flexWrap="wrap" sx={{ minWidth: 0 }}>
      <Stack sx={{ flex: { xs: '1 1 200px', sm: '0 1 auto' }, minWidth: 0, width: { sm: 320, xl: 400 } }}>
        <ProjectPicker projects={scope.projects} selected={scope.projectId} recent={recent} choose={value => set('project', value)} all/>
      </Stack>
      <Button variant="outlined" aria-haspopup="dialog" aria-expanded={Boolean(anchor)} onClick={event => setAnchor(event.currentTarget)}
        startIcon={<ProcurementIcon path="M4 6h16M7 12h10m-7 6h4"/>}>Bộ lọc</Button>
      {applied.map(filter => <Chip key={filter.key} size="small" variant="outlined" onDelete={() => set(filter.key, '')}
        label={filter.choices.find(choice => choice.id === filter.value)?.name ?? filter.label}/>)}
    <Popover open={Boolean(anchor)} anchorEl={anchor} onClose={() => setAnchor(null)} anchorOrigin={{ vertical: 'bottom', horizontal: 'right' }}
      transformOrigin={{ vertical: -6, horizontal: 'right' }} slotProps={{ paper: { role: 'dialog', 'aria-label': 'Lọc dự án' } }}>
      <Stack gap={2} sx={{ p: 2, width: 280, maxWidth: '90vw' }}>
        {filters.map(filter => <Pick key={filter.key} label={filter.label} value={filter.choices.some(row => row.id === filter.value) ? filter.value : ''}
          set={value => set(filter.key, value)} choices={filter.choices} all={filter.all}/>)}
      </Stack>
    </Popover>
  </Stack>;
}
