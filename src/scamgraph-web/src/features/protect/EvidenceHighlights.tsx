import { Box, Paper, Stack, Typography } from '@mui/material';
import ChatBubbleOutlineRoundedIcon from '@mui/icons-material/ChatBubbleOutlineRounded';
import {
  deriveProtectOutcome,
  localizeIndicatorKind,
  localizeUnknownOrCondition,
  type SafeProtectResult,
} from './protectUtils';

interface EvidenceHighlightsProps {
  result: SafeProtectResult;
}

export function EvidenceHighlights({ result }: EvidenceHighlightsProps) {
  const tier = deriveProtectOutcome(result);
  if (tier === 'failed' || !result.assessment) {
    return null;
  }

  const grounded = result.assessment.matchedIndicators.filter(
    (ind) => ind.groundedInSource && ind.quote.trim().length > 0
  );
  const localizedUnknowns = result.assessment.unknowns.map(localizeUnknownOrCondition);

  if (grounded.length === 0 && tier !== 'insufficient_information') {
    return null;
  }

  return (
    <Paper sx={{ p: { xs: 2.25, sm: 3 } }}>
      <Stack spacing={1.75}>
        <Stack direction="row" spacing={1} alignItems="center">
          <ChatBubbleOutlineRoundedIcon color="primary" fontSize="small" />
          <Typography variant="h2" component="h2" color="text.primary">
            {tier === 'suspicious' ? 'Vì sao AI cảnh báo?' : 'Vì sao AI đưa ra nhận định này?'}
          </Typography>
        </Stack>

        {grounded.length > 0 ? (
          <Stack spacing={1.25}>
            {grounded.map((ind, idx) => {
              const { label, isNeutralMention } = localizeIndicatorKind(ind.kind);
              return (
                <Box
                  key={`${ind.kind}-${idx}`}
                  sx={{
                    p: 1.75,
                    borderRadius: 3,
                    bgcolor: isNeutralMention ? '#F8F9FC' : '#FEF2F2',
                    border: '1px solid',
                    borderColor: isNeutralMention ? '#E5E7EB' : '#FECACA',
                  }}
                >
                  <Typography
                    variant="subtitle1"
                    sx={{
                      fontWeight: 700,
                      color: isNeutralMention ? '#0F172A' : '#991B1B',
                    }}
                  >
                    {label}
                  </Typography>
                  <Typography
                    variant="body1"
                    sx={{
                      mt: 0.5,
                      fontWeight: 600,
                      color: '#0F172A',
                      wordBreak: 'break-word',
                    }}
                  >
                    “{ind.quote}”
                  </Typography>
                  <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mt: 0.5 }}>
                    {isNeutralMention
                      ? 'Thông tin được nhắc tới trong tin nhắn bạn gửi; tự thân chi tiết này không khẳng định người gửi lừa đảo.'
                      : 'Cụm từ trích nguyên văn từ nội dung bạn gửi.'}
                  </Typography>
                </Box>
              );
            })}
          </Stack>
        ) : (
          <Stack component="ul" spacing={0.75} sx={{ m: 0, pl: 2.5 }}>
            {localizedUnknowns.length > 0 ? (
              localizedUnknowns.map((item, idx) => (
                <Typography key={idx} component="li" variant="body2" color="text.secondary">
                  {item}
                </Typography>
              ))
            ) : (
              <Typography variant="body2" color="text.secondary">
                Tin nhắn chưa nêu đủ thông tin về người yêu cầu, mục đích hoặc cách thức giao dịch để đánh giá rõ.
              </Typography>
            )}
          </Stack>
        )}
      </Stack>
    </Paper>
  );
}
