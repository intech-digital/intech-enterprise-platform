import { useState } from 'react';
import { Stack, TextField, Typography } from '@mui/material';
import { query, useProcurement, type Project } from './api';
import { CommandForm, Pending, Pick, Register, Section, choice } from './shared';

interface Account { id: string; displayName: string; enrolled: boolean; enrollmentVersion: number | null;
  grants: { id: string; action: string; version: number; reach: string; revocable: boolean }[] }
interface Access { canEnroll: boolean; permissions: { key: string; meaning: string }[]; items: Account[] }

export default function Administration({ project }: { project: Project }) {
  const [search, setSearch] = useState('');
  const [selected, select] = useState('');
  const root = '/projects/' + project.id + '/access';
  const data = useProcurement<Access>(root + query({ search }));
  const account = data.data?.items.find(row => row.id === selected);
  return <Section title="Phân quyền dự án">
    <TextField size="small" label="Tìm tài khoản theo tên" value={search} onChange={event => { setSearch(event.target.value); select(''); }}/>
    <Pending loading={data.isPending} error={data.error}/>
    {data.data && <Pick label="Tài khoản ERP" value={selected} set={select} choices={data.data.items.map(user => choice(user.id, user.displayName))}/>}
    {account && data.data && <AccountAccess key={account.id} account={account} data={data.data} root={root}/>}
  </Section>;
}

function AccountAccess({ account, data, root }: { account: Account; data: Access; root: string }) {
  const [permission, setPermission] = useState('');
  const path = root + '/accounts/' + account.id;
  return <Stack gap={2}>
    <Typography>{account.enrolled ? 'Đang tham gia Procurement' : account.enrollmentVersion === null ? 'Chưa tham gia Procurement' : 'Đã thu hồi quyền vào phân hệ'}</Typography>
    {!account.enrolled && data.canEnroll && account.enrollmentVersion === null &&
      <CommandForm label="Cho phép vào phân hệ" confirm="Cho phép tài khoản này tham gia Procurement. Quyền công trình được cấp riêng."
        request={() => ({ path: path + '/enroll' })}/>}
    {account.enrolled && <>
      <CommandForm label="Cấp quyền công trình" disabled={!permission} request={() => ({ path: path + '/grants', body: { action: permission } })}>
        <Pick label="Quyền nghiệp vụ" value={permission} set={setPermission} choices={data.permissions.map(row => choice(row.key, row.meaning))}/>
      </CommandForm>
      <Register title="Quyền đang cấp" rows={account.grants} rowKey={row => row.id} headings={['Quyền', 'Phạm vi', 'Thao tác']}
        render={row => [data.permissions.find(item => item.key === row.action)?.meaning ?? row.action,
          (row.reach === 'Project' ? 'Công trình' : row.reach === 'Owner' ? 'Hồ sơ của tài khoản' : 'Hồ sơ được giao'),
          row.revocable && <CommandForm key={row.id} label="Thu hồi quyền" confirm="Tài khoản sẽ mất quyền đang chọn trên công trình."
            request={() => ({ path: root + '/grants/' + row.id + '/revoke', method: 'PUT', body: { expectedVersion: row.version, confirm: true } })}/>]}/>
      {data.canEnroll && <CommandForm label="Thu hồi quyền vào phân hệ" confirm="Sau khi thu hồi, tài khoản sẽ mất quyền vào Procurement ở mọi công trình."
        request={() => ({ path: path + '/revoke', body: { expectedVersion: account.enrollmentVersion, confirm: true } })}/>}
    </>}
  </Stack>;
}
