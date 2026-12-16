import { useCallback, useEffect, useState } from 'react';
import { KeyRound, Link2, Unlink, UserPlus } from 'lucide-react';
import { z } from 'zod';
import { apiPost, apiPut } from '@/api/client';
import { useAuth } from '@/hooks/useAuth';
import { useEmsProfile } from '@/contexts/EmsProfileContext';
import { LIST_STALE_MS, useFetch } from '@/hooks/useFetch';
import { useListState } from '@/hooks/useListState';
import DataTable, { type ColumnDef } from '@/components/DataTable';
import { FilterBar } from '@/components/FilterBar';
import { FormField, focusFirstError, useZodForm } from '@/components/form';
import { DateInput, PhoneInput } from '@/components/inputs';
import Pagination from '@/components/Pagination';
import Badge from '@/components/Badge';
import StatusBadge from '@/components/StatusBadge';
import { Button } from '@/components/ui/button';
import { Checkbox, Segmented } from '@/components/ui/choice';
import { Combobox } from '@/components/ui/combobox';
import { useConfirm } from '@/components/ui/confirm';
import { ResponsiveDialog } from '@/components/ui/dialog';
import { Field, FieldGrid, FormSection } from '@/components/ui/field';
import { Empty } from '@/components/ui/feedback';
import { Input } from '@/components/ui/input';
import { errorMessage, notifyError, notifySuccess } from '@/components/ui/toast';
import { Avatar } from '@/layouts/Topbar';
import { PageHeader } from '@/layouts/templates';
import { searchEmployees } from '@/lib/lookups';
import { INDIAN_MOBILE_MESSAGE, isValidIndianMobile, toPhoneNumber } from '@/utils/phone';
import type { Employee, EmployeeSummary, UserEmployeeLink } from '@/pages/ems/emsTypes';
import { MIN_PASSWORD_LENGTH, StrengthMeter, type Role } from './adminShared';

interface User {
  userId: string;
  email: string;
  fullName: string;
  phoneNumber?: string | null;
  isActive?: boolean;
  lastLoginAt?: string | null;
  roles?: Role[];
}

function RoleChecklist({ roles, selected, onChange }: { roles: Role[]; selected: string[]; onChange: (ids: string[]) => void }) {
  if (roles.length === 0) return <p className="text-sm text-muted-foreground">No roles yet.</p>;
  return (
    <div className="space-y-1 rounded-lg border p-3">
      {roles.map((r) => (
        <Checkbox
          key={r.roleId}
          label={r.name}
          description={r.description || r.code}
          checked={selected.includes(r.roleId)}
          onCheckedChange={(checked) => onChange(checked ? [...selected, r.roleId] : selected.filter((id) => id !== r.roleId))}
        />
      ))}
    </div>
  );
}

const passwordRules = z.string().min(MIN_PASSWORD_LENGTH, `At least ${MIN_PASSWORD_LENGTH} characters`);

const createSchema = z.object({
  email: z.email('Enter a valid email'),
  fullName: z.string().trim().min(2, 'Enter the full name').max(200),
  phoneNumber: z.string().refine((v) => v === '' || isValidIndianMobile(v), INDIAN_MOBILE_MESSAGE),
  password: passwordRules,
  confirmPassword: z.string(),
}).refine((v) => v.password === v.confirmPassword, { path: ['confirmPassword'], message: "Passwords don't match" });

const resetSchema = z.object({ password: passwordRules, confirmPassword: z.string() })
  .refine((v) => v.password === v.confirmPassword, { path: ['confirmPassword'], message: "Passwords don't match" });

type UserTypeChoice = 'other' | 'employee';

interface InlineEmployeeDraft {
  fullName: string;
  email: string;
  phoneNumber: string;
  designation: string;
  department: string;
  dateOfJoining: string;
}

const emptyDraft: InlineEmployeeDraft = {
  fullName: '',
  email: '',
  phoneNumber: '',
  designation: '',
  department: '',
  dateOfJoining: '',
};

function CreateUserDialog({
  open,
  onOpenChange,
  roles,
  canManageEmployees,
  onCreated,
}: {
  open: boolean;
  onOpenChange: (o: boolean) => void;
  roles: Role[];
  canManageEmployees: boolean;
  onCreated: () => void;
}) {
  const form = useZodForm(createSchema, { email: '', fullName: '', phoneNumber: '', password: '', confirmPassword: '' });
  const { control, handleSubmit, reset, watch, formState } = form;
  const [roleIds, setRoleIds] = useState<string[]>([]);
  const [userType, setUserType] = useState<UserTypeChoice>('other');
  const [employeeId, setEmployeeId] = useState('');
  const [employeeLabel, setEmployeeLabel] = useState('');
  const [creatingInline, setCreatingInline] = useState(false);
  const [inlineDraft, setInlineDraft] = useState<InlineEmployeeDraft>(emptyDraft);
  const [serverError, setServerError] = useState<string | null>(null);

  useEffect(() => {
    if (open) {
      reset();
      setRoleIds([]);
      setUserType('other');
      setEmployeeId('');
      setEmployeeLabel('');
      setCreatingInline(false);
      setInlineDraft(emptyDraft);
      setServerError(null);
    }
  }, [open, reset]);

  const startInlineEmployee = (term: string) => {
    setCreatingInline(true);
    setEmployeeId('');
    setEmployeeLabel('');
    setInlineDraft({
      fullName: term || watch('fullName').trim(),
      email: watch('email').trim(),
      phoneNumber: watch('phoneNumber'),
      designation: '',
      department: '',
      dateOfJoining: '',
    });
  };

  const submit = handleSubmit(async (v) => {
    setServerError(null);
    let targetEmployeeId: string | null = null;

    if (canManageEmployees && userType === 'employee') {
      if (creatingInline) {
        if (inlineDraft.fullName.trim().length < 2) {
          setServerError('Enter the new employee full name (at least 2 characters).');
          return;
        }
        if (inlineDraft.phoneNumber && !isValidIndianMobile(inlineDraft.phoneNumber)) {
          setServerError(INDIAN_MOBILE_MESSAGE);
          return;
        }
        try {
          const empRes = await apiPost<{ data?: Employee } | Employee>('/api/v1/ems/employees', {
            fullName: inlineDraft.fullName.trim(),
            email: inlineDraft.email.trim() || null,
            phoneNumber: toPhoneNumber(inlineDraft.phoneNumber),
            designation: inlineDraft.designation.trim() || null,
            department: inlineDraft.department.trim() || null,
            dateOfJoining: inlineDraft.dateOfJoining || null,
          });
          const createdEmp = (empRes as { data?: Employee })?.data ?? (empRes as Employee);
          targetEmployeeId = createdEmp.employeeId;
          // Retain created employee on dialog state so retrying after a user-create error doesn't duplicate it.
          setEmployeeId(createdEmp.employeeId);
          setEmployeeLabel(`#${createdEmp.employeeCode} · ${createdEmp.fullName}`);
          setCreatingInline(false);
        } catch (err) {
          setServerError(errorMessage(err, "The employee wasn't created."));
          return;
        }
      } else {
        if (!employeeId) {
          setServerError('Select an employee or create a new employee record.');
          return;
        }
        targetEmployeeId = employeeId;
      }
    }

    try {
      const userRes = await apiPost<{ data?: { userId: string } } | { userId: string }>('/api/v1/users', {
        email: v.email.trim(),
        fullName: v.fullName.trim(),
        phoneNumber: toPhoneNumber(v.phoneNumber),
        password: v.password,
        roleIds,
      });
      const createdUser = (userRes as { data?: { userId: string } })?.data ?? (userRes as { userId: string });

      if (targetEmployeeId && createdUser?.userId) {
        try {
          await apiPut(`/api/v1/ems/user-links/${createdUser.userId}`, { employeeId: targetEmployeeId });
        } catch (linkErr) {
          notifyError(linkErr, 'User was created, but linking to the employee failed. Link them from the user sheet.');
          onOpenChange(false);
          onCreated();
          return;
        }
      }

      notifySuccess(targetEmployeeId ? 'User created and linked to employee' : 'User created');
      onOpenChange(false);
      onCreated();
    } catch (err) {
      setServerError(errorMessage(err, "The user wasn't created."));
    }
  }, focusFirstError);

  return (
    <ResponsiveDialog
      open={open}
      onOpenChange={onOpenChange}
      title="New user"
      size="lg"
      dirty={formState.isDirty || roleIds.length > 0 || Boolean(employeeId) || creatingInline}
      error={serverError}
      onSubmit={() => void submit()}
      footer={
        <>
          <Button variant="outline" onClick={() => onOpenChange(false)}>Cancel</Button>
          <Button type="submit" loading={formState.isSubmitting} loadingText="Creating…">Create user</Button>
        </>
      }
    >
      <div className="space-y-5">
        {canManageEmployees && (
          <Field label="User type">
            <Segmented<UserTypeChoice>
              aria-label="User type"
              value={userType}
              onValueChange={(v) => {
                setUserType(v);
                setServerError(null);
              }}
              options={[
                { value: 'other', label: 'Other' },
                { value: 'employee', label: 'Employee' },
              ]}
            />
          </Field>
        )}

        <FieldGrid>
          <FormField control={control} name="fullName" label="Full name" required render={(f) => <Input value={f.value} onChange={(e) => f.onChange(e.target.value)} onBlur={f.onBlur} autoFocus />} />
          <FormField control={control} name="email" label="Email" required render={(f) => <Input type="email" autoComplete="off" value={f.value} onChange={(e) => f.onChange(e.target.value)} onBlur={f.onBlur} />} />
        </FieldGrid>
        <FormField control={control} name="phoneNumber" label="Phone" optional render={(f) => <PhoneInput value={f.value} onValueChange={f.onChange} onBlur={f.onBlur} />} />

        {canManageEmployees && userType === 'employee' && (
          <FormSection title="Employee record">
            {!creatingInline ? (
              <Field label="Link to employee" required hint="Search existing employees or create a new record inline.">
                <Combobox
                  aria-label="Employee"
                  value={employeeId}
                  selectedLabel={employeeLabel}
                  onValueChange={(v, opt) => {
                    setEmployeeId(v);
                    setEmployeeLabel(opt?.label ?? '');
                  }}
                  search={searchEmployees}
                  placeholder="Search by employee code or name…"
                  searchPlaceholder="Type at least 2 characters…"
                  clearable
                  createAction={{ label: 'Create new employee', onSelect: startInlineEmployee }}
                />
              </Field>
            ) : (
              <div className="space-y-4 rounded-lg border bg-muted/30 p-4">
                <div className="flex items-center justify-between gap-2">
                  <div>
                    <p className="text-sm font-medium text-foreground">New employee</p>
                    <p className="text-caption text-muted-foreground">Employee code will be auto-generated.</p>
                  </div>
                  <Button variant="ghost" size="sm" onClick={() => setCreatingInline(false)}>Pick existing</Button>
                </div>
                <FieldGrid>
                  <Field label="Employee full name" required>
                    <Input value={inlineDraft.fullName} onChange={(e) => setInlineDraft((d) => ({ ...d, fullName: e.target.value }))} />
                  </Field>
                  <Field label="Employee email" optional>
                    <Input type="email" value={inlineDraft.email} onChange={(e) => setInlineDraft((d) => ({ ...d, email: e.target.value }))} />
                  </Field>
                </FieldGrid>
                <FieldGrid>
                  <Field label="Employee phone" optional>
                    <PhoneInput value={inlineDraft.phoneNumber} onValueChange={(v) => setInlineDraft((d) => ({ ...d, phoneNumber: v }))} />
                  </Field>
                  <Field label="Date of joining" optional>
                    <DateInput value={inlineDraft.dateOfJoining} onValueChange={(v) => setInlineDraft((d) => ({ ...d, dateOfJoining: v }))} />
                  </Field>
                </FieldGrid>
                <FieldGrid>
                  <Field label="Designation" optional>
                    <Input value={inlineDraft.designation} onChange={(e) => setInlineDraft((d) => ({ ...d, designation: e.target.value }))} />
                  </Field>
                  <Field label="Department" optional>
                    <Input value={inlineDraft.department} onChange={(e) => setInlineDraft((d) => ({ ...d, department: e.target.value }))} />
                  </Field>
                </FieldGrid>
              </div>
            )}
          </FormSection>
        )}

        <FieldGrid>
          <FormField control={control} name="password" label="Initial password" required render={(f) => <Input type="password" autoComplete="new-password" value={f.value} onChange={(e) => f.onChange(e.target.value)} onBlur={f.onBlur} />} />
          <FormField control={control} name="confirmPassword" label="Confirm password" required render={(f) => <Input type="password" autoComplete="new-password" value={f.value} onChange={(e) => f.onChange(e.target.value)} onBlur={f.onBlur} />} />
        </FieldGrid>
        <StrengthMeter password={watch('password')} />
        <FormSection title="Roles"><RoleChecklist roles={roles} selected={roleIds} onChange={setRoleIds} /></FormSection>
      </div>
    </ResponsiveDialog>
  );
}

// Side sheet: profile, employee link, roles, and reset password at the bottom (§10.12).
function UserSheet({
  user,
  linkedEmployee,
  canManageEmployees,
  onOpenChange,
  roles,
  onSaved,
  onEmployeeLinkChanged,
}: {
  user: User | null;
  linkedEmployee: EmployeeSummary | null;
  canManageEmployees: boolean;
  onOpenChange: (o: boolean) => void;
  roles: Role[];
  onSaved: () => void;
  onEmployeeLinkChanged: () => void;
}) {
  const confirm = useConfirm();
  const { user: currentUser } = useAuth();
  const { refresh: refreshEmsProfile } = useEmsProfile();
  const [roleIds, setRoleIds] = useState<string[]>([]);
  const [savingRoles, setSavingRoles] = useState(false);
  const [selectedEmpId, setSelectedEmpId] = useState('');
  const [selectedEmpLabel, setSelectedEmpLabel] = useState('');
  const [savingLink, setSavingLink] = useState(false);
  const [serverError, setServerError] = useState<string | null>(null);
  const resetForm = useZodForm(resetSchema, { password: '', confirmPassword: '' });

  useEffect(() => {
    if (!user) return;
    setRoleIds(user.roles?.map((r) => r.roleId) ?? []);
    setSelectedEmpId('');
    setSelectedEmpLabel('');
    setServerError(null);
    resetForm.reset();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [user]);

  if (!user) return null;
  const rolesDirty = [...roleIds].sort().join() !== (user.roles?.map((r) => r.roleId) ?? []).sort().join();

  const saveRoles = async () => {
    setSavingRoles(true);
    setServerError(null);
    try {
      await apiPut(`/api/v1/users/${user.userId}/roles`, { roleIds });
      notifySuccess('Roles saved');
      onSaved();
      onOpenChange(false);
    } catch (err) {
      setServerError(errorMessage(err, "The roles weren't saved."));
    } finally {
      setSavingRoles(false);
    }
  };

  const linkEmployee = async () => {
    if (!selectedEmpId) return;
    setSavingLink(true);
    setServerError(null);
    try {
      await apiPut(`/api/v1/ems/user-links/${user.userId}`, { employeeId: selectedEmpId });
      notifySuccess('Linked user to employee');
      setSelectedEmpId('');
      setSelectedEmpLabel('');
      onEmployeeLinkChanged();
      if (currentUser?.userId === user.userId) void refreshEmsProfile();
    } catch (err) {
      setServerError(errorMessage(err, 'Could not link employee.'));
    } finally {
      setSavingLink(false);
    }
  };

  const unlinkEmployee = async () => {
    if (!linkedEmployee) return;
    const ok = await confirm({
      title: `Unlink ${user.fullName} from #${linkedEmployee.employeeCode}?`,
      description: 'The employee record and time-tracking history remain intact. To link a different employee, unlink first.',
      confirmLabel: 'Unlink',
      tone: 'danger',
    });
    if (!ok) return;
    setSavingLink(true);
    setServerError(null);
    try {
      await apiPut(`/api/v1/ems/user-links/${user.userId}`, { employeeId: null });
      notifySuccess('User unlinked from employee');
      onEmployeeLinkChanged();
      if (currentUser?.userId === user.userId) void refreshEmsProfile();
    } catch (err) {
      setServerError(errorMessage(err, 'Could not unlink employee.'));
    } finally {
      setSavingLink(false);
    }
  };

  const resetPassword = resetForm.handleSubmit(async (v) => {
    const ok = await confirm({
      title: `Reset ${user.fullName}'s password?`,
      description: 'They are signed out of every session and must use the new password.',
      confirmLabel: 'Reset password',
      tone: 'danger',
    });
    if (!ok) return;
    try {
      await apiPut(`/api/v1/users/${user.userId}/password`, { newPassword: v.password });
      resetForm.reset();
      notifySuccess('Password reset', { description: `${user.email} was signed out of all sessions.` });
    } catch (err) {
      notifyError(err, "The password wasn't reset");
    }
  });

  return (
    <ResponsiveDialog
      open
      onOpenChange={onOpenChange}
      variant="sheet"
      title={user.fullName}
      description={user.email}
      dirty={rolesDirty}
      error={serverError}
      footer={
        <>
          <Button variant="outline" onClick={() => onOpenChange(false)}>Close</Button>
          <Button loading={savingRoles} loadingText="Saving…" disabled={!rolesDirty} onClick={() => void saveRoles()}>Save roles</Button>
        </>
      }
    >
      <div className="space-y-6">
        {canManageEmployees && (
          <FormSection title="Employee">
            {linkedEmployee ? (
              <div className="flex flex-wrap items-center justify-between gap-3 rounded-lg border p-3">
                <div className="min-w-0">
                  <div className="flex items-center gap-2">
                    <span className="truncate text-sm font-medium text-foreground">{linkedEmployee.fullName}</span>
                    <StatusBadge status={linkedEmployee.isActive ? 'ACTIVE' : 'INACTIVE'} inTable />
                  </div>
                  <span className="id-mono block text-caption text-muted-foreground">#{linkedEmployee.employeeCode}</span>
                </div>
                <Button variant="outline-danger" size="sm" icon={Unlink} loading={savingLink} onClick={() => void unlinkEmployee()}>
                  Unlink
                </Button>
              </div>
            ) : (
              <div className="space-y-2.5 rounded-lg border p-3">
                <p className="text-caption text-muted-foreground">Not linked to an employee record (Other).</p>
                <Combobox
                  aria-label="Link to employee"
                  value={selectedEmpId}
                  selectedLabel={selectedEmpLabel}
                  onValueChange={(v, opt) => {
                    setSelectedEmpId(v);
                    setSelectedEmpLabel(opt?.label ?? '');
                  }}
                  search={searchEmployees}
                  placeholder="Search employees…"
                  searchPlaceholder="Type at least 2 characters…"
                  clearable
                />
                <Button
                  variant="outline"
                  size="sm"
                  icon={Link2}
                  disabled={!selectedEmpId}
                  loading={savingLink}
                  loadingText="Linking…"
                  onClick={() => void linkEmployee()}
                >
                  Link to employee
                </Button>
              </div>
            )}
          </FormSection>
        )}

        <FormSection title="Roles"><RoleChecklist roles={roles} selected={roleIds} onChange={setRoleIds} /></FormSection>

        <section className="space-y-3 rounded-lg border border-danger/30 p-4">
          <div>
            <h3 className="text-subheading">Reset password</h3>
            <p className="text-caption text-muted-foreground">Sets a new password and signs the user out of every session.</p>
          </div>
          <FormField control={resetForm.control} name="password" label="New password" render={(f) => <Input type="password" autoComplete="new-password" value={f.value} onChange={(e) => f.onChange(e.target.value)} onBlur={f.onBlur} />} />
          <FormField control={resetForm.control} name="confirmPassword" label="Confirm password" render={(f) => <Input type="password" autoComplete="new-password" value={f.value} onChange={(e) => f.onChange(e.target.value)} onBlur={f.onBlur} />} />
          <StrengthMeter password={resetForm.watch('password')} />
          <Button variant="outline-danger" icon={KeyRound} loading={resetForm.formState.isSubmitting} onClick={() => void resetPassword()}>Reset password</Button>
        </section>
      </div>
    </ResponsiveDialog>
  );
}

export default function UsersPage() {
  const { hasRight } = useAuth();
  const canManageEmployees = hasRight('employees.manage');
  const list = useListState({ storageKey: 'users.pageSize', defaultSortBy: 'email', defaultSortDir: 'asc', initialFilters: {} as Record<string, string> });
  const { data: users, meta, loading, error, refetch } = useFetch<User[]>(`/api/v1/users?${list.query}`, [], { staleAfter: LIST_STALE_MS });
  const { data: roles } = useFetch<Role[]>('/api/v1/roles');
  const [createOpen, setCreateOpen] = useState(false);
  const [editing, setEditing] = useState<User | null>(null);
  const [employeeLinks, setEmployeeLinks] = useState<Record<string, EmployeeSummary>>({});

  const loadEmployeeLinks = useCallback(async (pageUsers: User[] | null) => {
    if (!canManageEmployees || !pageUsers || pageUsers.length === 0) {
      setEmployeeLinks({});
      return;
    }
    try {
      const res = await apiPost<{ data?: UserEmployeeLink[] } | UserEmployeeLink[]>(
        '/api/v1/ems/user-links/lookup',
        { userIds: pageUsers.map((u) => u.userId) },
      );
      const rows = (res as { data?: UserEmployeeLink[] })?.data ?? (res as UserEmployeeLink[]) ?? [];
      const next: Record<string, EmployeeSummary> = {};
      rows.forEach((r) => { next[r.userId] = r.employee; });
      setEmployeeLinks(next);
    } catch {
      // Non-blocking: UsersPage still renders even if EMS is unavailable.
    }
  }, [canManageEmployees]);

  useEffect(() => {
    void loadEmployeeLinks(users);
  }, [users, loadEmployeeLinks]);

  const columns: ColumnDef<User>[] = [
    {
      id: 'name', header: 'Name', sortKey: 'fullName', mobile: 'title',
      cell: (u) => (
        <span className="inline-flex items-center gap-2">
          <Avatar name={u.fullName} size="sm" />
          <span>
            <span className="block">{u.fullName}</span>
            <span className="block text-caption font-normal text-muted-foreground">{u.email}</span>
          </span>
        </span>
      ),
    },
    ...(canManageEmployees ? [{
      id: 'type',
      header: 'Type',
      mobile: 'badge' as const,
      cell: (u: User) => {
        const emp = employeeLinks[u.userId];
        if (!emp) return <Badge text="Other" variant="neutral" />;
        return (
          <span className="inline-flex flex-col items-start gap-0.5">
            <Badge text="Employee" variant="info" />
            <span className="text-caption text-muted-foreground">
              <span className="id-mono">#{emp.employeeCode}</span> · {emp.fullName}
            </span>
          </span>
        );
      },
    }] : []),
    {
      id: 'roles', header: 'Roles', mobile: 'meta',
      cell: (u) => {
        const r = u.roles ?? [];
        if (r.length === 0) return <Empty>No roles</Empty>;
        return (
          <span className="flex flex-wrap gap-1">
            {r.slice(0, 3).map((role) => <Badge key={role.roleId} text={role.name} variant="progress" />)}
            {r.length > 3 && <Badge text={`+${r.length - 3}`} />}
          </span>
        );
      },
    },
  ];

  return (
    <>
      <PageHeader
        title="Users"
        count={meta?.totalCount}
        description="Create users, link employee profiles, assign roles and reset credentials."
        actions={<Button icon={UserPlus} data-new-record onClick={() => setCreateOpen(true)}>New user</Button>}
      />
      <FilterBar searchValue={list.searchInput} onSearchChange={list.setSearchInput} searchPlaceholder="Search email or name…" resultCount={meta?.totalCount} resultLabel="users" />
      <DataTable
        label="Users"
        columns={columns}
        rows={users}
        getRowId={(u) => u.userId}
        loading={loading}
        error={error}
        onRetry={refetch}
        onRowClick={setEditing}
        sort={{ sortBy: list.sortBy, sortDir: list.sortDir, onSort: list.updateSort, onSortChange: list.setSort }}
        isFiltered={list.isFiltered}
        onClearFilters={list.clearFilters}
        accumulate={{ page: list.page, viewKey: list.viewKey }}
        empty={{ title: 'No users yet', action: <Button icon={UserPlus} onClick={() => setCreateOpen(true)}>New user</Button> }}
        footer={<Pagination meta={meta} pageSize={list.pageSize} onPageChange={list.setPage} onPageSizeChange={list.setPageSize} loading={loading} />}
      />
      <CreateUserDialog
        open={createOpen}
        onOpenChange={setCreateOpen}
        roles={roles ?? []}
        canManageEmployees={canManageEmployees}
        onCreated={() => (list.page === 1 ? void refetch() : list.setPage(1))}
      />
      <UserSheet
        user={editing}
        linkedEmployee={editing ? (employeeLinks[editing.userId] ?? null) : null}
        canManageEmployees={canManageEmployees}
        onOpenChange={(o) => !o && setEditing(null)}
        roles={roles ?? []}
        onSaved={() => void refetch()}
        onEmployeeLinkChanged={() => void loadEmployeeLinks(users)}
      />
    </>
  );
}
