import { useCallback, useEffect, useState } from 'react';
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
  FormControl,
  FormControlLabel,
  Grid2 as Grid,
  InputLabel,
  MenuItem,
  Paper,
  Select,
  Skeleton,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import SaveOutlinedIcon from '@mui/icons-material/SaveOutlined';
import PublishRoundedIcon from '@mui/icons-material/PublishRounded';
import BlockRoundedIcon from '@mui/icons-material/BlockRounded';
import AutoFixHighRoundedIcon from '@mui/icons-material/AutoFixHighRounded';
import { useSearchParams } from 'react-router-dom';
import { apiClient } from '../api/client';
import type {
  PatternCardDetail,
  PatternCardListItem,
  PatternContent,
  PatternVersionDetail,
} from '../api/types';
import { PatternStateBadge } from '../components/StatusBadges';
import { useSession } from '../context/SessionContext';
import { useGuidedJourney } from '../features/guided/GuidedJourneyContext';

function linesToArray(val: string): string[] {
  return val
    .split('\n')
    .map((s) => s.trim())
    .filter(Boolean);
}

const VALID_PATTERN_FILTERS = new Set(['active', 'draft', 'draft_only', 'revoked', 'has_draft']);

export function PatternsPage() {
  const { session, switchRole } = useSession();
  const guided = useGuidedJourney();
  const [searchParams, setSearchParams] = useSearchParams();

  const rawStatusParam = (searchParams.get('status') ?? '').toLowerCase();
  const initialPatternStatus = VALID_PATTERN_FILTERS.has(rawStatusParam)
    ? rawStatusParam === 'has_draft'
      ? 'draft'
      : rawStatusParam
    : '';

  const [statusFilter, setStatusFilter] = useState<string>(initialPatternStatus);
  const [searchQuery, setSearchQuery] = useState<string>('');
  const [cards, setCards] = useState<PatternCardListItem[]>([]);
  const [loadingList, setLoadingList] = useState(false);

  const selectedParam = searchParams.get('selected');
  const [selectedCardId, setSelectedCardId] = useState<string | null>(selectedParam);
  const [detail, setDetail] = useState<PatternCardDetail | null>(null);
  const [selectedVersionId, setSelectedVersionId] = useState<string | null>(null);
  const [loadingDetail, setLoadingDetail] = useState(false);

  // Draft editing state
  const [editTitle, setEditTitle] = useState('');
  const [editSuspectedType, setEditSuspectedType] = useState('refund_related');
  const [editObjective, setEditObjective] = useState('');
  const [editSteps, setEditSteps] = useState('');
  const [editIndicators, setEditIndicators] = useState('');
  const [editExclusions, setEditExclusions] = useState('');
  const [editVariants, setEditVariants] = useState('');
  const [editAdvice, setEditAdvice] = useState('');

  const [reviewConfirmed, setReviewConfirmed] = useState(false);
  const [decisionReason, setDecisionReason] = useState('');
  const [busy, setBusy] = useState(false);
  const [feedback, setFeedback] = useState<{ severity: 'success' | 'error'; message: string } | null>(null);

  const [revokeOpen, setRevokeOpen] = useState(false);
  const [revokeReason, setRevokeReason] = useState('');

  const isAnalyst = session?.role === 'analyst';

  const hydrateEditor = (ver: PatternVersionDetail) => {
    setEditTitle(ver.content.title);
    setEditSuspectedType(ver.content.suspectedType);
    setEditObjective(ver.content.objective);
    setEditSteps(ver.content.behaviorSteps.join('\n'));
    setEditIndicators(ver.content.indicators.join('\n'));
    setEditExclusions(ver.content.exclusionConditions.join('\n'));
    setEditVariants(ver.content.variants.join('\n'));
    setEditAdvice(ver.content.preventionAdvice.join('\n'));
    setReviewConfirmed(ver.reviewConfirmed);
    setDecisionReason('');
  };

  const loadCards = useCallback(async () => {
    if (!isAnalyst) return;
    setLoadingList(true);
    try {
      const res = await apiClient.listPatterns(statusFilter || undefined, searchQuery || undefined, 1, 50);
      setCards(res.items);
      if (!selectedCardId && res.items.length > 0) {
        setSelectedCardId(res.items[0].patternId);
      }
    } catch (err) {
      setFeedback({
        severity: 'error',
        message: err instanceof Error ? err.message : 'Không thể tải danh sách Pattern Card.',
      });
    } finally {
      setLoadingList(false);
    }
  }, [isAnalyst, statusFilter, searchQuery, selectedCardId]);

  const loadDetail = useCallback(async (patternId: string) => {
    if (!isAnalyst) return;
    setLoadingDetail(true);
    try {
      const d = await apiClient.getPatternDetail(patternId);
      setDetail(d);
      const preferred =
        d.versions.find((v) => v.state === 'draft') ??
        d.versions.find((v) => v.versionId === d.activeVersionId) ??
        d.versions[0];
      if (preferred) {
        setSelectedVersionId(preferred.versionId);
        hydrateEditor(preferred);
      }
    } catch (err) {
      setFeedback({
        severity: 'error',
        message: err instanceof Error ? err.message : 'Không thể tải chi tiết Pattern Card.',
      });
    } finally {
      setLoadingDetail(false);
    }
  }, [isAnalyst]);

  useEffect(() => {
    void loadCards();
  }, [loadCards]);

  useEffect(() => {
    if (selectedCardId && isAnalyst) {
      void loadDetail(selectedCardId);
    }
  }, [selectedCardId, isAnalyst, loadDetail]);

  if (!isAnalyst) {
    return (
      <Paper sx={{ p: 4, textAlign: 'center', maxWidth: 620, mx: 'auto', mt: 3 }}>
        <Typography variant="h2" sx={{ mb: 1 }}>
          Kho Tri thức Scam Pattern dành cho Chuyên viên
        </Typography>
        <Typography variant="body2" color="text.secondary" sx={{ mb: 2.5 }}>
          Chuyển sang vai trò Chuyên viên (Analyst) để chỉnh sửa bản nháp, phê duyệt phát hành hoặc thu hồi Pattern Card.
        </Typography>
        <Button variant="contained" onClick={() => void switchRole('analyst')}>
          Chuyển sang vai trò Chuyên viên (Analyst)
        </Button>
      </Paper>
    );
  }

  const currentVersion = detail?.versions.find((v) => v.versionId === selectedVersionId) ?? detail?.versions[0];

  const buildDraftPayload = (ver: PatternVersionDetail): PatternContent => ({
    title: editTitle.trim(),
    suspectedType: editSuspectedType,
    objective: editObjective.trim(),
    behaviorSteps: linesToArray(editSteps),
    indicators: linesToArray(editIndicators),
    exclusionConditions: linesToArray(editExclusions),
    variants: linesToArray(editVariants),
    preventionAdvice: linesToArray(editAdvice),
    sourceRefs: ver.content.sourceRefs,
  });

  const handleSaveDraft = async () => {
    if (!detail || !currentVersion) return;
    setBusy(true);
    setFeedback(null);
    try {
      const updated = await apiClient.updatePatternDraft(
        detail.patternId,
        currentVersion.versionId,
        currentVersion.revisionToken,
        buildDraftPayload(currentVersion)
      );
      setDetail(updated);
      const refreshedVer = updated.versions.find((v) => v.versionId === currentVersion.versionId);
      if (refreshedVer) hydrateEditor(refreshedVer);
      await loadCards();
      setFeedback({ severity: 'success', message: 'Đã lưu cập nhật bản nháp Pattern Card.' });
    } catch (err) {
      setFeedback({
        severity: 'error',
        message: err instanceof Error ? err.message : 'Không thể lưu bản nháp.',
      });
    } finally {
      setBusy(false);
    }
  };

  const handleApproveDraft = async () => {
    if (!detail || !currentVersion) return;
    setBusy(true);
    setFeedback(null);
    try {
      // Save any pending edits first so approved vector reflects edited text
      const saved = await apiClient.updatePatternDraft(
        detail.patternId,
        currentVersion.versionId,
        currentVersion.revisionToken,
        buildDraftPayload(currentVersion)
      );
      const latestVer = saved.versions.find((v) => v.versionId === currentVersion.versionId)!;

      const approved = await apiClient.approvePatternVersion(
        detail.patternId,
        latestVer.versionId,
        latestVer.revisionToken,
        reviewConfirmed,
        decisionReason
      );
      setDetail(approved);
      const activeVer = approved.versions.find((v) => v.versionId === approved.activeVersionId) ?? approved.versions[0];
      if (activeVer) {
        setSelectedVersionId(activeVer.versionId);
        hydrateEditor(activeVer);
      }
      await loadCards();
      guided.markMilestone('patternApproved');
      setFeedback({
        severity: 'success',
        message: `Đã phê duyệt & tạo vector truy xuất RAG cho ${approved.code} (v${activeVer?.versionNo}). Các báo cáo mới từ thời điểm này sẽ đối chiếu tri thức này!`,
      });
    } catch (err) {
      setFeedback({
        severity: 'error',
        message: err instanceof Error ? err.message : 'Phê duyệt Pattern Card thất bại.',
      });
    } finally {
      setBusy(false);
    }
  };

  const handleRejectDraft = async () => {
    if (!detail || !currentVersion) return;
    setBusy(true);
    setFeedback(null);
    try {
      const updated = await apiClient.rejectPatternVersion(
        detail.patternId,
        currentVersion.versionId,
        currentVersion.revisionToken,
        decisionReason
      );
      setDetail(updated);
      await loadCards();
      setFeedback({ severity: 'success', message: 'Đã từ chối bản nháp; phiên bản active trước đó (nếu có) được giữ nguyên.' });
    } catch (err) {
      setFeedback({
        severity: 'error',
        message: err instanceof Error ? err.message : 'Không thể từ chối bản nháp.',
      });
    } finally {
      setBusy(false);
    }
  };

  const handleProposeRevision = async () => {
    if (!detail) return;
    setBusy(true);
    setFeedback(null);
    try {
      const updated = await apiClient.createPatternRevision(detail.patternId, []);
      setDetail(updated);
      const draftVer = updated.versions.find((v) => v.state === 'draft');
      if (draftVer) {
        setSelectedVersionId(draftVer.versionId);
        hydrateEditor(draftVer);
      }
      await loadCards();
      setFeedback({ severity: 'success', message: 'Đã khởi tạo phiên bản nháp mới để chuyên viên cập nhật tri thức.' });
    } catch (err) {
      setFeedback({
        severity: 'error',
        message: err instanceof Error ? err.message : 'Không thể tạo revision mới.',
      });
    } finally {
      setBusy(false);
    }
  };

  const handleConfirmRevoke = async () => {
    if (!detail || !detail.activeVersionId) return;
    setBusy(true);
    setFeedback(null);
    try {
      const updated = await apiClient.revokePatternCard(detail.patternId, detail.activeVersionId, revokeReason);
      setDetail(updated);
      setRevokeOpen(false);
      setRevokeReason('');
      await loadCards();
      setFeedback({
        severity: 'success',
        message: 'Đã thu hồi Pattern Card. Các lượt phân tích báo cáo mới sẽ ngừng trích dẫn thẻ này ngay lập tức.',
      });
    } catch (err) {
      setFeedback({
        severity: 'error',
        message: err instanceof Error ? err.message : 'Không thể thu hồi Pattern Card.',
      });
    } finally {
      setBusy(false);
    }
  };

  return (
    <Stack spacing={2.5}>
      <Box>
        <Typography variant="h1" sx={{ mb: 0.5 }}>
          Kho Tri thức Phòng ngừa — Scam Pattern Cards
        </Typography>
        <Typography variant="body2" color="text.secondary" className="sg-prose">
          Quản lý vòng đời tri thức có phiên bản: chỉ các phiên bản <strong>Đã duyệt · Đang hiệu lực</strong> trong cùng workspace mới được truy xuất bằng RAG để cảnh báo báo cáo tiếp theo.
        </Typography>
      </Box>

      {feedback && (
        <Alert severity={feedback.severity} onClose={() => setFeedback(null)}>
          {feedback.message}
        </Alert>
      )}

      <Grid container spacing={2.5}>
        <Grid size={{ xs: 12, lg: 4 }}>
          <Paper sx={{ p: 2 }}>
            <Stack spacing={1.25} sx={{ mb: 1.75 }}>
              <TextField
                size="small"
                placeholder="Tìm mã PAT-XXX hoặc tiêu đề…"
                value={searchQuery}
                onChange={(e) => setSearchQuery(e.target.value)}
              />
              <FormControl size="small" fullWidth>
                <InputLabel id="pattern-status-label">Lọc trạng thái thẻ</InputLabel>
                <Select
                  labelId="pattern-status-label"
                  label="Lọc trạng thái thẻ"
                  value={statusFilter}
                  onChange={(e) => setStatusFilter(e.target.value)}
                >
                  <MenuItem value="">Tất cả</MenuItem>
                  <MenuItem value="active">Đang hiệu lực (Active)</MenuItem>
                  <MenuItem value="draft">Có bản nháp (Draft)</MenuItem>
                  <MenuItem value="revoked">Đã thu hồi (Revoked)</MenuItem>
                </Select>
              </FormControl>
            </Stack>

            {loadingList ? (
              <Stack spacing={1}>
                <Skeleton variant="rounded" height={68} />
                <Skeleton variant="rounded" height={68} />
              </Stack>
            ) : cards.length === 0 ? (
              <Typography variant="body2" color="text.secondary" sx={{ py: 3, textAlign: 'center' }}>
                Chưa có Pattern Card nào. Hãy sang màn hình <strong>Không gian điều tra</strong>, chọn ít nhất 1 hồ sơ đã phân tích để AI đề xuất bản nháp đầu tiên.
              </Typography>
            ) : (
              <Stack spacing={1}>
                {cards.map((card) => {
                  const selected = card.patternId === selectedCardId;
                  return (
                    <Box
                      key={card.patternId}
                      onClick={() => {
                        setSelectedCardId(card.patternId);
                        setSearchParams({ selected: card.patternId });
                      }}
                      sx={{
                        p: 1.35,
                        borderRadius: 1,
                        cursor: 'pointer',
                        border: selected ? '1px solid #1D4ED8' : '1px solid #CBD5E1',
                        bgcolor: selected ? '#EFF6FF' : '#FFFFFF',
                        '&:hover': { bgcolor: selected ? '#EFF6FF' : '#F8FAFC' },
                      }}
                    >
                      <Stack direction="row" justifyContent="space-between" alignItems="center" sx={{ mb: 0.5 }}>
                        <Typography variant="caption" className="sg-mono" sx={{ fontWeight: 700, color: '#1E3A8A' }}>
                          {card.code} · {card.activeVersionNo ? `Active v${card.activeVersionNo}` : `Latest v${card.latestVersionNo}`}
                        </Typography>
                        <PatternStateBadge state={card.status} />
                      </Stack>
                      <Typography variant="subtitle2" sx={{ fontWeight: 600, color: '#0F172A' }}>
                        {card.title}
                      </Typography>
                      <Typography variant="caption" color="text.secondary">
                        Báo cáo căn cứ: {card.sourceCount} {card.hasDraftVersion ? '· Có bản nháp chờ duyệt' : ''}
                      </Typography>
                    </Box>
                  );
                })}
              </Stack>
            )}
          </Paper>
        </Grid>

        <Grid size={{ xs: 12, lg: 8 }}>
          <Paper sx={{ p: 2.5, minHeight: 540 }}>
            {loadingDetail ? (
              <Stack spacing={1.5}>
                <Skeleton variant="text" width="60%" height={36} />
                <Skeleton variant="rounded" height={280} />
              </Stack>
            ) : !detail || !currentVersion ? (
              <Box sx={{ py: 8, textAlign: 'center' }}>
                <Typography variant="subtitle1">Chọn một Pattern Card để xem hoặc phê duyệt</Typography>
              </Box>
            ) : (
              <Stack spacing={2.25}>
                <Stack
                  direction={{ xs: 'column', sm: 'row' }}
                  justifyContent="space-between"
                  alignItems={{ xs: 'flex-start', sm: 'center' }}
                  spacing={1.25}
                >
                  <Box>
                    <Stack direction="row" spacing={1} alignItems="center" sx={{ mb: 0.5 }}>
                      <Chip
                        size="small"
                        className="sg-mono"
                        label={`${detail.code} · Version ${currentVersion.versionNo}`}
                        sx={{ bgcolor: '#DBEAFE', color: '#1E3A8A' }}
                      />
                      <PatternStateBadge state={currentVersion.state} />
                    </Stack>
                    <Typography variant="h2">{detail.title}</Typography>
                  </Box>

                  <Stack direction="row" spacing={1} flexWrap="wrap">
                    {detail.versions.length > 1 && (
                      <FormControl size="small" sx={{ minWidth: 130 }}>
                        <InputLabel id="ver-select-lbl">Phiên bản</InputLabel>
                        <Select
                          labelId="ver-select-lbl"
                          label="Phiên bản"
                          value={currentVersion.versionId}
                          onChange={(e) => {
                            const v = detail.versions.find((x) => x.versionId === e.target.value);
                            if (v) {
                              setSelectedVersionId(v.versionId);
                              hydrateEditor(v);
                            }
                          }}
                        >
                          {detail.versions.map((v) => (
                            <MenuItem key={v.versionId} value={v.versionId}>
                              v{v.versionNo} ({v.state})
                            </MenuItem>
                          ))}
                        </Select>
                      </FormControl>
                    )}

                    {detail.status === 'active' && !detail.versions.some((v) => v.state === 'draft') && (
                      <Button
                        size="small"
                        variant="outlined"
                        startIcon={<AutoFixHighRoundedIcon />}
                        disabled={busy}
                        onClick={() => void handleProposeRevision()}
                      >
                        Tạo bản nháp Revision mới
                      </Button>
                    )}

                    {detail.status === 'active' && detail.activeVersionId && (
                      <Button
                        size="small"
                        variant="outlined"
                        color="error"
                        startIcon={<BlockRoundedIcon />}
                        disabled={busy}
                        onClick={() => setRevokeOpen(true)}
                      >
                        Thu hồi thẻ
                      </Button>
                    )}
                  </Stack>
                </Stack>

                <Divider />

                {currentVersion.state === 'draft' ? (
                  <Stack spacing={2}>
                    <Alert severity="warning">
                      Đây là <strong>Bản nháp (v{currentVersion.versionNo})</strong> do AI đề xuất từ báo cáo nguồn. Bản nháp hoàn toàn chưa được đưa vào kho truy xuất RAG cho tới khi chuyên viên kiểm tra điều kiện loại trừ và bấm Phê duyệt.
                    </Alert>

                    <Grid container spacing={1.75}>
                      <Grid size={{ xs: 12, sm: 8 }}>
                        <TextField
                          label="Tiêu đề Pattern Card"
                          fullWidth
                          size="small"
                          value={editTitle}
                          onChange={(e) => setEditTitle(e.target.value)}
                        />
                      </Grid>
                      <Grid size={{ xs: 12, sm: 4 }}>
                        <FormControl size="small" fullWidth>
                          <InputLabel id="suspected-type-lbl">Nhóm kịch bản</InputLabel>
                          <Select
                            labelId="suspected-type-lbl"
                            label="Nhóm kịch bản"
                            value={editSuspectedType}
                            onChange={(e) => setEditSuspectedType(e.target.value)}
                          >
                            <MenuItem value="refund_related">refund_related</MenuItem>
                            <MenuItem value="job_related">job_related</MenuItem>
                            <MenuItem value="impersonation">impersonation</MenuItem>
                            <MenuItem value="investment_related">investment_related</MenuItem>
                            <MenuItem value="other">other</MenuItem>
                          </Select>
                        </FormControl>
                      </Grid>
                      <Grid size={{ xs: 12 }}>
                        <TextField
                          label="Mục đích lừa đảo cốt lõi"
                          fullWidth
                          size="small"
                          value={editObjective}
                          onChange={(e) => setEditObjective(e.target.value)}
                        />
                      </Grid>
                      <Grid size={{ xs: 12, md: 6 }}>
                        <TextField
                          label="Cấu trúc hành vi (mỗi dòng 1 bước)"
                          multiline
                          minRows={3}
                          fullWidth
                          size="small"
                          value={editSteps}
                          onChange={(e) => setEditSteps(e.target.value)}
                        />
                      </Grid>
                      <Grid size={{ xs: 12, md: 6 }}>
                        <TextField
                          label="Đặc điểm nhận diện (mỗi dòng 1 dấu hiệu)"
                          multiline
                          minRows={3}
                          fullWidth
                          size="small"
                          value={editIndicators}
                          onChange={(e) => setEditIndicators(e.target.value)}
                        />
                      </Grid>
                      <Grid size={{ xs: 12, md: 6 }}>
                        <TextField
                          label="Điều kiện loại trừ bắt buộc (tránh cảnh báo nhầm tin hợp lệ)"
                          multiline
                          minRows={3}
                          fullWidth
                          size="small"
                          value={editExclusions}
                          onChange={(e) => setEditExclusions(e.target.value)}
                        />
                      </Grid>
                      <Grid size={{ xs: 12, md: 6 }}>
                        <TextField
                          label="Các biến thể ghi nhận (mỗi dòng 1 biến thể)"
                          multiline
                          minRows={3}
                          fullWidth
                          size="small"
                          value={editVariants}
                          onChange={(e) => setEditVariants(e.target.value)}
                        />
                      </Grid>
                      <Grid size={{ xs: 12 }}>
                        <TextField
                          label="Khuyến nghị phòng ngừa hiển thị cho người báo cáo (mỗi dòng 1 ý)"
                          multiline
                          minRows={3}
                          fullWidth
                          size="small"
                          value={editAdvice}
                          onChange={(e) => setEditAdvice(e.target.value)}
                        />
                      </Grid>
                    </Grid>

                    <Box sx={{ p: 1.75, bgcolor: '#F8FAFC', borderRadius: 1, border: '1px solid #CBD5E1' }}>
                      <FormControlLabel
                        control={
                          <Checkbox
                            checked={reviewConfirmed}
                            onChange={(e) => setReviewConfirmed(e.target.checked)}
                          />
                        }
                        label="Tôi xác nhận đã đối chiếu các báo cáo nguồn bên dưới, rà soát điều kiện loại trừ và đồng ý phát hành tri thức phòng ngừa này."
                      />
                      <TextField
                        size="small"
                        fullWidth
                        sx={{ mt: 1 }}
                        placeholder="Nhập lý do phê duyệt hoặc lý do từ chối bản nháp (tối thiểu 5 ký tự)…"
                        value={decisionReason}
                        onChange={(e) => setDecisionReason(e.target.value)}
                      />
                      <Stack direction="row" spacing={1} justifyContent="flex-end" sx={{ mt: 1.5 }}>
                        <Button
                          variant="outlined"
                          startIcon={<SaveOutlinedIcon />}
                          disabled={busy}
                          onClick={() => void handleSaveDraft()}
                        >
                          Lưu bản nháp
                        </Button>
                        <Button
                          variant="outlined"
                          color="error"
                          disabled={busy || decisionReason.trim().length < 5}
                          onClick={() => void handleRejectDraft()}
                        >
                          Từ chối nháp
                        </Button>
                        <Button
                          variant="contained"
                          color="primary"
                          startIcon={<PublishRoundedIcon />}
                          disabled={busy || !reviewConfirmed || decisionReason.trim().length < 5}
                          onClick={() => void handleApproveDraft()}
                        >
                          {busy ? 'Đang xử lý…' : `Phê duyệt & Phát hành v${currentVersion.versionNo}`}
                        </Button>
                      </Stack>
                    </Box>
                  </Stack>
                ) : (
                  <Stack spacing={2}>
                    <Box sx={{ p: 2, bgcolor: '#F8FAFC', borderRadius: 1, border: '1px solid #CBD5E1' }}>
                      <Typography variant="subtitle2" color="text.secondary">
                        Mục đích kịch bản ({currentVersion.content.suspectedType})
                      </Typography>
                      <Typography variant="body1" sx={{ mb: 1.5, fontWeight: 500 }}>
                        {currentVersion.content.objective}
                      </Typography>

                      <Grid container spacing={2}>
                        <Grid size={{ xs: 12, md: 6 }}>
                          <Typography variant="subtitle2" sx={{ mb: 0.5 }}>
                            Cấu trúc hành vi
                          </Typography>
                          <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap>
                            {currentVersion.content.behaviorSteps.map((s) => (
                              <Chip key={s} size="small" className="sg-mono" label={s} sx={{ bgcolor: '#E2E8F0' }} />
                            ))}
                          </Stack>
                        </Grid>
                        <Grid size={{ xs: 12, md: 6 }}>
                          <Typography variant="subtitle2" sx={{ mb: 0.5 }}>
                            Đặc điểm nhận diện
                          </Typography>
                          <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap>
                            {currentVersion.content.indicators.map((ind) => (
                              <Chip
                                key={ind}
                                size="small"
                                className="sg-mono"
                                label={ind}
                                sx={{ bgcolor: '#FEF3C7', color: '#92400E' }}
                              />
                            ))}
                          </Stack>
                        </Grid>
                      </Grid>

                      <Divider sx={{ my: 1.75 }} />

                      <Typography variant="subtitle2" sx={{ mb: 0.5 }}>
                        Điều kiện loại trừ (Tránh báo nhầm nội dung hợp lệ)
                      </Typography>
                      <Stack component="ul" spacing={0.4} sx={{ m: 0, pl: 2.25, mb: 1.5 }}>
                        {currentVersion.content.exclusionConditions.map((ex, i) => (
                          <Typography component="li" variant="body2" key={i}>
                            {ex}
                          </Typography>
                        ))}
                      </Stack>

                      <Typography variant="subtitle2" sx={{ mb: 0.5 }}>
                        Khuyến nghị phòng ngừa
                      </Typography>
                      <Stack component="ul" spacing={0.4} sx={{ m: 0, pl: 2.25 }}>
                        {currentVersion.content.preventionAdvice.map((adv, i) => (
                          <Typography component="li" variant="body2" key={i}>
                            {adv}
                          </Typography>
                        ))}
                      </Stack>
                    </Box>
                  </Stack>
                )}

                <Box>
                  <Typography variant="subtitle1" sx={{ mb: 0.75 }}>
                    Báo cáo làm căn cứ kiểm chứng ({currentVersion.content.sourceRefs.length})
                  </Typography>
                  <Stack spacing={0.75}>
                    {currentVersion.content.sourceRefs.map((sr) => (
                      <Box
                        key={sr.reportId}
                        sx={{ p: 1, bgcolor: '#F8FAFC', borderRadius: 1, border: '1px solid #CBD5E1' }}
                      >
                        <Typography variant="caption" className="sg-mono" sx={{ fontWeight: 700 }}>
                          Report #{sr.reportId.slice(0, 8).toUpperCase()} · Analysis #{sr.analysisId.slice(0, 8).toUpperCase()}
                        </Typography>
                        <Typography variant="body2" color="text.secondary">
                          {sr.note}
                        </Typography>
                      </Box>
                    ))}
                  </Stack>
                </Box>

                <Box>
                  <Typography variant="subtitle1" sx={{ mb: 0.75 }}>
                    Nhật ký kiểm toán & phê duyệt ({detail.auditTrail.length})
                  </Typography>
                  <Stack spacing={0.5}>
                    {detail.auditTrail.map((ev) => (
                      <Typography key={ev.id} variant="caption" color="text.secondary" className="sg-mono">
                        [{new Date(ev.createdAt).toLocaleString('vi-VN')}] {ev.actorRole} → {ev.action}
                        {ev.reason ? ` — "${ev.reason}"` : ''}
                      </Typography>
                    ))}
                  </Stack>
                </Box>
              </Stack>
            )}
          </Paper>
        </Grid>
      </Grid>

      <Dialog open={revokeOpen} onClose={() => !busy && setRevokeOpen(false)} maxWidth="sm" fullWidth>
        <DialogTitle sx={{ fontWeight: 700 }}>Thu hồi Pattern Card đang hoạt động</DialogTitle>
        <DialogContent dividers>
          <Typography variant="body2" sx={{ mb: 2 }}>
            Sau khi thu hồi, Pattern Card này sẽ ngay lập tức bị loại khỏi tập truy xuất RAG cho mọi báo cáo mới, nhưng lịch sử trích dẫn trên các báo cáo cũ vẫn được bảo toàn nguyên vẹn.
          </Typography>
          <TextField
            label="Lý do thu hồi (bắt buộc tối thiểu 5 ký tự)"
            fullWidth
            multiline
            minRows={2}
            value={revokeReason}
            onChange={(e) => setRevokeReason(e.target.value)}
          />
        </DialogContent>
        <DialogActions sx={{ px: 3, py: 1.5 }}>
          <Button onClick={() => setRevokeOpen(false)} disabled={busy}>
            Hủy
          </Button>
          <Button
            variant="contained"
            color="error"
            disabled={busy || revokeReason.trim().length < 5}
            onClick={() => void handleConfirmRevoke()}
          >
            {busy ? 'Đang thu hồi…' : 'Xác nhận thu hồi'}
          </Button>
        </DialogActions>
      </Dialog>
    </Stack>
  );
}
