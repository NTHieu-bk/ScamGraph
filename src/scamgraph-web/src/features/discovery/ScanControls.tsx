import {
  Box,
  Button,
  Chip,
  FormControl,
  InputLabel,
  MenuItem,
  Paper,
  Select,
  Stack,
  Typography,
} from '@mui/material';
import RadarOutlinedIcon from '@mui/icons-material/RadarOutlined';
import type { DiscoveryScanResponse } from '../../api/types';

export type DiscoveryFilterStatus =
  | ''
  | 'pending_review'
  | 'draft_created'
  | 'dismissed'
  | 'stale';

interface ScanControlsProps {
  lookbackDays: number;
  onLookbackChange: (days: number) => void;
  statusFilter: DiscoveryFilterStatus;
  onStatusFilterChange: (status: DiscoveryFilterStatus) => void;
  scanning: boolean;
  onScan: () => void;
  lastScan: DiscoveryScanResponse | null;
}

const FILTER_OPTIONS: { value: DiscoveryFilterStatus; label: string }[] = [
  { value: '', label: 'Tất cả' },
  { value: 'pending_review', label: 'Chờ rà soát' },
  { value: 'draft_created', label: 'Đã tạo bản nháp' },
  { value: 'dismissed', label: 'Đã bỏ qua' },
  { value: 'stale', label: 'Dữ liệu cũ' },
];

export function ScanControls({
  lookbackDays,
  onLookbackChange,
  statusFilter,
  onStatusFilterChange,
  scanning,
  onScan,
  lastScan,
}: ScanControlsProps) {
  return (
    <Paper sx={{ p: 2.25, borderRadius: 3 }}>
      <Stack spacing={1.75}>
        <Stack
          direction={{ xs: 'column', md: 'row' }}
          spacing={1.5}
          alignItems={{ xs: 'stretch', md: 'center' }}
          justifyContent="space-between"
        >
          <Box>
            <Stack direction="row" spacing={1} alignItems="center">
              <Typography variant="h5" sx={{ fontWeight: 700, color: '#0F172A' }}>
                Khám phá thủ đoạn mới
              </Typography>
              <Chip
                size="small"
                label="Analyst Discovery"
                sx={{ bgcolor: '#F5F3FF', color: '#6D28D9', fontWeight: 700, border: '1px solid #DDD6FE' }}
              />
            </Stack>
            <Typography variant="body2" color="text.secondary" sx={{ mt: 0.4 }}>
              Gom cụm hành vi từ các báo cáo đã phân tích để phát hiện kịch bản lừa đảo mới chưa có trong kho tri thức.
              Không phát sinh thêm lượt gọi LLM khi quét.
            </Typography>
          </Box>

          <Stack direction="row" spacing={1.25} alignItems="center" flexShrink={0}>
            <FormControl size="small" sx={{ minWidth: 130 }}>
              <InputLabel id="discovery-lookback-label">Cửa sổ quét</InputLabel>
              <Select
                labelId="discovery-lookback-label"
                label="Cửa sổ quét"
                value={lookbackDays}
                disabled={scanning}
                onChange={(e) => onLookbackChange(Number(e.target.value))}
              >
                <MenuItem value={7}>7 ngày gần đây</MenuItem>
                <MenuItem value={14}>14 ngày gần đây</MenuItem>
                <MenuItem value={30}>30 ngày gần đây</MenuItem>
              </Select>
            </FormControl>

            <Button
              variant="contained"
              startIcon={<RadarOutlinedIcon />}
              disabled={scanning}
              onClick={onScan}
              sx={{
                bgcolor: '#6D28D9',
                '&:hover': { bgcolor: '#5B21B6' },
                fontWeight: 700,
                px: 2.25,
                whiteSpace: 'nowrap',
              }}
            >
              {scanning ? 'Đang quét...' : 'Quét báo cáo'}
            </Button>
          </Stack>
        </Stack>

        <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap>
          {FILTER_OPTIONS.map((opt) => {
            const active = statusFilter === opt.value;
            return (
              <Chip
                key={opt.value || 'all'}
                clickable
                size="small"
                label={opt.label}
                onClick={() => onStatusFilterChange(opt.value)}
                sx={{
                  bgcolor: active ? '#F5F3FF' : '#F8FAFC',
                  color: active ? '#6D28D9' : '#334155',
                  border: active ? '1px solid #6D28D9' : '1px solid #CBD5E1',
                  fontWeight: active ? 700 : 500,
                }}
              />
            );
          })}
        </Stack>

        {lastScan && (
          <Stack
            direction="row"
            spacing={1}
            flexWrap="wrap"
            useFlexGap
            sx={{ p: 1.25, borderRadius: 2, bgcolor: '#F8FAFC', border: '1px solid #E2E8F0' }}
          >
            <Chip size="small" label={`Đã quét: ${lastScan.scannedReportCount}/${lastScan.eligibleReportCount} báo cáo`} />
            {lastScan.duplicateReportCount > 0 && (
              <Chip size="small" label={`Loại trùng lặp: ${lastScan.duplicateReportCount}`} />
            )}
            {lastScan.skippedInvalidVectorCount > 0 && (
              <Chip size="small" color="warning" label={`Vector không hợp lệ: ${lastScan.skippedInvalidVectorCount}`} />
            )}
            <Chip size="small" label={`Cụm gắn kết: ${lastScan.cohesiveClusterCount}`} />
            <Chip
              size="small"
              label={`Đề xuất mới: ${lastScan.newCandidateCount} (đã tồn tại: ${lastScan.existingCandidateCount})`}
              sx={{ bgcolor: '#F5F3FF', color: '#6D28D9', fontWeight: 600 }}
            />
            <Chip
              size="small"
              label={
                lastScan.coverageStatus === 'no_active_cards'
                  ? 'Kho tri thức: Chưa có thẻ đã duyệt'
                  : `Kho tri thức: ${lastScan.compatibleCardCount}/${lastScan.activeCardCount} thẻ tương thích`
              }
            />
          </Stack>
        )}
      </Stack>
    </Paper>
  );
}
