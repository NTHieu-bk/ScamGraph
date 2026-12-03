import { Alert, Box, Paper, Stack, Typography } from '@mui/material';
import ChatBubbleOutlineRoundedIcon from '@mui/icons-material/ChatBubbleOutlineRounded';
import ImageOutlinedIcon from '@mui/icons-material/ImageOutlined';
import InfoOutlinedIcon from '@mui/icons-material/InfoOutlined';
import VisibilityOutlinedIcon from '@mui/icons-material/VisibilityOutlined';
import {
  deriveProtectOutcome,
  isIndicatorFromImage,
  localizeIndicatorKind,
  localizeUnknownOrCondition,
  parseSourceProvenance,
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

  const provenance = parseSourceProvenance(result.sourceTextRedacted);
  const includesImage =
    provenance.origin === 'image_extracted' ||
    provenance.origin === 'combined' ||
    result.assessment.inputModality === 'image_only' ||
    result.assessment.inputModality === 'text_and_image';
  const visualObservations = result.assessment.visualObservations ?? [];
  const imagePartialRead = Boolean(result.assessment.imagePartialRead);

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
    visualObservations.length > 0 ||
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

            {includesImage && (
              <Stack
                direction="row"
                spacing={1}
                alignItems="flex-start"
                data-testid="image-evidence-provenance-note"
                sx={{
                  p: 1.4,
                  borderRadius: '14px',
                  bgcolor: '#F5F3FF',
                  border: '1px solid #DDD6FE',
                }}
              >
                <ImageOutlinedIcon fontSize="small" sx={{ color: '#6D28D9', mt: 0.15, flexShrink: 0 }} />
                <Typography variant="caption" sx={{ color: '#4C1D95', lineHeight: 1.5 }}>
                  {provenance.origin === 'combined' || result.assessment.inputModality === 'text_and_image'
                    ? 'AI phân tích trực tiếp ngữ cảnh bạn nhập cùng hình ảnh chụp màn hình. Văn bản đọc từ ảnh là do AI trích xuất (chưa qua người dùng xác nhận); vui lòng tự đối chiếu lại với ảnh gốc.'
                    : 'Bằng chứng bên dưới được AI phân tích trực tiếp từ hình ảnh chụp màn hình (văn bản đọc từ ảnh chưa qua người dùng xác nhận). Độ chính xác phụ thuộc chất lượng ảnh; vui lòng tự đối chiếu lại với ảnh gốc.'}
                  {imagePartialRead
                    ? ' Lưu ý: Một phần văn bản trong ảnh bị mờ hoặc bị cắt khuất.'
                    : ''}
                </Typography>
              </Stack>
            )}

            {behavioralIndicators.length > 0 ? (
              <Stack spacing={1.25}>
                {behavioralIndicators.map((ind, idx) => {
                  const { label } = localizeIndicatorKind(ind.kind);
                  const fromImage = isIndicatorFromImage(ind, provenance);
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
                        {fromImage
                          ? 'Cụm từ hành vi được AI đọc từ văn bản trong ảnh (chưa qua người dùng xác nhận; hãy đối chiếu với ảnh gốc).'
                          : 'Cụm từ hành vi được trích nguyên văn từ nội dung bạn nhập.'}
                      </Typography>
                    </Box>
                  );
                })}
              </Stack>
            ) : tier === 'suspicious' ? (
              <Alert severity="warning" variant="outlined">
                {includesImage
                  ? 'AI cảnh báo rủi ro dựa trên ngữ cảnh tổng thể đọc được từ ảnh/nội dung bạn gửi (xem tóm tắt phía trên), chưa trích xuất được một cụm từ hành vi đơn lẻ rõ rệt. Hãy đối chiếu với ảnh gốc và xác minh độc lập trước khi chuyển tiền.'
                  : 'AI cảnh báo rủi ro dựa trên ngữ cảnh tổng thể trong tin nhắn (xem tóm tắt phía trên), chưa trích xuất được một cụm từ hành vi đơn lẻ rõ rệt. Hãy xác minh độc lập trước khi chuyển tiền.'}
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
                    Nội dung chưa nêu đủ thông tin về người yêu cầu, mục đích hoặc cách thức giao dịch để đánh giá rõ.
                  </Typography>
                )}
              </Stack>
            )}

            {visualObservations.length > 0 && (
              <Box
                data-testid="visual-observations-box"
                sx={{
                  p: 1.6,
                  borderRadius: '14px',
                  bgcolor: '#F8FAFC',
                  border: '1px solid #E2E8F0',
                }}
              >
                <Stack direction="row" spacing={0.85} alignItems="center" sx={{ mb: 0.5 }}>
                  <VisibilityOutlinedIcon fontSize="small" sx={{ color: '#475569' }} />
                  <Typography variant="subtitle2" sx={{ fontWeight: 700, color: '#334155' }}>
                    Quan sát trực quan từ ảnh
                  </Typography>
                </Stack>
                <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mb: 0.75 }}>
                  Nhận xét mô tả hình ảnh từ AI — không phải trích dẫn văn bản và không dùng để xác thực logo hay danh tính thương hiệu.
                </Typography>
                <Stack component="ul" spacing={0.5} sx={{ m: 0, pl: 2.25 }}>
                  {visualObservations.map((obs, idx) => (
                    <Typography key={idx} component="li" variant="body2" color="text.secondary">
                      {obs}
                    </Typography>
                  ))}
                </Stack>
              </Box>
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
              {includesImage
                ? 'Đây là các chi tiết ngữ cảnh xuất hiện trong nội dung bạn gửi hoặc AI đọc từ ảnh; tự thân chúng không phải bằng chứng kết luận lừa đảo.'
                : 'Đây là các chi tiết ngữ cảnh xuất hiện trong nội dung; tự thân chúng không phải bằng chứng kết luận lừa đảo.'}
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
