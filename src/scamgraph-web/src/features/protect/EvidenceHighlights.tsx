import { Alert, Box, Paper, Stack, Typography } from '@mui/material';
import ChatBubbleOutlineRoundedIcon from '@mui/icons-material/ChatBubbleOutlineRounded';
import InfoOutlinedIcon from '@mui/icons-material/InfoOutlined';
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
  const behavioralIndicators = grounded.filter(
    (ind) => !localizeIndicatorKind(ind.kind).isNeutralMention
  );
  const neutralMentions = grounded.filter(
    (ind) => localizeIndicatorKind(ind.kind).isNeutralMention
  );
  const localizedUnknowns = result.assessment.unknowns.map(localizeUnknownOrCondition);

  const showBehavioralSection =
    behavioralIndicators.length > 0 ||
    tier === 'suspicious' ||
    tier === 'insufficient_information';

  if (!showBehavioralSection && neutralMentions.length === 0) {
    return null;
  }

  return (
    <Stack spacing={2.5}>
      {showBehavioralSection && (
        <Paper sx={{ p: { xs: 2.25, sm: 3 } }}>
          <Stack spacing={1.75}>
            <Stack direction="row" spacing={1} alignItems="center">
              <ChatBubbleOutlineRoundedIcon color="primary" fontSize="small" />
              <Typography variant="h2" component="h2" color="text.primary">
                {tier === 'suspicious' ? 'Vì sao AI cảnh báo?' : 'Vì sao AI đưa ra nhận định này?'}
              </Typography>
            </Stack>

            {behavioralIndicators.length > 0 ? (
              <Stack spacing={1.25}>
                {behavioralIndicators.map((ind, idx) => {
                  const { label } = localizeIndicatorKind(ind.kind);
                  return (
                    <Box
                      key={`${ind.kind}-${idx}`}
                      sx={{
                        p: 1.75,
                        borderRadius: 3,
                        bgcolor: '#FEF2F2',
                        border: '1px solid #FECACA',
                      }}
                    >
                      <Typography variant="subtitle1" sx={{ fontWeight: 700, color: '#991B1B' }}>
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
                        Cụm từ hành vi được trích nguyên văn từ nội dung bạn gửi.
                      </Typography>
                    </Box>
                  );
                })}
              </Stack>
            ) : tier === 'suspicious' ? (
              <Alert severity="warning" variant="outlined">
                AI cảnh báo rủi ro dựa trên ngữ cảnh tổng thể trong tin nhắn (xem tóm tắt phía trên), chưa trích xuất được một cụm từ hành vi đơn lẻ rõ rệt. Hãy xác minh độc lập trước khi chuyển tiền.
              </Alert>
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
      )}

      {neutralMentions.length > 0 && (
        <Paper sx={{ p: { xs: 2, sm: 2.5 } }}>
          <Stack spacing={1.25}>
            <Stack direction="row" spacing={1} alignItems="center">
              <InfoOutlinedIcon sx={{ color: '#64748B' }} fontSize="small" />
              <Typography variant="subtitle1" component="h3" sx={{ fontWeight: 700, color: 'text.primary' }}>
                Thông tin được đề cập
              </Typography>
            </Stack>
            <Typography variant="caption" color="text.secondary">
              Đây là các chi tiết ngữ cảnh xuất hiện trong nội dung; tự thân chúng không phải bằng chứng kết luận lừa đảo.
            </Typography>
            <Stack spacing={1}>
              {neutralMentions.map((ind, idx) => {
                const { label } = localizeIndicatorKind(ind.kind);
                return (
                  <Box
                    key={`${ind.kind}-ctx-${idx}`}
                    sx={{
                      p: 1.5,
                      borderRadius: 2.5,
                      bgcolor: '#F8F9FC',
                      border: '1px solid #E5E7EB',
                    }}
                  >
                    <Typography variant="body2" sx={{ fontWeight: 700, color: '#334155' }}>
                      {label}
                    </Typography>
                    <Typography
                      variant="body2"
                      sx={{ mt: 0.25, fontWeight: 600, color: '#0F172A', wordBreak: 'break-word' }}
                    >
                      “{ind.quote}”
                    </Typography>
                  </Box>
                );
              })}
            </Stack>
          </Stack>
        </Paper>
      )}
    </Stack>
  );
}
