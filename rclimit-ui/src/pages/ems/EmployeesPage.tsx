import { useEffect, useState } from 'react';
import { UserPlus } from 'lucide-react';
import { z } from 'zod';
import { apiGet, apiPost, apiPut } from '@/api/client';
import { LIST_STALE_MS, useFetch } from '@/hooks/useFetch';
import { useListState } from '@/hooks/useListState';
import DataTable, { type ColumnDef } from '@/components/DataTable';
import { FilterBar, type FilterDef } from '@/components/FilterBar';
import { FormField, focusFirstError, useZodForm } from '@/components/form';
import { DateInput, PhoneInput } from '@/components/inputs';
import Pagination from '@/components/Pagination';
import StatusBadge from '@/components/StatusBadge';
import Badge from '@/components/Badge';
import { Button } from '@/components/ui/button';
import { Switch } from '@/components/ui/choice';
import { ResponsiveDialog } from '@/components/ui/dialog';
import { FieldGrid, FormSection } from '@/components/ui/field';
import { Empty, Skeleton } from '@/components/ui/feedback';
import { Input } from '@/components/ui/input';
import { errorMessage, notifySuccess } from '@/components/ui/toast';
import { PageHeader } from '@/layouts/templates';
import { formatPhone } from '@/lib/format';
import { INDIAN_MOBILE_MESSAGE, isValidIndianMobile, toPhoneNumber } from '@/utils/phone';
import type { Employee, EmployeeDetail } from './emsTypes';

function toNationalPhone(phone?: string | null): string {
  if (!phone) return '';
  const digits = phone.replace(/\D/g, '');
  return digits.length > 10 && digits.startsWith('91') ? digits.slice(-10) : digits.slice(0, 10);
}

const employeeSchema = z.object({
  fullName: z.string().trim().min(2, 'Enter the full name').max(200),
  email: z.string().trim().refine((v) => v === '' || z.email().safeParse(v).success, 'Enter a valid email'),
  phoneNumber: z.string().refine((v) => v === '' || isValidIndianMobile(v), INDIAN_MOBILE_MESSAGE),
  designation: z.string().trim().max(100),
  department: z.string().trim().max(100),
  dateOfJoining: z.string(),
  isActive: z.boolean(),
});

function EmployeeDialog({
  open,
  employee,
  onOpenChange,
  onSaved,
}: {
  open: boolean;
  employee: Employee | null;
  onOpenChange: (o: boolean) => void;
  onSaved: () => void;
}) {
  const isEdit = employee !== null;
  const form = useZodForm(employeeSchema, {
    fullName: '',
    email: '',
    phoneNumber: '',
    designation: '',
    department: '',
    dateOfJoining: '',
    isActive: true,
  });
  const { control, handleSubmit, reset, formState } = form;
  const [serverError, setServerError] = useState<string | null>(null);
  const [detail, setDetail] = useState<EmployeeDetail | null>(null);
  const [loadingDetail, setLoadingDetail] = useState(false);

  useEffect(() => {
    if (!open) return;
    setServerError(null);
    if (employee) {
      reset({
        fullName: employee.fullName,
        email: employee.email ?? '',
        phoneNumber: toNationalPhone(employee.phoneNumber),
        designation: employee.designation ?? '',
        department: employee.department ?? '',
        dateOfJoining: employee.dateOfJoining ?? '',
        isActive: employee.isActive,
      });
      setLoadingDetail(true);
      let cancelled = false;
      apiGet<{ data?: EmployeeDetail } | EmployeeDetail>(`/api/v1/ems/employees/${employee.employeeId}`)
        .then((res) => {
          if (cancelled) return;
          const d = (res as { data?: EmployeeDetail })?.data ?? (res as EmployeeDetail);
          setDetail(d);
        })
        .catch(() => {
          if (!cancelled) setDetail(null);
        })
        .finally(() => {
          if (!cancelled) setLoadingDetail(false);
        });
      return () => { cancelled = true; };
    } else {
      setDetail(null);
      setLoadingDetail(false);
      reset({
        fullName: '',
        email: '',
        phoneNumber: '',
        designation: '',
        department: '',
        dateOfJoining: '',
        isActive: true,
      });
    }
  }, [open, employee, reset]);

  const submit = handleSubmit(async (v) => {
    setServerError(null);
    const payload = {
      fullName: v.fullName.trim(),
      email: v.email.trim() || null,
      phoneNumber: toPhoneNumber(v.phoneNumber),
      designation: v.designation.trim() || null,
      department: v.department.trim() || null,
      dateOfJoining: v.dateOfJoining || null,
    };
    try {
      if (isEdit) {
        await apiPut(`/api/v1/ems/employees/${employee.employeeId}`, { ...payload, isActive: v.isActive });
        notifySuccess('Employee updated');
      } else {
        await apiPost('/api/v1/ems/employees', payload);
        notifySuccess('Employee created');
      }
      onOpenChange(false);
      onSaved();
    } catch (err) {
      setServerError(errorMessage(err, isEdit ? "The employee wasn't updated." : "The employee wasn't created."));
    }
  }, focusFirstError);

  return (
    <ResponsiveDialog
      open={open}
      onOpenChange={onOpenChange}
      title={isEdit ? `Edit employee #${employee.employeeCode}` : 'New employee'}
      description={isEdit ? 'Employee code is auto-assigned and read-only.' : 'An employee code is generated automatically.'}
      size="lg"
      dirty={formState.isDirty}
      error={serverError}
      onSubmit={() => void submit()}
      footer={
        <>
          <Button variant="outline" onClick={() => onOpenChange(false)}>Cancel</Button>
          <Button type="submit" loading={formState.isSubmitting} loadingText={isEdit ? 'Saving…' : 'Creating…'}>
            {isEdit ? 'Save changes' : 'Create employee'}
          </Button>
        </>
      }
    >
      <div className="space-y-5">
        {isEdit && (
          <div className="flex flex-wrap items-center justify-between gap-2 rounded-lg border bg-muted/40 px-3 py-2 text-sm">
            <span>
              <span className="text-muted-foreground">Employee code: </span>
              <span className="id-mono font-semibold">#{employee.employeeCode}</span>
            </span>
            <FormField
              control={control}
              name="isActive"
              label=""
              render={(f) => <Switch checked={f.value} onCheckedChange={f.onChange} label={f.value ? 'Active' : 'Inactive'} />}
            />
          </div>
        )}
        <FieldGrid>
          <FormField
            control={control}
            name="fullName"
            label="Full name"
            required
            render={(f) => <Input value={f.value} onChange={(e) => f.onChange(e.target.value)} onBlur={f.onBlur} autoFocus />}
          />
          <FormField
            control={control}
            name="email"
            label="Email"
            optional
            render={(f) => <Input type="email" autoComplete="off" value={f.value} onChange={(e) => f.onChange(e.target.value)} onBlur={f.onBlur} />}
          />
        </FieldGrid>
        <FieldGrid>
          <FormField
            control={control}
            name="phoneNumber"
            label="Phone"
            optional
            render={(f) => <PhoneInput value={f.value} onValueChange={f.onChange} onBlur={f.onBlur} />}
          />
          <FormField
            control={control}
            name="dateOfJoining"
            label="Date of joining"
            optional
            render={(f) => <DateInput value={f.value} onValueChange={f.onChange} onBlur={f.onBlur} />}
          />
        </FieldGrid>
        <FieldGrid>
          <FormField
            control={control}
            name="designation"
            label="Designation"
            optional
            render={(f) => <Input value={f.value} onChange={(e) => f.onChange(e.target.value)} onBlur={f.onBlur} />}
          />
          <FormField
            control={control}
            name="department"
            label="Department"
            optional
            render={(f) => <Input value={f.value} onChange={(e) => f.onChange(e.target.value)} onBlur={f.onBlur} />}
          />
        </FieldGrid>

        {isEdit && (
          <FormSection title="Linked users">
            {loadingDetail ? (
              <div className="space-y-2">
                <Skeleton className="h-9 w-full" />
              </div>
            ) : detail && detail.linkedUsers.length > 0 ? (
              <ul className="divide-y rounded-lg border">
                {detail.linkedUsers.map((u) => (
                  <li key={u.userId} className="flex items-center justify-between gap-3 px-3 py-2 text-sm">
                    <span className="min-w-0">
                      <span className="block truncate font-medium text-foreground">{u.fullName || 'Unnamed user'}</span>
                      {u.email && <span className="block truncate text-caption text-muted-foreground">{u.email}</span>}
                    </span>
                  </li>
                ))}
              </ul>
            ) : (
              <p className="text-sm text-muted-foreground">No linked users. Link accounts from Access control → Users.</p>
            )}
          </FormSection>
        )}
      </div>
    </ResponsiveDialog>
  );
}

const FILTERS: FilterDef[] = [
  {
    key: 'isActive',
    label: 'Status',
    type: 'single',
    options: [
      { value: 'true', label: 'Active' },
      { value: 'false', label: 'Inactive' },
    ],
  },
];

export default function EmployeesPage() {
  const list = useListState({
    storageKey: 'employees.pageSize',
    defaultSortBy: 'fullName',
    defaultSortDir: 'asc',
    initialFilters: { isActive: '' },
  });

  const { data: employees, meta, loading, error, refetch } = useFetch<Employee[]>(
    `/api/v1/ems/employees?${list.query}`,
    [],
    { staleAfter: LIST_STALE_MS },
  );

  const [dialogOpen, setDialogOpen] = useState(false);
  const [editing, setEditing] = useState<Employee | null>(null);

  const openCreate = () => {
    setEditing(null);
    setDialogOpen(true);
  };

  const openEdit = (emp: Employee) => {
    setEditing(emp);
    setDialogOpen(true);
  };

  const columns: ColumnDef<Employee>[] = [
    {
      id: 'code',
      header: 'Code',
      sortKey: 'employeeCode',
      mobile: 'subtitle',
      cell: (e) => <span className="id-mono font-medium">#{e.employeeCode}</span>,
    },
    {
      id: 'name',
      header: 'Name',
      sortKey: 'fullName',
      mobile: 'title',
      cell: (e) => (
        <span>
          <span className="block font-medium text-foreground">{e.fullName}</span>
          {(e.email || e.phoneNumber) && (
            <span className="block text-caption text-muted-foreground">
              {[e.email, e.phoneNumber ? formatPhone(e.phoneNumber) : null].filter(Boolean).join(' · ')}
            </span>
          )}
        </span>
      ),
    },
    {
      id: 'designation',
      header: 'Designation',
      sortKey: 'designation',
      mobile: 'meta',
      cell: (e) => e.designation || <Empty />,
    },
    {
      id: 'department',
      header: 'Department',
      sortKey: 'department',
      mobile: 'meta',
      cell: (e) => e.department || <Empty />,
    },
    {
      id: 'linkedUsers',
      header: 'Linked users',
      align: 'end',
      mobile: 'meta',
      cell: (e) => (
        e.linkedUsersCount > 0
          ? <Badge text={String(e.linkedUsersCount)} variant="info" />
          : <Empty>0</Empty>
      ),
    },
    {
      id: 'status',
      header: 'Status',
      sortKey: 'isActive',
      mobile: 'badge',
      cell: (e) => <StatusBadge status={e.isActive ? 'ACTIVE' : 'INACTIVE'} inTable />,
    },
  ];

  return (
    <>
      <PageHeader
        title="Employees"
        count={meta?.totalCount}
        description="Manage employee records and review their linked user accounts."
        actions={<Button icon={UserPlus} data-new-record onClick={openCreate}>New employee</Button>}
      />
      <FilterBar
        searchValue={list.searchInput}
        onSearchChange={list.setSearchInput}
        searchPlaceholder="Search code, name, email, designation…"
        filters={FILTERS}
        values={list.filters}
        onChange={list.setFilters}
        onClearAll={list.clearFilters}
        resultCount={meta?.totalCount}
        resultLabel="employees"
      />
      <DataTable
        label="Employees"
        columns={columns}
        rows={employees}
        getRowId={(e) => e.employeeId}
        loading={loading}
        error={error}
        onRetry={refetch}
        onRowClick={openEdit}
        sort={{ sortBy: list.sortBy, sortDir: list.sortDir, onSort: list.updateSort, onSortChange: list.setSort }}
        isFiltered={list.isFiltered}
        onClearFilters={list.clearFilters}
        accumulate={{ page: list.page, viewKey: list.viewKey }}
        empty={{ title: 'No employees yet', action: <Button icon={UserPlus} onClick={openCreate}>New employee</Button> }}
        footer={<Pagination meta={meta} pageSize={list.pageSize} onPageChange={list.setPage} onPageSizeChange={list.setPageSize} loading={loading} />}
      />
      <EmployeeDialog
        open={dialogOpen}
        employee={editing}
        onOpenChange={setDialogOpen}
        onSaved={() => (editing ? void refetch() : list.page === 1 ? void refetch() : list.setPage(1))}
      />
    </>
  );
}
