import { useCallback, useEffect, useState } from 'react';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  Chip,
  Divider,
  FormControl,
  Grid2 as Grid,
  InputLabel,
  MenuItem,
  Paper,
  Select,
  Skeleton,
  Stack,
  Tab,
  Tabs,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from '@mui/material';
import NoteAddOutlinedIcon from '@mui/icons-material/NoteAddOutlined';
import ReplayRoundedIcon from '@mui/icons-material/ReplayRounded';
import CheckCircleOutlineRoundedIcon from '@mui/icons-material/CheckCircleOutlineRounded';
import CancelOutlinedIcon from '@mui/icons-material/CancelOutlined';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { apiClient } from '../api/client';
import type {
  AnalystReportDetail,
  EvidenceCandidate,
  ReportEvidenceResponse,
  ReportListItem,
  SimilarMatchesResponse,
} from '../api/types';
import { EvidenceGraphSvg } from '../components/EvidenceGraphSvg';
import {
  HighlightedSourceText,
  KnowledgeStatusBadge,
  ReportStatusBadge,
  RiskLevelBadge,
} from '../components/StatusBadges';
import { useSession } from '../context/SessionContext';
import { useGuidedJourney } from '../features/guided/GuidedJourneyContext';

const VALID_REPORT_FILTERS = new Set(['analyzed', 'pending', 'failed']);

export function InvestigationPage() {
  const { session, switchRole } = useSession();
  const guided = useGuidedJourney();
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();

  const initialStatus = searchParams.get('status') ?? '';
  const initialTab = searchParams.get('tab') === 'evidence' ? 1 : 0;

  const [statusFilter, setStatusFilter] = useState<string>(
    VALID_REPORT_FILTERS.has(initialStatus) ? initialStatus : ''
  );
  const [reports, setReports] = useState<ReportListItem[]>([]);
  const [loadingList, setLoadingList] = useState(false);

  const [selectedReportId, setSelectedReportId] = useState<string | null>(null);
  const [checkedForDraft, setCheckedForDraft] = useState<string[]>([]);
  const [creatingDraft, setCreatingDraft] = useState(false);

  const [detail, setDetail] = useState<AnalystReportDetail | null>(null);
  const [similar, setSimilar] = useState<SimilarMatchesResponse | null>(null);
  const [evidence, setEvidence] = useState<ReportEvidenceResponse | null>(null);
  const [loadingDetail, setLoadingDetail] = useState(false);
  const [analyzing, setAnalyzing] = useState(false);
  const [pageError, setPageError] = useState<string | null>(null);

  const [activeTab, setActiveTab] = useState<number>(initialTab);
  const [evidenceView, setEvidenceView] = useState<'table' | 'graph'>('table');
  const [reviewReasons, setReviewReasons] = useState<Record<string, string>>({});
  const [reviewingId, setReviewingId] = useState<string | null>(null);

  const isAnalyst = session?.role === 'analyst';

  const loadList = useCallback(async () => {
    if (!isAnalyst) return;
    setLoadingList(true);
    try {
      const res = await apiClient.listReports(statusFilter || undefined, 1, 50);
      setReports(res.items);
      if (!selectedReportId && res.items.length > 0) {
        setSelectedReportId(res.items[0].reportId);
      }
    } catch (err) {
      setPageError(err instanceof Error ? err.message : 'Không thể tải danh sách hồ sơ.');
    } finally {
      setLoadingList(false);
    }
  }, [isAnalyst, statusFilter, selectedReportId]);

  const loadWorkspaceDetail = useCallback(async (reportId: string) => {
    if (!isAnalyst) return;
    setLoadingDetail(true);
    setPageError(null);
    try {
      const [det, sim, ev] = await Promise.all([
        apiClient.getReportAnalyst(reportId),
        apiClient.getSimilarMatches(reportId),
        apiClient.getReportEvidence(reportId),
      ]);
      setDetail(det);
      setSimilar(sim);
      setEvidence(ev);
    } catch (err) {
      setPageError(err instanceof Error ? err.message : 'Không thể tải chi tiết điều tra.');
    } finally {
      setLoadingDetail(false);
    }
  }, [isAnalyst]);

  useEffect(() => {
    void loadList();
  }, [loadList]);

  useEffect(() => {
    if (selectedReportId && isAnalyst) {
      void loadWorkspaceDetail(selectedReportId);
      guided.markMilestone('evidenceReviewed');
    }
  }, [selectedReportId, isAnalyst, loadWorkspaceDetail, guided]);

  if (!isAnalyst) {
    return (
      <Paper sx={{ p: 4, textAlign: 'center', maxWidth: 620, mx: 'auto', mt: 3 }}>
        <Typography variant="h2" sx={{ mb: 1 }}>
          Không gian điều tra dành cho Chuyên viên (Analyst)
        </Typography>
        <Typography variant="body2" color="text.secondary" sx={{ mb: 2.5 }}>
          Bạn đang ở vai trò Người báo cáo nên hệ thống cách ly toàn bộ hồ sơ của người khác. Trong bản demo, bạn có thể chuyển sang vai trò Chuyên viên để rà soát bằng chứng và tạo Pattern Card.
        </Typography>
        <Button variant="contained" onClick={() => void switchRole('analyst')}>
          Chuyển sang vai trò Chuyên viên (Analyst)
        </Button>
      </Paper>
    );
  }

  const toggleDraftSelection = (reportId: string) => {
    setCheckedForDraft((prev) =>
      prev.includes(reportId) ? prev.filter((id) => id !== reportId) : [...prev, reportId]
    );
  };

  const handleCreateDraft = async () => {
    if (checkedForDraft.length === 0) return;
    setCreatingDraft(true);
    setPageError(null);
    try {
      const created = await apiClient.createPatternDraft(checkedForDraft);
      navigate(`/patterns?selected=${created.patternId}`);
    } catch (err) {
      setPageError(err instanceof Error ? err.message : 'Không thể tạo Pattern Card nháp.');
    } finally {
      setCreatingDraft(false);
    }
  };

  const handleAnalyzeSelected = async (reportId: string) => {
    setAnalyzing(true);
    setPageError(null);
    try {
      await apiClient.analyzeReport(reportId);
      await loadList();
      await loadWorkspaceDetail(reportId);
    } catch (err) {
      setPageError(err instanceof Error ? err.message : 'Phân tích báo cáo gặp lỗi.');
      await loadList();
      await loadWorkspaceDetail(reportId);
    } finally {
      setAnalyzing(false);
    }
  };

  const handleReviewEvidence = async (link: EvidenceCandidate, decision: 'accepted' | 'rejected') => {
    const reason = (reviewReasons[link.evidenceLinkId] ?? '').trim();
    if (reason.length < 5) {
      setPageError('Vui lòng nhập lý do kiểm chứng tối thiểu 5 ký tự trước khi xác nhận/bác bỏ liên kết.');
      return;
    }
    setReviewingId(link.evidenceLinkId);
    setPageError(null);
    try {
      await apiClient.reviewEvidence(link.evidenceLinkId, decision, reason);
      if (selectedReportId) {
        const updatedEv = await apiClient.getReportEvidence(selectedReportId);
        setEvidence(updatedEv);
      }
    } catch (err) {
      setPageError(err instanceof Error ? err.message : 'Không thể lưu kết quả review bằng chứng.');
    } finally {
      setReviewingId(null);
    }
  };

  return (
    <Stack spacing={2.5}>
      <Stack
        direction={{ xs: 'column', md: 'row' }}
        justifyContent="space-between"
        alignItems={{ xs: 'flex-start', md: 'center' }}
        spacing={1.5}
      >
        <Box>
          <Typography variant="h1" sx={{ mb: 0.5 }}>
            Không gian Điều tra Gian lận
          </Typography>
          <Typography variant="body2" color="text.secondary">
            Tách biệt rõ ràng giữa <strong>Tương đồng hành vi ngữ nghĩa</strong> và <strong>Bằng chứng định danh trùng khớp</strong>; chọn các hồ sơ đã rà soát để kết tinh thành Pattern Card.
          </Typography>
        </Box>

        <Button
          variant="contained"
          startIcon={<NoteAddOutlinedIcon />}
          disabled={checkedForDraft.length === 0 || creatingDraft}
          onClick={() => void handleCreateDraft()}
        >
          {creatingDraft
            ? 'AI đang đề xuất bản nháp…'
            : `Tạo Pattern Card nháp (${checkedForDraft.length} hồ sơ chọn)`}
        </Button>
      </Stack>

      {pageError && (
        <Alert severity="error" onClose={() => setPageError(null)}>
          {pageError}
        </Alert>
      )}

      <Grid container spacing={2.5}>
        <Grid size={{ xs: 12, lg: 4 }}>
          <Paper sx={{ p: 2 }}>
            <Stack direction="row" justifyContent="space-between" alignItems="center" sx={{ mb: 1.5 }}>
              <Typography variant="h3">Hàng đợi hồ sơ ({reports.length})</Typography>
              <FormControl size="small" sx={{ minWidth: 145 }}>
                <InputLabel id="filter-status-label">Trạng thái</InputLabel>
                <Select
                  labelId="filter-status-label"
                  label="Trạng thái"
                  value={statusFilter}
                  onChange={(e) => setStatusFilter(e.target.value)}
                >
                  <MenuItem value="">Tất cả</MenuItem>
                  <MenuItem value="analyzed">Đã phân tích</MenuItem>
                  <MenuItem value="pending">Chờ phân tích</MenuItem>
                  <MenuItem value="failed">Phân tích lỗi</MenuItem>
                </Select>
              </FormControl>
            </Stack>

            {loadingList ? (
              <Stack spacing={1}>
                <Skeleton variant="rounded" height={68} />
                <Skeleton variant="rounded" height={68} />
                <Skeleton variant="rounded" height={68} />
              </Stack>
            ) : reports.length === 0 ? (
              <Typography variant="body2" color="text.secondary" sx={{ py: 3, textAlign: 'center' }}>
                Chưa có báo cáo nào trong workspace. Bạn có thể tạo báo cáo mới ở màn hình Tiếp nhận hoặc bấm Đặt lại kèm dữ liệu mẫu.
              </Typography>
            ) : (
              <Stack spacing={1} sx={{ maxHeight: 640, overflowY: 'auto', pr: 0.5 }}>
                {reports.map((item) => {
                  const isSelected = item.reportId === selectedReportId;
                  const canSelectForDraft = item.status === 'analyzed';
                  const isChecked = checkedForDraft.includes(item.reportId);

                  return (
                    <Box
                      key={item.reportId}
                      onClick={() => setSelectedReportId(item.reportId)}
                      sx={{
                        p: 1.25,
                        borderRadius: 1,
                        cursor: 'pointer',
                        border: isSelected ? '1px solid #1D4ED8' : '1px solid #CBD5E1',
                        bgcolor: isSelected ? '#EFF6FF' : '#FFFFFF',
                        '&:hover': { bgcolor: isSelected ? '#EFF6FF' : '#F8FAFC' },
                      }}
                    >
                      <Stack direction="row" justifyContent="space-between" alignItems="center">
                        <Stack direction="row" alignItems="center" spacing={0.5}>
                          <Checkbox
                            size="small"
                            disabled={!canSelectForDraft}
                            checked={isChecked}
                            onClick={(e) => e.stopPropagation()}
                            onChange={() => toggleDraftSelection(item.reportId)}
                            inputProps={{
                              'aria-label': `Chọn hồ sơ ${item.reportId.slice(0, 8)} làm nguồn Pattern Card`,
                            }}
                          />
                          <Typography variant="caption" className="sg-mono" sx={{ fontWeight: 700 }}>
                            #{item.reportId.slice(0, 8).toUpperCase()}
                          </Typography>
                        </Stack>
                        <ReportStatusBadge status={item.status} />
                      </Stack>

                      <Typography variant="body2" sx={{ my: 0.5, color: '#0F172A' }}>
                        {item.previewText}
                      </Typography>

                      <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap>
                        <RiskLevelBadge level={item.latestRiskLevel} />
                        {item.suspectedType && (
                          <Chip
                            size="small"
                            className="sg-mono"
                            label={item.suspectedType}
                            sx={{ bgcolor: '#F1F5F9', color: '#334155' }}
                          />
                        )}
                      </Stack>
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
                <Skeleton variant="text" width="50%" height={36} />
                <Skeleton variant="rounded" height={110} />
                <Skeleton variant="rounded" height={240} />
              </Stack>
            ) : !detail ? (
              <Box sx={{ py: 8, textAlign: 'center' }}>
                <Typography variant="subtitle1">Chọn một hồ sơ ở danh sách bên trái để điều tra</Typography>
              </Box>
            ) : (
              <Stack spacing={2.25}>
                <Stack
                  direction={{ xs: 'column', sm: 'row' }}
                  justifyContent="space-between"
                  alignItems={{ xs: 'flex-start', sm: 'center' }}
                  spacing={1}
                >
                  <Box>
                    <Typography variant="h2">
                      Hồ sơ <span className="sg-mono">#{detail.reportId.slice(0, 8).toUpperCase()}</span>
                    </Typography>
                    <Typography variant="caption" color="text.secondary">
                      Tạo lúc {new Date(detail.createdAt).toLocaleString('vi-VN')}
                    </Typography>
                  </Box>
                  <Stack direction="row" spacing={1} alignItems="center">
                    <ReportStatusBadge status={detail.status} />
                    {(detail.status === 'pending' || detail.status === 'failed') && (
                      <Button
                        size="small"
                        variant="contained"
                        startIcon={<ReplayRoundedIcon />}
                        disabled={analyzing}
                        onClick={() => void handleAnalyzeSelected(detail.reportId)}
                      >
                        {analyzing ? 'Đang chạy AI…' : 'Chạy phân tích AI'}
                      </Button>
                    )}
                  </Stack>
                </Stack>

                <Box sx={{ p: 1.75, bgcolor: '#F8FAFC', borderRadius: 1, border: '1px solid #CBD5E1' }}>
                  <Typography variant="caption" sx={{ fontWeight: 700, color: '#475569', display: 'block', mb: 0.75 }}>
                    VĂN BẢN ĐÃ ẨN DANH & THỰC THỂ ĐƯỢC XÁC MINH VỊ TRÍ (UTF-16 SPAN)
                  </Typography>
                  <HighlightedSourceText
                    text={detail.sourceTextRedacted}
                    highlights={[
                      ...detail.entities.map((e) => ({
                        start: e.spanStart,
                        length: e.spanLength,
                        label: `${e.kind}${e.isGenericExcluded ? ' (Định danh chung — loại trừ liên kết)' : ''}`,
                        tone: e.isGenericExcluded ? ('muted' as const) : ('entity' as const),
                      })),
                      ...(detail.extraction?.indicators ?? [])
                        .filter((i) => i.spanStart !== null && i.spanLength !== null)
                        .map((i) => ({
                          start: i.spanStart!,
                          length: i.spanLength!,
                          label: `Indicator: ${i.kind}`,
                          tone: 'warn' as const,
                        })),
                    ]}
                  />
                  {detail.entities.length > 0 && (
                    <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap sx={{ mt: 1.25 }}>
                      {detail.entities.map((ent) => (
                        <Chip
                          key={ent.entityId}
                          size="small"
                          className="sg-mono"
                          label={`${ent.kind}: ${ent.displayMasked} [${ent.spanStart}..${ent.spanStart + ent.spanLength}]${
                            ent.isGenericExcluded ? ' · Loại trừ chung' : ''
                          }`}
                          sx={{
                            bgcolor: ent.isGenericExcluded ? '#F1F5F9' : '#DBEAFE',
                            color: ent.isGenericExcluded ? '#475569' : '#1E3A8A',
                          }}
                        />
                      ))}
                    </Stack>
                  )}
                </Box>

                {detail.extraction && (
                  <Box sx={{ p: 1.75, borderRadius: 1, border: '1px solid #CBD5E1' }}>
                    <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1} sx={{ mb: 1 }}>
                      <Typography variant="subtitle1">Cấu trúc hành vi do AI trích xuất</Typography>
                      <Stack direction="row" spacing={1}>
                        <RiskLevelBadge level={detail.assessment?.riskLevel} />
                        <KnowledgeStatusBadge status={detail.assessment?.knowledgeStatus} />
                      </Stack>
                    </Stack>

                    <Grid container spacing={1.5}>
                      <Grid size={{ xs: 12, sm: 4 }}>
                        <Typography variant="caption" color="text.secondary">
                          Nhóm nghi vấn
                        </Typography>
                        <Typography variant="body2" className="sg-mono" sx={{ fontWeight: 600 }}>
                          {detail.extraction.suspectedType}
                        </Typography>
                      </Grid>
                      <Grid size={{ xs: 12, sm: 4 }}>
                        <Typography variant="caption" color="text.secondary">
                          Vai trò tự xưng
                        </Typography>
                        <Typography variant="body2" className="sg-mono">
                          {detail.extraction.claimedRole ?? '—'}
                        </Typography>
                      </Grid>
                      <Grid size={{ xs: 12, sm: 4 }}>
                        <Typography variant="caption" color="text.secondary">
                          Hành động yêu cầu
                        </Typography>
                        <Typography variant="body2" className="sg-mono">
                          {detail.extraction.requestedAction ?? '—'}
                        </Typography>
                      </Grid>
                    </Grid>

                    {detail.extraction.behaviorSteps.length > 0 && (
                      <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap sx={{ mt: 1.25 }}>
                        {detail.extraction.behaviorSteps.map((step) => (
                          <Chip
                            key={step}
                            size="small"
                            className="sg-mono"
                            label={step}
                            sx={{ bgcolor: '#F1F5F9', color: '#0F172A' }}
                          />
                        ))}
                      </Stack>
                    )}
                  </Box>
                )}

                <Divider />

                <Box>
                  <Tabs
                    value={activeTab}
                    onChange={(_, val: number) => setActiveTab(val)}
                    aria-label="Phân tách Tương đồng hành vi và Bằng chứng thực thể"
                  >
                    <Tab
                      label={`1. Tương đồng hành vi (${similar?.similarReports.length ?? 0} hồ sơ · ${
                        similar?.candidatePatterns.length ?? 0
                      } card)`}
                    />
                    <Tab
                      label={`2. Bằng chứng thực thể (${evidence?.evidenceLinks.length ?? 0} liên kết định danh)`}
                    />
                  </Tabs>

                  {activeTab === 0 && similar && (
                    <Stack spacing={2} sx={{ pt: 2 }}>
                      <Alert severity="info">
                        {similar.retrievalNote}
                      </Alert>

                      <Box>
                        <Typography variant="subtitle1" sx={{ mb: 1 }}>
                          Pattern Card đang hoạt động có cấu trúc tương đồng
                        </Typography>
                        {similar.candidatePatterns.length === 0 ? (
                          <Typography variant="body2" color="text.secondary">
                            Chưa có Pattern Card đã duyệt nào vượt ngưỡng tương đồng cấu hình.
                          </Typography>
                        ) : (
                          <Stack spacing={1}>
                            {similar.candidatePatterns.map((cp) => (
                              <Box
                                key={cp.versionId}
                                sx={{ p: 1.5, borderRadius: 1, border: '1px solid #BBF7D0', bgcolor: '#F0FDF4' }}
                              >
                                <Stack direction="row" justifyContent="space-between" alignItems="center">
                                  <Typography variant="subtitle2" sx={{ fontWeight: 700, color: '#14532D' }}>
                                    <span className="sg-mono">
                                      {cp.patternCode} · v{cp.versionNo}
                                    </span>{' '}
                                    — {cp.title}
                                  </Typography>
                                  <Chip
                                    size="small"
                                    className="sg-mono"
                                    label={`Cosine: ${cp.similarityScore.toFixed(3)}`}
                                    sx={{ bgcolor: '#DCFCE7', color: '#166534' }}
                                  />
                                </Stack>
                                <Typography variant="body2" sx={{ mt: 0.5 }}>
                                  {cp.objective}
                                </Typography>
                              </Box>
                            ))}
                          </Stack>
                        )}
                      </Box>

                      <Box>
                        <Typography variant="subtitle1" sx={{ mb: 1 }}>
                          Hồ sơ khác có hành vi tương đồng trong Workspace
                        </Typography>
                        {similar.similarReports.length === 0 ? (
                          <Typography variant="body2" color="text.secondary">
                            Chưa tìm thấy hồ sơ khác có mô tả hành vi tương đồng vượt ngưỡng.
                          </Typography>
                        ) : (
                          <Stack spacing={1}>
                            {similar.similarReports.map((sr) => (
                              <Box
                                key={sr.reportId}
                                sx={{ p: 1.5, borderRadius: 1, border: '1px solid #CBD5E1', bgcolor: '#FFFFFF' }}
                              >
                                <Stack direction="row" justifyContent="space-between" alignItems="center" sx={{ mb: 0.5 }}>
                                  <Button
                                    size="small"
                                    className="sg-mono"
                                    onClick={() => setSelectedReportId(sr.reportId)}
                                    sx={{ p: 0, minWidth: 0 }}
                                  >
                                    #{sr.reportId.slice(0, 8).toUpperCase()}
                                  </Button>
                                  <Chip
                                    size="small"
                                    className="sg-mono"
                                    label={`Cosine hành vi: ${sr.similarityScore.toFixed(3)}`}
                                    sx={{ bgcolor: '#EFF6FF', color: '#1E40AF', border: '1px solid #BFDBFE' }}
                                  />
                                </Stack>
                                <Typography variant="body2" sx={{ mb: 0.75 }}>
                                  {sr.previewText}
                                </Typography>
                                {sr.sharedBehaviorSteps.length > 0 && (
                                  <Typography variant="caption" color="text.secondary">
                                    Bước hành vi chung: <span className="sg-mono">{sr.sharedBehaviorSteps.join(', ')}</span>
                                  </Typography>
                                )}
                              </Box>
                            ))}
                          </Stack>
                        )}
                      </Box>
                    </Stack>
                  )}

                  {activeTab === 1 && evidence && (
                    <Stack spacing={2} sx={{ pt: 2 }}>
                      <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1}>
                        <Typography variant="caption" color="text.secondary" sx={{ flex: 1 }}>
                          {evidence.disclaimer}
                        </Typography>
                        <ToggleButtonGroup
                          size="small"
                          exclusive
                          value={evidenceView}
                          onChange={(_, v: 'table' | 'graph' | null) => v && setEvidenceView(v)}
                        >
                          <ToggleButton value="table">Bảng kiểm chứng</ToggleButton>
                          <ToggleButton value="graph">Đồ thị bằng chứng</ToggleButton>
                        </ToggleButtonGroup>
                      </Stack>

                      {evidenceView === 'graph' ? (
                        <EvidenceGraphSvg
                          nodes={evidence.graphNodes}
                          edges={evidence.graphEdges}
                          onSelectPeerReport={(id) => setSelectedReportId(id)}
                        />
                      ) : evidence.evidenceLinks.length === 0 ? (
                        <Box sx={{ p: 3, textAlign: 'center', bgcolor: '#F8FAFC', borderRadius: 1, border: '1px dashed #CBD5E1' }}>
                          <Typography variant="body2" color="text.secondary">
                            Không có định danh giả lập đủ điều kiện nào trùng khớp chính xác với hồ sơ khác trong workspace. (Các báo cáo chỉ giống kịch bản nhưng khác định danh sẽ chỉ xuất hiện ở tab Tương đồng hành vi).
                          </Typography>
                        </Box>
                      ) : (
                        <Stack spacing={1.5}>
                          {evidence.evidenceLinks.map((link) => (
                            <Box
                              key={link.evidenceLinkId}
                              sx={{ p: 1.75, borderRadius: 1, border: '1px solid #CBD5E1', bgcolor: '#FFFFFF' }}
                            >
                              <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1}>
                                <Stack direction="row" spacing={1} alignItems="center">
                                  <Chip
                                    size="small"
                                    className="sg-mono"
                                    label={`${link.entityKind}: ${link.displayMasked}`}
                                    sx={{ bgcolor: '#DBEAFE', color: '#1E3A8A' }}
                                  />
                                  <Typography variant="body2">
                                    trùng với hồ sơ{' '}
                                    <Button
                                      size="small"
                                      className="sg-mono"
                                      onClick={() => setSelectedReportId(link.peerReportId)}
                                      sx={{ p: 0, minWidth: 0 }}
                                    >
                                      #{link.peerReportId.slice(0, 8).toUpperCase()}
                                    </Button>
                                  </Typography>
                                </Stack>
                                <Chip
                                  size="small"
                                  label={
                                    link.state === 'accepted'
                                      ? 'Đã xác nhận liên kết (suspected)'
                                      : link.state === 'rejected'
                                      ? 'Đã bác bỏ liên kết'
                                      : 'Ứng viên chờ review'
                                  }
                                  sx={{
                                    bgcolor:
                                      link.state === 'accepted'
                                        ? '#F0FDF4'
                                        : link.state === 'rejected'
                                        ? '#FEF2F2'
                                        : '#FFFBEB',
                                    color:
                                      link.state === 'accepted'
                                        ? '#166534'
                                        : link.state === 'rejected'
                                        ? '#991B1B'
                                        : '#92400E',
                                  }}
                                />
                              </Stack>

                              <Typography variant="caption" className="sg-mono" color="text.secondary" sx={{ display: 'block', mt: 0.5 }}>
                                Mức bằng chứng: {link.strength} · Vị trí nguồn hiện tại [{link.currentSpanStart}..{link.currentSpanStart + link.currentSpanLength}] · Hồ sơ đối ứng [{link.peerSpanStart}..{link.peerSpanStart + link.peerSpanLength}]
                              </Typography>

                              <Typography variant="body2" sx={{ mt: 0.75, color: '#334155' }}>
                                Trích đoạn hồ sơ đối ứng: “{link.peerPreviewText}”
                              </Typography>

                              {link.reviewReason && (
                                <Typography variant="caption" sx={{ display: 'block', mt: 0.75, color: '#0F172A' }}>
                                  <strong>Ghi chú kiểm toán gần nhất:</strong> {link.reviewReason}
                                </Typography>
                              )}

                              <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ mt: 1.25 }}>
                                <TextField
                                  size="small"
                                  fullWidth
                                  placeholder="Nhập lý do nghiệp vụ kiểm chứng liên kết (tối thiểu 5 ký tự)…"
                                  value={reviewReasons[link.evidenceLinkId] ?? ''}
                                  onChange={(e) =>
                                    setReviewReasons((prev) => ({
                                      ...prev,
                                      [link.evidenceLinkId]: e.target.value,
                                    }))
                                  }
                                />
                                <Button
                                  size="small"
                                  variant="outlined"
                                  color="success"
                                  startIcon={<CheckCircleOutlineRoundedIcon />}
                                  disabled={reviewingId === link.evidenceLinkId}
                                  onClick={() => void handleReviewEvidence(link, 'accepted')}
                                >
                                  Chấp nhận
                                </Button>
                                <Button
                                  size="small"
                                  variant="outlined"
                                  color="error"
                                  startIcon={<CancelOutlinedIcon />}
                                  disabled={reviewingId === link.evidenceLinkId}
                                  onClick={() => void handleReviewEvidence(link, 'rejected')}
                                >
                                  Bác bỏ
                                </Button>
                              </Stack>
                            </Box>
                          ))}
                        </Stack>
                      )}
                    </Stack>
                  )}
                </Box>
              </Stack>
            )}
          </Paper>
        </Grid>
      </Grid>
    </Stack>
  );
}
