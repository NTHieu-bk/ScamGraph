import { useState } from 'react';
import {
  Alert,
  Box,
  Button,
  Chip,
  Collapse,
  Divider,
  Paper,
  Skeleton,
  Stack,
  Typography,
} from '@mui/material';
import LaunchRoundedIcon from '@mui/icons-material/LaunchRounded';
import WarningAmberRoundedIcon from '@mui/icons-material/WarningAmberRounded';
import ArrowDownwardRoundedIcon from '@mui/icons-material/ArrowDownwardRounded';
import ExpandMoreRoundedIcon from '@mui/icons-material/ExpandMoreRounded';
import { Link as RouterLink } from 'react-router-dom';
import type { DiscoveryCandidateDetail } from '../../api/types';
import { formatCandidateHeading, localizeSuspectedType } from './discoveryUtils';

interface CandidateDetailProps {
  detail: DiscoveryCandidateDetail | null;
  loading: boolean;
  onRescan: () => void;
  scanning: boolean;
  reviewActionsNode?: React.ReactNode;
}

function riskLabel(risk: string): { label: string; color: 'error' | 'warning' | 'default' } {
  if (risk === 'suspicious') return { label: 'Nghi ngờ lừa đảo', color: 'error' };
  if (risk === 'no_clear_indicators') return { label: 'Đối chứng / Ít dấu hiệu', color: 'default' };
  return { label: 'Cần kiểm tra thêm', color: 'warning' };
}

export function CandidateDetail({
  detail,
  loading,
  onRescan,
  scanning,
  reviewActionsNode,
}: CandidateDetailProps) {
  const [techOpen, setTechOpen] = useState(false);

  if (loading) {
    return (
      <Paper sx={{ p: 2.5, borderRadius: 3 }}>
        <Stack spacing={1.5}>
          <Skeleton variant="rounded" height={42} />
          <Skeleton variant="rounded" height={96} />
          <Skeleton variant="rounded" height={220} />
        </Stack>
      </Paper>
    );
  }

  if (!detail) {
    return (
      <Paper sx={{ p: 3, borderRadius: 3, textAlign: 'center', bgcolor: '#F8FAFC' }}>
        <Typography variant="subtitle1" sx={{ fontWeight: 700, color: '#0F172A' }}>
          Chọn một cụm đề xuất để xem chi tiết bằng chứng
        </Typography>
        <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
          Mỗi đề xuất hiển thị mức độ gắn kết nội cụm, so sánh với Pattern Card đang hoạt động và các câu trích dẫn nguồn đã kiểm chứng.
        </Typography>
      </Paper>
    );
  }

  const controlMembersCount = detail.members.filter(
    (m) => m.riskLevel !== 'suspicious' || m.exclusionChecks.some((e) => e.status === 'matched')
  ).length;

  return (
    <Paper sx={{ p: 2.5, borderRadius: 3 }}>
      <Stack spacing={2.25}>
        {/* Header & Quantitative Metrics (bounded decimals, never %) */}
        <Box>
          <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
            <Chip
              size="small"
              label={`${detail.memberCount} báo cáo thành viên`}
              sx={{ bgcolor: '#F5F3FF', color: '#6D28D9', fontWeight: 700 }}
            />
            <Typography variant="caption" color="text.secondary">
              Cửa sổ {detail.lookbackDays} ngày
            </Typography>
            <Stack direction="row" spacing={1} alignItems="center" sx={{ ml: 'auto' }}>
              <Button
                size="small"
                color="inherit"
                endIcon={
                  <ExpandMoreRoundedIcon
                    sx={{
                      transform: techOpen ? 'rotate(180deg)' : 'rotate(0deg)',
                      transition: 'transform 160ms ease',
                    }}
                  />
                }
                onClick={() => setTechOpen((prev) => !prev)}
                sx={{ color: '#475569', fontSize: '0.78rem' }}
              >
                Chi tiết kỹ thuật
              </Button>
              {detail.status === 'pending_review' && !detail.isStale && (
                <Button
                  size="small"
                  variant="outlined"
                  startIcon={<ArrowDownwardRoundedIcon fontSize="small" />}
                  onClick={() =>
                    document
                      .getElementById('discovery-review-actions')
                      ?.scrollIntoView({ behavior: 'smooth', block: 'center' })
                  }
                  sx={{ borderColor: '#DDD6FE', color: '#6D28D9', fontWeight: 700 }}
                >
                  Đi tới rà soát
                </Button>
              )}
            </Stack>
          </Stack>

          <Typography variant="h6" sx={{ fontWeight: 700, color: '#0F172A', mt: 1 }}>
            {formatCandidateHeading(detail.summary)}
          </Typography>
          <Typography variant="body2" color="text.secondary" sx={{ mt: 0.35 }}>
            {detail.summary}
          </Typography>

          <Collapse in={techOpen}>
            <Stack
              direction="row"
              spacing={0.75}
              flexWrap="wrap"
              useFlexGap
              sx={{ mt: 1, p: 1, borderRadius: 2, bgcolor: '#F8FAFC', border: '1px solid #E2E8F0' }}
            >
              <Chip size="small" className="sg-mono" label={`Thuật toán: ${detail.algorithmVersion}`} />
              <Chip size="small" className="sg-mono" label={`Embedding: ${detail.embeddingModel}`} />
              <Chip size="small" className="sg-mono" label={`Chiều: ${detail.dimension}`} />
              <Chip size="small" className="sg-mono" label={`Descriptor: ${detail.descriptorVersion}`} />
            </Stack>
          </Collapse>

          <Stack
            direction={{ xs: 'column', sm: 'row' }}
            spacing={1.25}
            sx={{ mt: 1.5 }}
          >
            <Box sx={{ flex: 1, p: 1.25, borderRadius: 2, bgcolor: '#F8FAFC', border: '1px solid #E2E8F0' }}>
              <Typography variant="caption" color="text.secondary" display="block">
                Độ gắn kết tối thiểu (complete-link)
              </Typography>
              <Typography variant="subtitle1" className="sg-mono" sx={{ fontWeight: 700, color: '#4C1D95' }}>
                {detail.cohesion.toFixed(2)}
              </Typography>
            </Box>
            <Box sx={{ flex: 1, p: 1.25, borderRadius: 2, bgcolor: '#F8FAFC', border: '1px solid #E2E8F0' }}>
              <Typography variant="caption" color="text.secondary" display="block">
                Tương đồng cặp trung bình
              </Typography>
              <Typography variant="subtitle1" className="sg-mono" sx={{ fontWeight: 700, color: '#0F172A' }}>
                {detail.meanSimilarity.toFixed(2)}
              </Typography>
            </Box>
            <Box sx={{ flex: 1, p: 1.25, borderRadius: 2, bgcolor: '#F8FAFC', border: '1px solid #E2E8F0' }}>
              <Typography variant="caption" color="text.secondary" display="block">
                Độ mới so với kho tri thức
              </Typography>
              <Typography variant="subtitle1" className="sg-mono" sx={{ fontWeight: 700, color: '#0F172A' }}>
                {detail.noveltyScore !== null && detail.noveltyScore !== undefined
                  ? detail.noveltyScore.toFixed(2)
                  : 'Chưa có thẻ'}
              </Typography>
            </Box>
          </Stack>
        </Box>

        {/* Stale Candidate Warning */}
        {detail.isStale && (
          <Alert
            severity="warning"
            action={
              <Button color="inherit" size="small" disabled={scanning} onClick={onRescan}>
                Quét lại báo cáo
              </Button>
            }
          >
            <Typography variant="subtitle2" sx={{ fontWeight: 700 }}>
              Đề xuất này đã cũ so với dữ liệu hiện tại
            </Typography>
            <Typography variant="body2">
              {detail.staleReason ?? 'Kho tri thức hoặc kết quả phân tích của báo cáo thành viên đã thay đổi.'}
            </Typography>
          </Alert>
        )}

        {/* Knowledge Coverage Comparison */}
        <Box sx={{ p: 1.5, borderRadius: 2, bgcolor: '#F5F3FF', border: '1px solid #DDD6FE' }}>
          <Typography variant="subtitle2" sx={{ fontWeight: 700, color: '#4C1D95' }}>
            Đối chiếu với kho Pattern Card hiện tại
          </Typography>
          {detail.coverageStatus === 'no_active_cards' ? (
            <Typography variant="body2" sx={{ color: '#334155', mt: 0.4 }}>
              Chưa có Pattern Card đã phê duyệt nào trong workspace. Đề xuất này có thể dùng để khởi tạo mẫu hành vi đầu tiên sau khi kiểm chứng.
            </Typography>
          ) : detail.bestPattern ? (
            <Typography variant="body2" sx={{ color: '#334155', mt: 0.4 }}>
              Thẻ gần nhất: <strong>{detail.bestPattern.patternCode} · v{detail.bestPattern.versionNo}</strong> ({detail.bestPattern.title}) — mức tương đồng{' '}
              <span className="sg-mono">{detail.bestPattern.similarity.toFixed(2)}</span>, thấp hơn ngưỡng bao phủ nên được xếp vào nhóm cần xem xét tạo mới.
            </Typography>
          ) : (
            <Typography variant="body2" sx={{ color: '#334155', mt: 0.4 }}>
              Chưa có thẻ tương thích khớp ngưỡng bao phủ ({detail.bestPatternSimilarity?.toFixed(2) ?? 'N/A'}).
            </Typography>
          )}
          <Typography variant="caption" sx={{ display: 'block', color: '#64748B', mt: 0.75 }}>
            Lưu ý: Cụm hành vi phản ánh độ tương đồng diễn biến từ báo cáo đã lọc; đây là hỗ trợ phân tích để chuyên viên kiểm chứng, không phải kết luận danh tính.
          </Typography>
        </Box>

        {/* Link to created Draft Pattern Card */}
        {detail.status === 'draft_created' && detail.draftPatternId && (
          <Alert
            severity="success"
            action={
              <Button
                component={RouterLink}
                to={`/patterns?selected=${detail.draftPatternId}`}
                color="inherit"
                size="small"
                endIcon={<LaunchRoundedIcon />}
                sx={{ fontWeight: 700 }}
              >
                Mở bản nháp Pattern Card
              </Button>
            }
          >
            Đã tạo bản nháp Pattern Card từ cụm này. Cần phê duyệt thủ công tại trang Tri thức Pattern Card trước khi kích hoạt RAG.
          </Alert>
        )}

        {/* Control / Benign / Exclusion Warning */}
        {controlMembersCount > 0 && (
          <Alert severity="info" icon={<WarningAmberRoundedIcon fontSize="inherit" />}>
            <Typography variant="subtitle2" sx={{ fontWeight: 700 }}>
              Lưu ý đối chứng & điều kiện loại trừ ({controlMembersCount} báo cáo)
            </Typography>
            <Typography variant="body2">
              Cụm này chứa thành viên không ở mức Nghi ngờ cao hoặc có dấu hiệu loại trừ hợp lệ. Chuyên viên cần kiểm tra điều kiện loại trừ trước khi phê duyệt thành Pattern Card chính thức.
            </Typography>
          </Alert>
        )}

        <Divider />

        {/* Member Evidence List */}
        <Stack spacing={1.25}>
          <Typography variant="subtitle2" sx={{ fontWeight: 700, color: '#0F172A' }}>
            Báo cáo thành viên & trích dẫn nguồn
          </Typography>

          {detail.members.map((member) => {
            const rl = riskLabel(member.riskLevel);
            const grounded = member.groundedIndicators.filter((i) => i.groundedInSource);
            return (
              <Box
                key={member.reportId}
                sx={{
                  p: 1.5,
                  borderRadius: 2,
                  border: member.isRepresentative ? '1.5px solid #C4B5FD' : '1px solid #E2E8F0',
                  bgcolor: member.isRepresentative ? '#FAF5FF' : '#FFFFFF',
                }}
              >
                <Stack direction="row" spacing={0.75} alignItems="center" flexWrap="wrap" useFlexGap>
                  {member.isRepresentative && (
                    <Chip
                      size="small"
                      label="Báo cáo đại diện"
                      sx={{ bgcolor: '#6D28D9', color: '#FFFFFF', fontWeight: 700, height: 22 }}
                    />
                  )}
                  <Chip size="small" color={rl.color} label={rl.label} sx={{ height: 22 }} />
                  <Chip
                    size="small"
                    variant="outlined"
                    label={localizeSuspectedType(member.suspectedType)}
                    sx={{ height: 22 }}
                  />
                  <Typography variant="caption" className="sg-mono" color="text.secondary" sx={{ ml: 'auto' }}>
                    Gần tâm: {member.similarityToMedoid.toFixed(2)}
                  </Typography>
                </Stack>

                <Typography variant="body2" sx={{ mt: 1, color: '#0F172A', lineHeight: 1.55 }}>
                  {member.previewText}
                </Typography>

                {grounded.length > 0 && (
                  <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap sx={{ mt: 1 }}>
                    {grounded.map((ind, idx) => (
                      <Chip
                        key={`${member.reportId}-ind-${idx}`}
                        size="small"
                        label={`"${ind.quote}"`}
                        sx={{ bgcolor: '#F1F5F9', color: '#334155', maxWidth: '100%' }}
                      />
                    ))}
                  </Stack>
                )}

                {member.exclusionChecks.length > 0 && (
                  <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap sx={{ mt: 0.75 }}>
                    {member.exclusionChecks.map((exc, idx) => (
                      <Chip
                        key={`${member.reportId}-exc-${idx}`}
                        size="small"
                        color="info"
                        variant="outlined"
                        label={`Loại trừ (${exc.status === 'matched' ? 'khớp' : exc.status === 'not_matched' ? 'không khớp' : 'chưa rõ'}): ${exc.condition}`}
                      />
                    ))}
                  </Stack>
                )}
              </Box>
            );
          })}
        </Stack>

        {reviewActionsNode}
      </Stack>
    </Paper>
  );
}
