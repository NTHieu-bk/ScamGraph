import React from 'react';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  FormControlLabel,
  Grid2 as Grid,
  Paper,
  Stack,
  Tab,
  Tabs,
  TextField,
  Typography,
} from '@mui/material';
import AutoAwesomeRoundedIcon from '@mui/icons-material/AutoAwesomeRounded';
import CheckCircleOutlineRoundedIcon from '@mui/icons-material/CheckCircleOutlineRounded';
import DeleteOutlineRoundedIcon from '@mui/icons-material/DeleteOutlineRounded';
import LockOutlinedIcon from '@mui/icons-material/LockOutlined';
import TextSnippetOutlinedIcon from '@mui/icons-material/TextSnippetOutlined';
import ImageOutlinedIcon from '@mui/icons-material/ImageOutlined';
import { ProtectShieldIllustration } from './ProtectShieldIllustration';
import { ImageInput } from './ImageInput';
import { ExtractedTextReview } from './ExtractedTextReview';
import { MAX_PROTECT_TEXT_LENGTH, PROTECT_SCENARIOS } from './protectUtils';

export type ProtectInputMode = 'text' | 'image';

interface ScamInputProps {
  inputMode?: ProtectInputMode;
  imageEnabled?: boolean;
  text: string;
  consentChecked: boolean;
  validationError: string | null;
  submitting: boolean;
  disabled?: boolean;
  selectedImageFile?: File | null;
  imagePreviewUrl?: string | null;
  imageConsentChecked?: boolean;
  extractingImage?: boolean;
  extractedText?: string | null;
  extractedWarnings?: string[];
  extractedTruncated?: boolean;
  onModeChange?: (mode: ProtectInputMode) => void;
  onTextChange: (value: string) => void;
  onConsentChange: (checked: boolean) => void;
  onSelectScenario: (scenarioText: string) => void;
  onClear: () => void;
  onSubmit: (e: React.FormEvent) => void;
  onSelectImageFile?: (file: File) => void;
  onRemoveImageFile?: () => void;
  onImageConsentChange?: (checked: boolean) => void;
  onImageClientError?: (message: string) => void;
  onExtractImageText?: () => void;
  onChangeExtractedText?: (value: string) => void;
  onResetExtractedReview?: () => void;
  onSubmitExtractedText?: () => void;
}

export function ScamInput({
  inputMode = 'text',
  imageEnabled = false,
  text,
  consentChecked,
  validationError,
  submitting,
  disabled = false,
  selectedImageFile = null,
  imagePreviewUrl = null,
  imageConsentChecked = false,
  extractingImage = false,
  extractedText = null,
  extractedWarnings = [],
  extractedTruncated = false,
  onModeChange,
  onTextChange,
  onConsentChange,
  onSelectScenario,
  onClear,
  onSubmit,
  onSelectImageFile,
  onRemoveImageFile,
  onImageConsentChange,
  onImageClientError,
  onExtractImageText,
  onChangeExtractedText,
  onResetExtractedReview,
  onSubmitExtractedText,
}: ScamInputProps) {
  const charCount = text.length;
  const overLimit = charCount > MAX_PROTECT_TEXT_LENGTH;
  const effectiveMode: ProtectInputMode = imageEnabled ? inputMode : 'text';

  return (
    <Stack spacing={{ xs: 2.5, md: 3.5 }}>
      {/* Mobile-compact, desktop-clear intro */}
      <Box sx={{ maxWidth: 680 }}>
        <Typography variant="h1" component="h1" color="text.primary">
          An tâm trước mỗi giao dịch.
        </Typography>
        <Typography
          variant="body1"
          color="text.secondary"
          sx={{ mt: 1, fontSize: { xs: '0.96rem', sm: '1.05rem' } }}
        >
          Kiểm tra tin nhắn và yêu cầu chuyển tiền đáng ngờ với sự hỗ trợ của AI.
        </Typography>
      </Box>

      <Grid container spacing={3} alignItems="flex-start">
        <Grid size={{ xs: 12, md: 7.5 }}>
          <Paper component="form" onSubmit={onSubmit} sx={{ p: { xs: 2.25, sm: 3.25 } }}>
            <Stack spacing={2.25}>
              <Stack direction="row" justifyContent="space-between" alignItems="center" gap={1} flexWrap="wrap">
                <Typography variant="h3" component="h2" color="text.primary">
                  Bạn nhận được tin nhắn đáng ngờ?
                </Typography>
                {effectiveMode === 'text' && (
                  <Typography
                    variant="caption"
                    color={overLimit ? 'error.main' : 'text.secondary'}
                    sx={{ fontWeight: 700 }}
                  >
                    {charCount.toLocaleString('vi-VN')} / {MAX_PROTECT_TEXT_LENGTH.toLocaleString('vi-VN')}
                  </Typography>
                )}
              </Stack>

              {imageEnabled && (
                <Tabs
                  value={effectiveMode}
                  onChange={(_, val: ProtectInputMode) => onModeChange?.(val)}
                  aria-label="Chọn cách nhập nội dung kiểm tra"
                  sx={{ borderBottom: '1px solid #E5E7EB', minHeight: 40 }}
                >
                  <Tab
                    value="text"
                    icon={<TextSnippetOutlinedIcon fontSize="small" />}
                    iconPosition="start"
                    label="Văn bản"
                    sx={{ minHeight: 40, textTransform: 'none', fontWeight: 700 }}
                  />
                  <Tab
                    value="image"
                    icon={<ImageOutlinedIcon fontSize="small" />}
                    iconPosition="start"
                    label="Hình ảnh"
                    sx={{ minHeight: 40, textTransform: 'none', fontWeight: 700 }}
                  />
                </Tabs>
              )}

              {effectiveMode === 'image' ? (
                extractedText !== null ? (
                  <ExtractedTextReview
                    text={extractedText}
                    warnings={extractedWarnings}
                    truncated={extractedTruncated}
                    submitting={submitting}
                    validationError={validationError}
                    onChangeText={(val) => onChangeExtractedText?.(val)}
                    onResetImage={() => onResetExtractedReview?.()}
                    onAnalyzeReviewedText={() => onSubmitExtractedText?.()}
                  />
                ) : (
                  <ImageInput
                    selectedFile={selectedImageFile}
                    previewUrl={imagePreviewUrl}
                    syntheticConfirmed={imageConsentChecked}
                    extracting={extractingImage}
                    validationError={validationError}
                    disabled={disabled}
                    onSelectFile={(f) => onSelectImageFile?.(f)}
                    onRemoveFile={() => onRemoveImageFile?.()}
                    onConfirmChange={(c) => onImageConsentChange?.(c)}
                    onClientError={(m) => onImageClientError?.(m)}
                    onExtract={() => onExtractImageText?.()}
                  />
                )
              ) : (
                <>
                  <Box>
                <Stack direction="row" justifyContent="space-between" alignItems="center" sx={{ mb: 0.75 }}>
                  <Typography
                    component="label"
                    htmlFor="protect-message-input"
                    variant="body2"
                    sx={{ fontWeight: 700, color: 'text.primary' }}
                  >
                    Tin nhắn cần kiểm tra
                  </Typography>
                  <Typography variant="caption" color="primary.main" sx={{ fontWeight: 700 }}>
                    Dữ liệu giả lập
                  </Typography>
                </Stack>
                <TextField
                  id="protect-message-input"
                  multiline
                  minRows={4}
                  maxRows={10}
                  fullWidth
                  disabled={submitting || disabled}
                  value={text}
                  onChange={(e) => onTextChange(e.target.value)}
                  error={overLimit}
                  placeholder="Dán nội dung tin nhắn hoặc mô tả tình huống của bạn tại đây..."
                  inputProps={{
                    'aria-label': 'Tin nhắn cần kiểm tra',
                  }}
                />
              </Box>

              <Box
                sx={{
                  p: 1.5,
                  borderRadius: 3,
                  bgcolor: '#F8F9FC',
                  border: '1px solid',
                  borderColor: validationError && !consentChecked ? 'error.main' : '#E5E7EB',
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
                      Tôi xác nhận chỉ sử dụng dữ liệu giả lập hoặc đã ẩn danh phù hợp.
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

              <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.25} alignItems="stretch">
                <Button
                  type="submit"
                  variant="contained"
                  size="large"
                  fullWidth
                  disabled={submitting || disabled}
                  startIcon={<AutoAwesomeRoundedIcon />}
                  sx={{ minHeight: 48, fontSize: '1rem' }}
                >
                  Kiểm tra với AI
                </Button>
                {text.length > 0 && (
                  <Button
                    type="button"
                    variant="outlined"
                    color="inherit"
                    disabled={submitting}
                    startIcon={<DeleteOutlineRoundedIcon />}
                    onClick={onClear}
                    sx={{ borderColor: '#E5E7EB', color: 'text.secondary', flexShrink: 0 }}
                  >
                    Xóa nội dung
                  </Button>
                )}
              </Stack>

              <Box sx={{ pt: 0.5 }}>
                <Typography
                  variant="caption"
                  color="text.secondary"
                  sx={{ display: 'block', mb: 1, fontWeight: 700 }}
                >
                  Thử một tình huống mẫu
                </Typography>
                <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
                  {PROTECT_SCENARIOS.map((scenario) => (
                    <Button
                      key={scenario.id}
                      type="button"
                      size="small"
                      variant="outlined"
                      disabled={submitting || disabled}
                      onClick={() => onSelectScenario(scenario.text)}
                      sx={{
                        minHeight: 40,
                        borderRadius: 999,
                        borderColor: '#E5E7EB',
                        bgcolor: '#F8F9FC',
                        color: '#334155',
                        fontWeight: 600,
                        fontSize: '0.84rem',
                        '&:hover': {
                          bgcolor: '#F5F3FF',
                          borderColor: '#C4B5FD',
                          color: '#4C1D95',
                        },
                      }}
                    >
                      {scenario.label}
                    </Button>
                  ))}
                </Stack>
              </Box>
                </>
              )}
            </Stack>
          </Paper>
        </Grid>

        {/* Desktop supporting guidance card — stays secondary below input on mobile */}
        <Grid size={{ xs: 12, md: 4.5 }}>
          <Paper
            sx={{
              p: { xs: 2.25, sm: 3 },
              bgcolor: '#F5F3FF',
              borderColor: '#E9D5FF',
            }}
          >
            <Stack spacing={2}>
              <Stack direction="row" spacing={1.75} alignItems="center">
                <ProtectShieldIllustration size={60} />
                <Box>
                  <Typography variant="subtitle1" sx={{ fontWeight: 800, color: '#4C1D95' }}>
                    Trợ lý rà soát trước giao dịch
                  </Typography>
                  <Typography variant="caption" color="text.secondary">
                    Dễ hiểu trong vài giây, không cần kiến thức kỹ thuật
                  </Typography>
                </Box>
              </Stack>

              <Stack spacing={1.25}>
                {[
                  'Chỉ ra cụm từ đáng ngờ dựa trên chính văn bản bạn gửi.',
                  'Đưa ra 2–3 việc cần làm ngay trước khi bấm chuyển tiền.',
                  'Tự động che bớt số tài khoản, số điện thoại nhạy cảm trước khi lưu.',
                ].map((line, i) => (
                  <Stack key={i} direction="row" spacing={1} alignItems="flex-start">
                    <CheckCircleOutlineRoundedIcon
                      fontSize="small"
                      sx={{ color: 'primary.main', mt: 0.25, flexShrink: 0 }}
                    />
                    <Typography variant="body2" color="text.primary">
                      {line}
                    </Typography>
                  </Stack>
                ))}
              </Stack>

              <Stack
                direction="row"
                spacing={1}
                alignItems="flex-start"
                sx={{
                  p: 1.25,
                  borderRadius: 2,
                  bgcolor: '#FFFFFF',
                  border: '1px solid #E5E7EB',
                }}
              >
                <LockOutlinedIcon fontSize="small" sx={{ color: 'text.secondary', mt: 0.2 }} />
                <Typography variant="caption" color="text.secondary" sx={{ lineHeight: 1.5 }}>
                  Phiên bản demo. Không nhập OTP, mật khẩu hoặc thông tin tài chính cá nhân thật.
                </Typography>
              </Stack>
            </Stack>
          </Paper>
        </Grid>
      </Grid>
    </Stack>
  );
}
