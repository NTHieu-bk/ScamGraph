import React, { useRef } from 'react';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  FormControlLabel,
  LinearProgress,
  Stack,
  Typography,
} from '@mui/material';
import ImageOutlinedIcon from '@mui/icons-material/ImageOutlined';
import DeleteOutlineRoundedIcon from '@mui/icons-material/DeleteOutlineRounded';
import DocumentScannerOutlinedIcon from '@mui/icons-material/DocumentScannerOutlined';

export const MAX_UPLOAD_IMAGE_BYTES = 2 * 1024 * 1024;
const ACCEPTED_TYPES = new Set(['image/png', 'image/jpeg', 'image/jpg']);

interface ImageInputProps {
  selectedFile: File | null;
  previewUrl: string | null;
  syntheticConfirmed: boolean;
  extracting: boolean;
  validationError: string | null;
  disabled?: boolean;
  onSelectFile: (file: File) => void;
  onRemoveFile: () => void;
  onConfirmChange: (checked: boolean) => void;
  onClientError: (message: string) => void;
  onExtract: () => void;
}

export function ImageInput({
  selectedFile,
  previewUrl,
  syntheticConfirmed,
  extracting,
  validationError,
  disabled = false,
  onSelectFile,
  onRemoveFile,
  onConfirmChange,
  onClientError,
  onExtract,
}: ImageInputProps) {
  const fileInputRef = useRef<HTMLInputElement | null>(null);

  const handleCandidateFile = (file: File | null | undefined) => {
    if (!file) return;
    const typeLower = (file.type || '').toLowerCase();
    const nameLower = (file.name || '').toLowerCase();
    const hasAllowedExt = nameLower.endsWith('.png') || nameLower.endsWith('.jpg') || nameLower.endsWith('.jpeg');

    if (!ACCEPTED_TYPES.has(typeLower) && !hasAllowedExt) {
      onClientError('Chỉ hỗ trợ ảnh chụp màn hình PNG hoặc JPEG (.png, .jpg, .jpeg).');
      return;
    }
    if (file.size <= 0) {
      onClientError('Tệp ảnh rỗng. Vui lòng chọn ảnh khác.');
      return;
    }
    if (file.size > MAX_UPLOAD_IMAGE_BYTES) {
      onClientError('Ảnh vượt quá giới hạn 2 MB. Vui lòng chọn ảnh dung lượng nhỏ hơn.');
      return;
    }
    onSelectFile(file);
  };

  const handleFileChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = '';
    handleCandidateFile(file);
  };

  const handlePaste = (e: React.ClipboardEvent) => {
    if (extracting || disabled) return;
    const items = e.clipboardData?.items;
    if (!items) return;
    for (const item of items) {
      if (item.kind === 'file' && item.type.startsWith('image/')) {
        const pastedFile = item.getAsFile();
        if (pastedFile) {
          e.preventDefault();
          handleCandidateFile(pastedFile);
          return;
        }
      }
    }
  };

  return (
    <Stack spacing={2} onPaste={handlePaste}>
      <Box
        sx={{
          p: 2.25,
          borderRadius: 3,
          border: '1.5px dashed',
          borderColor: selectedFile ? '#8B5CF6' : '#CBD5E1',
          bgcolor: '#F8FAFC',
          textAlign: 'center',
        }}
      >
        <input
          ref={fileInputRef}
          type="file"
          accept=".png,.jpg,.jpeg,image/png,image/jpeg"
          hidden
          data-testid="protect-image-file-input"
          onChange={handleFileChange}
        />

        {!selectedFile || !previewUrl ? (
          <Stack spacing={1.25} alignItems="center">
            <ImageOutlinedIcon sx={{ fontSize: 36, color: '#6D28D9' }} />
            <Typography variant="subtitle2" sx={{ fontWeight: 700, color: '#0F172A' }}>
              Tải ảnh chụp đoạn hội thoại / tin nhắn đáng ngờ
            </Typography>
            <Typography variant="caption" color="text.secondary">
              Hỗ trợ PNG hoặc JPEG tĩnh, tối đa 2 MB (≤ 4096×4096 px). Bạn cũng có thể dán (Ctrl+V) ảnh trực tiếp.
            </Typography>
            <Button
              type="button"
              variant="outlined"
              disabled={extracting || disabled}
              onClick={() => fileInputRef.current?.click()}
              sx={{ borderColor: '#C4B5FD', color: '#5B21B6', fontWeight: 700, textTransform: 'none', minHeight: 40 }}
            >
              Chọn ảnh PNG / JPEG
            </Button>
          </Stack>
        ) : (
          <Stack spacing={1.5} alignItems="center">
            <Box
              component="img"
              src={previewUrl}
              alt="Xem trước ảnh chụp màn hình giả lập"
              sx={{
                maxHeight: 240,
                maxWidth: '100%',
                borderRadius: 2,
                border: '1px solid #E2E8F0',
                objectFit: 'contain',
                bgcolor: '#FFFFFF',
              }}
            />
            <Typography variant="caption" color="text.secondary">
              {(selectedFile.size / 1024).toFixed(1)} KB · {selectedFile.type || 'image'} · Hệ thống xóa EXIF trước khi gửi AI và không lưu ảnh gốc.
            </Typography>
            <Stack direction="row" spacing={1} flexWrap="wrap" justifyContent="center">
              <Button
                type="button"
                size="small"
                variant="outlined"
                disabled={extracting || disabled}
                onClick={() => fileInputRef.current?.click()}
                sx={{ textTransform: 'none' }}
              >
                Thay ảnh khác
              </Button>
              <Button
                type="button"
                size="small"
                variant="outlined"
                color="error"
                disabled={extracting || disabled}
                startIcon={<DeleteOutlineRoundedIcon fontSize="small" />}
                onClick={onRemoveFile}
                sx={{ textTransform: 'none' }}
              >
                Xóa ảnh
              </Button>
            </Stack>
          </Stack>
        )}
      </Box>

      <Box
        sx={{
          p: 1.5,
          borderRadius: 3,
          bgcolor: '#F8F9FC',
          border: '1px solid',
          borderColor: validationError && !syntheticConfirmed ? 'error.main' : '#E5E7EB',
        }}
      >
        <FormControlLabel
          control={
            <Checkbox
              checked={syntheticConfirmed}
              disabled={extracting || disabled}
              onChange={(e) => onConfirmChange(e.target.checked)}
              inputProps={{ 'aria-required': 'true' }}
            />
          }
          label={
            <Typography variant="body2" color="text.primary">
              Tôi xác nhận đây là ảnh dữ liệu giả lập; không chứa thông tin tài chính cá nhân thật, OTP, mật khẩu, số thẻ đầy đủ hay định danh nhạy cảm thật.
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

      {extracting && (
        <Box role="status" aria-live="polite">
          <LinearProgress sx={{ borderRadius: 1, mb: 0.75 }} />
          <Typography variant="caption" color="text.secondary">
            Đang đọc nội dung văn bản từ ảnh… Kết quả sẽ hiển thị để bạn kiểm tra và chỉnh sửa trước khi phân tích.
          </Typography>
        </Box>
      )}

      <Button
        type="button"
        variant="contained"
        size="large"
        fullWidth
        disabled={!selectedFile || extracting || disabled}
        startIcon={<DocumentScannerOutlinedIcon />}
        onClick={onExtract}
        sx={{ minHeight: 48, fontSize: '1rem' }}
      >
        {extracting ? 'Đang trích xuất văn bản…' : 'Trích xuất văn bản từ ảnh'}
      </Button>
    </Stack>
  );
}
