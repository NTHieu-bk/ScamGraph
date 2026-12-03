import React, { useCallback, useEffect, useRef, useState } from 'react';
import { Alert, Box, Button, Paper, Skeleton, Stack, Typography } from '@mui/material';
import EditOutlinedIcon from '@mui/icons-material/EditOutlined';
import AddCircleOutlineRoundedIcon from '@mui/icons-material/AddCircleOutlineRounded';
import ExploreOutlinedIcon from '@mui/icons-material/ExploreOutlined';
import ShieldOutlinedIcon from '@mui/icons-material/ShieldOutlined';
import { useNavigate } from 'react-router-dom';
import { apiClient } from '../api/client';
import type { ReporterReportDetail } from '../api/types';
import { useSession } from '../context/SessionContext';
import { useGuidedJourney } from '../features/guided/GuidedJourneyContext';
import { useProtectShell } from '../features/protect/ProtectLayout';
import {
  isAbortError,
  mapProtectError,
  MAX_PROTECT_TEXT_LENGTH,
  toSafeProtectResult,
  type MappedProtectError,
  type SafeProtectResult,
} from '../features/protect/protectUtils';
import { ScamInput, type ProtectInputMode } from '../features/protect/ScamInput';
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
  const navigate = useNavigate();
  const guided = useGuidedJourney();
  const {
    setActiveHistoryReportId,
    refreshHistory,
    registerSelectHistoryHandler,
  } = useProtectShell();

  const [phase, setPhase] = useState<ProtectPhase>('input');

  // Strict separation: current draft composer state
  const [text, setText] = useState('');
  const [consentChecked, setConsentChecked] = useState(false);
  const [validationError, setValidationError] = useState<string | null>(null);
  const [idempotencyKey, setIdempotencyKey] = useState<string>(generateIdempotencyKey);
  const [draftPendingReportId, setDraftPendingReportId] = useState<string | null>(null);
  const [draftRedactedText, setDraftRedactedText] = useState<string | null>(null);
  const [submittedDraftSnapshot, setSubmittedDraftSnapshot] = useState('');

  // Strict separation: rendered result & error state
  const [requestError, setRequestError] = useState<MappedProtectError | null>(null);
  const [result, setResult] = useState<SafeProtectResult | null>(null);
  const [isHistoricalResult, setIsHistoricalResult] = useState(false);

  // M5 Image Intelligence state (memory/URL-safe, revoked on replace/unmount/reset)
  const [inputMode, setInputMode] = useState<ProtectInputMode>('text');
  const [selectedImageFile, setSelectedImageFile] = useState<File | null>(null);
  const [imagePreviewUrl, setImagePreviewUrl] = useState<string | null>(null);
  const [imageConsentChecked, setImageConsentChecked] = useState(false);
  const [extractingImage, setExtractingImage] = useState(false);
  const [extractedText, setExtractedText] = useState<string | null>(null);
  const [extractedWarnings, setExtractedWarnings] = useState<string[]>([]);
  const [extractedTruncated, setExtractedTruncated] = useState(false);
  const previewUrlRef = useRef<string | null>(null);

  const revokePreviewUrl = useCallback(() => {
    if (previewUrlRef.current) {
      URL.revokeObjectURL(previewUrlRef.current);
      previewUrlRef.current = null;
    }
    setImagePreviewUrl(null);
  }, []);

  const clearImageWorkflowState = useCallback(() => {
    revokePreviewUrl();
    setSelectedImageFile(null);
    setImageConsentChecked(false);
    setExtractingImage(false);
    setExtractedText(null);
    setExtractedWarnings([]);
    setExtractedTruncated(false);
  }, [revokePreviewUrl]);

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
    setInputMode('text');
    clearImageWorkflowState();
    setText('');
    setSubmittedDraftSnapshot('');
    setConsentChecked(false);
    setValidationError(null);
    setRequestError(null);
    setResult(null);
    setIsHistoricalResult(false);
    setDraftPendingReportId(null);
    setDraftRedactedText(null);
    setActiveHistoryReportId(null);
    setIdempotencyKey(generateIdempotencyKey());
  }, [sessionVersion, abortActiveRequest, clearImageWorkflowState, setActiveHistoryReportId]);

  useEffect(() => {
    return () => {
      abortActiveRequest();
      revokePreviewUrl();
    };
  }, [abortActiveRequest, revokePreviewUrl]);

  // Consume Step 7 unseen eSIM variant text when triggered from Guided Journey (never auto-submits!)
  useEffect(() => {
    if (!guided.pendingProtectDraftText) return;
    const preset = guided.pendingProtectDraftText;
    guided.clearPendingProtectDraftText();
    setPhase('input');
    setText(preset);
    setResult(null);
    setIsHistoricalResult(false);
    setDraftPendingReportId(null);
    setDraftRedactedText(null);
    setActiveHistoryReportId(null);
    setRequestError(null);
    setValidationError(null);
    setIdempotencyKey(generateIdempotencyKey());
    requestAnimationFrame(() => {
      document.getElementById('protect-message-input')?.focus();
    });
  }, [guided.pendingProtectDraftText, guided, setActiveHistoryReportId]);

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

  // History selection must never overwrite user's unsent draft text or draftPendingReportId.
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

  const invalidateDraftSubmission = useCallback(() => {
    setResult(null);
    setIsHistoricalResult(false);
    setDraftPendingReportId(null);
    setDraftRedactedText(null);
    setActiveHistoryReportId(null);
    setRequestError(null);
    setValidationError(null);
    setIdempotencyKey(generateIdempotencyKey());
  }, [setActiveHistoryReportId]);

  const handleTextChange = (nextText: string) => {
    setText(nextText);
    if (result || draftPendingReportId || requestError || validationError || isHistoricalResult) {
      invalidateDraftSubmission();
    }
  };

  const handleSelectScenario = (scenarioText: string) => {
    setText(scenarioText);
    invalidateDraftSubmission();
  };

  const handleClear = () => {
    abortActiveRequest();
    setText('');
    setSubmittedDraftSnapshot('');
    setConsentChecked(false);
    setPhase('input');
    invalidateDraftSubmission();
  };

  const handleEditCurrentInput = () => {
    abortActiveRequest();
    const restoreText = text || submittedDraftSnapshot;
    setText(restoreText);
    setPhase('input');
    invalidateDraftSubmission();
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

  const runAnalysisFlow = async (opts: {
    targetReportId: string | null;
    inputSnapshot: string;
    initialRedactedText: string | null;
    historical: boolean;
  }) => {
    abortActiveRequest();
    const seq = requestSeqRef.current;
    const controller = new AbortController();
    activeAbortRef.current = controller;

    setPhase('analyzing');
    setRequestError(null);
    setValidationError(null);

    let reportId = opts.targetReportId;
    let verifiedRedacted = opts.initialRedactedText;

    try {
      if (!reportId) {
        const created = await apiClient.submitReport(
          opts.inputSnapshot,
          idempotencyKey,
          controller.signal
        );
        if (seq !== requestSeqRef.current || controller.signal.aborted) return;
        reportId = created.reportId;
        verifiedRedacted = created.sourceTextRedacted;
        setDraftPendingReportId(reportId);
        setDraftRedactedText(created.sourceTextRedacted);
      }

      const analyzed = await apiClient.analyzeReport<ReporterReportDetail>(
        reportId,
        controller.signal
      );
      if (seq !== requestSeqRef.current || controller.signal.aborted) return;

      const safe = toSafeProtectResult(analyzed);
      setResult(safe);
      setIsHistoricalResult(opts.historical);
      setActiveHistoryReportId(safe.reportId);

      if (!opts.historical) {
        setSubmittedDraftSnapshot(opts.inputSnapshot);
        setDraftPendingReportId(safe.status === 'failed' ? safe.reportId : null);
        setDraftRedactedText(safe.sourceTextRedacted);
        setIdempotencyKey(generateIdempotencyKey());

        if (safe.status === 'analyzed' && safe.assessment) {
          guided.markMilestone('protectVariantTested');
          if (safe.assessment.knowledgeStatus === 'matched' && safe.assessment.patternCitations.length > 0) {
            guided.markMilestone('ragMatchObserved');
          }
        }
      }

      shouldFocusResultRef.current = true;
      setPhase('result');
      void refreshHistory();
    } catch (err) {
      if (isAbortError(err) || seq !== requestSeqRef.current) return;
      const mapped = mapProtectError(err);
      if (reportId) {
        // Never leak raw inputSnapshot into sourceTextRedacted on error: use server-verified redacted text only.
        setIsHistoricalResult(opts.historical);
        if (!opts.historical) {
          setSubmittedDraftSnapshot(opts.inputSnapshot);
          setDraftPendingReportId(reportId);
        }
        setResult({
          reportId,
          status: 'failed',
          sourceTextRedacted: verifiedRedacted ?? '',
          hasVerifiedRedactedSource: verifiedRedacted !== null,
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

    await runAnalysisFlow({
      targetReportId: draftPendingReportId,
      inputSnapshot: text,
      initialRedactedText: draftRedactedText,
      historical: false,
    });
  };

  const handleRetryAnalyze = async () => {
    if (phase === 'analyzing' || !session) return;
    if (isHistoricalResult && result) {
      await runAnalysisFlow({
        targetReportId: result.reportId,
        inputSnapshot: result.sourceTextRedacted,
        initialRedactedText: result.hasVerifiedRedactedSource !== false ? result.sourceTextRedacted : null,
        historical: true,
      });
      return;
    }

    const targetId = result?.reportId ?? draftPendingReportId;
    if (!targetId) return;
    await runAnalysisFlow({
      targetReportId: targetId,
      inputSnapshot: submittedDraftSnapshot || text,
      initialRedactedText: draftRedactedText,
      historical: false,
    });
  };

  const handleCancelAnalyzing = () => {
    abortActiveRequest();
    setPhase('input');
  };

  const handleSelectImageFile = (file: File) => {
    abortActiveRequest();
    revokePreviewUrl();
    const objectUrl = URL.createObjectURL(file);
    previewUrlRef.current = objectUrl;
    setSelectedImageFile(file);
    setImagePreviewUrl(objectUrl);
    setExtractedText(null);
    setExtractedWarnings([]);
    setExtractedTruncated(false);
    setValidationError(null);
    setRequestError(null);
  };

  const handleRemoveImageFile = () => {
    abortActiveRequest();
    clearImageWorkflowState();
    setValidationError(null);
    setRequestError(null);
  };

  const handleExtractImageText = async () => {
    if (!session || extractingImage || !selectedImageFile) return;
    if (!imageConsentChecked) {
      setValidationError('Vui lòng xác nhận ảnh chỉ chứa dữ liệu giả lập, không có OTP, mật khẩu hay thông tin tài chính thật.');
      return;
    }

    abortActiveRequest();
    const seq = requestSeqRef.current;
    const controller = new AbortController();
    activeAbortRef.current = controller;

    setExtractingImage(true);
    setValidationError(null);
    setRequestError(null);
    try {
      const res = await apiClient.extractImageText(selectedImageFile, true, controller.signal);
      if (seq !== requestSeqRef.current || controller.signal.aborted) return;
      setExtractedText(res.extractedText);
      setExtractedWarnings(res.warnings);
      setExtractedTruncated(res.truncated);
      setIdempotencyKey(generateIdempotencyKey());
    } catch (err) {
      if (isAbortError(err) || seq !== requestSeqRef.current) return;
      setRequestError(mapProtectError(err));
    } finally {
      if (seq === requestSeqRef.current) {
        setExtractingImage(false);
      }
      if (activeAbortRef.current === controller) {
        activeAbortRef.current = null;
      }
    }
  };

  const handleSubmitExtractedText = async () => {
    if (phase === 'analyzing' || !session || extractedText === null) return;
    const trimmed = extractedText.trim();
    if (!trimmed) {
      setValidationError('Văn bản trích xuất không được để trống.');
      return;
    }
    if (extractedText.length > MAX_PROTECT_TEXT_LENGTH) {
      setValidationError(`Văn bản vượt quá ${MAX_PROTECT_TEXT_LENGTH.toLocaleString('vi-VN')} ký tự. Vui lòng rút gọn trước khi phân tích.`);
      return;
    }

    setText(extractedText);
    setConsentChecked(true);
    await runAnalysisFlow({
      targetReportId: null,
      inputSnapshot: extractedText,
      initialRedactedText: null,
      historical: false,
    });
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

      {phase === 'input' && guided.startError && (
        <Alert severity="error" role="alert" onClose={guided.clearError}>
          {guided.startError}
        </Alert>
      )}

      {phase === 'input' && !guided.state.active && session && (
        <Paper
          variant="outlined"
          data-testid="protect-entry-choices"
          sx={{
            p: { xs: 1.5, sm: 2 },
            borderRadius: 3,
            bgcolor: '#FFFFFF',
            borderColor: '#E9D5FF',
          }}
        >
          <Stack
            direction={{ xs: 'column', sm: 'row' }}
            spacing={1.25}
            alignItems={{ xs: 'stretch', sm: 'center' }}
            justifyContent="space-between"
          >
            <Box>
              <Typography variant="subtitle2" sx={{ fontWeight: 800, color: '#4C1D95' }}>
                Chọn trải nghiệm nhanh cho người mới & Ban giám khảo
              </Typography>
              <Typography variant="caption" color="text.secondary">
                Kiểm tra ngay tin nhắn bạn có sẵn, hoặc mở vụ việc mẫu gồm 15 báo cáo giả lập chuẩn bị trước (0 lượt gọi AI khi nạp).
              </Typography>
            </Box>
            <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ flexShrink: 0 }}>
              <Button
                type="button"
                size="small"
                variant="outlined"
                startIcon={<ShieldOutlinedIcon fontSize="small" />}
                onClick={() => document.getElementById('protect-message-input')?.focus()}
                sx={{ borderColor: '#DDD6FE', color: '#5B21B6', fontWeight: 700, textTransform: 'none', minHeight: 40 }}
              >
                Tự kiểm tra tin nhắn
              </Button>
              <Button
                type="button"
                size="small"
                variant="contained"
                disabled={guided.starting}
                startIcon={<ExploreOutlinedIcon fontSize="small" />}
                onClick={() => void guided.startGuidedDemo(() => navigate('/workspace'))}
                sx={{ fontWeight: 700, textTransform: 'none', minHeight: 40 }}
              >
                {guided.starting ? 'Đang nạp vụ việc mẫu…' : 'Khám phá vụ việc mẫu'}
              </Button>
            </Stack>
          </Stack>
        </Paper>
      )}

      {phase === 'input' && (
        <ScamInput
          inputMode={inputMode}
          imageEnabled={Boolean(session?.features?.imageInputEnabled)}
          text={text}
          consentChecked={consentChecked}
          validationError={validationError}
          submitting={extractingImage}
          disabled={!session}
          selectedImageFile={selectedImageFile}
          imagePreviewUrl={imagePreviewUrl}
          imageConsentChecked={imageConsentChecked}
          extractingImage={extractingImage}
          extractedText={extractedText}
          extractedWarnings={extractedWarnings}
          extractedTruncated={extractedTruncated}
          onModeChange={(nextMode) => {
            setInputMode(nextMode);
            setValidationError(null);
            setRequestError(null);
          }}
          onTextChange={handleTextChange}
          onConsentChange={(checked) => {
            setConsentChecked(checked);
            setValidationError(null);
          }}
          onSelectScenario={handleSelectScenario}
          onClear={handleClear}
          onSubmit={handleSubmit}
          onSelectImageFile={handleSelectImageFile}
          onRemoveImageFile={handleRemoveImageFile}
          onImageConsentChange={(checked) => {
            setImageConsentChecked(checked);
            setValidationError(null);
          }}
          onImageClientError={(msg) => setValidationError(msg)}
          onExtractImageText={() => void handleExtractImageText()}
          onChangeExtractedText={(val) => {
            setExtractedText(val);
            setValidationError(null);
          }}
          onResetExtractedReview={handleRemoveImageFile}
          onSubmitExtractedText={() => void handleSubmitExtractedText()}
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
