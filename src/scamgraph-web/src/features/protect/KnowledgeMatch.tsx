import { Alert, Box, Chip, Paper, Stack, Typography } from '@mui/material';
import VerifiedUserOutlinedIcon from '@mui/icons-material/VerifiedUserOutlined';
import WarningAmberRoundedIcon from '@mui/icons-material/WarningAmberRounded';
import UpdateRoundedIcon from '@mui/icons-material/UpdateRounded';
import HelpOutlineRoundedIcon from '@mui/icons-material/HelpOutlineRounded';
import { getCardStatusMeta, type SafeProtectResult } from './protectUtils';

interface KnowledgeMatchProps {
  result: SafeProtectResult;
}

export function KnowledgeMatch({ result }: KnowledgeMatchProps) {
  if (!result.assessment) {
    return null;
  }

  const { knowledgeStatus, patternCitations } = result.assessment;

  // When there is no approved match, avoid cluttering consumer main flow with an empty card;
  // full status remains accessible inside ProtectDetailsAccordion.
  if (knowledgeStatus !== 'matched' && knowledgeStatus !== 'unavailable') {
    return null;
  }

  if (knowledgeStatus === 'unavailable') {
    return (
      <Paper sx={{ p: { xs: 2, sm: 2.5 }, bgcolor: '#FFFBEB', borderColor: '#FDE68A' }}>
        <Stack spacing={0.75}>
          <Typography variant="subtitle1" sx={{ fontWeight: 700, color: '#92400E' }}>
            Thủ đoạn tương tự
          </Typography>
          <Typography variant="body2" sx={{ color: '#78350F' }}>
            Tạm thời chưa thể đối chiếu với kho thủ đoạn đã kiểm chứng ở lượt này. Đánh giá hiện tại chỉ dựa trên nội dung văn bản bạn gửi.
          </Typography>
        </Stack>
      </Paper>
    );
  }

  if (patternCitations.length === 0) {
    return null;
  }

  return (
    <Paper sx={{ p: { xs: 2.25, sm: 3 } }}>
      <Stack spacing={1.5}>
        <Stack direction="row" spacing={1} alignItems="center">
          <VerifiedUserOutlinedIcon color="primary" fontSize="small" />
          <Typography variant="h2" component="h2" color="text.primary">
            Thủ đoạn tương tự
          </Typography>
        </Stack>

        <Stack spacing={1.25}>
          {patternCitations.map((citation, idx) => {
            const statusMeta = getCardStatusMeta(citation.cardCurrentStatus);
            const isWarning = citation.cardCurrentStatus === 'revoked';
            const isSuperseded = citation.cardCurrentStatus === 'superseded';
            const boxStyle = isWarning
              ? { bgcolor: '#FFFBEB', borderColor: '#FDE68A' }
              : statusMeta.isActive
                ? { bgcolor: '#F5F3FF', borderColor: '#DDD6FE' }
                : { bgcolor: '#F8F9FC', borderColor: '#E5E7EB' };

            return (
              <Box
                key={`${citation.patternCode}-${citation.versionNo}-${idx}`}
                sx={{
                  p: 1.75,
                  borderRadius: 3,
                  border: '1px solid',
                  ...boxStyle,
                }}
              >
                <Stack spacing={0.75}>
                  <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
                    <Typography variant="subtitle1" sx={{ fontWeight: 700, color: '#0F172A' }}>
                      {citation.title}
                    </Typography>
                    {!statusMeta.isActive && statusMeta.badgeLabel && (
                      <Chip
                        size="small"
                        color={isWarning ? 'warning' : isSuperseded ? 'info' : 'default'}
                        variant={statusMeta.tone === 'default' ? 'outlined' : 'filled'}
                        icon={
                          isWarning ? (
                            <WarningAmberRoundedIcon />
                          ) : isSuperseded ? (
                            <UpdateRoundedIcon />
                          ) : (
                            <HelpOutlineRoundedIcon />
                          )
                        }
                        label={statusMeta.badgeLabel}
                      />
                    )}
                  </Stack>

                  <Typography variant="body2" color="text.primary">
                    {citation.matchReason}
                  </Typography>

                  {isWarning ? (
                    <Alert severity="warning" variant="outlined" sx={{ mt: 0.5 }}>
                      {statusMeta.note}
                    </Alert>
                  ) : !statusMeta.isActive ? (
                    <Alert severity="info" variant="outlined" sx={{ mt: 0.5 }}>
                      {statusMeta.note}
                    </Alert>
                  ) : (
                    <Typography variant="caption" sx={{ fontWeight: 700, color: '#4C1D95' }}>
                      {statusMeta.note}
                    </Typography>
                  )}
                </Stack>
              </Box>
            );
          })}
        </Stack>
      </Stack>
    </Paper>
  );
}
