import { Alert, Stack } from '@mui/material';
import { permits } from './api';
import { Documents } from './Documents';
import { PageHeader, Section } from './shared';
import { useProcurementContext } from './Workspace';

export default function SignatureSettings() {
  const { project } = useProcurementContext();
  return <Stack gap={2}>
    <PageHeader title="Chữ ký của tôi">{project?.name}</PageHeader>
    {!project ? <Alert severity="info">Chọn dự án để xem chữ ký.</Alert> : permits(project, 'signature.write', true) ?
      <Section title="Ảnh chữ ký theo dự án">
        <Documents key={project.id} project={project.id} kind="signature" drawSignature/>
      </Section> : <Alert severity="info">Bạn chưa có quyền quản lý chữ ký tại dự án này.</Alert>}
  </Stack>;
}
