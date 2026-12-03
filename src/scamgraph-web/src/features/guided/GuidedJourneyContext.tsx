import React, { createContext, useCallback, useContext, useEffect, useState } from 'react';
import { apiClient } from '../../api/client';
import { useSession } from '../../context/SessionContext';

export const GUIDED_STEP7_UNSEEN_VARIANT =
  '[DỮ LIỆU GIẢ LẬP] Tin nhắn lạ tự xưng bộ phận kỹ thuật nhà mạng báo thuê bao chưa đồng bộ phôi eSIM 5G và sẽ bị cắt hai chiều sau 90 phút, yêu cầu mở link esim-khancap-new99.invalid xác nhận OTP và chuyển phí cấp đổi tới DEMO_ACCOUNT_ESIM_NEW99.';

export interface GuidedMilestones {
  sampleLoaded: boolean;
  workspaceVisited: boolean;
  discoveryScanned: boolean;
  evidenceReviewed: boolean;
  draftCreated: boolean;
  patternApproved: boolean;
  protectVariantTested: boolean;
  ragMatchObserved: boolean;
}

interface StoredGuidedState {
  active: boolean;
  collapsed: boolean;
  dismissed: boolean;
  roleSwitchedNotice: boolean;
  provenanceNotice: string | null;
  milestones: GuidedMilestones;
}

const DEFAULT_MILESTONES: GuidedMilestones = {
  sampleLoaded: false,
  workspaceVisited: false,
  discoveryScanned: false,
  evidenceReviewed: false,
  draftCreated: false,
  patternApproved: false,
  protectVariantTested: false,
  ragMatchObserved: false,
};

const DEFAULT_STATE: StoredGuidedState = {
  active: false,
  collapsed: false,
  dismissed: false,
  roleSwitchedNotice: false,
  provenanceNotice: null,
  milestones: { ...DEFAULT_MILESTONES },
};

interface GuidedJourneyContextValue {
  state: StoredGuidedState;
  starting: boolean;
  startError: string | null;
  pendingProtectDraftText: string | null;
  clearPendingProtectDraftText: () => void;
  requestFillStep7Variant: (onNavigateToProtect?: () => void) => void;
  startGuidedDemo: (onSuccessNavigate?: () => void) => Promise<void>;
  markMilestone: (key: keyof GuidedMilestones) => void;
  toggleCollapsed: () => void;
  dismissBanner: () => void;
  reopenBanner: () => void;
  clearError: () => void;
}

const NOOP_CONTEXT: GuidedJourneyContextValue = {
  state: DEFAULT_STATE,
  starting: false,
  startError: null,
  pendingProtectDraftText: null,
  clearPendingProtectDraftText: () => {},
  requestFillStep7Variant: () => {},
  startGuidedDemo: async () => {},
  markMilestone: () => {},
  toggleCollapsed: () => {},
  dismissBanner: () => {},
  reopenBanner: () => {},
  clearError: () => {},
};

const GuidedJourneyContext = createContext<GuidedJourneyContextValue>(NOOP_CONTEXT);

export function useGuidedJourney(): GuidedJourneyContextValue {
  return useContext(GuidedJourneyContext);
}

function storageKey(workspaceId: string, generation: number): string {
  return `sg_guided_v5:${workspaceId}:${generation}`;
}

export function GuidedJourneyProvider({ children }: { children: React.ReactNode }) {
  const { session, sessionVersion, switchRole } = useSession();
  const [state, setState] = useState<StoredGuidedState>(DEFAULT_STATE);
  const [starting, setStarting] = useState(false);
  const [startError, setStartError] = useState<string | null>(null);
  const [pendingProtectDraftText, setPendingProtectDraftText] = useState<string | null>(null);

  // Scope guided progress strictly to current (workspaceId, workspaceGeneration)
  useEffect(() => {
    setStartError(null);
    setPendingProtectDraftText(null);
    if (!session) {
      setState(DEFAULT_STATE);
      return;
    }

    try {
      const raw = sessionStorage.getItem(storageKey(session.workspaceId, session.workspaceGeneration));
      if (!raw) {
        setState(DEFAULT_STATE);
        return;
      }
      const parsed = JSON.parse(raw) as Partial<StoredGuidedState>;
      setState({
        active: Boolean(parsed.active),
        collapsed: Boolean(parsed.collapsed),
        dismissed: Boolean(parsed.dismissed),
        roleSwitchedNotice: Boolean(parsed.roleSwitchedNotice),
        provenanceNotice: typeof parsed.provenanceNotice === 'string' ? parsed.provenanceNotice : null,
        milestones: { ...DEFAULT_MILESTONES, ...(parsed.milestones ?? {}) },
      });
    } catch {
      setState(DEFAULT_STATE);
    }
  }, [session?.workspaceId, session?.workspaceGeneration, sessionVersion]);

  const persistState = useCallback(
    (updater: (prev: StoredGuidedState) => StoredGuidedState) => {
      setState((prev) => {
        const next = updater(prev);
        if (session) {
          try {
            sessionStorage.setItem(
              storageKey(session.workspaceId, session.workspaceGeneration),
              JSON.stringify(next)
            );
          } catch {
            // Ignore private-browsing quota issues cleanly
          }
        }
        return next;
      });
    },
    [session]
  );

  const startGuidedDemo = useCallback(
    async (onSuccessNavigate?: () => void) => {
      if (!session || starting) return;
      setStarting(true);
      setStartError(null);
      try {
        const res = await apiClient.loadSampleCase('v5');
        let switchedToAnalyst = false;
        if (session.role !== 'analyst') {
          await switchRole('analyst');
          switchedToAnalyst = true;
        }

        persistState((prev) => ({
          ...prev,
          active: true,
          collapsed: false,
          dismissed: false,
          roleSwitchedNotice: switchedToAnalyst || prev.roleSwitchedNotice,
          provenanceNotice: res.provenanceNotice,
          milestones: {
            ...prev.milestones,
            sampleLoaded: true,
          },
        }));

        onSuccessNavigate?.();
      } catch (err) {
        setStartError(err instanceof Error ? err.message : 'Không thể nạp vụ việc mẫu lúc này.');
      } finally {
        setStarting(false);
      }
    },
    [session, starting, switchRole, persistState]
  );

  const markMilestone = useCallback(
    (key: keyof GuidedMilestones) => {
      persistState((prev) => {
        if (!prev.active && key !== 'sampleLoaded') return prev;
        if (prev.milestones[key]) return prev;
        return {
          ...prev,
          milestones: {
            ...prev.milestones,
            [key]: true,
          },
        };
      });
    },
    [persistState]
  );

  const toggleCollapsed = useCallback(() => {
    persistState((prev) => ({ ...prev, collapsed: !prev.collapsed }));
  }, [persistState]);

  const dismissBanner = useCallback(() => {
    persistState((prev) => ({ ...prev, dismissed: true }));
  }, [persistState]);

  const reopenBanner = useCallback(() => {
    persistState((prev) => ({ ...prev, active: true, collapsed: false, dismissed: false }));
  }, [persistState]);

  const requestFillStep7Variant = useCallback((onNavigateToProtect?: () => void) => {
    setPendingProtectDraftText(GUIDED_STEP7_UNSEEN_VARIANT);
    onNavigateToProtect?.();
  }, []);

  return (
    <GuidedJourneyContext.Provider
      value={{
        state,
        starting,
        startError,
        pendingProtectDraftText,
        clearPendingProtectDraftText: () => setPendingProtectDraftText(null),
        requestFillStep7Variant,
        startGuidedDemo,
        markMilestone,
        toggleCollapsed,
        dismissBanner,
        reopenBanner,
        clearError: () => setStartError(null),
      }}
    >
      {children}
    </GuidedJourneyContext.Provider>
  );
}
