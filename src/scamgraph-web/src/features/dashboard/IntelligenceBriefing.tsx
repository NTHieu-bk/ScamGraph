import { Box, Button, Paper, Stack, Typography } from '@mui/material';
import AutoAwesomeOutlinedIcon from '@mui/icons-material/AutoAwesomeOutlined';
import ArrowForwardRoundedIcon from '@mui/icons-material/ArrowForwardRounded';
import { Link as RouterLink } from 'react-router-dom';
import type { DashboardBriefingItem } from '../../api/types';

export function IntelligenceBriefing({ items }: { items: DashboardBriefingItem[] }) {
  return (
    <Paper
      sx={{
        p: 2.25,
        borderRadius: 3,
        bgcolor: '#FAF5FF',
        border: '1px solid #DDD6FE',
      }}
    >
      <Stack spacing={1.25}>
        <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1}>
          <Stack direction="row" spacing={1} alignItems="center">
            <AutoAwesomeOutlinedIcon fontSize="small" sx={{ color: '#6D28D9' }} />
            <Typography variant="subtitle1" sx={{ fontWeight: 700, color: '#4C1D95' }}>
              Những việc cần chú ý
            </Typography>
          </Stack>
          <Typography variant="caption" color="text.secondary">
            Tổng hợp xác định từ dữ liệu đã phân tích trong workspace · 0 lượt gọi AI khi tải trang
          </Typography>
        </Stack>

        <Stack spacing={1}>
          {items.map((item, idx) => (
            <Box
              key={`${item.kind}-${idx}`}
              sx={{
                display: 'flex',
                alignItems: { xs: 'flex-start', sm: 'center' },
                justifyContent: 'space-between',
                flexDirection: { xs: 'column', sm: 'row' },
                gap: 1,
                p: 1.25,
                borderRadius: 2,
                bgcolor: '#FFFFFF',
                border: '1px solid #EDE9FE',
              }}
            >
              <Typography variant="body2" sx={{ color: '#0F172A', fontWeight: 500 }}>
                {item.message}
              </Typography>
              <Button
                component={RouterLink}
                to={item.route}
                size="small"
                endIcon={<ArrowForwardRoundedIcon fontSize="small" />}
                sx={{ color: '#6D28D9', fontWeight: 700, flexShrink: 0 }}
              >
                {item.kind === 'discovery_review'
                  ? 'Xem đề xuất Discovery'
                  : item.kind === 'draft_approval'
                  ? 'Rà soát bản nháp'
                  : item.kind === 'onboarding'
                  ? 'Gửi báo cáo mẫu'
                  : 'Mở hàng đợi xử lý'}
              </Button>
            </Box>
          ))}
        </Stack>
      </Stack>
    </Paper>
  );
}
