import React, { useCallback, useEffect, useRef, useState } from 'react';
import { Alert, Box, Button, Skeleton, Stack } from '@mui/material';
import EditOutlinedIcon from '@mui/icons-material/EditOutlined';
import AddCircleOutlineRoundedIcon from '@mui/icons-material/AddCircleOutlineRounded';
import { apiClient } from '../api/client';
import type { ReporterReportDetail } from '../api/types';
import { useSession } from '../context/SessionContext';
import { useProtectShell } from '../features/protect/ProtectLayout';
import {
  isAbortError,
  mapProtectError,
  MAX_PROTECT_TEXT_LENGTH,
  toSafeProtectResult,
  type MappedProtectError,
  type SafeProtectResult,
} from '../features/protect/protectUtils';
import { ScamInput } from '../features/protect/ScamInput';
import { ProtectAnalyzingView } from '../features/protect/ProtectAnalyzingView';
import { RiskResult } from '../features/protect/RiskResult';
import { SafetyActionList } from '../features/protect/SafetyActionList';
import { EvidenceHighlights } from '../features/protect/EvidenceHighlights';
import { KnowledgeMatch } from '../features/protect/KnowledgeMatch';
import { ProtectDetailsAccordion } from '../features/protect/ProtectDetailsAccordion';

type ProtectPhase = 'input' | 'analyzing' | 'result';

function generateIdempotencyKey(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  return `${Date.now()}-${Math.random().toString(36).slice(2)}`;
}

export function ProtectPage() {
  const { session, sessionVersion, loading: sessionLoading, error: sessionError } = useSession();
  const {
    setActiveHistoryReportId,
    refreshHistory,
    registerSelectHistoryHandler,
  } = useProtectShell();

  const [phase, setPhase] = useState<ProtectPhase>('input');
  const [text, setText] = useState('');
  const [submittedTextSnapshot, setSubmittedTextSnapshot] = useState('');
  const [consentChecked, setConsentChecked] = useState(false);
  const [validationError, setValidationError] = useState<string | null>(null);

  const [idempotencyKey, setIdempotencyKey] = useState<string>(generateIdempotencyKey);
  const [pendingReportId, setPendingReportId] = useState<string | null>(null);
  const [requestError, setRequestError] = useState<MappedProtectError | null>(null);
  const [result, setResult] = useState<SafeProtectResult | null>(null);
  const [isHistoricalResult, setIsHistoricalResult] = useState(false);

  const activeAbortRef = useRef<AbortController | null>(null);
  const requestSeqRef = useRef(0);
  const resultHeadingRef = useRef<HTMLHeadingElement | null>(null);
  const shouldFocusResultRef = useRef(false);

  const abortActiveRequest = useCallback(() => {
    requestSeqRef.current += 1;
    if (activeAbortRef.current) {
      activeAbortRef.current.abort();
      activeAbortRef.current = null;
    }
  }, []);

  // Full transient cleanup whenever workspace changes, resets, expires, or role switches
  useEffect(() => {
    abortActiveRequest();
    setPhase('input');
    setText('');
    setSubmittedTextSnapshot('');
    setConsentChecked(false);
    setValidationError(null);
    setRequestError(null);
    setResult(null);
    setIsHistoricalResult(false);
    setPendingReportId(null);
    setActiveHistoryReportId(null);
    setIdempotencyKey(generateIdempotencyKey());
  }, [sessionVersion, abortActiveRequest, setActiveHistoryReportId]);

  useEffect(() => {
    return () => abortActiveRequest();
  }, [abortActiveRequest]);

  // Move focus & scroll cleanly to result heading when entering result state
  useEffect(() => {
    if (phase === 'result' && result && shouldFocusResultRef.current) {
      shouldFocusResultRef.current = false;
      const node = resultHeadingRef.current;
      if (node) {
        if (typeof node.scrollIntoView === 'function') {
          node.scrollIntoView({ behavior: 'smooth', block: 'start' });
        }
        node.focus({ preventScroll: true });
      }
    }
  }, [phase, result]);

  const handleSelectHistoryItem = useCallback(
    async (reportId: string) => {
      if (!session) return;
      abortActiveRequest();
      const seq = requestSeqRef.current;
      const controller = new AbortController();
      activeAbortRef.current = controller;

      setPhase('analyzing');
      setRequestError(null);
      setValidationError(null);

      try {
        const detail = await apiClient.getReportReporter(reportId, controller.signal);
        if (seq !== requestSeqRef.current || controller.signal.aborted) return;
        const safe = toSafeProtectResult(detail);
        setResult(safe);
        setSubmittedTextSnapshot(safe.sourceTextRedacted);
        setPendingReportId(safe.status === 'failed' ? safe.reportId : null);
        setIsHistoricalResult(true);
        setActiveHistoryReportId(reportId);
        shouldFocusResultRef.current = true;
        setPhase('result');
      } catch (err) {
        if (isAbortError(err) || seq !== requestSeqRef.current) return;
        setRequestError(mapProtectError(err));
        setPhase('input');
      } finally {
        if (activeAbortRef.current === controller) {
          activeAbortRef.current = null;
        }
      }
    },
    [session, abortActiveRequest, setActiveHistoryReportId]
  );

  useEffect(() => {
    registerSelectHistoryHandler((reportId) => {
      void handleSelectHistoryItem(reportId);
    });
    return () => registerSelectHistoryHandler(null);
  }, [registerSelectHistoryHandler, handleSelectHistoryItem]);

  const invalidateOldResultState = useCallback(() => {
    setResult(null);
    setIsHistoricalResult(false);
    setPendingReportId(null);
    setActiveHistoryReportId(null);
    setRequestError(null);
    setValidationError(null);
    setIdempotencyKey(generateIdempotencyKey());
  }, [setActiveHistoryReportId]);

  const handleTextChange = (nextText: string) => {
    setText(nextText);
    if (result || pendingReportId || requestError || validationError || isHistoricalResult) {
      invalidateOldResultState();
    }
  };

  const handleSelectScenario = (scenarioText: string) => {
    setText(scenarioText);
    invalidateOldResultState();
  };

  const handleClear = () => {
    abortActiveRequest();
    setText('');
    setSubmittedTextSnapshot('');
    setConsentChecked(false);
    setPhase('input');
    invalidateOldResultState();
  };

  const handleEditCurrentInput = () => {
    abortActiveRequest();
    const restoreText = text || submittedTextSnapshot;
    setText(restoreText);
    setPhase('input');
    setResult(null);
    setIsHistoricalResult(false);
    setPendingReportId(null);
    setActiveHistoryReportId(null);
    setRequestError(null);
    setValidationError(null);
    setIdempotencyKey(generateIdempotencyKey());
    requestAnimationFrame(() => {
      document.getElementById('protect-message-input')?.focus();
    });
  };

  const handleCheckAnother = () => {
    handleClear();
    requestAnimationFrame(() => {
      document.getElementById('protect-message-input')?.focus();
    });
  };

  const runAnalysisFlow = async (targetReportId: string | null, inputSnapshot: string) => {
    abortActiveRequest();
    const seq = requestSeqRef.current;
    const controller = new AbortController();
    activeAbortRef.current = controller;

    setPhase('analyzing');
    setRequestError(null);
    setValidationError(null);

    let reportId = targetReportId;
    try {
      if (!reportId) {
        const created = await apiClient.submitReport(
          inputSnapshot,
          idempotencyKey,
          controller.signal
        );
        if (seq !== requestSeqRef.current || controller.signal.aborted) return;
        reportId = created.reportId;
        setPendingReportId(reportId);
      }

      const analyzed = await apiClient.analyzeReport<ReporterReportDetail>(
        reportId,
        controller.signal
      );
      if (seq !== requestSeqRef.current || controller.signal.aborted) return;

      const safe = toSafeProtectResult(analyzed);
      setResult(safe);
      setSubmittedTextSnapshot(inputSnapshot);
      setIsHistoricalResult(false);
      setActiveHistoryReportId(safe.reportId);
      setPendingReportId(safe.status === 'failed' ? safe.reportId : null);
      setIdempotencyKey(generateIdempotencyKey());
      shouldFocusResultRef.current = true;
      setPhase('result');
      void refreshHistory();
    } catch (err) {
      if (isAbortError(err) || seq !== requestSeqRef.current) return;
      const mapped = mapProtectError(err);
      if (reportId) {
        // Persist report ID and render unified 'failed' outcome card so user has clear safety fallback & retry.
        setSubmittedTextSnapshot(inputSnapshot);
        setPendingReportId(reportId);
        setIsHistoricalResult(false);
        setResult({
          reportId,
          status: 'failed',
          sourceTextRedacted: inputSnapshot,
          createdAt: new Date().toISOString(),
          errorCode: mapped.code ?? 'ANALYSIS_INTERRUPTED',
          errorMessage: mapped.message,
          assessment: null,
        });
        setRequestError(mapped);
        shouldFocusResultRef.current = true;
        setPhase('result');
        void refreshHistory();
      } else {
        setRequestError(mapped);
        setPhase('input');
      }
    } finally {
      if (activeAbortRef.current === controller) {
        activeAbortRef.current = null;
      }
    }
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (phase === 'analyzing' || !session) return;

    const trimmed = text.trim();
    if (!trimmed) {
      setValidationError('Vui lòng dán nội dung tin nhắn cần kiểm tra trước khi gửi.');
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
        'Vui lòng tích xác nhận chỉ sử dụng dữ liệu giả lập hoặc đã ẩn danh phù hợp.'
      );
      return;
    }

    await runAnalysisFlow(pendingReportId, text);
  };

  const handleRetryAnalyze = async () => {
    if (phase === 'analyzing' || !session) return;
    const targetId = pendingReportId || result?.reportId;
    if (!targetId) return;
    await runAnalysisFlow(targetId, submittedTextSnapshot || text);
  };

  const handleCancelAnalyzing = () => {
    abortActiveRequest();
    setPhase('input');
  };

  if (sessionLoading && !session) {
    return (
      <Stack spacing={2.5} sx={{ maxWidth: 760, mx: 'auto' }}>
        <Skeleton variant="rounded" height={56} />
        <Skeleton variant="rounded" height={280} />
      </Stack>
    );
  }

  return (
    <Stack spacing={2.5}>
      {sessionError && (
        <Alert severity="error" role="alert">
          {sessionError}
        </Alert>
      )}

      {phase === 'input' && requestError && (
        <Alert severity="error" role="alert">
          {requestError.message}
        </Alert>
      )}

      {phase === 'input' && (
        <ScamInput
          text={text}
          consentChecked={consentChecked}
          validationError={validationError}
          submitting={false}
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
      )}

      {phase === 'analyzing' && <ProtectAnalyzingView onCancel={handleCancelAnalyzing} />}

      {phase === 'result' && result && (
        <Box
          sx={{
            display: 'grid',
            gridTemplateColumns: { xs: '1fr', md: 'minmax(0, 1.35fr) minmax(0, 1fr)' },
            gap: 2.5,
            alignItems: 'start',
          }}
        >
          <Box sx={{ gridColumn: { md: '1' } }}>
            <RiskResult
              result={result}
              headingRef={resultHeadingRef}
              isHistorical={isHistoricalResult}
              retrying={false}
              onRetryAnalyze={handleRetryAnalyze}
              onEditInput={!isHistoricalResult ? handleEditCurrentInput : undefined}
            />
          </Box>

          <Box sx={{ gridColumn: { md: '2' }, gridRow: { md: '1 / span 2' } }}>
            <SafetyActionList result={result} />
          </Box>

          <Stack spacing={2.5} sx={{ gridColumn: { md: '1' } }}>
            <EvidenceHighlights result={result} />
            <KnowledgeMatch result={result} />
            <ProtectDetailsAccordion result={result} />

            <Stack
              direction={{ xs: 'column', sm: 'row' }}
              spacing={1.5}
              sx={{ pt: 0.5 }}
            >
              <Button
                type="button"
                variant="contained"
                size="large"
                startIcon={<AddCircleOutlineRoundedIcon />}
                onClick={handleCheckAnother}
              >
                Kiểm tra nội dung khác
              </Button>
              {!isHistoricalResult && (
                <Button
                  type="button"
                  variant="outlined"
                  size="large"
                  startIcon={<EditOutlinedIcon />}
                  onClick={handleEditCurrentInput}
                  sx={{ borderColor: '#E5E7EB', color: 'text.primary', bgcolor: '#FFFFFF' }}
                >
                  Chỉnh sửa tin nhắn này
                </Button>
              )}
            </Stack>
          </Stack>
        </Box>
      )}
    </Stack>
  );
}
