import React, { useRef, useState } from 'react';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  FormControlLabel,
  IconButton,
  InputBase,
  Paper,
  Stack,
  Tooltip,
  Typography,
} from '@mui/material';
import AttachFileRoundedIcon from '@mui/icons-material/AttachFileRounded';
import AddPhotoAlternateOutlinedIcon from '@mui/icons-material/AddPhotoAlternateOutlined';
import AutoAwesomeRoundedIcon from '@mui/icons-material/AutoAwesomeRounded';
import CloseRoundedIcon from '@mui/icons-material/CloseRounded';
import ExploreOutlinedIcon from '@mui/icons-material/ExploreOutlined';
import SwapHorizRoundedIcon from '@mui/icons-material/SwapHorizRounded';
import {
  MAX_PROTECT_TEXT_LENGTH,
  PROTECT_SCENARIOS,
  validateImageAttachment,
} from './protectUtils';

interface UnifiedProtectComposerProps {
  imageEnabled: boolean;
  text: string;
  selectedImageFile: File | null;
  imagePreviewUrl: string | null;
  consentChecked: boolean;
  validationError: string | null;
  requestErrorMessage: string | null;
  submitting: boolean;
  disabled?: boolean;
  showGuidedAction?: boolean;
  guidedStarting?: boolean;
  onTextChange: (value: string) => void;
  onSelectImageFile: (file: File) => void;
  onRemoveImageFile: () => void;
  onImageClientError: (message: string) => void;
  onConsentChange: (checked: boolean) => void;
  onSelectScenario: (scenarioText: string) => void;
  onClear: () => void;
  onSubmit: (e: React.FormEvent) => void;
  onStartGuidedDemo?: () => void;
}

function formatImageMeta(file: File): string {
  const kb = Math.max(0.1, file.size / 1024);
  const sizeLabel = kb >= 1024 ? `${(kb / 1024).toFixed(2)} MB` : `${kb.toFixed(1)} KB`;
  const typeLabel =
    file.type.toLowerCase().includes('png') || file.name.toLowerCase().endsWith('.png')
      ? 'PNG'
      : 'JPEG';
  return `${typeLabel} · ${sizeLabel}`;
}

export function UnifiedProtectComposer({
  imageEnabled,
  text,
  selectedImageFile,
  imagePreviewUrl,
  consentChecked,
  validationError,
  requestErrorMessage,
  submitting,
  disabled = false,
  showGuidedAction = false,
  guidedStarting = false,
  onTextChange,
  onSelectImageFile,
  onRemoveImageFile,
  onImageClientError,
  onConsentChange,
  onSelectScenario,
  onClear,
  onSubmit,
  onStartGuidedDemo,
}: UnifiedProtectComposerProps) {
  const fileInputRef = useRef<HTMLInputElement | null>(null);
  const dragDepthRef = useRef(0);
  const [isDragOver, setIsDragOver] = useState(false);

  const charCount = text.length;
  const overLimit = charCount > MAX_PROTECT_TEXT_LENGTH;
  const hasImage = Boolean(imageEnabled && selectedImageFile && imagePreviewUrl);
  const hasAnyContent = text.length > 0 || Boolean(selectedImageFile);
  const effectiveError = validationError ?? requestErrorMessage;

  const processCandidateFile = (file: File | null | undefined) => {
    if (!imageEnabled || submitting || disabled) return;
    const check = validateImageAttachment(file);
    if (!check.valid) {
      onImageClientError(check.message);
      return;
    }
    onSelectImageFile(check.file);
  };

  const handleFileChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file) return;
    processCandidateFile(file);
  };

  const handleOpenFilePicker = () => {
    if (!imageEnabled || submitting || disabled) return;
    fileInputRef.current?.click();
  };

  const handlePaste = (e: React.ClipboardEvent) => {
    if (!imageEnabled || submitting || disabled) return;
    const clipboardItems = e.clipboardData?.items;
    if (clipboardItems && clipboardItems.length > 0) {
      for (const item of Array.from(clipboardItems)) {
        if (item.kind === 'file') {
          const pastedFile = item.getAsFile();
          if (pastedFile) {
            e.preventDefault();
            processCandidateFile(pastedFile);
            return;
          }
        }
      }
    }
    const clipboardFiles = e.clipboardData?.files;
    if (clipboardFiles && clipboardFiles.length > 0) {
      e.preventDefault();
      processCandidateFile(clipboardFiles[0]);
    }
  };

  const handleDragEnter = (e: React.DragEvent) => {
    if (!imageEnabled || submitting || disabled) return;
    e.preventDefault();
    dragDepthRef.current += 1;
    setIsDragOver(true);
  };

  const handleDragOver = (e: React.DragEvent) => {
    if (!imageEnabled || submitting || disabled) return;
    e.preventDefault();
    if (e.dataTransfer) {
      e.dataTransfer.dropEffect = 'copy';
    }
    if (!isDragOver) {
      setIsDragOver(true);
    }
  };

  const handleDragLeave = (e: React.DragEvent) => {
    if (!imageEnabled) return;
    e.preventDefault();
    dragDepthRef.current = Math.max(0, dragDepthRef.current - 1);
    if (dragDepthRef.current === 0) {
      setIsDragOver(false);
    }
  };

  const handleDrop = (e: React.DragEvent) => {
    if (!imageEnabled || submitting || disabled) return;
    e.preventDefault();
    dragDepthRef.current = 0;
    setIsDragOver(false);
    const files = e.dataTransfer?.files;
    if (!files || files.length === 0) return;
    if (files.length > 1) {
      onImageClientError('Mỗi lượt chỉ hỗ trợ đính kèm 1 ảnh PNG hoặc JPEG. Vui lòng chọn một ảnh.');
      return;
    }
    processCandidateFile(files[0]);
  };

  const handleKeyDown = (e: React.KeyboardEvent<HTMLTextAreaElement | HTMLInputElement>) => {
    if ((e.ctrlKey || e.metaKey) && e.key === 'Enter' && !submitting && !disabled) {
      e.preventDefault();
      const form = e.currentTarget.closest('form');
      if (form) {
        form.requestSubmit();
      }
    }
  };

  return (
    <Box sx={{ maxWidth: 760, width: '100%', mx: 'auto', alignSelf: 'center' }}>
      <Stack spacing={{ xs: 2.5, sm: 3 }} useFlexGap>
        {/* Calm, focused consumer intro */}
        <Box sx={{ textAlign: { xs: 'left', sm: 'center' }, pt: { xs: 0.5, sm: 2 } }}>
          <Typography variant="h1" component="h1" color="text.primary" sx={{ textWrap: 'balance' }}>
            An tâm trước mỗi giao dịch.
          </Typography>
          <Typography
            variant="body1"
            color="text.secondary"
            sx={{
              mt: 1,
              maxWidth: 600,
              mx: { sm: 'auto' },
              fontSize: { xs: '0.95rem', sm: '1.03rem' },
              textWrap: 'balance',
            }}
          >
            {imageEnabled
              ? 'Dán tin nhắn, mô tả tình huống hoặc gửi ảnh chụp màn hình để AI kiểm tra dấu hiệu lừa đảo.'
              : 'Dán tin nhắn hoặc mô tả tình huống để AI kiểm tra dấu hiệu lừa đảo trước khi chuyển tiền.'}
          </Typography>
        </Box>

        {/* Single Unified Multimodal AI Composer */}
        <Box component="form" onSubmit={onSubmit} noValidate>
          <Stack spacing={1.75}>
            <Paper
              data-testid="unified-protect-composer"
              onDragEnter={handleDragEnter}
              onDragOver={handleDragOver}
              onDragLeave={handleDragLeave}
              onDrop={handleDrop}
              onPaste={handlePaste}
              sx={{
                position: 'relative',
                bgcolor: isDragOver ? '#F5F3FF' : '#FFFFFF',
                borderRadius: '20px',
                border: isDragOver
                  ? '1.5px dashed #6D28D9'
                  : overLimit
                    ? '1.5px solid #DC2626'
                    : '1.5px solid #E2E8F0',
                boxShadow: '0 8px 28px rgba(15, 23, 42, 0.06)',
                transition: 'border-color 160ms ease, background-color 160ms ease, box-shadow 160ms ease',
                '&:focus-within': {
                  borderColor: overLimit ? '#DC2626' : '#6D28D9',
                  boxShadow: overLimit
                    ? '0 0 0 3px rgba(220, 38, 38, 0.10)'
                    : '0 0 0 3px rgba(109, 40, 217, 0.11), 0 10px 30px rgba(15, 23, 42, 0.06)',
                },
                overflow: 'hidden',
              }}
            >
              {imageEnabled && (
                <input
                  ref={fileInputRef}
                  type="file"
                  accept=".png,.jpg,.jpeg,image/png,image/jpeg"
                  hidden
                  data-testid="protect-image-file-input"
                  onChange={handleFileChange}
                />
              )}

              {/* Visible drag-over feedback overlay */}
              {isDragOver && imageEnabled && (
                <Box
                  data-testid="composer-drag-overlay"
                  sx={{
                    position: 'absolute',
                    inset: 0,
                    zIndex: 4,
                    bgcolor: 'rgba(245, 243, 255, 0.94)',
                    display: 'flex',
                    flexDirection: 'column',
                    alignItems: 'center',
                    justifyContent: 'center',
                    gap: 1,
                    p: 2,
                    pointerEvents: 'none',
                  }}
                >
                  <AddPhotoAlternateOutlinedIcon sx={{ fontSize: 36, color: '#6D28D9' }} />
                  <Typography variant="subtitle1" sx={{ fontWeight: 700, color: '#4C1D95' }}>
                    Thả ảnh PNG hoặc JPEG vào đây
                  </Typography>
                  <Typography variant="caption" color="text.secondary">
                    Tối đa 1 ảnh · 2 MB · Chỉ gửi AI khi bạn bấm Kiểm tra
                  </Typography>
                </Box>
              )}

              {/* Inline Image Attachment Preview inside the composer container */}
              {hasImage && selectedImageFile && imagePreviewUrl && (
                <Box
                  data-testid="composer-image-preview"
                  sx={{
                    px: { xs: 1.75, sm: 2.25 },
                    pt: { xs: 1.75, sm: 2 },
                    pb: 0.5,
                  }}
                >
                  <Stack
                    direction="row"
                    spacing={1.5}
                    alignItems="center"
                    sx={{
                      p: 1.15,
                      borderRadius: '14px',
                      bgcolor: '#F8F9FC',
                      border: '1px solid #E5E7EB',
                      maxWidth: '100%',
                    }}
                  >
                    <Box
                      component="img"
                      src={imagePreviewUrl}
                      alt="Xem trước ảnh đính kèm"
                      sx={{
                        width: 60,
                        height: 60,
                        borderRadius: '10px',
                        objectFit: 'cover',
                        border: '1px solid #E2E8F0',
                        bgcolor: '#FFFFFF',
                        flexShrink: 0,
                      }}
                    />

                    <Box sx={{ minWidth: 0, flex: 1 }}>
                      <Typography
                        variant="body2"
                        sx={{
                          fontWeight: 700,
                          color: 'text.primary',
                          overflow: 'hidden',
                          textOverflow: 'ellipsis',
                          whiteSpace: 'nowrap',
                        }}
                      >
                        {selectedImageFile.name || 'Ảnh chụp màn hình'}
                      </Typography>
                      <Typography variant="caption" color="text.secondary" sx={{ display: 'block' }}>
                        {formatImageMeta(selectedImageFile)} · Không lưu ảnh gốc
                      </Typography>
                    </Box>

                    <Stack direction="row" spacing={0.5} alignItems="center" sx={{ flexShrink: 0 }}>
                      <Tooltip title="Thay ảnh khác">
                        <Button
                          type="button"
                          size="small"
                          variant="text"
                          disabled={submitting || disabled}
                          startIcon={<SwapHorizRoundedIcon fontSize="small" />}
                          onClick={handleOpenFilePicker}
                          aria-label="Thay ảnh đính kèm"
                          sx={{
                            minHeight: 36,
                            minWidth: 'auto',
                            px: 1,
                            color: '#4C1D95',
                            fontSize: '0.8rem',
                            fontWeight: 700,
                          }}
                        >
                          <Box component="span" sx={{ display: { xs: 'none', sm: 'inline' } }}>
                            Thay ảnh
                          </Box>
                        </Button>
                      </Tooltip>
                      <Tooltip title="Xóa ảnh đính kèm">
                        <IconButton
                          type="button"
                          size="small"
                          disabled={submitting || disabled}
                          onClick={onRemoveImageFile}
                          aria-label="Xóa ảnh đính kèm"
                          sx={{
                            minWidth: 36,
                            minHeight: 36,
                            color: '#64748B',
                            '&:hover': { color: '#DC2626', bgcolor: '#FEF2F2' },
                          }}
                        >
                          <CloseRoundedIcon fontSize="small" />
                        </IconButton>
                      </Tooltip>
                    </Stack>
                  </Stack>
                </Box>
              )}

              {/* Auto-expanding Textarea */}
              <Box sx={{ px: { xs: 1.75, sm: 2.25 }, pt: hasImage ? 1 : { xs: 1.75, sm: 2.25 }, pb: 1.25 }}>
                <InputBase
                  id="protect-message-input"
                  multiline
                  minRows={3}
                  maxRows={10}
                  fullWidth
                  disabled={submitting || disabled}
                  value={text}
                  onChange={(e) => onTextChange(e.target.value)}
                  onKeyDown={handleKeyDown}
                  placeholder={
                    imageEnabled
                      ? 'Dán tin nhắn, mô tả tình huống hoặc gửi ảnh chụp màn hình...'
                      : 'Dán tin nhắn hoặc mô tả tình huống cần kiểm tra...'
                  }
                  inputProps={{
                    'aria-label': 'Tin nhắn hoặc mô tả tình huống cần kiểm tra',
                  }}
                  sx={{
                    fontSize: '1rem',
                    lineHeight: 1.6,
                    color: 'text.primary',
                    '& textarea::placeholder': {
                      color: '#64748B',
                      opacity: 1,
                    },
                  }}
                />
              </Box>

              {/* Minimal Bottom Action Bar: Attachment bottom-left, single AI Send bottom-right */}
              <Stack
                direction="row"
                alignItems="center"
                justifyContent="space-between"
                spacing={1}
                sx={{
                  px: { xs: 1.25, sm: 1.75 },
                  py: 1,
                  borderTop: '1px solid #F1F5F9',
                }}
              >
                <Stack direction="row" spacing={0.75} alignItems="center" sx={{ minWidth: 0 }}>
                  {imageEnabled && (
                    <Tooltip title="Đính kèm ảnh chụp màn hình (PNG/JPEG, tối đa 2 MB)">
                      <span>
                        <IconButton
                          type="button"
                          disabled={submitting || disabled}
                          onClick={handleOpenFilePicker}
                          aria-label="Đính kèm ảnh chụp màn hình"
                          data-testid="composer-attach-button"
                          sx={{
                            minWidth: 44,
                            minHeight: 44,
                            borderRadius: '12px',
                            color: hasImage ? '#6D28D9' : '#475569',
                            bgcolor: hasImage ? '#F5F3FF' : 'transparent',
                            '&:hover': {
                              bgcolor: '#F5F3FF',
                              color: '#6D28D9',
                            },
                          }}
                        >
                          <AttachFileRoundedIcon fontSize="small" />
                        </IconButton>
                      </span>
                    </Tooltip>
                  )}

                  <Typography
                    variant="caption"
                    data-testid="composer-char-counter"
                    color={overLimit ? 'error.main' : 'text.secondary'}
                    sx={{
                      fontWeight: 600,
                      fontVariantNumeric: 'tabular-nums',
                      whiteSpace: 'nowrap',
                      px: 0.5,
                    }}
                  >
                    {charCount.toLocaleString('vi-VN')} / {MAX_PROTECT_TEXT_LENGTH.toLocaleString('vi-VN')}
                  </Typography>

                  {hasAnyContent && (
                    <Button
                      type="button"
                      size="small"
                      variant="text"
                      disabled={submitting}
                      onClick={onClear}
                      sx={{
                        minHeight: 36,
                        minWidth: 'auto',
                        px: 1,
                        color: 'text.secondary',
                        fontSize: '0.82rem',
                        fontWeight: 600,
                      }}
                    >
                      Xóa
                    </Button>
                  )}
                </Stack>

                <Button
                  type="submit"
                  variant="contained"
                  color="primary"
                  disabled={submitting || disabled}
                  startIcon={<AutoAwesomeRoundedIcon fontSize="small" />}
                  data-testid="composer-submit-button"
                  sx={{
                    minHeight: 44,
                    px: { xs: 2, sm: 2.5 },
                    borderRadius: '12px',
                    fontSize: '0.94rem',
                    fontWeight: 700,
                    flexShrink: 0,
                  }}
                >
                  Kiểm tra với AI
                </Button>
              </Stack>
            </Paper>

            {/* Explicit single-submit synthetic-data authorization */}
            <Box
              sx={{
                px: 1.5,
                py: 1.15,
                borderRadius: '14px',
                bgcolor: '#FFFFFF',
                border: '1px solid',
                borderColor: validationError && !consentChecked ? 'error.main' : '#E5E7EB',
              }}
            >
              <FormControlLabel
                control={
                  <Checkbox
                    size="small"
                    checked={consentChecked}
                    disabled={submitting || disabled}
                    onChange={(e) => onConsentChange(e.target.checked)}
                    inputProps={{ 'aria-required': 'true' }}
                    sx={{ mt: -0.25 }}
                  />
                }
                label={
                  <Stack spacing={0.25}>
                    <Typography variant="body2" color="text.primary" sx={{ fontSize: '0.89rem', lineHeight: 1.5 }}>
                      {hasImage
                        ? 'Tôi xác nhận nội dung văn bản và ảnh chỉ chứa dữ liệu giả lập (không có OTP, mật khẩu, số thẻ hay thông tin cá nhân thật) và đồng ý gửi tới nhà cung cấp AI bên ngoài để phân tích.'
                        : 'Tôi xác nhận chỉ sử dụng dữ liệu giả lập hoặc đã ẩn danh phù hợp (không nhập OTP, mật khẩu hay số thẻ thật) và đồng ý gửi văn bản tới nhà cung cấp AI bên ngoài để phân tích.'}
                    </Typography>
                    {hasImage && (
                      <Typography variant="caption" color="text.secondary" data-testid="composer-external-provider-notice">
                        Ảnh (đã xóa metadata EXIF) và nội dung văn bản chỉ được gửi trực tiếp tới nhà cung cấp AI bên ngoài sau khi bạn bấm Kiểm tra với AI; hệ thống không lưu ảnh gốc và không thể quét trước toàn bộ nội dung nhạy cảm bên trong hình ảnh trước khi gửi.
                      </Typography>
                    )}
                  </Stack>
                }
                sx={{ alignItems: 'flex-start', m: 0 }}
              />
            </Box>

            {effectiveError && (
              <Alert severity="error" role="alert">
                {effectiveError}
              </Alert>
            )}
          </Stack>
        </Box>

        {/* Quiet Quick Sample Prompts + Subtle Secondary Guided Demo Action */}
        <Stack spacing={1.75} alignItems={{ xs: 'flex-start', sm: 'center' }}>
          <Stack spacing={1} alignItems={{ xs: 'flex-start', sm: 'center' }} sx={{ width: '100%' }}>
            <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
              Thử một tình huống mẫu
            </Typography>
            <Stack
              direction="row"
              spacing={1}
              flexWrap="wrap"
              useFlexGap
              justifyContent={{ xs: 'flex-start', sm: 'center' }}
            >
              {PROTECT_SCENARIOS.map((scenario) => (
                <Button
                  key={scenario.id}
                  type="button"
                  size="small"
                  variant="outlined"
                  disabled={submitting || disabled}
                  onClick={() => onSelectScenario(scenario.text)}
                  sx={{
                    minHeight: 38,
                    borderRadius: 999,
                    borderColor: '#E2E8F0',
                    bgcolor: '#FFFFFF',
                    color: '#334155',
                    fontWeight: 600,
                    fontSize: '0.84rem',
                    px: 1.75,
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
          </Stack>

          {showGuidedAction && onStartGuidedDemo && (
            <Button
              type="button"
              size="small"
              variant="text"
              disabled={guidedStarting || submitting}
              startIcon={<ExploreOutlinedIcon fontSize="small" />}
              onClick={onStartGuidedDemo}
              data-testid="protect-guided-demo-link"
              sx={{
                color: '#4C1D95',
                fontWeight: 600,
                fontSize: '0.86rem',
                minHeight: 40,
                px: 1.5,
                '&:hover': { bgcolor: '#F5F3FF' },
              }}
            >
              {guidedStarting ? 'Đang mở vụ việc mẫu…' : 'Khám phá vụ việc mẫu'}
            </Button>
          )}
        </Stack>
      </Stack>
    </Box>
  );
}
