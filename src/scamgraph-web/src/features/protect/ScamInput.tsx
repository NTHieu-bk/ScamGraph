import React from 'react';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Chip,
  CircularProgress,
  FormControlLabel,
  Paper,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import ShieldOutlinedIcon from '@mui/icons-material/ShieldOutlined';
import DeleteOutlineRoundedIcon from '@mui/icons-material/DeleteOutlineRounded';
import { MAX_PROTECT_TEXT_LENGTH, PROTECT_SCENARIOS } from './protectUtils';

interface ScamInputProps {
  text: string;
  consentChecked: boolean;
  validationError: string | null;
  submitting: boolean;
  disabled?: boolean;
  onTextChange: (value: string) => void;
  onConsentChange: (checked: boolean) => void;
  onSelectScenario: (scenarioText: string) => void;
  onClear: () => void;
  onSubmit: (e: React.FormEvent) => void;
}

export function ScamInput({
  text,
  consentChecked,
  validationError,
  submitting,
  disabled = false,
  onTextChange,
  onConsentChange,
  onSelectScenario,
  onClear,
  onSubmit,
}: ScamInputProps) {
  const charCount = text.length;
  const overLimit = charCount > MAX_PROTECT_TEXT_LENGTH;

  return (
    <Paper
      component="form"
      onSubmit={onSubmit}
      elevation={0}
      sx={{
        p: { xs: 2, sm: 3 },
        borderRadius: 2.5,
        border: '1px solid',
        borderColor: 'divider',
        bgcolor: '#FFFFFF',
      }}
    >
      <Stack spacing={2}>
        <Box>
          <Stack direction="row" justifyContent="space-between" alignItems="center" gap={1} flexWrap="wrap">
            <Typography variant="h6" component="label" htmlFor="protect-message-input" sx={{ fontWeight: 700 }}>
              Dán tin nhắn hoặc nội dung yêu cầu chuyển tiền
            </Typography>
            <Typography
              variant="caption"
              color={overLimit ? 'error.main' : 'text.secondary'}
              sx={{ fontWeight: 600 }}
            >
              {charCount.toLocaleString('vi-VN')} / {MAX_PROTECT_TEXT_LENGTH.toLocaleString('vi-VN')} ký tự
            </Typography>
          </Stack>
          <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
            Dữ liệu nhạy cảm (số điện thoại, tài khoản ngân hàng, email...) sẽ được ẩn tự động trước khi lưu và phân tích.
          </Typography>
        </Box>

        <TextField
          id="protect-message-input"
          multiline
          minRows={5}
          maxRows={12}
          fullWidth
          disabled={submitting || disabled}
          value={text}
          onChange={(e) => onTextChange(e.target.value)}
          error={overLimit}
          placeholder="Ví dụ: Tin nhắn báo đơn hàng lỗi cần chuyển phí xác minh, người thân mượn tiền gấp qua số tài khoản lạ, hoặc liên kết yêu cầu nhập OTP..."
          inputProps={{
            'aria-label': 'Nội dung tin nhắn hoặc yêu cầu chuyển tiền cần kiểm tra',
          }}
        />

        <Box>
          <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mb: 1, fontWeight: 600 }}>
            Dữ liệu giả lập kiểm thử nhanh (không phải dữ liệu thật):
          </Typography>
          <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
            {PROTECT_SCENARIOS.map((scenario) => (
              <Chip
                key={scenario.id}
                label={scenario.label}
                variant="outlined"
                clickable={!submitting && !disabled}
                disabled={submitting || disabled}
                onClick={() => onSelectScenario(scenario.text)}
                sx={{
                  height: 'auto',
                  py: 0.5,
                  '& .MuiChip-label': { whiteSpace: 'normal' },
                }}
              />
            ))}
          </Stack>
        </Box>

        <Box
          sx={{
            p: 1.5,
            borderRadius: 2,
            bgcolor: '#F8FAFC',
            border: '1px solid',
            borderColor: validationError && !consentChecked ? 'error.main' : 'divider',
          }}
        >
          <FormControlLabel
            control={
              <Checkbox
                checked={consentChecked}
                disabled={submitting || disabled}
                onChange={(e) => onConsentChange(e.target.checked)}
                inputProps={{ 'aria-required': 'true' }}
              />
            }
            label={
              <Typography variant="body2" color="text.primary">
                Tôi xác nhận nội dung kiểm tra là <strong>dữ liệu giả lập/tổng hợp</strong> hoặc đã che thông tin cá nhân thật.
              </Typography>
            }
            sx={{ alignItems: 'flex-start', m: 0 }}
          />
        </Box>

        {validationError && (
          <Alert severity="error" role="alert">
            {validationError}
          </Alert>
        )}

        <Stack
          direction={{ xs: 'column-reverse', sm: 'row' }}
          spacing={1.5}
          alignItems={{ xs: 'stretch', sm: 'center' }}
          justifyContent="space-between"
        >
          <Button
            type="button"
            variant="text"
            color="inherit"
            startIcon={<DeleteOutlineRoundedIcon />}
            disabled={submitting || (!text && !validationError)}
            onClick={onClear}
            sx={{ minHeight: 44 }}
          >
            Xóa nội dung
          </Button>

          <Button
            type="submit"
            variant="contained"
            size="large"
            disabled={submitting || disabled}
            startIcon={
              submitting ? (
                <CircularProgress size={18} color="inherit" />
              ) : (
                <ShieldOutlinedIcon />
              )
            }
            sx={{
              minHeight: 48,
              px: 3,
              fontWeight: 700,
              fontSize: '0.98rem',
            }}
          >
            {submitting ? 'Đang phân tích dấu hiệu rủi ro...' : 'Kiểm tra trước khi chuyển tiền'}
          </Button>
        </Stack>
      </Stack>
    </Paper>
  );
}
