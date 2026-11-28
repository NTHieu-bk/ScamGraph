import {
  Alert,
  Box,
  Button,
  Chip,
  Divider,
  Paper,
  Stack,
  Typography,
} from '@mui/material';
import ReportProblemRoundedIcon from '@mui/icons-material/ReportProblemRounded';
import HelpOutlineRoundedIcon from '@mui/icons-material/HelpOutlineRounded';
import VerifiedUserOutlinedIcon from '@mui/icons-material/VerifiedUserOutlined';
import ErrorOutlineRoundedIcon from '@mui/icons-material/ErrorOutlineRounded';
import ReplayRoundedIcon from '@mui/icons-material/ReplayRounded';
import {
  deriveProtectOutcome,
  getOutcomeMeta,
  type SafeProtectResult,
} from './protectUtils';

interface RiskResultProps {
  result: SafeProtectResult;
  retrying?: boolean;
  onRetryAnalyze?: () => void;
}

export function RiskResult({ result, retrying = false, onRetryAnalyze }: RiskResultProps) {
  const tier = deriveProtectOutcome(result);
  const meta = getOutcomeMeta(tier);

  const icon =
    tier === 'suspicious' ? (
      <ReportProblemRoundedIcon fontSize="large" color="error" />
    ) : tier === 'no_clear_indicators' ? (
      <VerifiedUserOutlinedIcon fontSize="large" color="info" />
    ) : tier === 'failed' ? (
      <ErrorOutlineRoundedIcon fontSize="large" color="warning" />
    ) : (
      <HelpOutlineRoundedIcon fontSize="large" color="warning" />
    );

  const palette =
    tier === 'suspicious'
      ? { bg: '#FEF2F2', border: '#FCA5A5', fg: '#991B1B' }
      : tier === 'no_clear_indicators'
        ? { bg: '#F0F9FF', border: '#BAE6FD', fg: '#075985' }
        : { bg: '#FFFBEB', border: '#FDE68A', fg: '#92400E' };

  const exclusionItems = result.assessment?.exclusionChecks ?? [];
  const unknowns = result.assessment?.unknowns ?? [];

  return (
    <Paper
      elevation={0}
      role="region"
      aria-live="polite"
      aria-label="Kết quả kiểm tra rủi ro"
      sx={{
        p: { xs: 2, sm: 3 },
        borderRadius: 2.5,
        border: '1.5px solid',
        borderColor: palette.border,
        bgcolor: '#FFFFFF',
      }}
    >
      <Stack spacing={2}>
        <Box
          sx={{
            p: { xs: 1.75, sm: 2 },
            borderRadius: 2,
            bgcolor: palette.bg,
          }}
        >
          <Stack
            direction={{ xs: 'column', sm: 'row' }}
            spacing={1.5}
            alignItems={{ xs: 'flex-start', sm: 'center' }}
            justifyContent="space-between"
          >
            <Stack direction="row" spacing={1.5} alignItems="flex-start">
              {icon}
              <Box>
                <Chip
                  size="small"
                  color={meta.tone}
                  label={meta.chipLabel}
                  sx={{ fontWeight: 700, mb: 0.75 }}
                />
                <Typography variant="h6" sx={{ fontWeight: 800, color: palette.fg, lineHeight: 1.3 }}>
                  {meta.headline}
                </Typography>
                <Typography variant="body2" sx={{ color: palette.fg, mt: 0.5 }}>
                  {meta.subline}
                </Typography>
              </Box>
            </Stack>

            {tier === 'failed' && onRetryAnalyze && (
              <Button
                variant="contained"
                color="warning"
                disabled={retrying}
                startIcon={<ReplayRoundedIcon />}
                onClick={onRetryAnalyze}
                sx={{ minHeight: 44, flexShrink: 0 }}
              >
                {retrying ? 'Đang thử lại...' : 'Thử phân tích lại'}
              </Button>
            )}
          </Stack>
        </Box>

        {result.assessment ? (
          <Box>
            <Typography variant="subtitle2" sx={{ fontWeight: 700, mb: 0.5 }}>
              Tóm tắt đánh giá hành vi
            </Typography>
            <Typography variant="body1" color="text.primary" sx={{ lineHeight: 1.65 }}>
              {result.assessment.summary}
            </Typography>
          </Box>
        ) : (
          <Alert severity="warning">
            {result.errorMessage ||
              'Phiên phân tích trước không thể hoàn tất. Bạn có thể bấm "Thử phân tích lại" hoặc tự xác minh qua kênh chính thức.'}
          </Alert>
        )}

        {(exclusionItems.length > 0 || unknowns.length > 0) && (
          <>
            <Divider />
            <Stack spacing={1.5}>
              {exclusionItems.length > 0 && (
                <Box>
                  <Typography variant="subtitle2" sx={{ fontWeight: 700, mb: 0.75 }}>
                    Kiểm tra điều kiện loại trừ lừa đảo
                  </Typography>
                  <Stack spacing={0.75}>
                    {exclusionItems.map((check, idx) => (
                      <Box
                        key={`${check.condition}-${idx}`}
                        sx={{
                          p: 1.25,
                          borderRadius: 1.5,
                          bgcolor: '#F8FAFC',
                          border: '1px solid',
                          borderColor: 'divider',
                        }}
                      >
                        <Typography variant="body2" sx={{ fontWeight: 600 }}>
                          {check.condition} —{' '}
                          <Box component="span" sx={{ color: 'text.secondary', fontWeight: 500 }}>
                            {check.status === 'matched'
                              ? 'Có dấu hiệu loại trừ phù hợp'
                              : check.status === 'not_matched'
                                ? 'Không đáp ứng điều kiện an toàn'
                                : 'Chưa rõ'}
                          </Box>
                        </Typography>
                        {check.rationale && (
                          <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mt: 0.25 }}>
                            {check.rationale}
                          </Typography>
                        )}
                      </Box>
                    ))}
                  </Stack>
                </Box>
              )}

              {unknowns.length > 0 && (
                <Box>
                  <Typography variant="subtitle2" sx={{ fontWeight: 700, mb: 0.5 }}>
                    Thông tin còn thiếu / cần tự đối chiếu
                  </Typography>
                  <Box component="ul" sx={{ m: 0, pl: 2.5 }}>
                    {unknowns.map((item, idx) => (
                      <Typography key={idx} component="li" variant="body2" color="text.secondary" sx={{ mb: 0.25 }}>
                        {item}
                      </Typography>
                    ))}
                  </Box>
                </Box>
              )}
            </Stack>
          </>
        )}

        <Alert severity={tier === 'suspicious' ? 'error' : 'info'} variant="outlined">
          {meta.disclaimer}
        </Alert>
      </Stack>
    </Paper>
  );
}
