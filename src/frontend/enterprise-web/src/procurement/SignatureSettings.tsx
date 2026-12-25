import { Stack } from '@mui/material';
import { Documents } from './Documents';
import { PageHeader, Section } from './shared';

export default function SignatureSettings() {
  return <Stack gap={2}>
    <PageHeader title="Chữ ký của tôi">Dùng chung khi trình ký và ký duyệt hồ sơ mua hàng.</PageHeader>
    <Section title="Ảnh chữ ký tài khoản">
      <Documents kind="signature" drawSignature/>
    </Section>
  </Stack>;
}
