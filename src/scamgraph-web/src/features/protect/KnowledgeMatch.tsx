import { Alert, Box, Chip, Paper, Stack, Typography } from '@mui/material';
import MenuBookOutlinedIcon from '@mui/icons-material/MenuBookOutlined';
import { KnowledgeStatusBadge } from '../../components/StatusBadges';
import type { SafeProtectResult } from './protectUtils';

interface KnowledgeMatchProps {
  result: SafeProtectResult;
}

export function KnowledgeMatch({ result }: KnowledgeMatchProps) {
  if (!result.assessment) {
    return null;
  }

  const { knowledgeStatus, patternCitations } = result.assessment;

  return (
    <Paper
      elevation={0}
      sx={{
        p: { xs: 2, sm: 2.5 },
        borderRadius: 2.5,
        border: '1px solid',
        borderColor: 'divider',
        bgcolor: '#FFFFFF',
      }}
    >
      <Stack spacing={1.5}>
        <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1}>
          <Stack direction="row" spacing={1} alignItems="center">
            <MenuBookOutlinedIcon color="primary" fontSize="small" />
            <Typography variant="subtitle1" sx={{ fontWeight: 700 }}>
              Đối chiếu tri thức mô thức đã kiểm duyệt
            </Typography>
          </Stack>
          <KnowledgeStatusBadge status={knowledgeStatus} />
        </Stack>

        {knowledgeStatus === 'matched' && patternCitations.length > 0 ? (
          <Stack spacing={1.25}>
            {patternCitations.map((citation, idx) => (
              <Box
                key={`${citation.patternCode}-${citation.versionNo}-${idx}`}
                sx={{
                  p: 1.5,
                  borderRadius: 2,
                  bgcolor: '#F8FAFC',
                  border: '1px solid',
                  borderColor: 'divider',
                }}
              >
                <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" sx={{ mb: 0.75 }}>
                  <Chip
                    size="small"
                    color="primary"
                    variant="outlined"
                    label={`${citation.patternCode} · v${citation.versionNo}`}
                  />
                  {citation.cardCurrentStatus && (
                    <Chip
                      size="small"
                      variant="outlined"
                      color={citation.cardCurrentStatus === 'revoked' ? 'error' : 'success'}
                      label={citation.cardCurrentStatus === 'revoked' ? 'Đã thu hồi' : 'Đang hiệu lực'}
                    />
                  )}
                </Stack>
                <Typography variant="subtitle2" sx={{ fontWeight: 700 }}>
                  {citation.title}
                </Typography>
                <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
                  {citation.matchReason}
                </Typography>
              </Box>
            ))}
          </Stack>
        ) : knowledgeStatus === 'unavailable' ? (
          <Alert severity="warning" variant="outlined">
            Kho đối chiếu Pattern Card tạm thời không khả dụng ở lượt kiểm tra này. Đánh giá chỉ dựa trên phân tích văn bản hiện có.
          </Alert>
        ) : (
          <Typography variant="body2" color="text.secondary">
            Chưa tìm thấy Pattern Card đã phê duyệt nào khớp trực tiếp với nội dung bạn vừa gửi trong workspace hiện tại.
          </Typography>
        )}
      </Stack>
    </Paper>
  );
}
