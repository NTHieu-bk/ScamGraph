import { Box, Container, Typography } from '@mui/material';

export function ProtectFooter() {
  return (
    <Box
      component="footer"
      sx={{
        mt: 'auto',
        py: 2.5,
        borderTop: '1px solid #E5E7EB',
        bgcolor: '#FFFFFF',
      }}
    >
      <Container maxWidth="lg">
        <Typography
          variant="caption"
          color="text.secondary"
          sx={{ display: 'block', textAlign: 'center', lineHeight: 1.6 }}
        >
          Phiên bản demo nghiên cứu ScamGraph Protect · Chỉ sử dụng dữ liệu giả lập hoặc đã ẩn danh; không nhập mật khẩu, số thẻ thật hay mã OTP.
        </Typography>
      </Container>
    </Box>
  );
}
