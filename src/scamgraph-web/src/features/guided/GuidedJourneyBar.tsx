import {
  Alert,
  Box,
  Button,
  Chip,
  Collapse,
  IconButton,
  Paper,
  Stack,
  Typography,
} from '@mui/material';
import CheckCircleRoundedIcon from '@mui/icons-material/CheckCircleRounded';
import RadioButtonUncheckedRoundedIcon from '@mui/icons-material/RadioButtonUncheckedRounded';
import ExpandMoreRoundedIcon from '@mui/icons-material/ExpandMoreRounded';
import CloseRoundedIcon from '@mui/icons-material/CloseRounded';
import PlayArrowRoundedIcon from '@mui/icons-material/PlayArrowRounded';
import AutoAwesomeRoundedIcon from '@mui/icons-material/AutoAwesomeRounded';
import { useLocation, useNavigate } from 'react-router-dom';
import { useSession } from '../../context/SessionContext';
import { useGuidedJourney, type GuidedMilestones } from './GuidedJourneyContext';

interface StepDef {
  key: keyof GuidedMilestones;
  stepNo: number;
  label: string;
  hint: string;
  actionLabel: string;
  targetRoute: string;
}

const STEPS: StepDef[] = [
  {
    key: 'sampleLoaded',
    stepNo: 1,
    label: 'Mở vụ việc mẫu',
    hint: '15 báo cáo giả lập & 1 thẻ PAT-001 đã nạp (0 lượt AI).',
    actionLabel: 'Xem Workspace',
    targetRoute: '/workspace',
  },
  {
    key: 'workspaceVisited',
    stepNo: 2,
    label: 'Xem Workspace',
    hint: 'Kiểm tra KPI tổng hợp, xu hướng 7 ngày và hàng đợi nghiệp vụ từ PostgreSQL.',
    actionLabel: 'Đi tới Discovery',
    targetRoute: '/discovery',
  },
  {
    key: 'discoveryScanned',
    stepNo: 3,
    label: 'Quét Discovery',
    hint: 'Nhấn "Quét báo cáo" trên Discovery để phát hiện cụm hành vi mới (eSIM 5G) dù PAT-001 đang hoạt động.',
    actionLabel: 'Mở Discovery',
    targetRoute: '/discovery',
  },
  {
    key: 'evidenceReviewed',
    stepNo: 4,
    label: 'Rà soát báo cáo & bằng chứng',
    hint: 'Chọn cụm đề xuất, đối chiếu các câu trích dẫn nguồn hoặc xem đồ thị liên kết định danh tại Điều tra.',
    actionLabel: 'Mở Không gian điều tra',
    targetRoute: '/investigation',
  },
  {
    key: 'draftCreated',
    stepNo: 5,
    label: 'Tạo Pattern Card nháp',
    hint: 'Trong Discovery, tích xác nhận đã rà soát nguồn, nhập lý do và bấm "Tạo bản nháp" (AI tổng hợp).',
    actionLabel: 'Quay lại Discovery',
    targetRoute: '/discovery',
  },
  {
    key: 'patternApproved',
    stepNo: 6,
    label: 'Phê duyệt tri thức',
    hint: 'Mở Kho tri thức (/patterns), rà soát bản nháp và bấm Phê duyệt để đưa vào RAG.',
    actionLabel: 'Mở Kho tri thức',
    targetRoute: '/patterns',
  },
  {
    key: 'protectVariantTested',
    stepNo: 7,
    label: 'Thử biến thể mới trên Protect',
    hint: 'Điền sẵn một tin nhắn biến thể eSIM mới (chưa có trong DB), kiểm tra lại và bấm Phân tích.',
    actionLabel: 'Thử biến thể eSIM trên Protect',
    targetRoute: '/protect',
  },
  {
    key: 'ragMatchObserved',
    stepNo: 8,
    label: 'Xem tri thức được truy xuất',
    hint: 'Quan sát thẻ tri thức mới vừa duyệt xuất hiện trong mục "Tri thức đã kiểm chứng" của kết quả Protect.',
    actionLabel: 'Xem kết quả Protect',
    targetRoute: '/protect',
  },
];

export function GuidedJourneyBar() {
  const { session, switchRole } = useSession();
  const {
    state,
    toggleCollapsed,
    dismissBanner,
    requestFillStep7Variant,
  } = useGuidedJourney();
  const navigate = useNavigate();
  const location = useLocation();

  if (!session || !state.active || state.dismissed) {
    return null;
  }

  const completedCount = STEPS.filter((s) => state.milestones[s.key]).length;
  const currentStep = STEPS.find((s) => !state.milestones[s.key]) ?? STEPS[STEPS.length - 1];

  const handleStepAction = async (step: StepDef) => {
    if (step.key === 'protectVariantTested') {
      requestFillStep7Variant(() => navigate('/protect'));
      return;
    }

    if (step.targetRoute !== '/protect' && session.role !== 'analyst') {
      await switchRole('analyst');
    }

    if (location.pathname !== step.targetRoute) {
      navigate(step.targetRoute);
    }
  };

  return (
    <Paper
      variant="outlined"
      data-testid="guided-journey-bar"
      sx={{
        mb: 2,
        p: { xs: 1.5, sm: 2 },
        borderRadius: 3,
        bgcolor: '#FAF5FF',
        borderColor: '#DDD6FE',
      }}
    >
      <Stack spacing={1.25}>
        <Stack direction="row" spacing={1} alignItems="center" justifyContent="space-between" flexWrap="wrap" useFlexGap>
          <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
            <AutoAwesomeRoundedIcon fontSize="small" sx={{ color: '#6D28D9' }} />
            <Typography variant="subtitle2" sx={{ fontWeight: 800, color: '#4C1D95' }}>
              Hành trình vụ việc mẫu (8 bước)
            </Typography>
            <Chip
              size="small"
              label={`${completedCount}/8 hoàn thành`}
              sx={{ bgcolor: '#EDE9FE', color: '#5B21B6', fontWeight: 700 }}
            />
            <Chip
              size="small"
              variant="outlined"
              label="Dữ liệu mẫu chuẩn bị trước"
              sx={{ borderColor: '#C4B5FD', color: '#5B21B6', fontSize: '0.72rem' }}
            />
          </Stack>

          <Stack direction="row" spacing={0.5} alignItems="center">
            <Button
              size="small"
              color="inherit"
              onClick={toggleCollapsed}
              endIcon={
                <ExpandMoreRoundedIcon
                  sx={{
                    transform: state.collapsed ? 'rotate(0deg)' : 'rotate(180deg)',
                    transition: 'transform 160ms ease',
                  }}
                />
              }
              sx={{ color: '#5B21B6', fontWeight: 700, textTransform: 'none' }}
            >
              {state.collapsed ? 'Mở rộng' : 'Thu gọn'}
            </Button>
            <IconButton
              size="small"
              aria-label="Đóng thanh hướng dẫn vụ việc mẫu"
              onClick={dismissBanner}
              sx={{ color: '#64748B' }}
            >
              <CloseRoundedIcon fontSize="small" />
            </IconButton>
          </Stack>
        </Stack>

        <Collapse in={!state.collapsed}>
          <Stack spacing={1.25}>
            {state.roleSwitchedNotice && (
              <Alert severity="info" variant="outlined" sx={{ py: 0.25, bgcolor: '#FFFFFF' }}>
                <Typography variant="caption" color="text.secondary">
                  Đã tự động chuyển sang vai trò <strong>Chuyên viên (mô phỏng demo)</strong> để bạn trải nghiệm quy trình phân tích. Bạn vẫn có thể tự nhập dữ liệu mới bất cứ lúc nào.
                </Typography>
              </Alert>
            )}

            <Stack
              direction="row"
              spacing={0.75}
              flexWrap="wrap"
              useFlexGap
              role="list"
              aria-label="Các bước hành trình vụ việc mẫu"
            >
              {STEPS.map((s) => {
                const done = state.milestones[s.key];
                const isCurrent = s.key === currentStep.key && completedCount < STEPS.length;
                return (
                  <Chip
                    key={s.key}
                    role="listitem"
                    size="small"
                    clickable
                    onClick={() => void handleStepAction(s)}
                    icon={
                      done ? (
                        <CheckCircleRoundedIcon sx={{ fontSize: 16, color: '#059669 !important' }} />
                      ) : (
                        <RadioButtonUncheckedRoundedIcon sx={{ fontSize: 15, color: isCurrent ? '#6D28D9 !important' : '#94A3B8 !important' }} />
                      )
                    }
                    label={`${s.stepNo}. ${s.label}`}
                    sx={{
                      fontWeight: isCurrent || done ? 700 : 500,
                      bgcolor: done ? '#ECFDF5' : isCurrent ? '#EDE9FE' : '#FFFFFF',
                      color: done ? '#065F46' : isCurrent ? '#4C1D95' : '#475569',
                      border: '1px solid',
                      borderColor: done ? '#A7F3D0' : isCurrent ? '#8B5CF6' : '#E2E8F0',
                    }}
                  />
                );
              })}
            </Stack>

            <Box
              sx={{
                p: 1.25,
                borderRadius: 2,
                bgcolor: '#FFFFFF',
                border: '1px solid #E9D5FF',
                display: 'flex',
                flexDirection: { xs: 'column', sm: 'row' },
                alignItems: { xs: 'flex-start', sm: 'center' },
                justifyContent: 'space-between',
                gap: 1.25,
              }}
            >
              <Box>
                <Typography variant="caption" sx={{ fontWeight: 800, color: '#6D28D9', display: 'block' }}>
                  {completedCount === STEPS.length
                    ? 'Hoàn tất trọn vẹn vòng lặp tri thức!'
                    : `Bước tiếp theo (${currentStep.stepNo}/8): ${currentStep.label}`}
                </Typography>
                <Typography variant="body2" color="text.secondary">
                  {completedCount === STEPS.length
                    ? 'Bạn đã trải nghiệm đủ từ dữ liệu mẫu → Discovery → Pattern Card → Protect RAG. Bạn có thể thử nhập thêm tình huống mới hoặc kiểm tra ảnh chụp.'
                    : currentStep.hint}
                </Typography>
              </Box>

              {completedCount < STEPS.length && (
                <Button
                  size="small"
                  variant="contained"
                  startIcon={<PlayArrowRoundedIcon fontSize="small" />}
                  onClick={() => void handleStepAction(currentStep)}
                  sx={{ flexShrink: 0, textTransform: 'none', fontWeight: 700 }}
                >
                  {currentStep.actionLabel}
                </Button>
              )}
            </Box>
          </Stack>
        </Collapse>
      </Stack>
    </Paper>
  );
}
