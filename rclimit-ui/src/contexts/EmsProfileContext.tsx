import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { apiGet } from '@/api/client';
import { useAuth } from '@/hooks/useAuth';
import type { EmployeeSummary, MyEmsProfile } from '@/pages/ems/emsTypes';

interface EmsProfileContextValue {
  isEmployee: boolean;
  employee: EmployeeSummary | null;
  loading: boolean;
  refresh: () => Promise<void>;
}

const EmsProfileContext = createContext<EmsProfileContextValue>({
  isEmployee: false,
  employee: null,
  loading: false,
  refresh: async () => {},
});

export function EmsProfileProvider({ children }: { children: ReactNode }) {
  const { user, hasRight } = useAuth();
  const canTrack = hasRight('timetracking.record');
  const [profile, setProfile] = useState<MyEmsProfile>({ isEmployee: false, employee: null });
  const [loading, setLoading] = useState(false);

  const load = useCallback(async () => {
    if (!user || !canTrack) {
      setProfile({ isEmployee: false, employee: null });
      return;
    }
    setLoading(true);
    try {
      const res = await apiGet<{ data?: MyEmsProfile } | MyEmsProfile>('/api/v1/ems/me');
      const data = (res as { data?: MyEmsProfile })?.data ?? (res as MyEmsProfile);
      setProfile({ isEmployee: Boolean(data?.isEmployee), employee: data?.employee ?? null });
    } catch {
      // Degrade gracefully when EMS is unreachable so the rest of the app stays unaffected.
      setProfile({ isEmployee: false, employee: null });
    } finally {
      setLoading(false);
    }
  }, [user, canTrack]);

  useEffect(() => {
    void load();
  }, [load]);

  const value = useMemo<EmsProfileContextValue>(
    () => ({ isEmployee: profile.isEmployee, employee: profile.employee, loading, refresh: load }),
    [profile, loading, load],
  );

  return <EmsProfileContext.Provider value={value}>{children}</EmsProfileContext.Provider>;
}

// eslint-disable-next-line react-refresh/only-export-components
export function useEmsProfile(): EmsProfileContextValue {
  return useContext(EmsProfileContext);
}
