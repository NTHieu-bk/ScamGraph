import React, { useCallback, useEffect, useRef, useState } from 'react';
import {
  Alert,
  Box,
  Button,
  Collapse,
  Divider,
  Paper,
  Skeleton,
  Stack,
  Typography,
} from '@mui/material';
import ExpandMoreRoundedIcon from '@mui/icons-material/ExpandMoreRounded';
import ExpandLessRoundedIcon from '@mui/icons-material/ExpandLessRounded';
import HistoryRoundedIcon from '@mui/icons-material/HistoryRounded';
import ShieldRoundedIcon from '@mui/icons-material/ShieldRounded';
import { apiClient } from '../api/client';
import type { ReporterReportDetail, ReportListItem } from '../api/types';
import { ReportStatusBadge, RiskLevelBadge } from '../components/StatusBadges';
import { useSession } from '../context/SessionContext';
import {
  isAbortError,
  mapProtectError,
  MAX_PROTECT_TEXT_LENGTH,
  toSafeProtectResult,
  type MappedProtectError,
  type SafeProtectResult,
} from '../features/protect/protectUtils';
import { ScamInput } from '../features/protect/ScamInput';
import { RiskResult } from '../features/protect/RiskResult';
import { EvidenceHighlights } from '../features/protect/EvidenceHighlights';
import { KnowledgeMatch } from '../features/protect/KnowledgeMatch';
import { SafetyActionList } from '../features/protect/SafetyActionList';

function generateIdempotencyKey(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  return `${Date.now()}-${Math.random().toString(36).slice(2)}`;
}

export function ProtectPage() {
  const { session, sessionVersion, loading: sessionLoading, error: sessionError } = useSession();

  const [text, setText] = useState('');
  const [consentChecked, setConsentChecked] = useState(false);
  const [validationError, setValidationError] = useState<string | null>(null);

  const [idempotencyKey, setIdempotencyKey] = useState<string>(generateIdempotencyKey);
  const [pendingReportId, setPendingReportId] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [requestError, setRequestError] = useState<MappedProtectError | null>(null);
  const [result, setResult] = useState<SafeProtectResult | null>(null);

  const [historyOpen, setHistoryOpen] = useState(false);
  const [historyItems, setHistoryItems] = useState<ReportListItem[]>([]);
  const [loadingHistory, setLoadingHistory] = useState(false);
  const [loadingDetail, setLoadingDetail] = useState(false);

  const activeAbortRef = useRef<AbortController | null>(null);
  const resultSectionRef = useRef<HTMLDivElement | null>(null);

  const abortActiveRequest = useCallback(() => {
    if (activeAbortRef.current) {
      activeAbortRef.current.abort();
      activeAbortRef.current = null;
    }
  }, []);

  const loadHistory = useCallback(async (signal?: AbortSignal) => {
    if (!session) return;
    setLoadingHistory(true);
    try {
      const page = await apiClient.listReports(undefined, 1, 5, signal);
      setHistoryItems(page.items);
    } catch (err) {
      if (!isAbortError(err)) {
        setHistoryItems([]);
      }
    } finally {
      setLoadingHistory(false);
    }
  }, [session]);

  // Reset transient check state cleanly on workspace reset, expiry, or role change
  useEffect(() => {
    abortActiveRequest();
    setSubmitting(false);
    setRequestError(null);
    setValidationError(null);
    setResult(null);
    setPendingReportId(null);
    setConsentChecked(false);
    setIdempotencyKey(generateIdempotencyKey());
  }, [sessionVersion, abortActiveRequest]);

  useEffect(() => {
    const controller = new AbortController();
    if (session) {
      void loadHistory(controller.signal);
    }
    return () => {
      controller.abort();
    };
  }, [session, sessionVersion, loadHistory]);

  useEffect(() => {
    return () => abortActiveRequest();
  }, [abortActiveRequest]);

  const handleTextChange = (nextText: string) => {
    setText(nextText);
    setValidationError(null);
    if (pendingReportId) {
      setPendingReportId(null);
      setIdempotencyKey(generateIdempotencyKey());
    }
  };

  const handleSelectScenario = (scenarioText: string) => {
    setText(scenarioText);
    setValidationError(null);
    setRequestError(null);
    setPendingReportId(null);
    setIdempotencyKey(generateIdempotencyKey());
  };

  const handleClear = () => {
    abortActiveRequest();
    setText('');
    setConsentChecked(false);
    setValidationError(null);
    setRequestError(null);
    setResult(null);
    setPendingReportId(null);
    setIdempotencyKey(generateIdempotencyKey());
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (submitting || !session) return;

    const trimmed = text.trim();
    if (!trimmed) {
      setValidationError('Vui lòng dán hoặc nhập nội dung tin nhắn cần kiểm tra trước khi gửi.');
      return;
    }
    if (text.length > MAX_PROTECT_TEXT_LENGTH) {
      setValidationError(
        `Nội dung đang vượt quá ${MAX_PROTECT_TEXT_LENGTH.toLocaleString('vi-VN')} ký tự. Vui lòng rút gọn đoạn hội thoại trọng tâm.`
      );
      return;
    }
    if (!consentChecked) {
      setValidationError(
        'Vui lòng tích xác nhận nội dung kiểm tra là dữ liệu tổng hợp/giả lập hoặc đã che thông tin nhạy cảm.'
      );
      return;
    }

    abortActiveRequest();
    const controller = new AbortController();
    activeAbortRef.current = controller;

    setSubmitting(true);
    setValidationError(null);
    setRequestError(null);

    let reportId = pendingReportId;
    try {
      if (!reportId) {
        const created = await apiClient.submitReport(text, idempotencyKey, controller.signal);
        reportId = created.reportId;
        setPendingReportId(reportId);
      }

      const analyzed = await apiClient.analyzeReport<ReporterReportDetail>(reportId, controller.signal);
      setResult(toSafeProtectResult(analyzed));
      setPendingReportId(null);
      setIdempotencyKey(generateIdempotencyKey());
      void loadHistory(controller.signal);
    } catch (err) {
      if (isAbortError(err)) return;
      setRequestError(mapProtectError(err));
      if (reportId) {
        void loadHistory(controller.signal);
      }
    } finally {
      if (activeAbortRef.current === controller) {
        activeAbortRef.current = null;
      }
      setSubmitting(false);
    }
  };

  const handleRetryAnalyze = async () => {
    if (submitting || !session) return;
    const targetId = pendingReportId || result?.reportId;
    if (!targetId) return;

    abortActiveRequest();
    const controller = new AbortController();
    activeAbortRef.current = controller;

    setSubmitting(true);
    setRequestError(null);
    try {
      const analyzed = await apiClient.analyzeReport<ReporterReportDetail>(targetId, controller.signal);
      setResult(toSafeProtectResult(analyzed));
      setPendingReportId(null);
      void loadHistory(controller.signal);
    } catch (err) {
      if (isAbortError(err)) return;
      setRequestError(mapProtectError(err));
    } finally {
      if (activeAbortRef.current === controller) {
        activeAbortRef.current = null;
      }
      setSubmitting(false);
    }
  };

  const handleSelectHistoryItem = async (reportId: string) => {
    abortActiveRequest();
    const controller = new AbortController();
    activeAbortRef.current = controller;

    setLoadingDetail(true);
    setRequestError(null);
    try {
      const detail = await apiClient.getReportReporter(reportId, controller.signal);
      setResult(toSafeProtectResult(detail));
    } catch (err) {
      if (!isAbortError(err)) {
        setRequestError(mapProtectError(err));
      }
    } finally {
      if (activeAbortRef.current === controller) {
        activeAbortRef.current = null;
      }
      setLoadingDetail(false);
    }
  };

  const handleCheckAnother = () => {
    handleClear();
    const input = document.getElementById('protect-message-input');
    input?.focus();
  };

  if (sessionLoading && !session) {
    return (
      <Box sx={{ maxWidth: 820, mx: 'auto' }}>
        <Stack spacing={2}>
          <Skeleton variant="rounded" height={72} />
          <Skeleton variant="rounded" height={280} />
        </Stack>
      </Box>
    );
  }

  return (
    <Box sx={{ maxWidth: 820, mx: 'auto' }}>
      <Stack spacing={2.5}>
        <Box>
          <Stack direction="row" spacing={1} alignItems="center" sx={{ mb: 0.75 }}>
            <ShieldRoundedIcon color="primary" />
            <Typography variant="h5" component="h1" sx={{ fontWeight: 800 }}>
              Kiểm tra dấu hiệu lừa đảo trước khi chuyển tiền
            </Typography>
          </Stack>
          <Typography variant="body2" color="text.secondary">
            Công cụ bảo vệ người dùng cá nhân của ScamGraph V5: dán tin nhắn hoặc yêu cầu chuyển khoản để rà soát hành vi đáng ngờ và đối chiếu Pattern Card đã kiểm duyệt.
          </Typography>
        </Box>

        {sessionError && (
          <Alert severity="error" role="alert">
            {sessionError}
          </Alert>
        )}

        <ScamInput
          text={text}
          consentChecked={consentChecked}
          validationError={validationError}
          submitting={submitting}
          disabled={!session}
          onTextChange={handleTextChange}
          onConsentChange={(checked) => {
            setConsentChecked(checked);
            setValidationError(null);
          }}
          onSelectScenario={handleSelectScenario}
          onClear={handleClear}
          onSubmit={handleSubmit}
        />

        {requestError && (
          <Alert
            severity="error"
            role="alert"
            action={
              requestError.retryable && pendingReportId ? (
                <Button color="inherit" size="small" onClick={handleRetryAnalyze} disabled={submitting}>
                  Thử phân tích lại
                </Button>
              ) : undefined
            }
          >
            {requestError.message}
          </Alert>
        )}

        {(submitting || loadingDetail) && (
          <Paper
            elevation={0}
            sx={{ p: 2.5, borderRadius: 2.5, border: '1px solid', borderColor: 'divider' }}
          >
            <Stack spacing={1.5}>
              <Skeleton variant="text" width="45%" height={32} />
              <Skeleton variant="rounded" height={88} />
              <Skeleton variant="rounded" height={64} />
            </Stack>
          </Paper>
        )}

        {result && !submitting && !loadingDetail && (
          <Stack ref={resultSectionRef} spacing={2}>
            <RiskResult
              result={result}
              retrying={submitting}
              onRetryAnalyze={handleRetryAnalyze}
            />
            <EvidenceHighlights result={result} />
            <KnowledgeMatch result={result} />
            <SafetyActionList result={result} onCheckAnother={handleCheckAnother} />
          </Stack>
        )}

        <Paper
          elevation={0}
          sx={{
            p: 2,
            borderRadius: 2.5,
            border: '1px solid',
            borderColor: 'divider',
            bgcolor: '#FFFFFF',
          }}
        >
          <Button
            type="button"
            fullWidth
            color="inherit"
            onClick={() => setHistoryOpen((prev) => !prev)}
            endIcon={historyOpen ? <ExpandLessRoundedIcon /> : <ExpandMoreRoundedIcon />}
            startIcon={<HistoryRoundedIcon color="action" />}
            sx={{ justifyContent: 'space-between', fontWeight: 700, minHeight: 44 }}
          >
            <span>Lịch sử kiểm tra gần đây trong workspace ({historyItems.length})</span>
          </Button>

          <Collapse in={historyOpen}>
            <Divider sx={{ my: 1.5 }} />
            {loadingHistory ? (
              <Skeleton variant="rounded" height={64} />
            ) : historyItems.length === 0 ? (
              <Typography variant="body2" color="text.secondary">
                Chưa có lượt kiểm tra nào trong workspace hiện tại.
              </Typography>
            ) : (
              <Stack spacing={1}>
                {historyItems.map((item) => (
                  <Box
                    key={item.reportId}
                    onClick={() => handleSelectHistoryItem(item.reportId)}
                    role="button"
                    tabIndex={0}
                    onKeyDown={(ev) => {
                      if (ev.key === 'Enter' || ev.key === ' ') {
                        ev.preventDefault();
                        void handleSelectHistoryItem(item.reportId);
                      }
                    }}
                    sx={{
                      p: 1.25,
                      borderRadius: 1.5,
                      border: '1px solid',
                      borderColor: result?.reportId === item.reportId ? 'primary.main' : 'divider',
                      cursor: 'pointer',
                      bgcolor: result?.reportId === item.reportId ? '#F8FAFC' : '#FFFFFF',
                      '&:hover': { bgcolor: '#F8FAFC' },
                    }}
                  >
                    <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" sx={{ mb: 0.5 }}>
                      <ReportStatusBadge status={item.status} />
                      <RiskLevelBadge level={item.latestRiskLevel} />
                    </Stack>
                    <Typography variant="body2" color="text.primary" noWrap>
                      {item.previewText}
                    </Typography>
                  </Box>
                ))}
              </Stack>
            )}
          </Collapse>
        </Paper>
      </Stack>
    </Box>
  );
}
