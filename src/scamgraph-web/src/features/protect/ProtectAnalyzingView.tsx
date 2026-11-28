import { Box, Button, LinearProgress, Paper, Stack, Typography } from '@mui/material';
import ShieldOutlinedIcon from '@mui/icons-material/ShieldOutlined';
import { ProtectShieldIllustration } from './ProtectShieldIllustration';

interface ProtectAnalyzingViewProps {
  onCancel: () => void;
}

export function ProtectAnalyzingView({ onCancel }: ProtectAnalyzingViewProps) {
  return (
    <Box sx={{ maxWidth: 560, mx: 'auto', py: { xs: 2, sm: 5 } }}>
      <Paper
        role="status"
        aria-live="polite"
        sx={{
          p: { xs: 3, sm: 4 },
          textAlign: 'center',
        }}
      >
        <Stack spacing={2.5} alignItems="center">
          <ProtectShieldIllustration size={76} />

          <Box sx={{ width: '100%', maxWidth: 360 }}>
            <LinearProgress
              color="primary"
              aria-label="AI đang kiểm tra nội dung"
              sx={{
                height: 8,
                borderRadius: 999,
                bgcolor: '#F5F3FF',
              }}
            />
          </Box>

          <Stack spacing={1}>
            <Typography variant="h2" component="h1" color="text.primary">
              AI đang kiểm tra nội dung
            </Typography>
            <Typography variant="body1" color="text.secondary">
              ScamGraph đang phân tích những dấu hiệu đáng ngờ để hỗ trợ bạn đưa ra quyết định.
            </Typography>
          </Stack>

          <Stack
            direction="row"
            spacing={1}
            alignItems="center"
            sx={{
              px: 2,
              py: 1.25,
              borderRadius: 3,
              bgcolor: '#FFFBEB',
              border: '1px solid #FDE68A',
            }}
          >
            <ShieldOutlinedIcon fontSize="small" sx={{ color: '#D97706' }} />
            <Typography variant="body2" sx={{ fontWeight: 700, color: '#92400E' }}>
              Trong lúc này, bạn chưa nên thực hiện giao dịch.
            </Typography>
          </Stack>

          <Stack spacing={0.5} alignItems="center">
            <Button
              type="button"
              variant="text"
              color="inherit"
              onClick={onCancel}
              sx={{ color: 'text.secondary' }}
            >
              Hủy kiểm tra
            </Button>
            <Typography variant="caption" color="text.secondary">
              Hủy chờ trên trình duyệt (yêu cầu đã gửi có thể vẫn đang hoàn tất trên máy chủ).
            </Typography>
          </Stack>
        </Stack>
      </Paper>
    </Box>
  );
}
