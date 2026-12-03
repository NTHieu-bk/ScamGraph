import { Box, Button, LinearProgress, Paper, Stack, Typography } from '@mui/material';
import ShieldOutlinedIcon from '@mui/icons-material/ShieldOutlined';
import { ProtectShieldIllustration } from './ProtectShieldIllustration';
import type { ProtectAnalyzingStage } from './protectUtils';

interface ProtectAnalyzingViewProps {
  stage?: ProtectAnalyzingStage;
  onCancel: () => void;
}

const STAGE_COPY: Record<ProtectAnalyzingStage, string> = {
  multimodal_analyzing: 'Đang phân tích hình ảnh, nội dung và đối chiếu kho tri thức...',
  reading_image: 'Đang đọc nội dung ảnh...',
  checking_indicators: 'Đang kiểm tra dấu hiệu đáng ngờ và đối chiếu kho tri thức...',
  matching_knowledge: 'Đang đối chiếu với tri thức chống lừa đảo...',
  loading_history: 'Đang tải lại kết quả kiểm tra...',
};

export function ProtectAnalyzingView({
  stage = 'checking_indicators',
  onCancel,
}: ProtectAnalyzingViewProps) {
  const activeStageMessage = STAGE_COPY[stage] ?? STAGE_COPY.checking_indicators;

  return (
    <Box sx={{ width: '100%', maxWidth: 580, mx: 'auto', alignSelf: 'center', py: { xs: 2, sm: 5 } }}>
      <Paper
        role="status"
        aria-live="polite"
        data-testid="protect-analyzing-view"
        sx={{
          p: { xs: 3, sm: 4 },
          textAlign: 'center',
        }}
      >
        <Stack spacing={2.5} alignItems="center" useFlexGap>
          <ProtectShieldIllustration size={72} />

          <Box sx={{ width: '100%', maxWidth: 360 }}>
            <LinearProgress
              color="primary"
              aria-label="ScamGraph đang kiểm tra nội dung của bạn"
              sx={{
                height: 6,
                borderRadius: 999,
                bgcolor: '#F5F3FF',
              }}
            />
          </Box>

          <Stack spacing={0.75} alignItems="center">
            <Typography
              variant="h2"
              component="h1"
              color="text.primary"
              sx={{ textWrap: 'balance', maxWidth: 460 }}
            >
              ScamGraph đang kiểm tra nội dung của bạn...
            </Typography>
            <Typography
              variant="body1"
              color="primary.dark"
              data-testid="protect-analyzing-stage"
              sx={{ fontWeight: 600 }}
            >
              {activeStageMessage}
            </Typography>
          </Stack>

          <Stack
            direction="row"
            spacing={1}
            alignItems="center"
            sx={{
              px: 2,
              py: 1.15,
              borderRadius: '14px',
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
