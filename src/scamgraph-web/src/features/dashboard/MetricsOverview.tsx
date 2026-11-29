import { Box, Chip, Grid2 as Grid, Paper, Stack, Typography } from '@mui/material';
import AssignmentOutlinedIcon from '@mui/icons-material/AssignmentOutlined';
import GppMaybeOutlinedIcon from '@mui/icons-material/GppMaybeOutlined';
import MenuBookOutlinedIcon from '@mui/icons-material/MenuBookOutlined';
import AutoAwesomeMotionOutlinedIcon from '@mui/icons-material/AutoAwesomeMotionOutlined';
import type { DashboardOverviewResponse } from '../../api/types';

export function MetricsOverview({ overview }: { overview: DashboardOverviewResponse }) {
  const { period, knowledge, queues, discoveryEnabled, windowDays } = overview;

  const cards = [
    {
      label: 'Báo cáo mới',
      value: period.totalReports,
      sub: `Trong ${windowDays} ngày qua · ${period.analyzedReports} đã phân tích`,
      icon: <AssignmentOutlinedIcon fontSize="small" sx={{ color: '#6D28D9' }} />,
      bg: '#F5F3FF',
    },
    {
      label: 'Có dấu hiệu đáng ngờ',
      value: period.suspiciousReports,
      sub: `${period.noClearIndicatorsReports} không rõ dấu hiệu · ${period.insufficientInformationReports} cần thêm thông tin`,
      icon: <GppMaybeOutlinedIcon fontSize="small" sx={{ color: '#B91C1C' }} />,
      bg: '#FEF2F2',
    },
    {
      label: 'Tri thức đang hiệu lực',
      value: knowledge.activeCards,
      sub: `${knowledge.draftVersions} bản nháp chờ phê duyệt`,
      icon: <MenuBookOutlinedIcon fontSize="small" sx={{ color: '#15803D' }} />,
      bg: '#F0FDF4',
    },
    {
      label: 'Nhóm cần rà soát',
      value: discoveryEnabled ? queues.discoveryPending : 'Đang tắt',
      sub: discoveryEnabled
        ? queues.discoveryStaleExcluded > 0
          ? `Đã loại ${queues.discoveryStaleExcluded} nhóm lỗi thời`
          : 'Đề xuất hành vi chưa được bao phủ'
        : 'Tính năng Khám phá thủ đoạn đang tắt',
      icon: <AutoAwesomeMotionOutlinedIcon fontSize="small" sx={{ color: '#6D28D9' }} />,
      bg: '#F5F3FF',
    },
  ];

  return (
    <Stack spacing={1.5}>
      <Grid container spacing={2}>
        {cards.map((card) => (
          <Grid key={card.label} size={{ xs: 12, sm: 6, lg: 3 }}>
            <Paper sx={{ p: 2, height: '100%', borderRadius: 3 }}>
              <Stack spacing={1}>
                <Stack direction="row" spacing={1} alignItems="center">
                  <Box
                    sx={{
                      width: 28,
                      height: 28,
                      borderRadius: 1.5,
                      bgcolor: card.bg,
                      display: 'flex',
                      alignItems: 'center',
                      justifyContent: 'center',
                    }}
                  >
                    {card.icon}
                  </Box>
                  <Typography variant="body2" color="text.secondary" sx={{ fontWeight: 600 }}>
                    {card.label}
                  </Typography>
                </Stack>

                <Typography variant="h4" sx={{ fontWeight: 800, color: '#0F172A', letterSpacing: '-0.02em' }}>
                  {card.value}
                </Typography>

                <Typography variant="caption" color="text.secondary">
                  {card.sub}
                </Typography>
              </Stack>
            </Paper>
          </Grid>
        ))}
      </Grid>

      <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap>
        <Chip size="small" label={`Chờ phân tích (trong kỳ): ${period.pendingReports}`} />
        <Chip size="small" label={`Đang chạy: ${period.analyzingReports}`} />
        <Chip
          size="small"
          color={period.failedReports > 0 ? 'error' : 'default'}
          label={`Phân tích lỗi: ${period.failedReports}`}
        />
        {period.unknownAssessmentReports > 0 && (
          <Chip
            size="small"
            color="warning"
            label={`Thiếu đánh giá hợp lệ: ${period.unknownAssessmentReports}`}
          />
        )}
      </Stack>
    </Stack>
  );
}
