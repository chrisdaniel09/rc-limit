import { useMemo, useState } from 'react';
import { LIST_STALE_MS, useFetch } from '@/hooks/useFetch';
import { useListState } from '@/hooks/useListState';
import DataTable, { type ColumnDef } from '@/components/DataTable';
import { DateInput } from '@/components/inputs';
import Pagination from '@/components/Pagination';
import StatusBadge from '@/components/StatusBadge';
import { Button } from '@/components/ui/button';
import { Segmented } from '@/components/ui/choice';
import { Combobox } from '@/components/ui/combobox';
import { Field } from '@/components/ui/field';
import { Empty } from '@/components/ui/feedback';
import { PageHeader } from '@/layouts/templates';
import { EMPTY, formatDate, formatDuration, formatTime } from '@/lib/format';
import { searchEmployees } from '@/lib/lookups';
import type { TimeEntry } from './emsTypes';

type StatusFilter = '' | 'OPEN' | 'CLOSED' | 'AUTO_CLOSED';

const STATUS_OPTIONS: { value: StatusFilter; label: string }[] = [
  { value: '', label: 'All' },
  { value: 'OPEN', label: 'Open' },
  { value: 'CLOSED', label: 'Closed' },
  { value: 'AUTO_CLOSED', label: 'Auto-closed' },
];

export default function TimeEntriesAdminPage() {
  const list = useListState({
    storageKey: 'adminTimeEntries.pageSize',
    defaultSortBy: 'timeInAt',
    defaultSortDir: 'desc',
    initialFilters: { employeeId: '', fromDate: '', toDate: '', status: '' },
  });
  const [selectedEmployeeLabel, setSelectedEmployeeLabel] = useState<string>('');

  const url = useMemo(() => {
    const params = new URLSearchParams();
    params.set('page', String(list.page));
    params.set('pageSize', String(list.pageSize));
    if (list.filters.employeeId) params.set('employeeId', list.filters.employeeId);
    if (list.filters.fromDate) params.set('fromDate', list.filters.fromDate);
    if (list.filters.toDate) params.set('toDate', list.filters.toDate);
    if (list.filters.status) params.set('status', list.filters.status);
    return `/api/v1/ems/time-tracking/entries?${params.toString()}`;
  }, [list.page, list.pageSize, list.filters.employeeId, list.filters.fromDate, list.filters.toDate, list.filters.status]);

  const { data: entries, meta, loading, error, refetch } = useFetch<TimeEntry[]>(url, [], { staleAfter: LIST_STALE_MS });

  const hasFilters = Boolean(
    list.filters.employeeId || list.filters.fromDate || list.filters.toDate || list.filters.status,
  );

  const columns: ColumnDef<TimeEntry>[] = [
    {
      id: 'employee',
      header: 'Employee',
      mobile: 'title',
      cell: (e) => (
        <span>
          <span className="block font-medium text-foreground">{e.employeeName}</span>
          <span className="id-mono block text-caption text-muted-foreground">#{e.employeeCode}</span>
        </span>
      ),
    },
    {
      id: 'date',
      header: 'Date',
      mobile: 'subtitle',
      cell: (e) => <span className="num">{formatDate(e.localDate)}</span>,
    },
    {
      id: 'timeIn',
      header: 'Time in',
      mobile: 'meta',
      cell: (e) => (
        <span>
          <span className="num block">{formatTime(e.timeInAt)}</span>
          {e.recordedByName && <span className="block text-caption text-muted-foreground">{e.recordedByName}</span>}
        </span>
      ),
    },
    {
      id: 'timeOut',
      header: 'Time out',
      mobile: 'meta',
      cell: (e) => (
        e.timeOutAt ? (
          <span>
            <span className="num block">{formatTime(e.timeOutAt)}</span>
            {e.closedByName && <span className="block text-caption text-muted-foreground">{e.closedByName}</span>}
          </span>
        ) : <Empty />
      ),
    },
    {
      id: 'duration',
      header: 'Duration',
      align: 'end',
      mobile: 'meta',
      cell: (e) => {
        if (e.status === 'AUTO_CLOSED' || e.status === 'OPEN') return <Empty>{EMPTY}</Empty>;
        return <span className="num">{formatDuration(e.durationSeconds)}</span>;
      },
    },
    {
      id: 'status',
      header: 'Status',
      mobile: 'badge',
      cell: (e) => <StatusBadge status={e.status} domain="ems" inTable />,
    },
  ];

  return (
    <>
      <PageHeader
        title="Time entries"
        count={meta?.totalCount}
        description="Review employee time-in and time-out history across the organization."
      />

      <div className="mb-4 flex flex-wrap items-end gap-3">
        <Field label="Employee" className="min-w-52 flex-1 sm:max-w-xs">
          <Combobox
            aria-label="Filter by employee"
            value={list.filters.employeeId}
            selectedLabel={selectedEmployeeLabel}
            onValueChange={(value, option) => {
              setSelectedEmployeeLabel(option?.label ?? '');
              list.setFilters({ employeeId: value });
            }}
            search={searchEmployees}
            placeholder="All employees"
            searchPlaceholder="Search by code or name…"
            clearable
          />
        </Field>
        <Field label="From" className="w-36">
          <DateInput value={list.filters.fromDate} onValueChange={(v) => list.setFilters({ fromDate: v })} />
        </Field>
        <Field label="To" className="w-36">
          <DateInput value={list.filters.toDate} onValueChange={(v) => list.setFilters({ toDate: v })} />
        </Field>
        <Field label="Status">
          <Segmented<StatusFilter>
            aria-label="Filter by status"
            value={(list.filters.status as StatusFilter) || ''}
            onValueChange={(v) => list.setFilters({ status: v })}
            options={STATUS_OPTIONS}
          />
        </Field>
        {hasFilters && (
          <Button
            variant="ghost"
            size="sm"
            onClick={() => {
              setSelectedEmployeeLabel('');
              list.clearFilters();
            }}
            className="h-control text-muted-foreground"
          >
            Clear all
          </Button>
        )}
      </div>

      <DataTable
        label="Employee time entries"
        columns={columns}
        rows={entries}
        getRowId={(e) => e.timeEntryId}
        loading={loading}
        error={error}
        onRetry={refetch}
        isFiltered={hasFilters}
        onClearFilters={() => {
          setSelectedEmployeeLabel('');
          list.clearFilters();
        }}
        empty={{ title: 'No time entries found', description: 'Entries appear here once employees start clocking in.' }}
        footer={
          <Pagination
            meta={meta}
            pageSize={list.pageSize}
            onPageChange={list.setPage}
            onPageSizeChange={list.setPageSize}
            loading={loading}
          />
        }
      />
    </>
  );
}
