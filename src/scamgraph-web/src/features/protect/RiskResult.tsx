import React from 'react';
import { Alert, Box, Button, Chip, Paper, Stack, Typography } from '@mui/material';
import ReportProblemRoundedIcon from '@mui/icons-material/ReportProblemRounded';
import HelpOutlineRoundedIcon from '@mui/icons-material/HelpOutlineRounded';
import InfoOutlinedIcon from '@mui/icons-material/InfoOutlined';
import ErrorOutlineRoundedIcon from '@mui/icons-material/ErrorOutlineRounded';
import ReplayRoundedIcon from '@mui/icons-material/ReplayRounded';
import EditOutlinedIcon from '@mui/icons-material/EditOutlined';
import HistoryRoundedIcon from '@mui/icons-material/HistoryRounded';
import {
  deriveProtectOutcome,
  formatConsumerSummary,
  getOutcomeMeta,
  type SafeProtectResult,
} from './protectUtils';

interface RiskResultProps {
  result: SafeProtectResult;
  headingRef?: React.RefObject<HTMLHeadingElement | null>;
  isHistorical?: boolean;
  retrying?: boolean;
  onRetryAnalyze?: () => void;
  onEditInput?: () => void;
}

export function RiskResult({
  result,
  headingRef,
  isHistorical = false,
  retrying = false,
  onRetryAnalyze,
  onEditInput,
}: RiskResultProps) {
  const tier = deriveProtectOutcome(result);
  const meta = getOutcomeMeta(tier);

  const icon =
    tier === 'suspicious' ? (
      <ReportProblemRoundedIcon sx={{ fontSize: 34, color: '#DC2626' }} />
    ) : tier === 'no_clear_indicators' ? (
      <InfoOutlinedIcon sx={{ fontSize: 34, color: '#2563EB' }} />
    ) : tier === 'failed' ? (
      <ErrorOutlineRoundedIcon sx={{ fontSize: 34, color: '#D97706' }} />
    ) : (
      <HelpOutlineRoundedIcon sx={{ fontSize: 34, color: '#D97706' }} />
    );

  const palette =
    tier === 'suspicious'
      ? { bg: '#FEF2F2', border: '#FECACA', badgeBg: '#DC2626', badgeFg: '#FFFFFF', fg: '#7F1D1D' }
      : tier === 'no_clear_indicators'
        ? { bg: '#EFF6FF', border: '#BFDBFE', badgeBg: '#2563EB', badgeFg: '#FFFFFF', fg: '#1E3A8A' }
        : { bg: '#FFFBEB', border: '#FDE68A', badgeBg: '#D97706', badgeFg: '#FFFFFF', fg: '#78350F' };

  const consumerSummary =
    tier === 'failed'
      ? meta.defaultExplanation
      : formatConsumerSummary(tier, result.assessment?.summary);

  return (
    <Paper
      role="region"
      aria-live="polite"
      aria-label="Kết quả kiểm tra"
      sx={{
        p: { xs: 2.25, sm: 3 },
        borderColor: palette.border,
      }}
    >
      <Stack spacing={2}>
        {isHistorical && (
          <Stack
            direction="row"
            spacing={1}
            alignItems="center"
            sx={{
              px: 1.5,
              py: 1,
              borderRadius: 2.5,
              bgcolor: '#F5F3FF',
              border: '1px solid #DDD6FE',
            }}
          >
            <HistoryRoundedIcon fontSize="small" color="primary" />
            <Typography variant="caption" sx={{ fontWeight: 700, color: '#4C1D95' }}>
              Đang xem lại kết quả từ lịch sử kiểm tra
            </Typography>
          </Stack>
        )}

        <Box
          sx={{
            p: { xs: 2, sm: 2.5 },
            borderRadius: 3.5,
            bgcolor: palette.bg,
          }}
        >
          <Stack direction="row" spacing={1.75} alignItems="flex-start">
            <Box sx={{ mt: 0.25, flexShrink: 0 }}>{icon}</Box>
            <Box sx={{ minWidth: 0, flex: 1 }}>
              <Chip
                size="small"
                label={meta.supportingStatus}
                sx={{
                  mb: 1,
                  bgcolor: palette.badgeBg,
                  color: palette.badgeFg,
                  fontWeight: 700,
                }}
              />
              <Typography
                ref={headingRef}
                tabIndex={-1}
                variant="h1"
                component="h1"
                sx={{
                  color: palette.fg,
                  outline: 'none',
                  fontSize: { xs: '1.45rem', sm: '1.75rem' },
                }}
              >
                {meta.headline}
              </Typography>
              <Typography variant="body1" sx={{ color: palette.fg, mt: 1 }}>
                {consumerSummary}
              </Typography>
            </Box>
          </Stack>
        </Box>

        {tier === 'no_clear_indicators' && (
          <Alert severity="info" variant="outlined">
            <strong>{meta.disclaimer}</strong>{' '}
            Kẻ gian vẫn có thể dùng chiêu trò mới hoặc liên hệ qua kênh khác ngoài nội dung bạn gửi.
          </Alert>
        )}

        {tier === 'insufficient_information' && onEditInput && (
          <Stack direction="row" spacing={1.25} flexWrap="wrap" useFlexGap>
            <Button
              type="button"
              variant="outlined"
              color="warning"
              startIcon={<EditOutlinedIcon />}
              onClick={onEditInput}
            >
              Bổ sung thêm nội dung
            </Button>
          </Stack>
        )}

        {tier === 'failed' && onRetryAnalyze && (
          <Stack direction="row" spacing={1.25} flexWrap="wrap" useFlexGap>
            <Button
              type="button"
              variant="contained"
              color="warning"
              disabled={retrying}
              startIcon={<ReplayRoundedIcon />}
              onClick={onRetryAnalyze}
            >
              {retrying ? 'Đang kiểm tra lại...' : 'Thử kiểm tra lại'}
            </Button>
          </Stack>
        )}
      </Stack>
    </Paper>
  );
}
