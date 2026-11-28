import { useState } from 'react';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Divider,
  FormControlLabel,
  Stack,
  TextField,
  Typography,
} from '@mui/material';

interface ReviewActionsProps {
  disabled: boolean;
  submitting: boolean;
  error: string | null;
  onCreateDraft: (reviewConfirmed: boolean, reason: string) => Promise<void>;
  onDismiss: (reason: string) => Promise<void>;
}

export function ReviewActions({
  disabled,
  submitting,
  error,
  onCreateDraft,
  onDismiss,
}: ReviewActionsProps) {
  const [reason, setReason] = useState('');
  const [confirmed, setConfirmed] = useState(false);

  const trimmed = reason.trim();

  return (
    <Box id="discovery-review-actions" sx={{ pt: 0.5 }}>
      <Divider sx={{ mb: 2 }} />
      <Stack spacing={1.5}>
        <Typography variant="subtitle2" sx={{ fontWeight: 700, color: '#0F172A' }}>
          Rà soát chuyên viên (Human-in-the-Loop)
        </Typography>

        {error && <Alert severity="error">{error}</Alert>}

        <TextField
          fullWidth
          size="small"
          multiline
          minRows={2}
          label="Ghi chú lý do rà soát / phân loại"
          placeholder="Ví dụ: Cụm 3 báo cáo cùng mô thức nhiệm vụ chốt đơn đòi nộp phí kích hoạt, chưa có Pattern Card bao phủ."
          value={reason}
          disabled={disabled || submitting}
          onChange={(e) => setReason(e.target.value)}
        />

        <FormControlLabel
          control={
            <Checkbox
              checked={confirmed}
              disabled={disabled || submitting}
              onChange={(e) => setConfirmed(e.target.checked)}
              sx={{ color: '#6D28D9', '&.Mui-checked': { color: '#6D28D9' } }}
            />
          }
          label={
            <Typography variant="body2" sx={{ color: '#334155' }}>
              Tôi đã đối chiếu bằng chứng trích dẫn nguồn và các điều kiện loại trừ của các báo cáo thành viên.
            </Typography>
          }
        />

        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.25}>
          <Button
            variant="contained"
            disabled={disabled || submitting || !confirmed || !trimmed}
            onClick={() => void onCreateDraft(confirmed, trimmed)}
            sx={{
              bgcolor: '#6D28D9',
              '&:hover': { bgcolor: '#5B21B6' },
              fontWeight: 700,
            }}
          >
            {submitting ? 'Đang tạo bản nháp...' : 'Rà soát và tạo bản nháp'}
          </Button>

          <Button
            variant="outlined"
            color="inherit"
            disabled={disabled || submitting || !trimmed}
            onClick={() => void onDismiss(trimmed)}
            sx={{ borderColor: '#CBD5E1', color: '#334155', fontWeight: 600 }}
          >
            Bỏ qua đề xuất
          </Button>
        </Stack>
      </Stack>
    </Box>
  );
}
