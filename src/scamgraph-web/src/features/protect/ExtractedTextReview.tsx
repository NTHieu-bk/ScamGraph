import { Alert, Box, Button, Stack, TextField, Typography } from '@mui/material';
import AutoAwesomeRoundedIcon from '@mui/icons-material/AutoAwesomeRounded';
import RestartAltRoundedIcon from '@mui/icons-material/RestartAltRounded';
import { MAX_PROTECT_TEXT_LENGTH } from './protectUtils';

interface ExtractedTextReviewProps {
  text: string;
  warnings: string[];
  truncated: boolean;
  submitting: boolean;
  validationError: string | null;
  onChangeText: (value: string) => void;
  onResetImage: () => void;
  onAnalyzeReviewedText: () => void;
}

export function ExtractedTextReview({
  text,
  warnings,
  truncated,
  submitting,
  validationError,
  onChangeText,
  onResetImage,
  onAnalyzeReviewedText,
}: ExtractedTextReviewProps) {
  const overLimit = text.length > MAX_PROTECT_TEXT_LENGTH;
  const partialRead = warnings.includes('PARTIAL_TEXT_READ');

  return (
    <Stack spacing={2} data-testid="extracted-text-review">
      <Alert severity="info" variant="outlined">
        <Typography variant="body2" sx={{ fontWeight: 700, mb: 0.25 }}>
          Bước bắt buộc: Kiểm tra & chỉnh sửa văn bản trích xuất
        </Typography>
        <Typography variant="caption" color="text.secondary">
          Đây mới là văn bản đọc từ ảnh, <strong>chưa phải kết quả đánh giá lừa đảo</strong>. Hãy đối chiếu chính xác với ảnh gốc rồi mới bấm kiểm tra.
        </Typography>
      </Alert>

      {(truncated || partialRead) && (
        <Alert severity="warning">
          {truncated &&
            `Văn bản trích xuất vượt ${MAX_PROTECT_TEXT_LENGTH.toLocaleString('vi-VN')} ký tự và đã được cắt theo giới hạn nhập. Hãy giữ lại đoạn hội thoại trọng tâm. `}
          {partialRead && 'Một phần nội dung trong ảnh chưa rõ nét; vui lòng bổ sung hoặc chỉnh lại phần còn thiếu.'}
        </Alert>
      )}

      <Box>
        <Stack direction="row" justifyContent="space-between" alignItems="center" sx={{ mb: 0.75 }}>
          <Typography
            component="label"
            htmlFor="protect-extracted-review-input"
            variant="body2"
            sx={{ fontWeight: 700, color: 'text.primary' }}
          >
            Văn bản trích xuất từ ảnh (có thể sửa trực tiếp)
          </Typography>
          <Typography
            variant="caption"
            color={overLimit ? 'error.main' : 'text.secondary'}
            sx={{ fontWeight: 700 }}
          >
            {text.length.toLocaleString('vi-VN')} / {MAX_PROTECT_TEXT_LENGTH.toLocaleString('vi-VN')}
          </Typography>
        </Stack>
        <TextField
          id="protect-extracted-review-input"
          multiline
          minRows={5}
          maxRows={10}
          fullWidth
          disabled={submitting}
          value={text}
          error={overLimit}
          onChange={(e) => onChangeText(e.target.value)}
          inputProps={{ 'aria-label': 'Văn bản trích xuất từ ảnh để kiểm tra' }}
        />
      </Box>

      {validationError && (
        <Alert severity="error" role="alert">
          {validationError}
        </Alert>
      )}

      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.25}>
        <Button
          type="button"
          variant="contained"
          size="large"
          fullWidth
          disabled={submitting || !text.trim() || overLimit}
          startIcon={<AutoAwesomeRoundedIcon />}
          onClick={onAnalyzeReviewedText}
          sx={{ minHeight: 48, fontSize: '1rem' }}
        >
          Kiểm tra nội dung đã rà soát với AI
        </Button>
        <Button
          type="button"
          variant="outlined"
          color="inherit"
          disabled={submitting}
          startIcon={<RestartAltRoundedIcon />}
          onClick={onResetImage}
          sx={{ flexShrink: 0, textTransform: 'none' }}
        >
          Chọn ảnh khác
        </Button>
      </Stack>
    </Stack>
  );
}
