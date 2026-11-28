import { BrowserRouter, Navigate, Route, Routes, Link as RouterLink } from 'react-router-dom';
import { Alert, Button, CssBaseline, Paper, Stack, ThemeProvider, Typography } from '@mui/material';
import { operateTheme } from './theme';
import { SessionProvider, useSession } from './context/SessionContext';
import { AppLayout } from './components/AppLayout';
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
      <Paper elevation={0} sx={{ maxWidth: 680, mx: 'auto', p: 3, borderRadius: 2.5, border: '1px solid', borderColor: 'divider' }}>
        <Stack spacing={2}>
          <Alert severity="info">
            Module ScamGraph Protect hiện đang tạm tắt theo cấu hình hệ thống (`Features:ProtectEnabled=false`).
          </Alert>
          <Typography variant="body2" color="text.secondary">
            Bạn vẫn có thể gửi và theo dõi báo cáo qua luồng tiếp nhận chuẩn của ScamGraph.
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

export function App() {
  return (
    <ThemeProvider theme={operateTheme}>
      <CssBaseline />
      <BrowserRouter>
        <SessionProvider>
          <AppLayout>
            <Routes>
              <Route path="/" element={<HomeRedirect />} />
              <Route path="/protect" element={<ProtectRouteGuard />} />
              <Route path="/report" element={<ReportIntakePage />} />
              <Route path="/investigation" element={<InvestigationPage />} />
              <Route path="/patterns" element={<PatternsPage />} />
              <Route path="*" element={<HomeRedirect />} />
            </Routes>
          </AppLayout>
        </SessionProvider>
      </BrowserRouter>
    </ThemeProvider>
  );
}
