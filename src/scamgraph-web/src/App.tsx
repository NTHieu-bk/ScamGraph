import { useEffect } from 'react';
import { BrowserRouter, Navigate, Route, Routes, Link as RouterLink, useLocation } from 'react-router-dom';
import { Alert, Button, CssBaseline, Paper, Stack, ThemeProvider, Typography } from '@mui/material';
import { operateTheme } from './theme';
import { SessionProvider, useSession } from './context/SessionContext';
import { GuidedJourneyProvider } from './features/guided/GuidedJourneyContext';
import { AppLayout } from './components/AppLayout';
import { ProtectLayout } from './features/protect/ProtectLayout';
import { ProtectPage } from './pages/ProtectPage';
import { ReportIntakePage } from './pages/ReportIntakePage';
import { InvestigationPage } from './pages/InvestigationPage';
import { PatternsPage } from './pages/PatternsPage';
import { DiscoveryPage } from './pages/DiscoveryPage';
import { DashboardPage } from './pages/DashboardPage';

function HomeRedirect() {
  const { session } = useSession();
  const protectEnabled = session?.features?.protectEnabled ?? true;
  return <Navigate to={protectEnabled ? '/protect' : '/report'} replace />;
}

function ProtectRouteGuard() {
  const { session } = useSession();
  if (session && session.features && !session.features.protectEnabled) {
    return (
      <Paper sx={{ maxWidth: 640, mx: 'auto', p: 3 }}>
        <Stack spacing={2}>
          <Alert severity="info">
            Trải nghiệm ScamGraph Protect hiện đang tạm tắt theo cấu hình hệ thống.
          </Alert>
          <Typography variant="body2" color="text.secondary">
            Bạn vẫn có thể gửi và theo dõi báo cáo qua luồng Tiếp nhận báo cáo chuẩn của ScamGraph.
          </Typography>
          <div>
            <Button component={RouterLink} to="/report" variant="contained">
              Chuyển đến Tiếp nhận báo cáo
            </Button>
          </div>
        </Stack>
      </Paper>
    );
  }
  return <ProtectPage />;
}

function DiscoveryRouteGuard() {
  const { session } = useSession();
  if (session && !(session.features?.discoveryEnabled ?? false)) {
    return (
      <Paper sx={{ maxWidth: 640, mx: 'auto', p: 3 }}>
        <Stack spacing={2}>
          <Alert severity="info">
            Tính năng Khám phá thủ đoạn mới hiện đang tạm tắt theo cấu hình hệ thống.
          </Alert>
          <Typography variant="body2" color="text.secondary">
            Bạn vẫn có thể điều tra các báo cáo và quản lý Pattern Card thủ công.
          </Typography>
          <div>
            <Button component={RouterLink} to="/investigation" variant="contained">
              Về Không gian điều tra
            </Button>
          </div>
        </Stack>
      </Paper>
    );
  }
  if (session && session.role !== 'analyst') {
    return (
      <Paper sx={{ maxWidth: 640, mx: 'auto', p: 3 }}>
        <Stack spacing={2}>
          <Alert severity="warning">
            Khu vực Khám phá thủ đoạn mới chỉ dành cho vai trò Chuyên viên phân tích (Analyst).
          </Alert>
          <Typography variant="body2" color="text.secondary">
            Hãy chuyển sang vai trò Chuyên viên phân tích ở thanh công cụ phía trên để rà soát các cụm hành vi mới.
          </Typography>
          <div>
            <Button component={RouterLink} to="/protect" variant="outlined">
              Quay lại Kiểm tra trước giao dịch
            </Button>
          </div>
        </Stack>
      </Paper>
    );
  }
  return <DiscoveryPage />;
}

function WorkspaceRouteGuard() {
  const { session } = useSession();
  if (session && !(session.features?.dashboardEnabled ?? false)) {
    return (
      <Paper sx={{ maxWidth: 640, mx: 'auto', p: 3 }}>
        <Stack spacing={2}>
          <Alert severity="info">
            Tính năng Tổng quan chống gian lận hiện đang tạm tắt theo cấu hình hệ thống.
          </Alert>
          <Typography variant="body2" color="text.secondary">
            Bạn vẫn có thể làm việc tại Không gian điều tra và Kho tri thức Pattern Card.
          </Typography>
          <div>
            <Button component={RouterLink} to="/investigation" variant="contained">
              Về Không gian điều tra
            </Button>
          </div>
        </Stack>
      </Paper>
    );
  }
  if (session && session.role !== 'analyst') {
    return (
      <Paper sx={{ maxWidth: 640, mx: 'auto', p: 3 }}>
        <Stack spacing={2}>
          <Alert severity="warning">
            Khu vực Tổng quan chống gian lận chỉ dành cho vai trò Chuyên viên phân tích (Analyst).
          </Alert>
          <Typography variant="body2" color="text.secondary">
            Hãy chuyển sang vai trò Chuyên viên ở thanh công cụ phía trên để xem số liệu tổng hợp và hàng đợi công việc.
          </Typography>
          <div>
            <Button component={RouterLink} to="/protect" variant="outlined">
              Quay lại Kiểm tra trước giao dịch
            </Button>
          </div>
        </Stack>
      </Paper>
    );
  }
  return <DashboardPage />;
}

function OperationalRoutes() {
  return (
    <ThemeProvider theme={operateTheme}>
      <CssBaseline />
      <AppLayout>
        <Routes>
          <Route path="/workspace" element={<WorkspaceRouteGuard />} />
          <Route path="/report" element={<ReportIntakePage />} />
          <Route path="/investigation" element={<InvestigationPage />} />
          <Route path="/discovery" element={<DiscoveryRouteGuard />} />
          <Route path="/patterns" element={<PatternsPage />} />
          <Route path="*" element={<HomeRedirect />} />
        </Routes>
      </AppLayout>
    </ThemeProvider>
  );
}

function RouteTitleUpdater() {
  const { pathname } = useLocation();
  useEffect(() => {
    const titleByRoute: Record<string, string> = {
      '/protect': 'ScamGraph Protect — Kiểm tra trước giao dịch',
      '/workspace': 'Workspace — ScamGraph Fraud Intelligence',
      '/discovery': 'Khám phá thủ đoạn mới — ScamGraph',
      '/investigation': 'Không gian điều tra — ScamGraph',
      '/patterns': 'Kho tri thức Pattern Card — ScamGraph',
      '/report': 'Tiếp nhận báo cáo — ScamGraph',
    };
    document.title = titleByRoute[pathname] ?? 'ScamGraph — AI Fraud Intelligence & Protection';
  }, [pathname]);
  return null;
}

export function App() {
  return (
    <BrowserRouter>
      <RouteTitleUpdater />
      <SessionProvider>
        <GuidedJourneyProvider>
          <Routes>
            <Route path="/" element={<HomeRedirect />} />
            <Route
              path="/protect"
              element={
                <ProtectLayout>
                  <ProtectRouteGuard />
                </ProtectLayout>
              }
            />
            <Route path="/*" element={<OperationalRoutes />} />
          </Routes>
        </GuidedJourneyProvider>
      </SessionProvider>
    </BrowserRouter>
  );
}
