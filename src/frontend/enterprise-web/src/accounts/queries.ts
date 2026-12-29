import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { coreApi, type Company, type ErpApplication, type Unit } from '../core-api';
import { useSession } from '../session';
import type { DirectoryUser } from './model';

export type Definition = { code: string; name: string };
export type RegisteredModule = { application: ErpApplication; active: boolean; roles: Definition[]; permissions: Definition[]; scopes: string[] };
export type Catalog = { coreRoles: Definition[]; modules: RegisteredModule[] };
export type ScopedRole = { id: string; code: string; name: string; permissions: string[]; active: boolean; version: number };
export type ProjectPerson = { id: string; username: string; displayName: string; coreRole: string; legacyRole: string | null; active: boolean; effective: boolean; blocked: string | null;
  roles: { id: string; roleId: string; name: string; active: boolean; allProjects?: boolean }[]; direct: { key: string; reach: string; source: 'legacy' | 'direct' }[]; permissions: string[] };
export type AccessProject = { id: string; code: string; name: string; archived: boolean; organizationActive: boolean; companyId: string; businessUnitId: string | null;
  company: string | null; unit: string | null; people: ProjectPerson[] };
export type ProjectAccess = { editable: boolean; directors: string[]; permissions: { key: string; meaning: string }[]; projects: AccessProject[];
  everywhere: { id: string; userId: string; displayName: string; username: string; roleId: string; name: string; active: boolean; effective: boolean }[] };
/** Role scope covering every active project of every active company. */
export const allProjectsScope = '00000000-0000-0000-0000-000000000000';
export const allProjectsLabel = 'Mọi dự án của mọi công ty';
export type AuditItem = { id: string; at: string; action: string; outcome: string; resourceType: string; resourceId: string | null; correlationId: string; module: string;
  actor: { id: string; name: string | null } | null; target: string | null; company: string | null; details: unknown };
export type AuditPageData = { total: number; page: number; size: number; items: AuditItem[] };
export type Summary = { loginsDenied: number; permissionDenied: number; activeSessions: number | null; companies: number; units: number; files: { state: string; count: number; bytes: number }[] };

const useActor = () => useSession().data?.user.id;

export function useAdminCatalog(enabled = true) {
  const actor = useActor();
  return useQuery({ queryKey: ['admin-catalog', actor], queryFn: () => coreApi<Catalog>('/api/core/administration/modules'), enabled });
}
export function useAccountDirectory(enabled = true) {
  const actor = useActor();
  return useQuery({ queryKey: ['account-directory', actor], queryFn: () => coreApi<DirectoryUser[]>('/api/core/account-directory'), enabled });
}
export function useOrganizations() {
  const actor = useActor();
  const companies = useQuery({ queryKey: ['account-companies', actor], queryFn: () => coreApi<Company[]>('/api/core/companies') });
  const units = useQuery({ queryKey: ['account-units', actor], queryFn: () => coreApi<Unit[]>('/api/core/units') });
  return { companies, units };
}
export function useScopedRoles(enabled = true) {
  const actor = useActor();
  return useQuery({ queryKey: ['scoped-roles', actor], queryFn: () => coreApi<ScopedRole[]>('/api/core/scoped-roles/procurement'), retry: false, enabled });
}
export function useProjectAccess(enabled = true) {
  const actor = useActor();
  return useQuery({ queryKey: ['project-access', actor], queryFn: () => coreApi<ProjectAccess>('/api/core/project-access'), retry: false, enabled });
}
export function useAuditSearch(params: URLSearchParams, enabled = true) {
  const actor = useActor();
  const query = params.toString();
  return useQuery({ queryKey: ['audit-search', actor, query], queryFn: () => coreApi<AuditPageData>('/api/core/audit/search?' + query), placeholderData: keepPreviousData, enabled });
}
export function useAdministrationSummary(enabled = true) {
  const actor = useActor();
  return useQuery({ queryKey: ['administration-summary', actor], queryFn: () => coreApi<Summary>('/api/core/administration/summary'), enabled });
}
