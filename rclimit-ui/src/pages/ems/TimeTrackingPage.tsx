import { useCallback, useEffect, useMemo, useState } from 'react';
import { Clock, LogIn, LogOut, UserX } from 'lucide-react';
import { apiGet, apiPost, type ProblemDetailsError } from '@/api/client';
import { useListState } from '@/hooks/useListState';
import { useFetch } from '@/hooks/useFetch';
import DataTable, { type ColumnDef } from '@/components/DataTable';
import { DateInput } from '@/components/inputs';
import Pagination from '@/components/Pagination';
import StatusBadge from '@/components/StatusBadge';
import { Alert } from '@/components/ui/alert';
import { Button } from '@/components/ui/button';
import { Field } from '@/components/ui/field';
import { Card, Empty, EmptyState, Skeleton } from '@/components/ui/feedback';
import { errorMessage, notifySuccess } from '@/components/ui/toast';
import { PageHeader } from '@/layouts/templates';
import { EMPTY, formatDate, formatDuration, formatTime } from '@/lib/format';
import type { MyTimeStatus, TimeEntry } from './emsTypes';

export default function TimeTrackingPage() {
  const [status, setStatus] = useState<MyTimeStatus | null>(null);
  const [statusLoading, setStatusLoading] = useState(true);
  const [statusError, setStatusError] = useState<string | null>(null);
  const [notAnEmployee, setNotAnEmployee] = useState(false);
  const [actionLoading, setActionLoading] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const [nowMs, setNowMs] = useState(() => Date.now());
  const [statusLoadedAt, setStatusLoadedAt] = useState(() => Date.now());

  const list = useListState({
    storageKey: 'myTimeEntries.pageSize',
    defaultSortBy: 'timeInAt',
    defaultSortDir: 'desc',
    initialFilters: { fromDate: '', toDate: '' },
  });

  const loadStatus = useCallback(async () => {
    setStatusLoading(true);
    setStatusError(null);
    try {
      const raw = await apiGet<{ data?: MyTimeStatus } | MyTimeStatus>('/api/v1/ems/time-tracking/me');
      const data = (raw as { data?: MyTimeStatus })?.data ?? (raw as MyTimeStatus);
      setStatus(data);
      setNotAnEmployee(false);
      setStatusLoadedAt(Date.now());
      setNowMs(Date.now());
    } catch (err) {
      const pd = (err as ProblemDetailsError)?.problemDetails;
      if (pd?.errorCode === 'NOT_AN_EMPLOYEE') {
        setNotAnEmployee(true);
        setStatus(null);
      } else {
        setStatusError(errorMessage(err, 'Could not load time-tracking status.'));
      }
    } finally {
      setStatusLoading(false);
    }
  }, []);

  useEffect(() => {
    void loadStatus();
  }, [loadStatus]);

  // Tick every 30 s while clocked in so live duration stays current.
  useEffect(() => {
    if (!status?.isClockedIn) return;
    const id = setInterval(() => setNowMs(Date.now()), 30_000);
    return () => clearInterval(id);
  }, [status?.isClockedIn]);

  const entriesUrl = useMemo(() => {
    if (notAnEmployee || !status) return null;
    const params = new URLSearchParams();
    params.set('page', String(list.page));
    params.set('pageSize', String(list.pageSize));
    if (list.filters.fromDate) params.set('fromDate', list.filters.fromDate);
    if (list.filters.toDate) params.set('toDate', list.filters.toDate);
    return `/api/v1/ems/time-tracking/me/entries?${params.toString()}`;
  }, [notAnEmployee, status, list.page, list.pageSize, list.filters.fromDate, list.filters.toDate]);

  const {
    data: entries,
    meta,
    loading: entriesLoading,
    error: entriesError,
    refetch: refetchEntries,
  } = useFetch<TimeEntry[]>(entriesUrl);

  const handleClockAction = async () => {
    if (!status) return;
    setActionLoading(true);
    setActionError(null);
    try {
      if (status.isClockedIn) {
        await apiPost('/api/v1/ems/time-tracking/me/clock-out', {});
        notifySuccess('Clocked out');
      } else {
        await apiPost('/api/v1/ems/time-tracking/me/clock-in', {});
        notifySuccess('Clocked in');
      }
      await loadStatus();
      void refetchEntries();
    } catch (err) {
      setActionError(errorMessage(err, status.isClockedIn ? 'Could not clock out.' : 'Could not clock in.'));
    } finally {
      setActionLoading(false);
    }
  };

  if (statusLoading && !status && !notAnEmployee) {
    return (
      <div className="space-y-4">
        <PageHeader title="Time tracking" description="Record your daily time in and time out." />
        <Skeleton className="h-32 w-full" />
        <Skeleton className="h-64 w-full" />
      </div>
    );
  }

  if (notAnEmployee) {
    return (
      <>
        <PageHeader title="Time tracking" description="Record your daily time in and time out." />
        <Card>
          <EmptyState
            icon={UserX}
            title="Account not linked to an employee"
            description="Your account isn't linked to an employee record. Ask an admin to link your account under Access control → Users."
          />
        </Card>
      </>
    );
  }

  if (statusError && !status) {
    return (
      <>
        <PageHeader title="Time tracking" description="Record your daily time in and time out." />
        <Alert
          tone="danger"
          title="Could not load time tracking"
          action={<Button variant="outline" size="sm" onClick={() => void loadStatus()}>Retry</Button>}
        >
          {statusError}
        </Alert>
      </>
    );
  }

  const timeZone = status?.timeZone ?? 'Asia/Kolkata';
  const elapsedSinceLoadSec = status?.isClockedIn ? Math.max(0, Math.floor((nowMs - statusLoadedAt) / 1000)) : 0;
  const liveOpenSec = status?.openEntry
    ? Math.max(0, Math.floor((nowMs - new Date(status.openEntry.timeInAt).getTime()) / 1000))
    : 0;
  const liveTodayTotalSec = (status?.todayWorkedSeconds ?? 0) + elapsedSinceLoadSec;

  const columns: ColumnDef<TimeEntry>[] = [
    {
      id: 'date',
      header: 'Date',
      mobile: 'title',
      cell: (e) => <span className="num font-medium">{formatDate(e.localDate)}</span>,
    },
    {
      id: 'timeIn',
      header: 'Time in',
      mobile: 'meta',
      cell: (e) => <span className="num">{formatTime(e.timeInAt, timeZone)}</span>,
    },
    {
      id: 'timeOut',
      header: 'Time out',
      mobile: 'meta',
      cell: (e) => (
        e.timeOutAt
          ? <span className="num">{formatTime(e.timeOutAt, timeZone)}</span>
          : <Empty />
      ),
    },
    {
      id: 'duration',
      header: 'Duration',
      align: 'end',
      mobile: 'meta',
      cell: (e) => {
        if (e.status === 'AUTO_CLOSED') return <Empty>{EMPTY}</Empty>;
        if (e.status === 'OPEN') {
          const sec = Math.max(0, Math.floor((nowMs - new Date(e.timeInAt).getTime()) / 1000));
          return <span className="num font-medium text-primary">{formatDuration(sec)}</span>;
        }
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

  const hasDateFilter = Boolean(list.filters.fromDate || list.filters.toDate);

  return (
    <div className="space-y-6">
      <PageHeader
        title="Time tracking"
        description={status ? `Employee #${status.employee.employeeCode} · ${status.employee.fullName}` : 'Record your daily time in and time out.'}
      />

      {status && (
        <Card>
          <div className="flex flex-col gap-4 sm:flex-row sm:items-center sm:justify-between">
            <div className="space-y-1">
              <div className="flex flex-wrap items-center gap-2">
                <Clock aria-hidden className="size-4 text-muted-foreground" />
                {status.isClockedIn && status.openEntry ? (
                  <p className="text-subheading text-foreground">
                    Clocked in since <span className="num">{formatTime(status.openEntry.timeInAt, timeZone)}</span>{' '}
                    <span className="num text-muted-foreground">({formatDuration(liveOpenSec)})</span>
                  </p>
                ) : (
                  <p className="text-subheading text-foreground">Not clocked in</p>
                )}
              </div>
              <p className="text-sm text-muted-foreground">
                Today&apos;s worked total:{' '}
                <span className="num font-medium text-foreground">
                  {liveTodayTotalSec > 0 ? formatDuration(liveTodayTotalSec) : '0m'}
                </span>
                {status.todayAutoClosedCount > 0 && (
                  <span> · {status.todayAutoClosedCount} auto-closed (excluded)</span>
                )}
              </p>
            </div>
            <div className="shrink-0">
              <Button
                variant={status.isClockedIn ? 'outline' : 'primary'}
                icon={status.isClockedIn ? LogOut : LogIn}
                loading={actionLoading}
                loadingText={status.isClockedIn ? 'Clocking out…' : 'Clocking in…'}
                disabled={!status.employee.isActive && !status.isClockedIn}
                onClick={() => void handleClockAction()}
              >
                {status.isClockedIn ? 'Time out' : 'Time in'}
              </Button>
            </div>
          </div>

          {!status.employee.isActive && (
            <Alert tone="warning" className="mt-4" title="Employee profile inactive">
              Your employee record is marked inactive. Contact an administrator before clocking in.
            </Alert>
          )}

          {actionError && (
            <Alert tone="danger" className="mt-4" title="Action failed">
              {actionError}
            </Alert>
          )}
        </Card>
      )}

      <section className="space-y-3">
        <div className="flex flex-wrap items-end justify-between gap-3">
          <div>
            <h2 className="text-heading text-foreground">History</h2>
            <p className="text-caption text-muted-foreground">
              Auto-closed entries are excluded from worked totals until reviewed.
            </p>
          </div>
          <div className="flex flex-wrap items-end gap-2">
            <Field label="From" className="w-36">
              <DateInput value={list.filters.fromDate} onValueChange={(v) => list.setFilters({ fromDate: v })} />
            </Field>
            <Field label="To" className="w-36">
              <DateInput value={list.filters.toDate} onValueChange={(v) => list.setFilters({ toDate: v })} />
            </Field>
            {hasDateFilter && (
              <Button variant="ghost" size="sm" onClick={list.clearFilters} className="h-control text-muted-foreground">
                Clear
              </Button>
            )}
          </div>
        </div>

        <DataTable
          label="Time entry history"
          columns={columns}
          rows={entries}
          getRowId={(e) => e.timeEntryId}
          loading={entriesLoading}
          error={entriesError}
          onRetry={refetchEntries}
          isFiltered={hasDateFilter}
          onClearFilters={list.clearFilters}
          empty={{ title: 'No time entries yet', description: 'Clock in above to start recording your time.' }}
          footer={
            <Pagination
              meta={meta}
              pageSize={list.pageSize}
              onPageChange={list.setPage}
              onPageSizeChange={list.setPageSize}
              loading={entriesLoading}
            />
          }
        />
      </section>
    </div>
  );
}
