import { Box, Divider, Stack, Typography } from '@mui/material';
import LoadingState from '../LoadingState';
import { Card, StatusIndicator } from '../ui';
import { errorText, roleLabel } from './model';
import { blockedLabels, coreRights, groupPermissions, salesRights } from './permissions';
import { useProjectAccess } from './queries';

type Right = { code: string; name: string; roles: string[]; note?: Record<string, string> };

/** What the account can do with the choices on screen. Unsaved ERP and Sales choices are included; Procurement always shows saved grants. */
export function EffectiveRights({ accountId, coreRole, active, sales, salesScopes, salesEverywhere, changed, enabled }: {
  accountId?: string; coreRole: string; active: boolean; sales: string | null; salesScopes: string[]; salesEverywhere?: boolean; changed: boolean; enabled: boolean;
}) {
  const access = useProjectAccess(enabled && Boolean(accountId));
  const projects = (access.data?.projects ?? []).flatMap(project => project.people.filter(person => person.id === accountId).map(person => ({ project, person })));
  const names = new Map(access.data?.permissions.map(row => [row.key, row.meaning]));
  const list = (rights: Right[], role: string) => <Box component="ul" sx={{ m: 0, pl: 2.25 }}>{rights.filter(right => right.roles.includes(role)).map(right => <li key={right.code}>
    <Typography variant="body2">{right.name}{right.note?.[role] && <Typography component="span" variant="body2" color="text.secondary"> · {right.note[role]}</Typography>}</Typography></li>)}</Box>;
  return <Card title="Quyền hiệu lực" action={changed && <StatusIndicator tone="info">Xem trước, chưa lưu</StatusIndicator>}>
    {!active ? <Typography>Tài khoản ngừng hoạt động nên không dùng được quyền nào.</Typography> : <Stack gap={1.75} divider={<Divider/>}>
      <Stack gap={.75}><Typography fontWeight={650}>ERP · {roleLabel(coreRole)}</Typography>{list(coreRights, coreRole)}</Stack>
      <Stack gap={.75}>
        <Typography fontWeight={650}>Kinh doanh{sales && sales !== 'hidden' && ' · ' + roleLabel(sales, true)}</Typography>
        {sales === 'hidden' ? <Typography variant="body2" color="text.secondary">Ngoài phạm vi bạn được xem.</Typography> : !sales ? <Typography variant="body2" color="text.secondary">Không vào được phân hệ.</Typography> : <>
          <Typography variant="body2" color="text.secondary">{sales === 'director' || salesEverywhere ? 'Mọi công ty' : salesScopes.join('; ')}</Typography>{list(salesRights, sales)}</>}
      </Stack>
      <Stack gap={.75}>
        <Typography fontWeight={650}>Mua hàng</Typography>
        {coreRole === 'director' ? <Typography variant="body2">Toàn quyền trên mọi dự án.</Typography>
          : !accountId ? <Typography variant="body2" color="text.secondary">Cấp sau khi tạo tài khoản.</Typography>
            : access.isPending ? <LoadingState compact/> : access.error ? <Typography variant="body2" color="text.secondary">{errorText(access.error)}</Typography>
              : !projects.length ? <Typography variant="body2" color="text.secondary">Chưa có quyền trên dự án nào.</Typography>
                : projects.map(({ project, person }) => <Box component="details" key={project.id} sx={{ '& summary': { cursor: 'pointer' } }}>
                  <summary><Typography component="span" variant="body2" fontWeight={600}>{project.code} · {project.name}</Typography></summary>
                  <Stack gap={.5} sx={{ pl: 2, pt: .5 }}>
                    {person.blocked && <Typography variant="body2" color="warning.dark">Chưa hiệu lực: {blockedLabels[person.blocked] ?? person.blocked}</Typography>}
                    {person.roles.length > 0 && <Typography variant="body2">Vai trò: {person.roles.map(role => role.name + (role.allProjects ? ' (mọi dự án)' : '')).join(', ')}</Typography>}
                    {groupPermissions([...new Set([...person.permissions, ...(person.blocked ? person.direct.map(grant => grant.key) : [])])].map(key => ({ code: key, name: names.get(key) ?? key })))
                      .map(group => <Typography key={group.prefix} variant="body2" color="text.secondary"><Box component="span" sx={{ color: 'text.primary' }}>{group.label}:</Box> {group.items.map(item => item.name).join('; ')}</Typography>)}
                  </Stack>
                </Box>)}
      </Stack>
    </Stack>}
  </Card>;
}
