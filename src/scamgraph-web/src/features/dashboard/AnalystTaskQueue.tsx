import {
  Chip,
  List,
  ListItemButton,
  ListItemIcon,
  ListItemText,
  Paper,
  Stack,
  Typography,
} from '@mui/material';
import AutoAwesomeMotionOutlinedIcon from '@mui/icons-material/AutoAwesomeMotionOutlined';
import ManageSearchRoundedIcon from '@mui/icons-material/ManageSearchRounded';
import StyleOutlinedIcon from '@mui/icons-material/StyleOutlined';
import PendingActionsOutlinedIcon from '@mui/icons-material/PendingActionsOutlined';
import ErrorOutlineRoundedIcon from '@mui/icons-material/ErrorOutlineRounded';
import ChevronRightRoundedIcon from '@mui/icons-material/ChevronRightRounded';
import { Link as RouterLink } from 'react-router-dom';
import type { DashboardOperationalQueues } from '../../api/types';

interface AnalystTaskQueueProps {
  queues: DashboardOperationalQueues;
  discoveryEnabled: boolean;
}

export function AnalystTaskQueue({ queues, discoveryEnabled }: AnalystTaskQueueProps) {
  const tasks = [
    ...(discoveryEnabled
      ? [
          {
            key: 'discovery',
            label: 'Rà soát nhóm hành vi',
            helper:
              queues.discoveryStaleExcluded > 0
                ? `Đã lọc bỏ ${queues.discoveryStaleExcluded} đề xuất lỗi thời`
                : 'Cụm báo cáo mới chưa được bao phủ',
            count: queues.discoveryPending,
            to: '/discovery?status=pending_review',
            icon: <AutoAwesomeMotionOutlinedIcon fontSize="small" sx={{ color: '#6D28D9' }} />,
          },
        ]
      : []),
    {
      key: 'evidence',
      label: 'Kiểm chứng bằng chứng',
      helper: 'Liên kết trùng định danh chờ rà soát',
      count: queues.evidenceCandidates,
      to: '/investigation?tab=evidence',
      icon: <ManageSearchRoundedIcon fontSize="small" sx={{ color: '#475569' }} />,
    },
    {
      key: 'drafts',
      label: 'Phê duyệt tri thức',
      helper: 'Pattern Card bản nháp chưa vào RAG',
      count: queues.draftVersions,
      to: '/patterns?status=draft',
      icon: <StyleOutlinedIcon fontSize="small" sx={{ color: '#6D28D9' }} />,
    },
    {
      key: 'pending',
      label: 'Báo cáo chưa xử lý',
      helper: 'Hồ sơ mới tiếp nhận chờ AI phân tích',
      count: queues.pendingReports,
      to: '/investigation?status=pending',
      icon: <PendingActionsOutlinedIcon fontSize="small" sx={{ color: '#475569' }} />,
    },
    {
      key: 'failed',
      label: 'Báo cáo lỗi cần thử lại',
      helper: 'Gián đoạn AI ở lần chạy gần nhất',
      count: queues.failedReports,
      to: '/investigation?status=failed',
      icon: <ErrorOutlineRoundedIcon fontSize="small" sx={{ color: queues.failedReports > 0 ? '#B91C1C' : '#64748B' }} />,
    },
  ];

  return (
    <Paper sx={{ p: 2.25, borderRadius: 3, height: '100%' }}>
      <Stack spacing={1.25}>
        <Stack direction="row" justifyContent="space-between" alignItems="center">
          <Typography variant="subtitle1" sx={{ fontWeight: 700, color: '#0F172A' }}>
            Hàng đợi công việc
          </Typography>
          <Typography variant="caption" color="text.secondary">
            Toàn workspace
          </Typography>
        </Stack>

        {!discoveryEnabled && (
          <Chip
            size="small"
            label="Discovery đang tắt — chỉ hiển thị hàng đợi điều tra & tri thức"
            sx={{ alignSelf: 'flex-start', bgcolor: '#F8FAFC', color: '#475569' }}
          />
        )}

        <List disablePadding sx={{ display: 'flex', flexDirection: 'column', gap: 0.75 }}>
          {tasks.map((task) => (
            <ListItemButton
              key={task.key}
              component={RouterLink}
              to={task.to}
              sx={{
                borderRadius: 2,
                border: '1px solid #E2E8F0',
                py: 1,
                px: 1.5,
                '&:hover': { bgcolor: '#FAF5FF', borderColor: '#DDD6FE' },
              }}
            >
              <ListItemIcon sx={{ minWidth: 34 }}>{task.icon}</ListItemIcon>
              <ListItemText
                primary={task.label}
                secondary={task.helper}
                primaryTypographyProps={{ variant: 'body2', sx: { fontWeight: 700, color: '#0F172A' } }}
                secondaryTypographyProps={{ variant: 'caption' }}
              />
              <Stack direction="row" spacing={0.75} alignItems="center">
                <Chip
                  size="small"
                  label={task.count}
                  sx={{
                    minWidth: 32,
                    fontWeight: 700,
                    bgcolor: task.count > 0 ? '#F5F3FF' : '#F1F5F9',
                    color: task.count > 0 ? '#6D28D9' : '#64748B',
                  }}
                />
                <ChevronRightRoundedIcon fontSize="small" sx={{ color: '#94A3B8' }} />
              </Stack>
            </ListItemButton>
          ))}
        </List>
      </Stack>
    </Paper>
  );
}
