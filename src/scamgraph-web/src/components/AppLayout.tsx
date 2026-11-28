import React, { useState } from 'react';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Chip,
  Container,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  LinearProgress,
  Stack,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from '@mui/material';
import ShieldOutlinedIcon from '@mui/icons-material/ShieldOutlined';
import VerifiedUserOutlinedIcon from '@mui/icons-material/VerifiedUserOutlined';
import RestartAltRoundedIcon from '@mui/icons-material/RestartAltRounded';
import AssignmentOutlinedIcon from '@mui/icons-material/AssignmentOutlined';
import ManageSearchRoundedIcon from '@mui/icons-material/ManageSearchRounded';
import StyleOutlinedIcon from '@mui/icons-material/StyleOutlined';
import AutoAwesomeMotionOutlinedIcon from '@mui/icons-material/AutoAwesomeMotionOutlined';
import { Link as RouterLink, useLocation, useNavigate } from 'react-router-dom';
import { useSession } from '../context/SessionContext';
import type { UserRole } from '../api/types';

export function AppLayout({ children }: { children: React.ReactNode }) {
  const { session, loading, error, refreshSession, switchRole, resetWorkspace } = useSession();
  const location = useLocation();
  const navigate = useNavigate();

  const [switchingRole, setSwitchingRole] = useState(false);
  const [resetOpen, setResetOpen] = useState(false);
  const [seedFixtures, setSeedFixtures] = useState(true);
  const [resetting, setResetting] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);

  const handleRoleChange = async (_: React.MouseEvent<HTMLElement>, nextRole: UserRole | null) => {
    if (!nextRole || !session || nextRole === session.role) return;
    setSwitchingRole(true);
    setActionError(null);
    try {
      await switchRole(nextRole);
      if (nextRole === 'reporter' && location.pathname !== '/report' && location.pathname !== '/protect') {
        navigate('/report');
      }
    } catch (err) {
      setActionError(err instanceof Error ? err.message : 'Không thể chuyển vai trò.');
    } finally {
      setSwitchingRole(false);
    }
  };

  const handleConfirmReset = async () => {
    setResetting(true);
    setActionError(null);
    try {
      await resetWorkspace(seedFixtures);
      setResetOpen(false);
      navigate('/investigation');
    } catch (err) {
      setActionError(err instanceof Error ? err.message : 'Không thể đặt lại workspace.');
    } finally {
      setResetting(false);
    }
  };

  const protectEnabled = session?.features?.protectEnabled ?? true;
  const discoveryEnabled = session?.features?.discoveryEnabled ?? false;
  const navItems = [
    ...(protectEnabled
      ? [{ to: '/protect', label: 'Kiểm tra trước giao dịch', icon: <VerifiedUserOutlinedIcon fontSize="small" /> }]
      : []),
    { to: '/report', label: 'Tiếp nhận báo cáo', icon: <AssignmentOutlinedIcon fontSize="small" /> },
    ...(session?.role === 'analyst'
      ? [
          { to: '/investigation', label: 'Không gian điều tra', icon: <ManageSearchRoundedIcon fontSize="small" /> },
          ...(discoveryEnabled
            ? [{ to: '/discovery', label: 'Khám phá thủ đoạn mới', icon: <AutoAwesomeMotionOutlinedIcon fontSize="small" /> }]
            : []),
          { to: '/patterns', label: 'Tri thức Pattern Card', icon: <StyleOutlinedIcon fontSize="small" /> },
        ]
      : []),
  ];

  return (
    <Box sx={{ minHeight: '100vh', display: 'flex', flexDirection: 'column', bgcolor: 'background.default' }}>
      <Box
        component="header"
        sx={{
          bgcolor: '#FFFFFF',
          borderBottom: '1px solid #CBD5E1',
          position: 'sticky',
          top: 0,
          zIndex: 20,
        }}
      >
        <Container maxWidth="xl" sx={{ py: 1.25 }}>
          <Stack
            direction={{ xs: 'column', md: 'row' }}
            spacing={1.5}
            alignItems={{ xs: 'stretch', md: 'center' }}
            justifyContent="space-between"
          >
            <Stack direction="row" spacing={2} alignItems="center" flexWrap="wrap">
              <Stack direction="row" spacing={1} alignItems="center">
                <ShieldOutlinedIcon sx={{ color: '#1D4ED8', fontSize: 24 }} />
                <Box>
                  <Typography variant="subtitle1" sx={{ fontWeight: 700, lineHeight: 1.2, color: '#0F172A' }}>
                    ScamGraph V5
                  </Typography>
                  <Typography variant="caption" sx={{ color: '#475569', display: 'block' }}>
                    Adaptive AI Fraud Intelligence & Prevention
                  </Typography>
                </Box>
              </Stack>

              <Stack direction="row" spacing={0.5} flexWrap="wrap" useFlexGap component="nav" aria-label="Điều hướng chính">
                {navItems.map((item) => {
                  const active = location.pathname.startsWith(item.to);
                  return (
                    <Button
                      key={item.to}
                      component={RouterLink}
                      to={item.to}
                      size="small"
                      startIcon={item.icon}
                      sx={{
                        px: 1.1,
                        fontSize: '0.8125rem',
                        whiteSpace: 'nowrap',
                        color: active ? '#1D4ED8' : '#334155',
                        bgcolor: active ? '#EFF6FF' : 'transparent',
                        border: active ? '1px solid #BFDBFE' : '1px solid transparent',
                        '&:hover': { bgcolor: active ? '#DBEAFE' : '#F1F5F9' },
                      }}
                    >
                      {item.label}
                    </Button>
                  );
                })}
              </Stack>
            </Stack>

            {session && (
              <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap">
                <Chip
                  size="small"
                  className="sg-mono"
                  label={`${session.workspaceDisplayId} · Gen ${session.workspaceGeneration}`}
                  sx={{ bgcolor: '#F1F5F9', color: '#0F172A', border: '1px solid #CBD5E1' }}
                />
                <Chip
                  size="small"
                  label={session.aiMode === 'mock' ? 'AI: Mock kiểm thử' : 'AI: Live Provider'}
                  sx={{
                    bgcolor: session.aiMode === 'mock' ? '#FFFBEB' : '#F0FDF4',
                    color: session.aiMode === 'mock' ? '#92400E' : '#166534',
                    border: session.aiMode === 'mock' ? '1px solid #FDE68A' : '1px solid #BBF7D0',
                  }}
                />
                <ToggleButtonGroup
                  size="small"
                  exclusive
                  value={session.role}
                  onChange={handleRoleChange}
                  disabled={switchingRole}
                  aria-label="Chuyển vai trò demo"
                >
                  <ToggleButton value="reporter" sx={{ py: 0.4, px: 1.25, fontSize: '0.8rem', textTransform: 'none' }}>
                    Người báo cáo
                  </ToggleButton>
                  <ToggleButton value="analyst" sx={{ py: 0.4, px: 1.25, fontSize: '0.8rem', textTransform: 'none' }}>
                    Chuyên viên
                  </ToggleButton>
                </ToggleButtonGroup>

                {session.role === 'analyst' && (
                  <Button
                    size="small"
                    variant="outlined"
                    color="error"
                    startIcon={<RestartAltRoundedIcon fontSize="small" />}
                    onClick={() => setResetOpen(true)}
                  >
                    Đặt lại
                  </Button>
                )}
              </Stack>
            )}
          </Stack>
        </Container>
        {(loading || switchingRole || resetting) && <LinearProgress />}
      </Box>

      <Box sx={{ bgcolor: '#F1F5F9', borderBottom: '1px solid #CBD5E1', py: 0.75 }}>
        <Container maxWidth="xl">
          <Typography variant="caption" sx={{ color: '#334155', display: 'block' }}>
            <strong>Lưu ý môi trường Demo cô lập & Dữ liệu giả lập:</strong> Đây là phiên thử nghiệm cô lập theo trình duyệt (tự hết hạn sau 24 giờ); nút chuyển đổi <em>Người báo cáo / Chuyên viên</em> chỉ mô phỏng vai trò phục vụ giám khảo trải nghiệm quy trình V4, không phải cơ chế xác thực nhân sự thật. Chỉ nhập dữ liệu tổng hợp đã ẩn danh (
            <span className="sg-mono">DEMO_ACCOUNT_*</span>, <span className="sg-mono">DEMO_CONTACT_*</span>,{' '}
            <span className="sg-mono">*.invalid</span>); tuyệt đối không nhập họ tên thật, số thẻ, mật khẩu hay mã OTP.
          </Typography>
        </Container>
      </Box>

      <Container maxWidth="xl" component="main" sx={{ py: 2.5, flex: 1 }}>
        {error && (
          <Alert
            severity="error"
            sx={{ mb: 2 }}
            action={
              <Button color="inherit" size="small" onClick={() => void refreshSession()}>
                Thử kết nối lại
              </Button>
            }
          >
            {error}
          </Alert>
        )}

        {actionError && (
          <Alert severity="warning" sx={{ mb: 2 }} onClose={() => setActionError(null)}>
            {actionError}
          </Alert>
        )}

        {children}
      </Container>

      <Dialog open={resetOpen} onClose={() => !resetting && setResetOpen(false)} maxWidth="sm" fullWidth>
        <DialogTitle sx={{ fontWeight: 700 }}>Xác nhận đặt lại Workspace Demo</DialogTitle>
        <DialogContent dividers>
          <Typography variant="body2" sx={{ mb: 2, color: '#334155' }}>
            Thao tác này sẽ thu hồi workspace hiện tại, xóa toàn bộ báo cáo và Pattern Card thử nghiệm của phiên này, đồng thời khởi tạo một thế hệ workspace mới độc lập. Hạn mức ngân sách AI toàn cục trong ngày không bị xóa.
          </Typography>
          <FormControlLabel
            control={
              <Checkbox
                checked={seedFixtures}
                onChange={(e) => setSeedFixtures(e.target.checked)}
              />
            }
            label="Nạp sẵn 3 báo cáo giả lập mẫu để kiểm thử nhanh luồng điều tra"
          />
        </DialogContent>
        <DialogActions sx={{ px: 3, py: 1.5 }}>
          <Button onClick={() => setResetOpen(false)} disabled={resetting}>
            Hủy bỏ
          </Button>
          <Button variant="contained" color="error" onClick={() => void handleConfirmReset()} disabled={resetting}>
            {resetting ? 'Đang đặt lại…' : 'Xác nhận đặt lại'}
          </Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}
