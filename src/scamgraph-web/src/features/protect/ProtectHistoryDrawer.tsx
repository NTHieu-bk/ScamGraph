import {
  Alert,
  Box,
  Button,
  Chip,
  Divider,
  Drawer,
  IconButton,
  Skeleton,
  Stack,
  Typography,
} from '@mui/material';
import CloseRoundedIcon from '@mui/icons-material/CloseRounded';
import ReplayRoundedIcon from '@mui/icons-material/ReplayRounded';
import HistoryRoundedIcon from '@mui/icons-material/HistoryRounded';
import ImageOutlinedIcon from '@mui/icons-material/ImageOutlined';
import type { ReportListItem } from '../../api/types';
import { formatHistoryOutcomeLabel, formatHistoryPreviewText } from './protectUtils';

interface ProtectHistoryDrawerProps {
  open: boolean;
  items: ReportListItem[];
  loading: boolean;
  error: string | null;
  activeReportId: string | null;
  onClose: () => void;
  onRefresh: () => void;
  onSelectReport: (reportId: string) => void;
}

function formatShortTime(iso: string): string {
  try {
    return new Date(iso).toLocaleString('vi-VN', {
      hour: '2-digit',
      minute: '2-digit',
      day: '2-digit',
      month: '2-digit',
    });
  } catch {
    return '';
  }
}

export function ProtectHistoryDrawer({
  open,
  items,
  loading,
  error,
  activeReportId,
  onClose,
  onRefresh,
  onSelectReport,
}: ProtectHistoryDrawerProps) {
  return (
    <Drawer
      anchor="right"
      open={open}
      onClose={onClose}
      PaperProps={{
        sx: {
          width: { xs: '100%', sm: 420 },
          borderRadius: { xs: 0, sm: '20px 0 0 20px' },
          border: 'none',
          p: 2.5,
        },
      }}
      aria-label="Lịch sử kiểm tra gần đây"
    >
      <Stack spacing={2} sx={{ height: '100%' }}>
        <Stack direction="row" alignItems="center" justifyContent="space-between">
          <Stack direction="row" spacing={1} alignItems="center">
            <HistoryRoundedIcon color="primary" />
            <Typography variant="h3" component="h2">
              Lịch sử kiểm tra
            </Typography>
          </Stack>
          <IconButton
            onClick={onClose}
            aria-label="Đóng lịch sử"
            sx={{ minWidth: 44, minHeight: 44 }}
          >
            <CloseRoundedIcon />
          </IconButton>
        </Stack>

        <Typography variant="body2" color="text.secondary">
          Các nội dung đã kiểm tra trong phiên hiện tại (đã ẩn thông tin nhạy cảm). Chọn một mục để xem lại kết quả.
        </Typography>

        <Divider />

        <Box sx={{ flex: 1, overflowY: 'auto', pr: 0.5 }}>
          {loading ? (
            <Stack spacing={1.5}>
              <Skeleton variant="rounded" height={88} />
              <Skeleton variant="rounded" height={88} />
              <Skeleton variant="rounded" height={88} />
            </Stack>
          ) : error ? (
            <Alert
              severity="error"
              action={
                <Button color="inherit" size="small" onClick={onRefresh} startIcon={<ReplayRoundedIcon />}>
                  Thử lại
                </Button>
              }
            >
              {error}
            </Alert>
          ) : items.length === 0 ? (
            <Box
              sx={{
                py: 5,
                px: 2,
                textAlign: 'center',
                borderRadius: 3,
                bgcolor: '#F8F9FC',
                border: '1px dashed #E5E7EB',
              }}
            >
              <Typography variant="body2" color="text.secondary">
                Chưa có lượt kiểm tra nào trong phiên này.
              </Typography>
            </Box>
          ) : (
            <Stack spacing={1.25}>
              {items.map((item) => {
                const outcome = formatHistoryOutcomeLabel(item.status, item.latestRiskLevel);
                const preview = formatHistoryPreviewText(item.previewText);
                const selected = activeReportId === item.reportId;
                return (
                  <Box
                    key={item.reportId}
                    component="button"
                    type="button"
                    onClick={() => {
                      onSelectReport(item.reportId);
                      onClose();
                    }}
                    sx={{
                      width: '100%',
                      textAlign: 'left',
                      p: 1.75,
                      borderRadius: 3,
                      border: selected ? '1.5px solid #6D28D9' : '1px solid #E5E7EB',
                      bgcolor: selected ? '#F5F3FF' : '#FFFFFF',
                      cursor: 'pointer',
                      transition: 'background-color 150ms ease, border-color 150ms ease',
                      '&:hover': {
                        bgcolor: '#F8F9FC',
                        borderColor: '#C4B5FD',
                      },
                    }}
                  >
                    <Stack
                      direction="row"
                      alignItems="center"
                      justifyContent="space-between"
                      spacing={1}
                      sx={{ mb: 0.75 }}
                    >
                      <Stack direction="row" spacing={0.75} alignItems="center">
                        <Chip
                          size="small"
                          color={outcome.tone === 'default' ? undefined : outcome.tone}
                          variant={outcome.tone === 'default' ? 'outlined' : 'filled'}
                          label={outcome.label}
                          sx={{ fontWeight: 700, fontSize: '0.75rem' }}
                        />
                        {preview.isImageOrigin && (
                          <Chip
                            size="small"
                            variant="outlined"
                            icon={<ImageOutlinedIcon sx={{ fontSize: '14px !important' }} />}
                            label="Ảnh"
                            sx={{ fontWeight: 600, fontSize: '0.72rem', height: 22 }}
                          />
                        )}
                      </Stack>
                      <Typography variant="caption" color="text.secondary">
                        {formatShortTime(item.createdAt)}
                      </Typography>
                    </Stack>
                    <Typography
                      variant="body2"
                      color="text.primary"
                      sx={{
                        display: '-webkit-box',
                        WebkitLineClamp: 2,
                        WebkitBoxOrient: 'vertical',
                        overflow: 'hidden',
                      }}
                    >
                      {preview.label}
                    </Typography>
                  </Box>
                );
              })}
            </Stack>
          )}
        </Box>
      </Stack>
    </Drawer>
  );
}
