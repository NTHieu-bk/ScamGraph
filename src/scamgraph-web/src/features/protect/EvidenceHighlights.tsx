import { Box, Chip, Paper, Stack, Typography } from '@mui/material';
import { HighlightedSourceText } from '../../components/StatusBadges';
import type { SafeProtectResult } from './protectUtils';

interface EvidenceHighlightsProps {
  result: SafeProtectResult;
}

export function EvidenceHighlights({ result }: EvidenceHighlightsProps) {
  const indicators = result.assessment?.matchedIndicators ?? [];
  const highlights = indicators
    .filter((i) => i.groundedInSource && i.spanStart !== null && i.spanLength !== null && i.spanLength > 0)
    .map((i) => ({
      start: i.spanStart as number,
      length: i.spanLength as number,
      label: i.kind,
      tone: 'warn' as const,
    }));

  const groundedIndicators = indicators.filter((i) => i.groundedInSource && i.quote.trim().length > 0);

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
        <Box>
          <Typography variant="subtitle1" sx={{ fontWeight: 700 }}>
            Dấu hiệu trích xuất từ nội dung bạn gửi
          </Typography>
          <Typography variant="caption" color="text.secondary">
            Các định danh nhạy cảm (như số tài khoản, số điện thoại, liên kết cá nhân) đã được ẩn bớt trước khi hiển thị.
          </Typography>
        </Box>

        <Box
          sx={{
            p: 1.5,
            borderRadius: 2,
            bgcolor: '#F8FAFC',
            border: '1px solid',
            borderColor: 'divider',
          }}
        >
          <HighlightedSourceText text={result.sourceTextRedacted} highlights={highlights} />
        </Box>

        {groundedIndicators.length > 0 ? (
          <Stack spacing={0.75}>
            <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
              Các cụm từ được đánh dấu ({groundedIndicators.length}):
            </Typography>
            <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
              {groundedIndicators.map((ind, idx) => (
                <Chip
                  key={`${ind.kind}-${idx}`}
                  size="small"
                  color="warning"
                  variant="outlined"
                  label={`${ind.kind}: "${ind.quote}"`}
                  sx={{ height: 'auto', py: 0.4, '& .MuiChip-label': { whiteSpace: 'normal' } }}
                />
              ))}
            </Stack>
          </Stack>
        ) : (
          <Typography variant="body2" color="text.secondary">
            Không có đoạn trích hành vi đáng ngờ nào được gắn cờ trong văn bản này.
          </Typography>
        )}
      </Stack>
    </Paper>
  );
}
