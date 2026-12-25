import { Alert, Stack } from '@mui/material';
import { permits } from './api';
import { Documents } from './Documents';
import { PageHeader, Section } from './shared';
import { useProcurementContext } from './Workspace';

export default function SignatureSettings() {
  const { project } = useProcurementContext();
  return <Stack gap={2}>
    <PageHeader title="Chữ ký của tôi">{project?.name}</PageHeader>
    {!project ? <Alert severity="info">Chọn công trình để xem chữ ký.</Alert> : permits(project, 'signature.write', true) ?
      <Section title="Ảnh chữ ký theo công trình">
        <Documents key={project.id} project={project.id} targetId={project.id} kind="signature"/>
      </Section> : <Alert severity="info">Công trình này chưa cấp quyền quản lý chữ ký.</Alert>}
  </Stack>;
}
