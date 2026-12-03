import React, { createContext, useCallback, useContext, useEffect, useRef, useState } from 'react';
import { Box, Container, CssBaseline, ThemeProvider } from '@mui/material';
import { apiClient } from '../../api/client';
import type { ReportListItem } from '../../api/types';
import { useSession } from '../../context/SessionContext';
import { protectTheme } from './protectTheme';
import { isAbortError } from './protectUtils';
import { ProtectHeader } from './ProtectHeader';
import { ProtectHistoryDrawer } from './ProtectHistoryDrawer';
import { ProtectDemoMenu } from './ProtectDemoMenu';
import { ProtectFooter } from './ProtectFooter';
import { GuidedJourneyBar } from '../guided/GuidedJourneyBar';

interface ProtectShellContextValue {
  historyItems: ReportListItem[];
  activeHistoryReportId: string | null;
  setActiveHistoryReportId: (id: string | null) => void;
  refreshHistory: () => Promise<void>;
  openHistory: () => void;
  registerSelectHistoryHandler: (handler: ((reportId: string) => void) | null) => void;
}

const ProtectShellContext = createContext<ProtectShellContextValue | undefined>(undefined);

export function useProtectShell(): ProtectShellContextValue {
  const ctx = useContext(ProtectShellContext);
  if (!ctx) {
    throw new Error('useProtectShell must be used inside ProtectLayout');
  }
  return ctx;
}

export function ProtectLayout({ children }: { children: React.ReactNode }) {
  const { session, sessionVersion } = useSession();

  const [historyOpen, setHistoryOpen] = useState(false);
  const [demoMenuOpen, setDemoMenuOpen] = useState(false);
  const [historyItems, setHistoryItems] = useState<ReportListItem[]>([]);
  const [historyLoading, setHistoryLoading] = useState(false);
  const [historyError, setHistoryError] = useState<string | null>(null);
  const [activeHistoryReportId, setActiveHistoryReportId] = useState<string | null>(null);

  const selectHandlerRef = useRef<((reportId: string) => void) | null>(null);
  const historyAbortRef = useRef<AbortController | null>(null);

  const registerSelectHistoryHandler = useCallback(
    (handler: ((reportId: string) => void) | null) => {
      selectHandlerRef.current = handler;
    },
    []
  );

  const refreshHistory = useCallback(async () => {
    if (!session) return;
    if (historyAbortRef.current) {
      historyAbortRef.current.abort();
    }
    const controller = new AbortController();
    historyAbortRef.current = controller;
    setHistoryLoading(true);
    setHistoryError(null);
    try {
      const page = await apiClient.listReports(undefined, 1, 10, controller.signal);
      if (!controller.signal.aborted) {
        setHistoryItems(page.items);
      }
    } catch (err) {
      if (!isAbortError(err) && !controller.signal.aborted) {
        setHistoryError('Không thể tải lịch sử kiểm tra lúc này.');
      }
    } finally {
      if (!controller.signal.aborted) {
        setHistoryLoading(false);
      }
    }
  }, [session]);

  useEffect(() => {
    if (historyAbortRef.current) {
      historyAbortRef.current.abort();
    }
    setHistoryItems([]);
    setHistoryError(null);
    setActiveHistoryReportId(null);
    setHistoryOpen(false);
    if (session) {
      void refreshHistory();
    }
    return () => {
      if (historyAbortRef.current) {
        historyAbortRef.current.abort();
      }
    };
  }, [session, sessionVersion, refreshHistory]);

  const handleOpenHistory = () => {
    setHistoryOpen(true);
    if (session) {
      void refreshHistory();
    }
  };

  const handleSelectReport = (reportId: string) => {
    setActiveHistoryReportId(reportId);
    if (selectHandlerRef.current) {
      selectHandlerRef.current(reportId);
    }
  };

  return (
    <ThemeProvider theme={protectTheme}>
      <CssBaseline />
      <ProtectShellContext.Provider
        value={{
          historyItems,
          activeHistoryReportId,
          setActiveHistoryReportId,
          refreshHistory,
          openHistory: handleOpenHistory,
          registerSelectHistoryHandler,
        }}
      >
        <Box
          sx={{
            minHeight: '100vh',
            display: 'flex',
            flexDirection: 'column',
            bgcolor: 'background.default',
          }}
        >
          <ProtectHeader
            historyCount={historyItems.length}
            onOpenHistory={handleOpenHistory}
            onOpenDemoMenu={() => setDemoMenuOpen(true)}
          />

          <Container
            component="main"
            maxWidth="lg"
            sx={{
              flex: 1,
              py: { xs: 2.5, sm: 4 },
              px: { xs: 2, sm: 3 },
            }}
          >
            <GuidedJourneyBar />
            {children}
          </Container>

          <ProtectFooter />

          <ProtectHistoryDrawer
            open={historyOpen}
            items={historyItems}
            loading={historyLoading}
            error={historyError}
            activeReportId={activeHistoryReportId}
            onClose={() => setHistoryOpen(false)}
            onRefresh={() => void refreshHistory()}
            onSelectReport={handleSelectReport}
          />

          <ProtectDemoMenu
            open={demoMenuOpen}
            onClose={() => setDemoMenuOpen(false)}
          />
        </Box>
      </ProtectShellContext.Provider>
    </ThemeProvider>
  );
}
