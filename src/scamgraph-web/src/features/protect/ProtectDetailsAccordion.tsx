import {
  Accordion,
  AccordionDetails,
  AccordionSummary,
  Box,
  Chip,
  Divider,
  Stack,
  Typography,
} from '@mui/material';
import ExpandMoreRoundedIcon from '@mui/icons-material/ExpandMoreRounded';
import { HighlightedSourceText } from '../../components/StatusBadges';
import {
  getCardStatusMeta,
  getOutcomeMeta,
  localizeIndicatorKind,
  localizeUnknownOrCondition,
  parseSourceProvenance,
  type SafeProtectResult,
} from './protectUtils';

interface ProtectDetailsAccordionProps {
  result: SafeProtectResult;
}

export function ProtectDetailsAccordion({ result }: ProtectDetailsAccordionProps) {
  const assessment = result.assessment;
  const provenance = parseSourceProvenance(result.sourceTextRedacted);
  const groundedIndicators = (assessment?.matchedIndicators ?? []).filter(
    (i) => i.groundedInSource && i.spanStart !== null && i.spanLength !== null && i.spanLength > 0
  );
  const highlights = groundedIndicators.map((i) => ({
    start: i.spanStart as number,
    length: i.spanLength as number,
    label: localizeIndicatorKind(i.kind).label,
    tone: localizeIndicatorKind(i.kind).isNeutralMention ? ('entity' as const) : ('warn' as const),
  }));

  const knowledgeStatusText = !assessment
    ? 'Chưa hoàn tất đối chiếu tri thức.'
    : assessment.knowledgeStatus === 'matched'
      ? `Có ${assessment.patternCitations.length} mẫu thủ đoạn tương tự được trích dẫn.`
      : assessment.knowledgeStatus === 'unavailable'
        ? 'Kho tri thức tạm gián đoạn khi phân tích lượt này.'
        : 'Chưa khớp mẫu thủ đoạn nào trong kho tri thức đã phê duyệt.';

  return (
    <Accordion
      disableGutters
      elevation={0}
      sx={{
        borderRadius: '20px !important',
        border: '1px solid #E5E7EB',
        bgcolor: '#FFFFFF',
        boxShadow: '0 4px 20px rgba(15, 23, 42, 0.04)',
        '&::before': { display: 'none' },
      }}
    >
      <AccordionSummary
        expandIcon={<ExpandMoreRoundedIcon />}
        aria-controls="protect-analysis-details-content"
        id="protect-analysis-details-header"
        sx={{ minHeight: 56, px: { xs: 2.25, sm: 3 } }}
      >
        <Typography variant="subtitle1" sx={{ fontWeight: 700, color: 'text.primary' }}>
          Xem chi tiết phân tích
        </Typography>
      </AccordionSummary>

      <AccordionDetails
        id="protect-analysis-details-content"
        sx={{ px: { xs: 2.25, sm: 3 }, pb: 3, pt: 0 }}
      >
        <Stack spacing={2.25}>
          <Divider />

          {assessment && (
            <Box>
              <Typography variant="subtitle2" sx={{ fontWeight: 700, mb: 0.5 }}>
                Tóm tắt đầy đủ từ AI
              </Typography>
              <Typography variant="body2" color="text.secondary">
                {assessment.summary || getOutcomeMeta(assessment.riskLevel).defaultExplanation}
              </Typography>
            </Box>
          )}

          {result.hasVerifiedRedactedSource !== false && result.sourceTextRedacted.length > 0 ? (
            provenance.origin === 'image_extracted' ? (
              <Box data-testid="details-image-provenance">
                <Typography variant="subtitle2" sx={{ fontWeight: 700, mb: 0.5 }}>
                  Nguồn dữ liệu phân tích
                </Typography>
                <Typography variant="body2" color="text.secondary">
                  Phân tích được thực hiện từ nội dung AI tự động đọc từ ảnh chụp màn hình đã xóa metadata EXIF. Hệ thống không lưu tệp ảnh gốc và không hiển thị toàn bộ văn bản trung gian; các cụm từ làm căn cứ đã được trích ở mục phía trên.
                </Typography>
              </Box>
            ) : provenance.origin === 'combined' ? (
              <Box data-testid="details-combined-provenance">
                <Typography variant="subtitle2" sx={{ fontWeight: 700, mb: 0.5 }}>
                  Nguồn dữ liệu kết hợp (văn bản bạn nhập & ảnh chụp màn hình)
                </Typography>
                <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mb: 1 }}>
                  Ngữ cảnh bạn cung cấp đã được ẩn thông tin nhạy cảm; nội dung AI đọc từ ảnh chụp màn hình không lưu ảnh gốc và không hiển thị bản trích xuất đầy đủ.
                </Typography>
                {provenance.userContextText && (
                  <Box
                    sx={{
                      p: 1.75,
                      borderRadius: 2.5,
                      bgcolor: '#F8F9FC',
                      border: '1px solid #E5E7EB',
                    }}
                  >
                    <Typography variant="body2" color="text.primary" sx={{ whiteSpace: 'pre-wrap' }}>
                      {provenance.userContextText}
                    </Typography>
                  </Box>
                )}
              </Box>
            ) : (
              <Box>
                <Typography variant="subtitle2" sx={{ fontWeight: 700, mb: 0.5 }}>
                  Nội dung đã che thông tin nhạy cảm
                </Typography>
                <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mb: 1 }}>
                  Số điện thoại, số tài khoản hoặc định danh cá nhân (nếu có) đã được ẩn bớt trước khi lưu.
                </Typography>
                <Box
                  sx={{
                    p: 1.75,
                    borderRadius: 2.5,
                    bgcolor: '#F8F9FC',
                    border: '1px solid #E5E7EB',
                  }}
                >
                  <HighlightedSourceText text={result.sourceTextRedacted} highlights={highlights} />
                </Box>
              </Box>
            )
          ) : (
            <Box>
              <Typography variant="subtitle2" sx={{ fontWeight: 700, mb: 0.5 }}>
                Nội dung đã che thông tin nhạy cảm
              </Typography>
              <Typography variant="body2" color="text.secondary">
                Chưa có bản lưu đã ẩn thông tin nhạy cảm từ máy chủ cho lượt kiểm tra gián đoạn này.
              </Typography>
            </Box>
          )}

          {assessment && assessment.exclusionChecks.length > 0 && (
            <Box>
              <Typography variant="subtitle2" sx={{ fontWeight: 700, mb: 0.75 }}>
                Đối chiếu dấu hiệu ngoại lệ an toàn
              </Typography>
              <Stack spacing={1}>
                {assessment.exclusionChecks.map((check, i) => (
                  <Box
                    key={`${check.condition}-${i}`}
                    sx={{
                      p: 1.5,
                      borderRadius: 2.5,
                      bgcolor: '#F8F9FC',
                      border: '1px solid #E5E7EB',
                    }}
                  >
                    <Typography variant="body2" sx={{ fontWeight: 600 }}>
                      {localizeUnknownOrCondition(check.condition)} —{' '}
                      <Box component="span" sx={{ color: 'text.secondary', fontWeight: 500 }}>
                        {check.status === 'matched'
                          ? 'Phù hợp dấu hiệu loại trừ'
                          : check.status === 'not_matched'
                            ? 'Không đáp ứng điều kiện an toàn'
                            : 'Chưa xác định'}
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

          {assessment && assessment.unknowns.length > 0 && (
            <Box>
              <Typography variant="subtitle2" sx={{ fontWeight: 700, mb: 0.5 }}>
                Thông tin chưa thể xác định
              </Typography>
              <Stack component="ul" spacing={0.5} sx={{ m: 0, pl: 2.5 }}>
                {assessment.unknowns.map((u, idx) => (
                  <Typography key={idx} component="li" variant="body2" color="text.secondary">
                    {localizeUnknownOrCondition(u)}
                  </Typography>
                ))}
              </Stack>
            </Box>
          )}

          <Box>
            <Typography variant="subtitle2" sx={{ fontWeight: 700, mb: 0.5 }}>
              Nguồn gốc đối chiếu tri thức
            </Typography>
            <Typography variant="body2" color="text.secondary">
              {knowledgeStatusText}
            </Typography>
            {assessment && assessment.patternCitations.length > 0 && (
              <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap sx={{ mt: 1 }}>
                {assessment.patternCitations.map((c, idx) => {
                  const statusMeta = getCardStatusMeta(c.cardCurrentStatus);
                  return (
                    <Chip
                      key={`${c.patternCode}-${c.versionNo}-${idx}`}
                      size="small"
                      variant="outlined"
                      color={statusMeta.tone === 'default' ? undefined : statusMeta.tone}
                      label={`${c.patternCode} · v${c.versionNo} (${statusMeta.label})`}
                    />
                  );
                })}
              </Stack>
            )}
          </Box>

          <Typography variant="caption" color="text.secondary" sx={{ lineHeight: 1.6 }}>
            Giới hạn phân tích: Kết quả được AI suy luận dựa trên nội dung văn bản đã gửi và tri thức hiện có tại thời điểm kiểm tra. Luôn xác minh trực tiếp qua tổng đài hoặc ứng dụng chính thức trước khi chuyển tiền.
          </Typography>
        </Stack>
      </AccordionDetails>
    </Accordion>
  );
}
