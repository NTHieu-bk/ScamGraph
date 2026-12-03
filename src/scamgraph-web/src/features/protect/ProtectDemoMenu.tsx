import { useState } from 'react';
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
  FormControlLabel,
  IconButton,
  Stack,
  Typography,
} from '@mui/material';
import CloseRoundedIcon from '@mui/icons-material/CloseRounded';
import ManageSearchRoundedIcon from '@mui/icons-material/ManageSearchRounded';
import AssignmentOutlinedIcon from '@mui/icons-material/AssignmentOutlined';
import RestartAltRoundedIcon from '@mui/icons-material/RestartAltRounded';
import SwapHorizRoundedIcon from '@mui/icons-material/SwapHorizRounded';
import ExploreOutlinedIcon from '@mui/icons-material/ExploreOutlined';
import { Link as RouterLink, useNavigate } from 'react-router-dom';
import { useSession } from '../../context/SessionContext';
import { useGuidedJourney } from '../guided/GuidedJourneyContext';

interface ProtectDemoMenuProps {
  open: boolean;
  onClose: () => void;
}

export function ProtectDemoMenu({ open, onClose }: ProtectDemoMenuProps) {
  const { session, switchRole, resetWorkspace } = useSession();
  const guided = useGuidedJourney();
  const navigate = useNavigate();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [seedFixtures, setSeedFixtures] = useState(true);

  const handleOpenAnalystWorkspace = async () => {
    if (!session || busy) return;
    setBusy(true);
    setError(null);
    try {
      if (session.role !== 'analyst') {
        await switchRole('analyst');
      }
      onClose();
      navigate('/investigation');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Không thể chuyển sang Không gian chuyên viên.');
    } finally {
      setBusy(false);
    }
  };

  const handleToggleRole = async () => {
    if (!session || busy) return;
    const next = session.role === 'reporter' ? 'analyst' : 'reporter';
    setBusy(true);
    setError(null);
    try {
      await switchRole(next);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Không thể thay đổi vai trò demo.');
    } finally {
      setBusy(false);
    }
  };

  const handleResetDemo = async () => {
    if (!session || busy) return;
    setBusy(true);
    setError(null);
    try {
      // Backend restricts workspace reset to analyst role; use existing role-switch path if needed.
      if (session.role !== 'analyst') {
        await switchRole('analyst');
      }
      await resetWorkspace(seedFixtures);
      await switchRole('reporter');
      onClose();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Không thể đặt lại phiên Demo.');
    } finally {
      setBusy(false);
    }
  };

  return (
    <Dialog
      open={open}
      onClose={busy ? undefined : onClose}
      fullWidth
      maxWidth="xs"
      aria-labelledby="protect-demo-dialog-title"
    >
      <DialogTitle
        id="protect-demo-dialog-title"
        sx={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', pb: 1 }}
      >
        <Typography variant="h3" component="span">
          Chế độ Demo & Điều hướng
        </Typography>
        <IconButton
          onClick={onClose}
          disabled={busy}
          aria-label="Đóng menu Demo"
          sx={{ minWidth: 44, minHeight: 44 }}
        >
          <CloseRoundedIcon />
        </IconButton>
      </DialogTitle>

      <DialogContent>
        <Stack spacing={2}>
          <Alert severity="info" variant="outlined">
            Môi trường thử nghiệm cô lập theo trình duyệt. Chuyển đổi vai trò chỉ phục vụ mô phỏng đánh giá sản phẩm, không phải xác thực người dùng thật.
          </Alert>

          {error && (
            <Alert severity="error" role="alert">
              {error}
            </Alert>
          )}

          <Box
            sx={{
              p: 2,
              borderRadius: 2,
              bgcolor: '#F5F3FF',
              border: '1px solid #DDD6FE',
            }}
          >
            <Stack spacing={1.25}>
              <Typography variant="subtitle1" sx={{ fontWeight: 700, color: '#4C1D95' }}>
                Dành cho chuyên viên & ban giám khảo
              </Typography>
              <Typography variant="body2" color="text.secondary">
                Mở giao diện điều tra chuyên sâu với đồ thị bằng chứng, các báo cáo tương tự và quản lý tri thức.
              </Typography>
              <Button
                type="button"
                variant="contained"
                fullWidth
                disabled={busy || guided.starting || !session?.canSwitchToAnalyst}
                startIcon={<ExploreOutlinedIcon />}
                onClick={async () => {
                  await guided.startGuidedDemo(() => {
                    onClose();
                    navigate('/workspace');
                  });
                }}
              >
                {guided.starting ? 'Đang nạp vụ việc mẫu…' : 'Khám phá vụ việc mẫu (15 báo cáo)'}
              </Button>
              <Button
                type="button"
                variant="outlined"
                fullWidth
                disabled={busy || guided.starting || !session?.canSwitchToAnalyst}
                startIcon={<ManageSearchRoundedIcon />}
                onClick={handleOpenAnalystWorkspace}
                sx={{ borderColor: '#C4B5FD', color: '#4C1D95', bgcolor: '#FFFFFF' }}
              >
                Không gian chuyên viên (Demo)
              </Button>
            </Stack>
          </Box>

          <Button
            component={RouterLink}
            to="/report"
            variant="outlined"
            fullWidth
            onClick={onClose}
            startIcon={<AssignmentOutlinedIcon />}
            sx={{ borderColor: '#E5E7EB', color: '#0F172A' }}
          >
            Chuyển đến biểu mẫu Tiếp nhận báo cáo
          </Button>

          <Divider />

          {session && (
            <Stack spacing={1.25}>
              <Typography variant="subtitle2" sx={{ fontWeight: 700 }}>
                Thông tin phiên kỹ thuật
              </Typography>
              <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
                <Chip
                  size="small"
                  className="sg-mono"
                  label={`${session.workspaceDisplayId} · Gen ${session.workspaceGeneration}`}
                />
                <Chip
                  size="small"
                  color={session.aiMode === 'mock' ? 'warning' : 'primary'}
                  variant="outlined"
                  label={session.aiMode === 'mock' ? 'AI: Mock kiểm thử' : 'AI: Live Provider'}
                />
                <Chip
                  size="small"
                  variant="outlined"
                  label={session.role === 'analyst' ? 'Vai trò: Chuyên viên' : 'Vai trò: Người báo cáo'}
                />
              </Stack>

              <Button
                type="button"
                variant="text"
                size="small"
                disabled={busy || !session.canSwitchToAnalyst}
                startIcon={<SwapHorizRoundedIcon />}
                onClick={handleToggleRole}
                sx={{ justifyContent: 'flex-start', px: 1 }}
              >
                {session.role === 'reporter'
                  ? 'Đổi vai trò phiên sang Chuyên viên'
                  : 'Đổi vai trò phiên về Người báo cáo'}
              </Button>

              <Box
                sx={{
                  p: 1.5,
                  borderRadius: 2,
                  bgcolor: '#F8F9FC',
                  border: '1px solid #E5E7EB',
                }}
              >
                <FormControlLabel
                  control={
                    <Checkbox
                      size="small"
                      checked={seedFixtures}
                      disabled={busy}
                      onChange={(e) => setSeedFixtures(e.target.checked)}
                    />
                  }
                  label={
                    <Typography variant="caption" color="text.secondary">
                      Nạp sẵn 3 báo cáo giả lập sau khi đặt lại
                    </Typography>
                  }
                  sx={{ mb: 1 }}
                />
                <Button
                  type="button"
                  variant="outlined"
                  color="warning"
                  size="small"
                  fullWidth
                  disabled={busy || !session.canSwitchToAnalyst}
                  startIcon={<RestartAltRoundedIcon />}
                  onClick={handleResetDemo}
                >
                  Đặt lại phiên Demo mới
                </Button>
              </Box>
            </Stack>
          )}
        </Stack>
      </DialogContent>

      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={onClose} disabled={busy}>
          Đóng
        </Button>
      </DialogActions>
    </Dialog>
  );
}
