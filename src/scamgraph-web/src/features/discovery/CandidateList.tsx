import {
  Box,
  Button,
  Chip,
  List,
  ListItemButton,
  Paper,
  Skeleton,
  Stack,
  Typography,
} from '@mui/material';
import ExploreOutlinedIcon from '@mui/icons-material/ExploreOutlined';
import type { DiscoveryCandidateListItem } from '../../api/types';
import { formatCandidateHeading } from './discoveryUtils';

interface CandidateListProps {
  items: DiscoveryCandidateListItem[];
  totalCount: number;
  loading: boolean;
  selectedId: string | null;
  hasScannedOnce: boolean;
  loadingSampleCase?: boolean;
  onLoadSampleCase?: () => void;
  onSelect: (id: string) => void;
}

const STATUS_STYLE: Record<
  string,
  { label: string; bg: string; color: string; border: string }
> = {
  pending_review: {
    label: 'Chờ rà soát',
    bg: '#F5F3FF',
    color: '#6D28D9',
    border: '#DDD6FE',
  },
  draft_created: {
    label: 'Đã tạo bản nháp',
    bg: '#ECFDF5',
    color: '#047857',
    border: '#A7F3D0',
  },
  dismissed: {
    label: 'Đã bỏ qua',
    bg: '#F1F5F9',
    color: '#475569',
    border: '#CBD5E1',
  },
  stale: {
    label: 'Dữ liệu cũ',
    bg: '#FFFBEB',
    color: '#B45309',
    border: '#FDE68A',
  },
};

export function CandidateList({
  items,
  totalCount,
  loading,
  selectedId,
  hasScannedOnce,
  loadingSampleCase = false,
  onLoadSampleCase,
  onSelect,
}: CandidateListProps) {
  return (
    <Paper sx={{ p: 1.5, borderRadius: 3 }}>
      <Stack direction="row" justifyContent="space-between" alignItems="center" sx={{ px: 0.75, pb: 1.25 }}>
        <Typography variant="subtitle2" sx={{ fontWeight: 700, color: '#0F172A' }}>
          Danh sách đề xuất ({totalCount})
        </Typography>
        <Typography variant="caption" color="text.secondary">
          Độ gắn kết & độ mới (0–1)
        </Typography>
      </Stack>

      {loading ? (
        <Stack spacing={1} sx={{ p: 0.5 }}>
          <Skeleton variant="rounded" height={84} />
          <Skeleton variant="rounded" height={84} />
          <Skeleton variant="rounded" height={84} />
        </Stack>
      ) : items.length === 0 ? (
        <Box sx={{ p: 2.5, textAlign: 'center', bgcolor: '#F8FAFC', borderRadius: 2, border: '1px dashed #CBD5E1' }}>
          <Typography variant="subtitle2" sx={{ fontWeight: 700, color: '#0F172A' }}>
            {hasScannedOnce
              ? 'Chưa phát hiện cụm thủ đoạn mới vượt ngưỡng'
              : 'Chưa có đề xuất khám phá nào'}
          </Typography>
          <Typography variant="body2" color="text.secondary" sx={{ mt: 0.75 }}>
            {hasScannedOnce
              ? 'Các báo cáo trong cửa sổ quét hiện chưa tạo thành cụm tối thiểu 3 báo cáo có độ gắn kết cao hoặc đã được bao phủ bởi Pattern Card hiện có.'
              : 'Nhấn "Quét báo cáo" ở phía trên để phát hiện các nhóm báo cáo có hành vi tương tự chưa được kho tri thức bao phủ.'}
          </Typography>
          {onLoadSampleCase && (
            <Button
              size="small"
              variant="outlined"
              disabled={loadingSampleCase}
              startIcon={<ExploreOutlinedIcon fontSize="small" />}
              onClick={onLoadSampleCase}
              sx={{ mt: 1.5, borderColor: '#DDD6FE', color: '#5B21B6', fontWeight: 700, textTransform: 'none' }}
            >
              {loadingSampleCase ? 'Đang nạp vụ việc mẫu…' : 'Nạp vụ việc mẫu (15 báo cáo) & Quét'}
            </Button>
          )}
        </Box>
      ) : (
        <List disablePadding sx={{ display: 'flex', flexDirection: 'column', gap: 1 }}>
          {items.map((item) => {
            const active = item.id === selectedId;
            const st = STATUS_STYLE[item.status] ?? STATUS_STYLE.pending_review;
            return (
              <ListItemButton
                key={item.id}
                selected={active}
                onClick={() => onSelect(item.id)}
                sx={{
                  borderRadius: 2,
                  border: active ? '1.5px solid #6D28D9' : '1px solid #E2E8F0',
                  bgcolor: active ? '#F5F3FF' : '#FFFFFF',
                  alignItems: 'flex-start',
                  flexDirection: 'column',
                  gap: 0.75,
                  p: 1.5,
                  '&.Mui-selected': {
                    bgcolor: '#F5F3FF',
                    '&:hover': { bgcolor: '#EDE9FE' },
                  },
                }}
              >
                <Stack direction="row" spacing={0.75} alignItems="center" flexWrap="wrap" useFlexGap sx={{ width: '100%' }}>
                  <Chip
                    size="small"
                    label={st.label}
                    sx={{
                      height: 22,
                      fontSize: '0.72rem',
                      fontWeight: 700,
                      bgcolor: st.bg,
                      color: st.color,
                      border: `1px solid ${st.border}`,
                    }}
                  />
                  {item.isStale && item.status !== 'stale' && (
                    <Chip
                      size="small"
                      label="Cần quét lại"
                      sx={{
                        height: 22,
                        fontSize: '0.72rem',
                        fontWeight: 700,
                        bgcolor: '#FFFBEB',
                        color: '#B45309',
                        border: '1px solid #FDE68A',
                      }}
                    />
                  )}
                  <Typography variant="caption" color="text.secondary" sx={{ ml: 'auto' }}>
                    {item.memberCount} báo cáo
                  </Typography>
                </Stack>

                <Typography
                  variant="body2"
                  sx={{
                    fontWeight: 600,
                    color: '#0F172A',
                    display: '-webkit-box',
                    WebkitLineClamp: 2,
                    WebkitBoxOrient: 'vertical',
                    overflow: 'hidden',
                  }}
                >
                  {formatCandidateHeading(item.summary)}
                </Typography>

                <Stack direction="row" spacing={1.5} alignItems="center">
                  <Typography variant="caption" className="sg-mono" sx={{ color: '#4C1D95', fontWeight: 600 }}>
                    Gắn kết: {item.cohesion.toFixed(2)}
                  </Typography>
                  <Typography variant="caption" className="sg-mono" color="text.secondary">
                    {item.noveltyScore !== null && item.noveltyScore !== undefined
                      ? `Độ mới: ${item.noveltyScore.toFixed(2)}`
                      : 'Chưa có thẻ duyệt'}
                  </Typography>
                </Stack>
              </ListItemButton>
            );
          })}
        </List>
      )}
    </Paper>
  );
}
