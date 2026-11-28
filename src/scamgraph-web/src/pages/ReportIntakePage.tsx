import React, { useCallback, useEffect, useState } from 'react';
import {
  Alert,
  Box,
  Button,
  Chip,
  Divider,
  Grid2 as Grid,
  Paper,
  Skeleton,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import SendRoundedIcon from '@mui/icons-material/SendRounded';
import ReplayRoundedIcon from '@mui/icons-material/ReplayRounded';
import FactCheckOutlinedIcon from '@mui/icons-material/FactCheckOutlined';
import { apiClient } from '../api/client';
import type { ReporterReportDetail, ReportListItem } from '../api/types';
import {
  HighlightedSourceText,
  KnowledgeStatusBadge,
  PatternStateBadge,
  ReportStatusBadge,
  RiskLevelBadge,
} from '../components/StatusBadges';
import { useSession } from '../context/SessionContext';

const SYNTHETIC_PRESETS = [
  {
    label: '1. Kịch bản hoàn tiền #1 (DEMO_ACCOUNT_REFUND_01)',
    text: '[DỮ LIỆU GIẢ LẬP] Người gửi tự xưng nhân viên chăm sóc khách hàng thông báo đơn hàng lỗi được hoàn tiền, yêu cầu chuyển khoản phí xác minh tới DEMO_ACCOUNT_REFUND_01 hoặc truy cập cổng refund-portal-01.invalid.',
  },
  {
    label: '2. Kịch bản hoàn tiền #2 (Trùng định danh DEMO_ACCOUNT_REFUND_01)',
    text: '[DỮ LIỆU GIẢ LẬP] Bộ phận bồi hoàn sàn thương mại liên hệ thông báo có khoản hoàn trả giao dịch, đề nghị nộp phí trước vào tài khoản DEMO_ACCOUNT_REFUND_01 qua trang refund-portal-01.invalid để giải ngân.',
  },
  {
    label: '3. Biến thể hoàn tiền mới (Khác định danh — Kiểm tra RAG sau duyệt)',
    text: '[DỮ LIỆU GIẢ LẬP] Tin nhắn mạo danh đơn vị vận chuyển báo hoàn tiền kiện hàng thất lạc nhưng yêu cầu thanh toán phí kích hoạt hồ sơ vào DEMO_ACCOUNT_VARIANT_88.',
  },
  {
    label: '4. Thông báo hợp lệ / Hard Negative (Kiểm tra không báo nhầm)',
    text: '[DỮ LIỆU GIẢ LẬP] Thông báo bảo trì hệ thống định kỳ và biên lai giao dịch định kỳ hợp lệ: Đơn vị hỗ trợ không thu bất kỳ khoản phí nào, không yêu cầu cung cấp OTP; vui lòng tra cứu trực tiếp trên ứng dụng chính thức.',
  },
];

export function ReportIntakePage() {
  const { session, loading: sessionLoading } = useSession();
  const [text, setText] = useState('');
  const [idempotencyKey, setIdempotencyKey] = useState(() => crypto.randomUUID());
  const [submitting, setSubmitting] = useState(false);
  const [submitError, setSubmitError] = useState<string | null>(null);

  const [reports, setReports] = useState<ReportListItem[]>([]);
  const [loadingList, setLoadingList] = useState(false);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [detail, setDetail] = useState<ReporterReportDetail | null>(null);
  const [loadingDetail, setLoadingDetail] = useState(false);

  const loadReports = useCallback(async () => {
    if (!session) return;
    setLoadingList(true);
    try {
      const page = await apiClient.listReports(undefined, 1, 20);
      setReports(page.items);
      if (!selectedId && page.items.length > 0) {
        setSelectedId(page.items[0].reportId);
      }
    } catch {
      // Handled gracefully in UI
    } finally {
      setLoadingList(false);
    }
  }, [session, selectedId]);

  const loadDetail = useCallback(async (id: string) => {
    setLoadingDetail(true);
    try {
      const d = await apiClient.getReportReporter(id);
      setDetail(d);
    } catch (err) {
      setSubmitError(err instanceof Error ? err.message : 'Không thể tải chi tiết báo cáo.');
    } finally {
      setLoadingDetail(false);
    }
  }, []);

  useEffect(() => {
    void loadReports();
  }, [loadReports]);

  useEffect(() => {
    if (selectedId) {
      void loadDetail(selectedId);
    } else {
      setDetail(null);
    }
  }, [selectedId, loadDetail]);

  const handleSubmitAndAnalyze = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!text.trim()) return;
    setSubmitting(true);
    setSubmitError(null);
    try {
      const created = await apiClient.submitReport(text, idempotencyKey);
      setSelectedId(created.reportId);
      setText('');
      setIdempotencyKey(crypto.randomUUID());

      try {
        await apiClient.analyzeReport(created.reportId);
      } catch (analyzeErr) {
        setSubmitError(
          analyzeErr instanceof Error
            ? analyzeErr.message
            : 'Báo cáo đã được lưu nhưng lượt phân tích AI gặp lỗi. Bạn có thể bấm Thử phân tích lại.'
        );
      }

      await loadReports();
      await loadDetail(created.reportId);
    } catch (err) {
      setSubmitError(err instanceof Error ? err.message : 'Không thể gửi báo cáo.');
    } finally {
      setSubmitting(false);
    }
  };

  const handleRetryAnalyze = async (reportId: string) => {
    setSubmitting(true);
    setSubmitError(null);
    try {
      await apiClient.analyzeReport(reportId);
      await loadReports();
      await loadDetail(reportId);
    } catch (err) {
      setSubmitError(err instanceof Error ? err.message : 'Thử phân tích lại chưa thành công.');
      await loadReports();
      await loadDetail(reportId);
    } finally {
      setSubmitting(false);
    }
  };

  const assessment = detail?.assessment;

  return (
    <Stack spacing={2.5}>
      <Box>
        <Typography variant="h1" sx={{ mb: 0.5 }}>
          Tiếp nhận & Kiểm tra Báo cáo Đáng ngờ
        </Typography>
        <Typography variant="body2" color="text.secondary" className="sg-prose">
          Gửi nội dung tin nhắn hoặc yêu cầu giao dịch giả lập để AI trích xuất hành vi và đối chiếu với kho Pattern Card đã được chuyên viên phê duyệt.
        </Typography>
      </Box>

      <Grid container spacing={2.5}>
        <Grid size={{ xs: 12, lg: 5 }}>
          <Stack spacing={2}>
            <Paper sx={{ p: 2.25 }}>
              <Typography variant="h3" sx={{ mb: 1 }}>
                Nhập nội dung báo cáo giả lập
              </Typography>

              <Stack direction="row" spacing={0.75} useFlexGap flexWrap="wrap" sx={{ mb: 1.5 }}>
                {SYNTHETIC_PRESETS.map((preset) => (
                  <Chip
                    key={preset.label}
                    size="small"
                    label={preset.label}
                    onClick={() => {
                      setText(preset.text);
                      setIdempotencyKey(crypto.randomUUID());
                    }}
                    sx={{
                      cursor: 'pointer',
                      bgcolor: '#F8FAFC',
                      border: '1px solid #CBD5E1',
                      '&:hover': { bgcolor: '#EFF6FF', borderColor: '#93C5FD' },
                    }}
                  />
                ))}
              </Stack>

              <Box component="form" onSubmit={(e) => void handleSubmitAndAnalyze(e)}>
                <TextField
                  label="Nội dung tin nhắn / tình huống cần kiểm tra (chỉ dùng dữ liệu giả lập)"
                  multiline
                  minRows={5}
                  maxRows={10}
                  fullWidth
                  value={text}
                  onChange={(e) => setText(e.target.value)}
                  disabled={submitting}
                  inputProps={{ maxLength: 4000 }}
                  helperText={`${text.length} / 4000 ký tự · Các SĐT/email/URL ngoài .invalid sẽ tự động bị che ẩn danh trước khi gọi AI.`}
                />

                {submitError && (
                  <Alert severity="error" sx={{ mt: 1.5 }}>
                    {submitError}
                  </Alert>
                )}

                <Stack direction="row" justifyContent="flex-end" sx={{ mt: 1.75 }}>
                  <Button
                    type="submit"
                    variant="contained"
                    startIcon={<SendRoundedIcon />}
                    disabled={!session || sessionLoading || submitting || text.trim().length === 0}
                  >
                    {sessionLoading
                      ? 'Đang khởi tạo Workspace…'
                      : submitting
                      ? 'Đang gửi & phân tích AI…'
                      : 'Gửi & Phân tích báo cáo'}
                  </Button>
                </Stack>
              </Box>
            </Paper>

            <Paper sx={{ p: 2.25 }}>
              <Typography variant="h3" sx={{ mb: 1.25 }}>
                Lịch sử báo cáo trong phiên ({reports.length})
              </Typography>
              {loadingList ? (
                <Stack spacing={1}>
                  <Skeleton variant="rounded" height={58} />
                  <Skeleton variant="rounded" height={58} />
                </Stack>
              ) : reports.length === 0 ? (
                <Typography variant="body2" color="text.secondary">
                  Chưa có báo cáo nào. Chọn một kịch bản mẫu phía trên hoặc nhập nội dung để bắt đầu.
                </Typography>
              ) : (
                <Stack spacing={1}>
                  {reports.map((item) => {
                    const selected = item.reportId === selectedId;
                    return (
                      <Box
                        key={item.reportId}
                        onClick={() => setSelectedId(item.reportId)}
                        sx={{
                          p: 1.25,
                          borderRadius: 1,
                          cursor: 'pointer',
                          border: selected ? '1px solid #1D4ED8' : '1px solid #CBD5E1',
                          bgcolor: selected ? '#EFF6FF' : '#FFFFFF',
                          '&:hover': { bgcolor: selected ? '#EFF6FF' : '#F8FAFC' },
                        }}
                      >
                        <Stack direction="row" justifyContent="space-between" alignItems="center" sx={{ mb: 0.5 }}>
                          <Typography variant="caption" className="sg-mono" sx={{ fontWeight: 600, color: '#334155' }}>
                            #{item.reportId.slice(0, 8).toUpperCase()}
                          </Typography>
                          <ReportStatusBadge status={item.status} />
                        </Stack>
                        <Typography variant="body2" sx={{ color: '#0F172A', mb: 0.75 }}>
                          {item.previewText}
                        </Typography>
                        <RiskLevelBadge level={item.latestRiskLevel} />
                      </Box>
                    );
                  })}
                </Stack>
              )}
            </Paper>
          </Stack>
        </Grid>

        <Grid size={{ xs: 12, lg: 7 }}>
          <Paper sx={{ p: 2.5, minHeight: 420 }}>
            {loadingDetail ? (
              <Stack spacing={1.5}>
                <Skeleton variant="text" width="55%" height={34} />
                <Skeleton variant="rounded" height={90} />
                <Skeleton variant="rounded" height={160} />
              </Stack>
            ) : !detail ? (
              <Box sx={{ py: 6, textAlign: 'center' }}>
                <FactCheckOutlinedIcon sx={{ fontSize: 40, color: '#64748B', mb: 1 }} />
                <Typography variant="subtitle1">Chưa chọn báo cáo để xem kết quả</Typography>
                <Typography variant="body2" color="text.secondary">
                  Kết quả phân tích hành vi, điều kiện loại trừ và khuyến nghị phòng ngừa sẽ hiển thị tại đây.
                </Typography>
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
                      Kết quả đánh giá báo cáo{' '}
                      <span className="sg-mono">#{detail.reportId.slice(0, 8).toUpperCase()}</span>
                    </Typography>
                    <Typography variant="caption" color="text.secondary">
                      Ghi nhận lúc {new Date(detail.createdAt).toLocaleString('vi-VN')}
                    </Typography>
                  </Box>
                  <Stack direction="row" spacing={1} alignItems="center">
                    <ReportStatusBadge status={detail.status} />
                    {(detail.status === 'failed' || detail.status === 'pending') && (
                      <Button
                        size="small"
                        variant="outlined"
                        startIcon={<ReplayRoundedIcon />}
                        disabled={submitting}
                        onClick={() => void handleRetryAnalyze(detail.reportId)}
                      >
                        Thử phân tích lại
                      </Button>
                    )}
                  </Stack>
                </Stack>

                {detail.status === 'failed' && (
                  <Alert severity="error">
                    <strong>Chưa thể hoàn tất phân tích AI ({detail.errorCode ?? 'ERROR'}):</strong>{' '}
                    {detail.errorMessage ?? 'Nhà cung cấp AI không sẵn sàng hoặc thiếu cấu hình khóa API.'} Hệ thống giữ nguyên trạng thái chưa kết luận thay vì suy đoán an toàn giả.
                  </Alert>
                )}

                <Box sx={{ p: 1.75, bgcolor: '#F8FAFC', borderRadius: 1, border: '1px solid #CBD5E1' }}>
                  <Typography variant="caption" sx={{ fontWeight: 700, color: '#475569', display: 'block', mb: 0.75 }}>
                    NỘI DUNG ĐÃ ẨN DANH & ĐỐI CHIẾU TRÍCH DẪN NGUỒN
                  </Typography>
                  <HighlightedSourceText
                    text={detail.sourceTextRedacted}
                    highlights={(assessment?.matchedIndicators ?? [])
                      .filter((i) => i.spanStart !== null && i.spanLength !== null)
                      .map((i) => ({
                        start: i.spanStart!,
                        length: i.spanLength!,
                        label: `Dấu hiệu: ${i.kind}`,
                        tone: 'warn' as const,
                      }))}
                  />
                </Box>

                {assessment && (
                  <>
                    <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
                      <RiskLevelBadge level={assessment.riskLevel} />
                      <KnowledgeStatusBadge status={assessment.knowledgeStatus} />
                    </Stack>

                    <Box>
                      <Typography variant="subtitle1" sx={{ mb: 0.5 }}>
                        Tóm tắt nhận định
                      </Typography>
                      <Typography variant="body1" className="sg-prose">
                        {assessment.summary}
                      </Typography>
                    </Box>

                    <Divider />

                    {assessment.patternCitations.length > 0 && (
                      <Box>
                        <Typography variant="subtitle1" sx={{ mb: 1 }}>
                          Tri thức phòng ngừa đã kiểm chứng được trích dẫn ({assessment.patternCitations.length})
                        </Typography>
                        <Stack spacing={1.25}>
                          {assessment.patternCitations.map((cit) => (
                            <Box
                              key={`${cit.patternCode}-v${cit.versionNo}`}
                              sx={{
                                p: 1.75,
                                borderRadius: 1,
                                bgcolor: '#F0FDF4',
                                border: '1px solid #BBF7D0',
                              }}
                            >
                              <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1}>
                                <Typography variant="subtitle2" sx={{ fontWeight: 700, color: '#14532D' }}>
                                  <span className="sg-mono">
                                    {cit.patternCode} · v{cit.versionNo}
                                  </span>{' '}
                                  — {cit.title}
                                </Typography>
                                <PatternStateBadge state={cit.cardCurrentStatus} />
                              </Stack>
                              <Typography variant="body2" sx={{ mt: 0.75, color: '#166534' }}>
                                {cit.matchReason}
                              </Typography>
                            </Box>
                          ))}
                        </Stack>
                      </Box>
                    )}

                    <Grid container spacing={2}>
                      <Grid size={{ xs: 12, md: 6 }}>
                        <Typography variant="subtitle1" sx={{ mb: 0.75 }}>
                          Dấu hiệu ghi nhận từ văn bản nguồn
                        </Typography>
                        {assessment.matchedIndicators.length === 0 ? (
                          <Typography variant="body2" color="text.secondary">
                            Không có trích dẫn dấu hiệu rủi ro trực tiếp trong văn bản.
                          </Typography>
                        ) : (
                          <Stack spacing={0.75}>
                            {assessment.matchedIndicators.map((ind, idx) => (
                              <Box
                                key={idx}
                                sx={{ p: 1, bgcolor: '#FFFBEB', border: '1px solid #FDE68A', borderRadius: 1 }}
                              >
                                <Typography variant="caption" className="sg-mono" sx={{ fontWeight: 600, color: '#92400E' }}>
                                  {ind.kind}
                                </Typography>
                                <Typography variant="body2" sx={{ color: '#0F172A' }}>
                                  “{ind.quote}”
                                </Typography>
                              </Box>
                            ))}
                          </Stack>
                        )}
                      </Grid>

                      <Grid size={{ xs: 12, md: 6 }}>
                        <Typography variant="subtitle1" sx={{ mb: 0.75 }}>
                          Kiểm tra điều kiện loại trừ & Điểm chưa rõ
                        </Typography>
                        <Stack spacing={0.75}>
                          {assessment.exclusionChecks.map((ex, idx) => (
                            <Box
                              key={idx}
                              sx={{ p: 1, bgcolor: '#F8FAFC', border: '1px solid #CBD5E1', borderRadius: 1 }}
                            >
                              <Typography variant="caption" sx={{ fontWeight: 700, color: '#1E3A8A' }}>
                                [{ex.status === 'matched' ? 'Khớp loại trừ' : ex.status === 'not_matched' ? 'Không khớp loại trừ' : 'Chưa rõ'}] {ex.condition}
                              </Typography>
                              <Typography variant="body2" color="text.secondary">
                                {ex.rationale}
                              </Typography>
                            </Box>
                          ))}
                          {assessment.unknowns.length > 0 && (
                            <Typography variant="caption" color="text.secondary">
                              Yếu tố chưa thể xác minh: {assessment.unknowns.join(', ')}
                            </Typography>
                          )}
                        </Stack>
                      </Grid>
                    </Grid>

                    <Box sx={{ p: 1.75, bgcolor: '#EFF6FF', borderRadius: 1, border: '1px solid #BFDBFE' }}>
                      <Typography variant="subtitle2" sx={{ fontWeight: 700, color: '#1E3A8A', mb: 0.75 }}>
                        Khuyến nghị xác minh an toàn
                      </Typography>
                      <Stack component="ul" spacing={0.5} sx={{ m: 0, pl: 2.25 }}>
                        {assessment.advice.map((adv, idx) => (
                          <Typography component="li" variant="body2" key={idx} sx={{ color: '#0F172A' }}>
                            {adv}
                          </Typography>
                        ))}
                      </Stack>
                    </Box>
                  </>
                )}
              </Stack>
            )}
          </Paper>
        </Grid>
      </Grid>
    </Stack>
  );
}
