import { useCallback, useEffect, useState } from 'react';
import {
  Alert,
  Box,
  Button,
  FormControl,
  Grid2 as Grid,
  InputLabel,
  MenuItem,
  Paper,
  Select,
  Skeleton,
  Stack,
  Typography,
} from '@mui/material';
import RefreshRoundedIcon from '@mui/icons-material/RefreshRounded';
import ExploreOutlinedIcon from '@mui/icons-material/ExploreOutlined';
import { apiClient } from '../api/client';
import type { DashboardOverviewResponse } from '../api/types';
import { useSession } from '../context/SessionContext';
import { useGuidedJourney } from '../features/guided/GuidedJourneyContext';
import { MetricsOverview } from '../features/dashboard/MetricsOverview';
import { IntelligenceBriefing } from '../features/dashboard/IntelligenceBriefing';
import { ReportTrendChart } from '../features/dashboard/ReportTrendChart';
import { AnalystTaskQueue } from '../features/dashboard/AnalystTaskQueue';

export function DashboardPage() {
  const { session, sessionVersion } = useSession();
  const guided = useGuidedJourney();

  const [days, setDays] = useState<number>(7);
  const [overview, setOverview] = useState<DashboardOverviewResponse | null>(null);
  const [loading, setLoading] = useState<boolean>(false);
  const [error, setError] = useState<string | null>(null);

  const canQuery =
    session?.role === 'analyst' && (session.features?.dashboardEnabled ?? false);

  const fetchOverview = useCallback(
    async (signal?: AbortSignal) => {
      if (!canQuery) return;
      setLoading(true);
      setError(null);
      try {
        const res = await apiClient.getDashboardOverview(days, signal);
        if (!signal?.aborted) {
          setOverview(res);
          if (res.period.totalReports > 0 || res.knowledge.activeCards > 0) {
            guided.markMilestone('workspaceVisited');
          }
        }
      } catch (err) {
        if (err instanceof DOMException && err.name === 'AbortError') return;
        if (!signal?.aborted) {
          setError(err instanceof Error ? err.message : 'Không thể tải dữ liệu tổng quan.');
        }
      } finally {
        if (!signal?.aborted) {
          setLoading(false);
        }
      }
    },
    [canQuery, days]
  );

  useEffect(() => {
    if (!canQuery) {
      setOverview(null);
      return;
    }
    const controller = new AbortController();
    void fetchOverview(controller.signal);
    return () => {
      controller.abort();
    };
  }, [canQuery, sessionVersion, days, fetchOverview]);

  return (
    <Stack spacing={2.5}>
      <Stack
        direction={{ xs: 'column', sm: 'row' }}
        spacing={1.5}
        alignItems={{ xs: 'stretch', sm: 'center' }}
        justifyContent="space-between"
      >
        <Box>
          <Typography variant="h1" sx={{ color: '#0F172A' }}>
            Tổng quan chống gian lận
          </Typography>
          <Typography variant="body2" color="text.secondary">
            Theo dõi khối lượng xử lý, phát hiện hành vi mới và điều phối nhanh tới các hàng đợi chuyên viên.
          </Typography>
        </Box>

        <Stack direction="row" spacing={1} alignItems="center">
          <FormControl size="small" sx={{ minWidth: 140 }}>
            <InputLabel id="dashboard-days-label">Kỳ thống kê</InputLabel>
            <Select
              labelId="dashboard-days-label"
              label="Kỳ thống kê"
              value={days}
              disabled={loading}
              onChange={(e) => setDays(Number(e.target.value))}
            >
              <MenuItem value={7}>7 ngày gần đây</MenuItem>
              <MenuItem value={14}>14 ngày gần đây</MenuItem>
              <MenuItem value={30}>30 ngày gần đây</MenuItem>
            </Select>
          </FormControl>

          <Button
            variant="outlined"
            size="small"
            startIcon={<RefreshRoundedIcon fontSize="small" />}
            disabled={loading}
            onClick={() => void fetchOverview()}
            sx={{ borderColor: '#E2E8F0', color: '#334155', minHeight: 40 }}
          >
            Làm mới
          </Button>
        </Stack>
      </Stack>

      {error && (
        <Alert
          severity="error"
          action={
            <Button color="inherit" size="small" onClick={() => void fetchOverview()}>
              Thử lại
            </Button>
          }
        >
          {error}
        </Alert>
      )}

      {loading && !overview ? (
        <Stack spacing={2}>
          <Grid container spacing={2}>
            {[0, 1, 2, 3].map((idx) => (
              <Grid key={idx} size={{ xs: 12, sm: 6, lg: 3 }}>
                <Skeleton variant="rounded" height={116} />
              </Grid>
            ))}
          </Grid>
          <Skeleton variant="rounded" height={120} />
          <Skeleton variant="rounded" height={280} />
        </Stack>
      ) : overview ? (
        <Stack spacing={2.25}>
          {overview.period.totalReports === 0 && overview.knowledge.activeCards === 0 && (
            <Alert
              severity="info"
              variant="outlined"
              action={
                <Button
                  size="small"
                  variant="contained"
                  disabled={guided.starting}
                  startIcon={<ExploreOutlinedIcon fontSize="small" />}
                  onClick={() =>
                    void guided.startGuidedDemo(() => {
                      void fetchOverview();
                    })
                  }
                >
                  {guided.starting ? 'Đang nạp…' : 'Nạp vụ việc mẫu (15 báo cáo)'}
                </Button>
              }
            >
              Workspace hiện đang trống. Bạn có thể nạp nhanh bộ 15 báo cáo mẫu chuẩn bị trước (0 lượt AI) hoặc gửi báo cáo mới tại Protect.
            </Alert>
          )}
          <MetricsOverview overview={overview} />
          <IntelligenceBriefing items={overview.briefing} />
          <Grid container spacing={2.25} alignItems="stretch">
            <Grid size={{ xs: 12, lg: 7.5 }}>
              <ReportTrendChart
                trend={overview.trend}
                trendNote={overview.trendNote}
                windowDays={overview.windowDays}
              />
            </Grid>
            <Grid size={{ xs: 12, lg: 4.5 }}>
              <AnalystTaskQueue
                queues={overview.queues}
                discoveryEnabled={overview.discoveryEnabled}
              />
            </Grid>
          </Grid>
        </Stack>
      ) : (
        <Paper sx={{ p: 3, textAlign: 'center', borderRadius: 3 }}>
          <Typography variant="body2" color="text.secondary">
            Chưa có dữ liệu tổng quan trong phiên làm việc này.
          </Typography>
        </Paper>
      )}
    </Stack>
  );
}
