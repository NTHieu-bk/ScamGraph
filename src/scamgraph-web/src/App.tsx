import { CssBaseline, ThemeProvider } from '@mui/material';
import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom';
import { AppLayout } from './components/AppLayout';
import { SessionProvider } from './context/SessionContext';
import { InvestigationPage } from './pages/InvestigationPage';
import { PatternsPage } from './pages/PatternsPage';
import { ReportIntakePage } from './pages/ReportIntakePage';
import { operateTheme } from './theme';

export function App() {
  return (
    <ThemeProvider theme={operateTheme}>
      <CssBaseline />
      <BrowserRouter>
        <SessionProvider>
          <AppLayout>
            <Routes>
              <Route path="/" element={<Navigate to="/report" replace />} />
              <Route path="/report" element={<ReportIntakePage />} />
              <Route path="/investigation" element={<InvestigationPage />} />
              <Route path="/patterns" element={<PatternsPage />} />
              <Route path="*" element={<Navigate to="/report" replace />} />
            </Routes>
          </AppLayout>
        </SessionProvider>
      </BrowserRouter>
    </ThemeProvider>
  );
}
