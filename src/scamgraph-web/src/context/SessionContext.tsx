import React, { createContext, useCallback, useContext, useEffect, useState } from 'react';
import { apiClient, ApiClientError } from '../api/client';
import type { SessionInfo, UserRole } from '../api/types';

interface SessionContextValue {
  session: SessionInfo | null;
  sessionVersion: number;
  loading: boolean;
  error: string | null;
  refreshSession: () => Promise<void>;
  switchRole: (role: UserRole) => Promise<SessionInfo>;
  resetWorkspace: (seedDemoFixtures: boolean) => Promise<SessionInfo>;
}

const SessionContext = createContext<SessionContextValue | undefined>(undefined);

export function SessionProvider({ children }: { children: React.ReactNode }) {
  const [session, setSession] = useState<SessionInfo | null>(null);
  const [sessionVersion, setSessionVersion] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const applySession = useCallback((next: SessionInfo) => {
    setSession((prev) => {
      if (
        !prev ||
        prev.workspaceId !== next.workspaceId ||
        prev.workspaceGeneration !== next.workspaceGeneration ||
        prev.role !== next.role ||
        prev.sessionId !== next.sessionId
      ) {
        setSessionVersion((v) => v + 1);
      }
      return next;
    });
  }, []);

  const bootstrap = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const current = await apiClient.getSession();
      applySession(current);
    } catch (err) {
      if (err instanceof ApiClientError && err.problem.status === 401) {
        try {
          const created = await apiClient.createWorkspace();
          applySession(created);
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
  }, [applySession]);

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
    applySession(updated);
    return updated;
  }, [applySession]);

  const resetWorkspace = useCallback(async (seedDemoFixtures: boolean) => {
    const updated = await apiClient.resetWorkspace(seedDemoFixtures);
    applySession(updated);
    return updated;
  }, [applySession]);

  return (
    <SessionContext.Provider
      value={{
        session,
        sessionVersion,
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
