import React, { useState } from 'react';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  Drawer,
  FormControlLabel,
  IconButton,
  LinearProgress,
  List,
  ListItemButton,
  ListItemIcon,
  ListItemText,
  Popover,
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
import SpaceDashboardOutlinedIcon from '@mui/icons-material/SpaceDashboardOutlined';
import MenuRoundedIcon from '@mui/icons-material/MenuRounded';
import TuneOutlinedIcon from '@mui/icons-material/TuneOutlined';
import { Link as RouterLink, useLocation, useNavigate } from 'react-router-dom';
import { useSession } from '../context/SessionContext';
import { GuidedJourneyBar } from '../features/guided/GuidedJourneyBar';
import type { UserRole } from '../api/types';

const SIDEBAR_WIDTH = 248;

export function AppLayout({ children }: { children: React.ReactNode }) {
  const { session, loading, error, refreshSession, switchRole, resetWorkspace } = useSession();
  const location = useLocation();
  const navigate = useNavigate();

  const [switchingRole, setSwitchingRole] = useState(false);
  const [resetOpen, setResetOpen] = useState(false);
  const [seedFixtures, setSeedFixtures] = useState(true);
  const [resetting, setResetting] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const [mobileNavOpen, setMobileNavOpen] = useState(false);
  const [demoAnchor, setDemoAnchor] = useState<HTMLElement | null>(null);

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
      navigate(dashboardEnabled ? '/workspace' : '/investigation');
    } catch (err) {
      setActionError(err instanceof Error ? err.message : 'Không thể đặt lại workspace.');
    } finally {
      setResetting(false);
    }
  };

  const protectEnabled = session?.features?.protectEnabled ?? true;
  const discoveryEnabled = session?.features?.discoveryEnabled ?? false;
  const dashboardEnabled = session?.features?.dashboardEnabled ?? false;
  const isAnalyst = session?.role === 'analyst';

  const navItems = [
    ...(isAnalyst && dashboardEnabled
      ? [{ to: '/workspace', label: 'Tổng quan', icon: <SpaceDashboardOutlinedIcon fontSize="small" /> }]
      : []),
    ...(isAnalyst && discoveryEnabled
      ? [{ to: '/discovery', label: 'Khám phá thủ đoạn mới', icon: <AutoAwesomeMotionOutlinedIcon fontSize="small" /> }]
      : []),
    { to: '/report', label: 'Tiếp nhận báo cáo', icon: <AssignmentOutlinedIcon fontSize="small" /> },
    ...(isAnalyst
      ? [
          { to: '/investigation', label: 'Không gian điều tra', icon: <ManageSearchRoundedIcon fontSize="small" /> },
          { to: '/patterns', label: 'Kho tri thức', icon: <StyleOutlinedIcon fontSize="small" /> },
        ]
      : []),
  ];

  const sidebarContent = (
    <Box
      sx={{
        height: '100%',
        display: 'flex',
        flexDirection: 'column',
        bgcolor: '#FFFFFF',
        borderRight: '1px solid #E2E8F0',
      }}
    >
      <Box sx={{ px: 2.25, py: 2, borderBottom: '1px solid #F1F5F9' }}>
        <Stack direction="row" spacing={1.25} alignItems="center">
          <Box
            sx={{
              width: 34,
              height: 34,
              borderRadius: 2,
              bgcolor: '#6D28D9',
              color: '#FFFFFF',
              display: 'flex',
              alignItems: 'center',
              justifyContent: 'center',
            }}
          >
            <ShieldOutlinedIcon fontSize="small" />
          </Box>
          <Box>
            <Typography variant="subtitle1" sx={{ fontWeight: 800, lineHeight: 1.15, color: '#0F172A' }}>
              ScamGraph
            </Typography>
            <Typography
              variant="caption"
              sx={{
                color: '#6D28D9',
                fontWeight: 700,
                letterSpacing: '0.08em',
                fontSize: '0.68rem',
              }}
            >
              {isAnalyst ? 'WORKSPACE' : 'DEMO PORTAL'}
            </Typography>
          </Box>
        </Stack>
      </Box>

      <List component="nav" aria-label="Điều hướng chính" sx={{ px: 1.25, py: 1.5, flex: 1 }}>
        {navItems.map((item) => {
          const active = location.pathname.startsWith(item.to);
          return (
            <ListItemButton
              key={item.to}
              component={RouterLink}
              to={item.to}
              onClick={() => setMobileNavOpen(false)}
              sx={{
                borderRadius: 2,
                mb: 0.5,
                py: 0.9,
                px: 1.25,
                bgcolor: active ? '#F5F3FF' : 'transparent',
                color: active ? '#6D28D9' : '#334155',
                border: active ? '1px solid #DDD6FE' : '1px solid transparent',
                '&:hover': {
                  bgcolor: active ? '#EDE9FE' : '#F8FAFC',
                },
              }}
            >
              <ListItemIcon sx={{ minWidth: 34, color: active ? '#6D28D9' : '#64748B' }}>
                {item.icon}
              </ListItemIcon>
              <ListItemText
                primary={item.label}
                primaryTypographyProps={{
                  variant: 'body2',
                  sx: { fontWeight: active ? 700 : 500 },
                }}
              />
            </ListItemButton>
          );
        })}
      </List>

      <Divider />

      <Box sx={{ p: 1.25 }}>
        {protectEnabled && (
          <ListItemButton
            component={RouterLink}
            to="/protect"
            onClick={() => setMobileNavOpen(false)}
            sx={{
              borderRadius: 2,
              py: 0.9,
              px: 1.25,
              color: '#334155',
              '&:hover': { bgcolor: '#F5F3FF', color: '#6D28D9' },
            }}
          >
            <ListItemIcon sx={{ minWidth: 34, color: '#6D28D9' }}>
              <VerifiedUserOutlinedIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText
              primary="Kiểm tra trước giao dịch"
              secondary="ScamGraph Protect"
              primaryTypographyProps={{ variant: 'body2', sx: { fontWeight: 600 } }}
              secondaryTypographyProps={{ variant: 'caption' }}
            />
          </ListItemButton>
        )}

        <Button
          fullWidth
          size="small"
          color="inherit"
          startIcon={<TuneOutlinedIcon fontSize="small" />}
          onClick={(e) => setDemoAnchor(e.currentTarget)}
          sx={{
            mt: 0.75,
            justifyContent: 'flex-start',
            px: 1.5,
            color: '#475569',
            bgcolor: '#F8FAFC',
            border: '1px solid #E2E8F0',
          }}
        >
          Thông tin Demo & AI
        </Button>
      </Box>
    </Box>
  );

  return (
    <Box sx={{ minHeight: '100vh', display: 'flex', bgcolor: 'background.default' }}>
      {/* Desktop persistent left Sidebar */}
      <Box
        sx={{
          width: { md: SIDEBAR_WIDTH },
          flexShrink: { md: 0 },
          display: { xs: 'none', md: 'block' },
        }}
      >
        <Box sx={{ position: 'sticky', top: 0, height: '100vh', width: SIDEBAR_WIDTH }}>
          {sidebarContent}
        </Box>
      </Box>

      {/* Mobile Drawer navigation */}
      <Drawer
        anchor="left"
        open={mobileNavOpen}
        onClose={() => setMobileNavOpen(false)}
        sx={{ display: { xs: 'block', md: 'none' } }}
        PaperProps={{ sx: { width: SIDEBAR_WIDTH } }}
      >
        {sidebarContent}
      </Drawer>

      {/* Right Main Area */}
      <Box sx={{ flex: 1, minWidth: 0, display: 'flex', flexDirection: 'column' }}>
        <Box
          component="header"
          sx={{
            bgcolor: '#FFFFFF',
            borderBottom: '1px solid #E2E8F0',
            position: 'sticky',
            top: 0,
            zIndex: 20,
          }}
        >
          <Stack
            direction="row"
            spacing={1}
            alignItems="center"
            justifyContent="space-between"
            flexWrap="wrap"
            useFlexGap
            sx={{ px: { xs: 1.5, sm: 3 }, minHeight: 58, py: 0.75 }}
          >
            <Stack direction="row" spacing={1} alignItems="center">
              <IconButton
                aria-label="Mở menu điều hướng"
                onClick={() => setMobileNavOpen(true)}
                size="small"
                sx={{ display: { xs: 'inline-flex', md: 'none' }, border: '1px solid #E2E8F0' }}
              >
                <MenuRoundedIcon fontSize="small" />
              </IconButton>

              <Typography variant="subtitle2" sx={{ fontWeight: 700, color: '#0F172A' }}>
                {isAnalyst ? 'Không gian làm việc chuyên viên' : 'Cổng báo cáo & kiểm tra'}
              </Typography>

              {session && (
                <Chip
                  size="small"
                  className="sg-mono"
                  label={`${session.workspaceDisplayId} · Gen ${session.workspaceGeneration}`}
                  sx={{
                    bgcolor: '#F8FAFC',
                    color: '#334155',
                    border: '1px solid #E2E8F0',
                    fontSize: '0.72rem',
                  }}
                />
              )}
            </Stack>

            {session && (
              <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap">
                <ToggleButtonGroup
                  size="small"
                  exclusive
                  value={session.role}
                  onChange={handleRoleChange}
                  disabled={switchingRole}
                  aria-label="Chuyển vai trò demo"
                >
                  <ToggleButton value="reporter" sx={{ py: 0.4, px: 1.15, fontSize: '0.78rem', textTransform: 'none' }}>
                    Người báo cáo
                  </ToggleButton>
                  <ToggleButton value="analyst" sx={{ py: 0.4, px: 1.15, fontSize: '0.78rem', textTransform: 'none' }}>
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
          {(loading || switchingRole || resetting) && <LinearProgress />}
        </Box>

        <Box sx={{ bgcolor: '#F1F5F9', borderBottom: '1px solid #E2E8F0', px: { xs: 1.5, sm: 3 }, py: 0.75 }}>
          <Typography variant="caption" sx={{ color: '#475569', display: 'block' }}>
            <strong>Môi trường Demo cô lập & Dữ liệu giả lập:</strong> Nút{' '}
            <em>Người báo cáo / Chuyên viên</em> chỉ mô phỏng vai trò trải nghiệm quy trình. Chỉ nhập dữ liệu tổng hợp đã ẩn danh (
            <span className="sg-mono">DEMO_ACCOUNT_*</span>, <span className="sg-mono">DEMO_CONTACT_*</span>,{' '}
            <span className="sg-mono">*.invalid</span>); không nhập thông tin thật hay mã OTP.
          </Typography>
        </Box>

        <Box component="main" sx={{ px: { xs: 1.5, sm: 3 }, py: 2.5, flex: 1, maxWidth: 1360, width: '100%', mx: 'auto' }}>
          <GuidedJourneyBar />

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
        </Box>
      </Box>

      <Popover
        open={Boolean(demoAnchor)}
        anchorEl={demoAnchor}
        onClose={() => setDemoAnchor(null)}
        anchorOrigin={{ vertical: 'top', horizontal: 'left' }}
        transformOrigin={{ vertical: 'bottom', horizontal: 'left' }}
      >
        <Box sx={{ p: 2, maxWidth: 300 }}>
          <Typography variant="subtitle2" sx={{ fontWeight: 700, mb: 1 }}>
            Thông tin Phiên Demo
          </Typography>
          {session && (
            <Stack spacing={0.75}>
              <Typography variant="caption" className="sg-mono" color="text.secondary">
                Workspace: {session.workspaceDisplayId} (Gen {session.workspaceGeneration})
              </Typography>
              <Chip
                size="small"
                label={session.aiMode === 'mock' ? 'AI: Mock kiểm thử' : 'AI: Live Provider'}
                sx={{
                  alignSelf: 'flex-start',
                  bgcolor: session.aiMode === 'mock' ? '#FFFBEB' : '#F0FDF4',
                  color: session.aiMode === 'mock' ? '#92400E' : '#166534',
                }}
              />
              <Typography variant="caption" color="text.secondary">
                Phiên thử nghiệm cô lập 24h theo trình duyệt. Chuyển vai trò là mô phỏng demo, không phải xác thực người dùng thực.
              </Typography>
            </Stack>
          )}
        </Box>
      </Popover>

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
