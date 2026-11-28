import { BrowserRouter, Navigate, Route, Routes, Link as RouterLink } from 'react-router-dom';
import { Alert, Button, CssBaseline, Paper, Stack, ThemeProvider, Typography } from '@mui/material';
import { operateTheme } from './theme';
import { SessionProvider, useSession } from './context/SessionContext';
import { AppLayout } from './components/AppLayout';
import { ProtectLayout } from './features/protect/ProtectLayout';
import { ProtectPage } from './pages/ProtectPage';
import { ReportIntakePage } from './pages/ReportIntakePage';
import { InvestigationPage } from './pages/InvestigationPage';
import { PatternsPage } from './pages/PatternsPage';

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

function OperationalRoutes() {
  return (
    <ThemeProvider theme={operateTheme}>
      <CssBaseline />
      <AppLayout>
        <Routes>
          <Route path="/report" element={<ReportIntakePage />} />
          <Route path="/investigation" element={<InvestigationPage />} />
          <Route path="/patterns" element={<PatternsPage />} />
          <Route path="*" element={<HomeRedirect />} />
        </Routes>
      </AppLayout>
    </ThemeProvider>
  );
}

export function App() {
  return (
    <BrowserRouter>
      <SessionProvider>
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
      </SessionProvider>
    </BrowserRouter>
  );
}
