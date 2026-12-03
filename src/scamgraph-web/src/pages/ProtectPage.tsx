import React, { useCallback, useEffect, useRef, useState } from 'react';
import { Alert, Box, Button, Skeleton, Stack } from '@mui/material';
import EditOutlinedIcon from '@mui/icons-material/EditOutlined';
import AddCircleOutlineRoundedIcon from '@mui/icons-material/AddCircleOutlineRounded';
import { useNavigate } from 'react-router-dom';
import { apiClient } from '../api/client';
import type { ReporterReportDetail } from '../api/types';
import { useSession } from '../context/SessionContext';
import { useGuidedJourney } from '../features/guided/GuidedJourneyContext';
import { useProtectShell } from '../features/protect/ProtectLayout';
import {
  composeMultimodalPayload,
  containsProhibitedSecret,
  isAbortError,
  mapProtectError,
  MAX_PROTECT_TEXT_LENGTH,
  toSafeProtectResult,
  type MappedProtectError,
  type ProtectAnalyzingStage,
  type SafeProtectResult,
} from '../features/protect/protectUtils';
import { UnifiedProtectComposer } from '../features/protect/UnifiedProtectComposer';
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
  const [analyzingStage, setAnalyzingStage] = useState<ProtectAnalyzingStage>('checking_indicators');

  // Strict separation: current draft composer state (text + optional 1 PNG/JPEG attachment)
  const [text, setText] = useState('');
  const [selectedImageFile, setSelectedImageFile] = useState<File | null>(null);
  const [imagePreviewUrl, setImagePreviewUrl] = useState<string | null>(null);
  const [consentChecked, setConsentChecked] = useState(false);
  const [validationError, setValidationError] = useState<string | null>(null);
  const [idempotencyKey, setIdempotencyKey] = useState<string>(generateIdempotencyKey);
  const [draftPendingReportId, setDraftPendingReportId] = useState<string | null>(null);
  const [draftRedactedText, setDraftRedactedText] = useState<string | null>(null);
  const [submittedUserTextSnapshot, setSubmittedUserTextSnapshot] = useState('');

  // Strict separation: rendered result & error state
  const [requestError, setRequestError] = useState<MappedProtectError | null>(null);
  const [result, setResult] = useState<SafeProtectResult | null>(null);
  const [isHistoricalResult, setIsHistoricalResult] = useState(false);

  const previewUrlRef = useRef<string | null>(null);
  const activeAbortRef = useRef<AbortController | null>(null);
  const requestSeqRef = useRef(0);
  const submittingLockRef = useRef(false);
  const resultHeadingRef = useRef<HTMLHeadingElement | null>(null);
  const shouldFocusResultRef = useRef(false);

  const imageEnabled = Boolean(session?.features?.imageInputEnabled);

  const revokePreviewUrl = useCallback(() => {
    if (previewUrlRef.current) {
      URL.revokeObjectURL(previewUrlRef.current);
      previewUrlRef.current = null;
    }
    setImagePreviewUrl(null);
  }, []);

  const clearAttachment = useCallback(() => {
    revokePreviewUrl();
    setSelectedImageFile(null);
  }, [revokePreviewUrl]);

  const abortActiveRequest = useCallback(() => {
    requestSeqRef.current += 1;
    submittingLockRef.current = false;
    if (activeAbortRef.current) {
      activeAbortRef.current.abort();
      activeAbortRef.current = null;
    }
  }, []);

  // Full transient cleanup whenever workspace changes, resets, expires, or role switches
  useEffect(() => {
    abortActiveRequest();
    setPhase('input');
    setAnalyzingStage('checking_indicators');
    clearAttachment();
    setText('');
    setSubmittedUserTextSnapshot('');
    setConsentChecked(false);
    setValidationError(null);
    setRequestError(null);
    setResult(null);
    setIsHistoricalResult(false);
    setDraftPendingReportId(null);
    setDraftRedactedText(null);
    setActiveHistoryReportId(null);
    setIdempotencyKey(generateIdempotencyKey());
  }, [sessionVersion, abortActiveRequest, clearAttachment, setActiveHistoryReportId]);

  // If image feature flag becomes false dynamically, strip any local attachment cleanly
  useEffect(() => {
    if (!imageEnabled && selectedImageFile) {
      clearAttachment();
    }
  }, [imageEnabled, selectedImageFile, clearAttachment]);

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
    abortActiveRequest();
    clearAttachment();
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
  }, [guided.pendingProtectDraftText, guided, abortActiveRequest, clearAttachment, setActiveHistoryReportId]);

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

  // History selection must never overwrite user's unsent draft text/attachment or draftPendingReportId.
  const handleSelectHistoryItem = useCallback(
    async (reportId: string) => {
      if (!session) return;
      abortActiveRequest();
      const seq = requestSeqRef.current;
      const controller = new AbortController();
      activeAbortRef.current = controller;

      setAnalyzingStage('loading_history');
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

  const handleSelectImageFile = (file: File) => {
    if (!imageEnabled) return;
    abortActiveRequest();
    revokePreviewUrl();
    const objectUrl = URL.createObjectURL(file);
    previewUrlRef.current = objectUrl;
    setSelectedImageFile(file);
    setImagePreviewUrl(objectUrl);
    invalidateDraftSubmission();
  };

  const handleRemoveImageFile = () => {
    abortActiveRequest();
    clearAttachment();
    invalidateDraftSubmission();
  };

  const handleSelectScenario = (scenarioText: string) => {
    clearAttachment();
    setText(scenarioText);
    invalidateDraftSubmission();
  };

  const handleClear = () => {
    abortActiveRequest();
    clearAttachment();
    setText('');
    setSubmittedUserTextSnapshot('');
    setConsentChecked(false);
    setPhase('input');
    invalidateDraftSubmission();
  };

  const handleEditCurrentInput = () => {
    abortActiveRequest();
    // Restore original user-entered text (and keep original attached image if any); never dump raw OCR transcript.
    if (!text && submittedUserTextSnapshot) {
      setText(submittedUserTextSnapshot);
    }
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

  const runUnifiedAnalysisFlow = async (opts: {
    targetReportId: string | null;
    userTextSnapshot: string;
    imageFile: File | null;
    initialRedactedText: string | null;
    historical: boolean;
  }) => {
    if (submittingLockRef.current) return;
    abortActiveRequest();
    submittingLockRef.current = true;

    const seq = requestSeqRef.current;
    const controller = new AbortController();
    activeAbortRef.current = controller;

    setRequestError(null);
    setValidationError(null);
    setAnalyzingStage(
      !opts.targetReportId && opts.imageFile ? 'reading_image' : 'checking_indicators'
    );
    setPhase('analyzing');

    let reportId = opts.targetReportId;
    let verifiedRedacted = opts.initialRedactedText;

    try {
      let submissionPayload = opts.userTextSnapshot;

      if (!reportId) {
        if (opts.imageFile) {
          // Stage 1: Validate image, strip EXIF in RAM, extract text & check prohibited secrets on backend
          const extractRes = await apiClient.extractImageText(
            opts.imageFile,
            true,
            controller.signal
          );
          if (seq !== requestSeqRef.current || controller.signal.aborted) return;

          if (extractRes.truncated) {
            setValidationError(
              `Nội dung chữ trong ảnh vượt quá giới hạn ${MAX_PROTECT_TEXT_LENGTH.toLocaleString('vi-VN')} ký tự nên không thể phân tích trọn vẹn mà không bị cắt bớt. Vui lòng cắt ảnh chụp gọn hơn hoặc dán đoạn hội thoại trọng tâm.`
            );
            setPhase('input');
            return;
          }

          const combined = composeMultimodalPayload(
            opts.userTextSnapshot,
            extractRes.extractedText,
            MAX_PROTECT_TEXT_LENGTH
          );
          if (!combined.ok) {
            setValidationError(combined.errorMessage);
            setPhase('input');
            return;
          }
          submissionPayload = combined.payloadText;
        } else {
          const textOnly = composeMultimodalPayload(
            opts.userTextSnapshot,
            null,
            MAX_PROTECT_TEXT_LENGTH
          );
          if (!textOnly.ok) {
            setValidationError(textOnly.errorMessage);
            setPhase('input');
            return;
          }
          submissionPayload = textOnly.payloadText;
        }

        // Stage 2: Create report ONLY after image extraction & prohibited-content validation succeed
        setAnalyzingStage('checking_indicators');
        const created = await apiClient.submitReport(
          submissionPayload,
          idempotencyKey,
          controller.signal
        );
        if (seq !== requestSeqRef.current || controller.signal.aborted) return;
        reportId = created.reportId;
        verifiedRedacted = created.sourceTextRedacted;
        setDraftPendingReportId(reportId);
        setDraftRedactedText(created.sourceTextRedacted);
      }

      // Stage 3: Execute Protect analysis & approved knowledge matching
      setAnalyzingStage('matching_knowledge');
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
        setSubmittedUserTextSnapshot(opts.userTextSnapshot);
        setDraftPendingReportId(safe.status === 'failed' ? safe.reportId : null);
        setDraftRedactedText(safe.sourceTextRedacted);
        setIdempotencyKey(generateIdempotencyKey());

        if (safe.status === 'analyzed' && safe.assessment) {
          guided.markMilestone('protectVariantTested');
          if (
            safe.assessment.knowledgeStatus === 'matched' &&
            safe.assessment.patternCitations.length > 0
          ) {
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
        // Never leak raw input into sourceTextRedacted on error: use server-verified redacted text only.
        setIsHistoricalResult(opts.historical);
        if (!opts.historical) {
          setSubmittedUserTextSnapshot(opts.userTextSnapshot);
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
        // Extraction or pre-submit validation failed: ZERO report created, preserve valid user input cleanly.
        setRequestError(mapped);
        setPhase('input');
      }
    } finally {
      if (seq === requestSeqRef.current) {
        submittingLockRef.current = false;
      }
      if (activeAbortRef.current === controller) {
        activeAbortRef.current = null;
      }
    }
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (phase === 'analyzing' || submittingLockRef.current || !session) return;

    const trimmed = text.trim();
    const attachedFile = imageEnabled ? selectedImageFile : null;

    if (!trimmed && !attachedFile) {
      setValidationError(
        imageEnabled
          ? 'Vui lòng dán nội dung tin nhắn hoặc đính kèm ảnh chụp màn hình cần kiểm tra.'
          : 'Vui lòng dán nội dung tin nhắn cần kiểm tra trước khi gửi.'
      );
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
        attachedFile
          ? 'Vui lòng xác nhận dữ liệu giả lập và đồng ý để AI đọc ảnh, phân tích nội dung được trích xuất trước khi gửi.'
          : 'Vui lòng tích xác nhận chỉ sử dụng dữ liệu giả lập hoặc đã ẩn danh phù hợp.'
      );
      return;
    }

    // Defense-in-depth client pre-check on user text before sending any attached image to Vision provider
    if (trimmed) {
      const secretCheck = containsProhibitedSecret(trimmed);
      if (secretCheck.rejected) {
        setValidationError(
          secretCheck.message ??
            'Phát hiện thông tin nhạy cảm (OTP/mật khẩu/số thẻ). Vui lòng loại bỏ dữ liệu thật trước khi gửi.'
        );
        return;
      }
    }

    await runUnifiedAnalysisFlow({
      targetReportId: draftPendingReportId,
      userTextSnapshot: text,
      imageFile: attachedFile,
      initialRedactedText: draftRedactedText,
      historical: false,
    });
  };

  const handleRetryAnalyze = async () => {
    if (phase === 'analyzing' || submittingLockRef.current || !session) return;
    if (isHistoricalResult && result) {
      await runUnifiedAnalysisFlow({
        targetReportId: result.reportId,
        userTextSnapshot: '',
        imageFile: null,
        initialRedactedText:
          result.hasVerifiedRedactedSource !== false ? result.sourceTextRedacted : null,
        historical: true,
      });
      return;
    }

    const targetId = result?.reportId ?? draftPendingReportId;
    if (!targetId) return;
    await runUnifiedAnalysisFlow({
      targetReportId: targetId,
      userTextSnapshot: submittedUserTextSnapshot || text,
      imageFile: null, // Report already created; retry only calls analyzeReport without re-extracting image!
      initialRedactedText: draftRedactedText,
      historical: false,
    });
  };

  const handleCancelAnalyzing = () => {
    abortActiveRequest();
    setPhase('input');
  };

  if (sessionLoading && !session) {
    return (
      <Stack spacing={2.5} sx={{ maxWidth: 760, mx: 'auto' }}>
        <Skeleton variant="rounded" height={56} />
        <Skeleton variant="rounded" height={240} />
      </Stack>
    );
  }

  return (
    <Stack spacing={2.5} useFlexGap>
      {sessionError && (
        <Alert severity="error" role="alert">
          {sessionError}
        </Alert>
      )}

      {phase === 'input' && guided.startError && (
        <Alert severity="error" role="alert" onClose={guided.clearError}>
          {guided.startError}
        </Alert>
      )}

      {phase === 'input' && (
        <UnifiedProtectComposer
          imageEnabled={imageEnabled}
          text={text}
          selectedImageFile={selectedImageFile}
          imagePreviewUrl={imagePreviewUrl}
          consentChecked={consentChecked}
          validationError={validationError}
          requestErrorMessage={requestError?.message ?? null}
          submitting={false}
          disabled={!session}
          showGuidedAction={!guided.state.active && Boolean(session)}
          guidedStarting={guided.starting}
          onTextChange={handleTextChange}
          onSelectImageFile={handleSelectImageFile}
          onRemoveImageFile={handleRemoveImageFile}
          onImageClientError={(msg) => {
            setRequestError(null);
            setValidationError(msg);
          }}
          onConsentChange={(checked) => {
            setConsentChecked(checked);
            setValidationError(null);
          }}
          onSelectScenario={handleSelectScenario}
          onClear={handleClear}
          onSubmit={handleSubmit}
          onStartGuidedDemo={() => void guided.startGuidedDemo(() => navigate('/workspace'))}
        />
      )}

      {phase === 'analyzing' && (
        <ProtectAnalyzingView stage={analyzingStage} onCancel={handleCancelAnalyzing} />
      )}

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
                  {selectedImageFile ? 'Thay ảnh / chỉnh sửa' : 'Chỉnh sửa tin nhắn này'}
                </Button>
              )}
            </Stack>
          </Stack>
        </Box>
      )}
    </Stack>
  );
}
