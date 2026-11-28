import React, { createContext, useCallback, useContext, useEffect, useState } from 'react';
import { apiClient, ApiClientError } from '../api/client';
import type { SessionInfo, UserRole } from '../api/types';

interface SessionContextValue {
  session: SessionInfo | null;
  loading: boolean;
  error: string | null;
  refreshSession: () => Promise<void>;
  switchRole: (role: UserRole) => Promise<SessionInfo>;
  resetWorkspace: (seedDemoFixtures: boolean) => Promise<SessionInfo>;
}

const SessionContext = createContext<SessionContextValue | undefined>(undefined);

export function SessionProvider({ children }: { children: React.ReactNode }) {
  const [session, setSession] = useState<SessionInfo | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const bootstrap = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const current = await apiClient.getSession();
      setSession(current);
    } catch (err) {
      if (err instanceof ApiClientError && err.problem.status === 401) {
        try {
          const created = await apiClient.createWorkspace();
          setSession(created);
        } catch (createErr) {
          setError(
            createErr instanceof Error
              ? createErr.message
              : 'Không thể khởi tạo workspace demo.'
          );
        }
      } else {
        setError(err instanceof Error ? err.message : 'Lỗi kết nối máy chủ.');
      }
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void bootstrap();
  }, [bootstrap]);

  useEffect(() => {
    const onExpired = () => {
      void bootstrap();
    };
    window.addEventListener('sg:session-expired', onExpired);
    return () => window.removeEventListener('sg:session-expired', onExpired);
  }, [bootstrap]);

  const switchRole = useCallback(async (role: UserRole) => {
    const updated = await apiClient.switchRole(role);
    setSession(updated);
    return updated;
  }, []);

  const resetWorkspace = useCallback(async (seedDemoFixtures: boolean) => {
    const updated = await apiClient.resetWorkspace(seedDemoFixtures);
    setSession(updated);
    return updated;
  }, []);

  return (
    <SessionContext.Provider
      value={{
        session,
        loading,
        error,
        refreshSession: bootstrap,
        switchRole,
        resetWorkspace,
      }}
    >
      {children}
    </SessionContext.Provider>
  );
}

export function useSession(): SessionContextValue {
  const ctx = useContext(SessionContext);
  if (!ctx) {
    throw new Error('useSession must be used inside SessionProvider');
  }
  return ctx;
}
