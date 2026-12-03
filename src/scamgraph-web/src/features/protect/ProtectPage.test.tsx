import { describe, it, expect, vi, beforeEach } from 'vitest';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { ProtectLayout } from './ProtectLayout';
import { ProtectPage } from '../../pages/ProtectPage';
import { KnowledgeMatch } from './KnowledgeMatch';
import { EvidenceHighlights } from './EvidenceHighlights';
import { ProtectDetailsAccordion } from './ProtectDetailsAccordion';
import { apiClient, ApiClientError } from '../../api/client';
import type { ReporterReportDetail, ReportListItem, SessionInfo } from '../../api/types';
import {
  composeMultimodalPayload,
  IMAGE_CONTENT_MARKER,
  toSafeProtectResult,
  USER_CONTEXT_MARKER,
} from './protectUtils';

const mockNavigate = vi.fn();

vi.mock('react-router-dom', async () => {
  const actual = await vi.importActual<typeof import('react-router-dom')>('react-router-dom');
  return {
    ...actual,
    useNavigate: () => mockNavigate,
  };
});

let mockSessionValue: {
  session: SessionInfo | null;
  sessionVersion: number;
  loading: boolean;
  error: string | null;
  refreshSession: () => Promise<void>;
  switchRole: (r: 'reporter' | 'analyst') => Promise<SessionInfo>;
  resetWorkspace: (seed: boolean) => Promise<SessionInfo>;
};

vi.mock('../../context/SessionContext', () => ({
  useSession: () => mockSessionValue,
}));

const BASE_SESSION: SessionInfo = {
  sessionId: 'sess-1',
  workspaceId: 'ws-1',
  workspaceDisplayId: 'WS-TEST01',
  workspaceGeneration: 1,
  role: 'reporter',
  canSwitchToAnalyst: true,
  aiMode: 'mock',
  expiresAt: new Date(Date.now() + 3600_000).toISOString(),
  csrfToken: 'csrf-1',
  features: {
    protectEnabled: true,
    discoveryEnabled: true,
    dashboardEnabled: false,
    imageInputEnabled: true,
  },
};

function makeDetail(
  riskLevel: 'suspicious' | 'insufficient_information' | 'no_clear_indicators' | null,
  status: 'analyzed' | 'failed' = 'analyzed',
  reportId = 'rep-100',
  cardStatus: string = 'active',
  sourceTextOverride?: string
): ReporterReportDetail {
  const sourceText =
    sourceTextOverride ?? '[DỮ LIỆU GIẢ LẬP] Chuyển phí xác minh tới DEMO_ACCOUNT_REFUND_01.';
  return {
    reportId,
    status,
    sourceTextRedacted: sourceText,
    createdAt: new Date().toISOString(),
    errorCode: status === 'failed' ? 'AI_UNAVAILABLE' : null,
    errorMessage: status === 'failed' ? 'Dịch vụ AI tạm gián đoạn' : null,
    assessment:
      status === 'failed' || !riskLevel
        ? null
        : {
            riskLevel,
            summary:
              riskLevel === 'suspicious'
                ? 'Phát hiện dấu hiệu đáng ngờ khớp 1 Pattern Card liên quan đến yêu cầu nộp phí hoàn tiền.'
                : riskLevel === 'insufficient_information'
                  ? 'Nội dung còn ngắn, chưa đủ thông tin bối cảnh.'
                  : 'Không ghi nhận dấu hiệu đòi chuyển tiền hay mã OTP.',
            matchedIndicators:
              riskLevel === 'suspicious'
                ? [
                    {
                      kind: 'refund_lure',
                      quote: 'hoàn tiền',
                      spanStart: Math.max(0, sourceText.indexOf('hoàn tiền')),
                      spanLength: 9,
                      groundedInSource: true,
                    },
                    {
                      kind: 'advance_fee',
                      quote: 'phí xác minh',
                      spanStart: Math.max(0, sourceText.indexOf('phí xác minh')),
                      spanLength: 12,
                      groundedInSource: true,
                    },
                  ]
                : [],
            exclusionChecks:
              riskLevel === 'no_clear_indicators'
                ? [
                    {
                      condition: 'no_fee_or_secret_requested_official_notice',
                      status: 'matched',
                      rationale: 'Không yêu cầu thu phí hoặc OTP.',
                    },
                  ]
                : [],
            unknowns:
              riskLevel === 'insufficient_information' ? ['sender_real_identity'] : [],
            knowledgeStatus: riskLevel === 'suspicious' ? 'matched' : 'no_match',
            patternCitations:
              riskLevel === 'suspicious'
                ? [
                    {
                      patternCode: 'PAT-REFUND-01',
                      title: 'Giả mạo hoàn tiền thu phí xác minh',
                      versionNo: 1,
                      cardCurrentStatus: cardStatus,
                      matchReason: 'Khớp mô thức đòi phí mở khóa hoàn tiền.',
                      preventionAdvice: ['Kiểm tra lại mã đơn trực tiếp trên ứng dụng mua sắm.'],
                    },
                  ]
                : [],
            advice: ['Không chuyển khoản phí xác minh qua tài khoản cá nhân lạ.'],
          },
  };
}

function makeFakePng(name = 'chat.png', sizeBytes = 1024): File {
  const bytes = new Uint8Array(sizeBytes);
  bytes[0] = 0x89;
  bytes[1] = 0x50;
  bytes[2] = 0x4e;
  bytes[3] = 0x47;
  return new File([bytes], name, { type: 'image/png' });
}

describe('ProtectPage & UnifiedProtectComposer (Multimodal AI Input + Regression)', () => {
  let createObjectUrlSpy: ReturnType<typeof vi.fn>;
  let revokeObjectUrlSpy: ReturnType<typeof vi.fn>;
  let objectUrlSeq = 0;

  beforeEach(() => {
    vi.restoreAllMocks();
    mockNavigate.mockReset();
    objectUrlSeq = 0;
    createObjectUrlSpy = vi.fn(() => `blob:mock-preview-${++objectUrlSeq}`);
    revokeObjectUrlSpy = vi.fn();
    Object.defineProperty(URL, 'createObjectURL', {
      configurable: true,
      writable: true,
      value: createObjectUrlSpy,
    });
    Object.defineProperty(URL, 'revokeObjectURL', {
      configurable: true,
      writable: true,
      value: revokeObjectUrlSpy,
    });

    mockSessionValue = {
      session: {
        ...BASE_SESSION,
        features: { ...BASE_SESSION.features!, imageInputEnabled: true },
      },
      sessionVersion: 1,
      loading: false,
      error: null,
      refreshSession: vi.fn(),
      switchRole: vi.fn().mockResolvedValue({ ...BASE_SESSION, role: 'analyst' }),
      resetWorkspace: vi.fn().mockResolvedValue({ ...BASE_SESSION, workspaceGeneration: 2 }),
    };

    vi.spyOn(apiClient, 'listReports').mockResolvedValue({
      items: [],
      page: 1,
      pageSize: 10,
      totalCount: 0,
    });
  });

  function renderProtect() {
    return render(
      <MemoryRouter initialEntries={['/protect']}>
        <ProtectLayout>
          <ProtectPage />
        </ProtectLayout>
      </MemoryRouter>
    );
  }

  it('renders a single unified composer with no tabs, no OCR buttons, subtle secondary Guided Demo, and keeps Demo menu working', async () => {
    renderProtect();

    expect(screen.queryByRole('tab')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Trích xuất văn bản/i })).not.toBeInTheDocument();
    expect(screen.queryByText(/15 báo cáo/i)).not.toBeInTheDocument();
    expect(screen.queryByText(/WS-TEST01/)).not.toBeInTheDocument();

    expect(screen.getByText(/An tâm trước mỗi giao dịch\./i)).toBeInTheDocument();
    expect(
      screen.getByPlaceholderText('Dán tin nhắn, mô tả tình huống hoặc gửi ảnh chụp màn hình...')
    ).toBeInTheDocument();
    expect(screen.getByTestId('composer-attach-button')).toBeInTheDocument();
    expect(screen.getByTestId('composer-submit-button')).toHaveTextContent('Kiểm tra với AI');
    expect(screen.getByTestId('protect-guided-demo-link')).toHaveTextContent('Khám phá vụ việc mẫu');

    fireEvent.click(screen.getByRole('button', { name: /Mở menu chế độ Demo/i }));
    expect(await screen.findByText(/WS-TEST01/)).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: /Không gian chuyên viên \(Demo\)/i }));
    await waitFor(() => expect(mockSessionValue.switchRole).toHaveBeenCalledWith('analyst'));
    expect(mockNavigate).toHaveBeenCalledWith('/investigation');
  });

  it('hides attachment controls cleanly when ImageInputEnabled=false while text composer works normally', () => {
    mockSessionValue = {
      ...mockSessionValue,
      session: {
        ...BASE_SESSION,
        features: { ...BASE_SESSION.features!, imageInputEnabled: false },
      },
    };
    renderProtect();

    expect(screen.queryByTestId('composer-attach-button')).not.toBeInTheDocument();
    expect(screen.queryByTestId('protect-image-file-input')).not.toBeInTheDocument();
    expect(screen.getByRole('textbox')).toBeInTheDocument();
    expect(screen.getByTestId('composer-submit-button')).toBeInTheDocument();
  });

  it('enforces unchecked synthetic consent and 4000-character limit before calling API (Text-only)', async () => {
    const submitSpy = vi.spyOn(apiClient, 'submitReport');
    renderProtect();

    const checkbox = screen.getByRole('checkbox') as HTMLInputElement;
    expect(checkbox.checked).toBe(false);

    fireEvent.click(screen.getByRole('button', { name: 'Yêu cầu nộp phí hoàn tiền' }));
    expect(submitSpy).not.toHaveBeenCalled();

    fireEvent.click(screen.getByTestId('composer-submit-button'));
    expect(await screen.findByRole('alert')).toHaveTextContent(/xác nhận/i);
    expect(submitSpy).not.toHaveBeenCalled();

    fireEvent.change(screen.getByRole('textbox'), { target: { value: 'A'.repeat(4001) } });
    fireEvent.click(checkbox);
    fireEvent.click(screen.getByTestId('composer-submit-button'));
    expect(await screen.findByRole('alert')).toHaveTextContent(/4\.000 ký tự/i);
    expect(submitSpy).not.toHaveBeenCalled();
  });

  it('supports Image-only single-submit via file selection with zero OCR review screen, image provenance notice, and no full raw transcript dump', async () => {
    const extractedContent =
      'Người gửi tự xưng CSKH thông báo hoàn tiền đơn hàng lỗi và yêu cầu chuyển phí xác minh tới DEMO_ACCOUNT_IMG_01.';
    const combinedText = `${IMAGE_CONTENT_MARKER}\n${extractedContent}`;

    let resolveExtract!: (val: {
      sourceType: string;
      extractedText: string;
      requiresUserReview: boolean;
      warnings: string[];
      truncated: boolean;
    }) => void;
    const extractSpy = vi.spyOn(apiClient, 'extractImageText').mockImplementationOnce(
      () => new Promise((res) => { resolveExtract = res; })
    );
    const submitSpy = vi.spyOn(apiClient, 'submitReport').mockResolvedValueOnce({
      reportId: 'rep-img-1',
      status: 'pending',
      sourceTextRedacted: combinedText,
      redactedPlaceholders: {},
      createdAt: new Date().toISOString(),
    });
    const analyzeSpy = vi
      .spyOn(apiClient, 'analyzeReport')
      .mockResolvedValueOnce(makeDetail('suspicious', 'analyzed', 'rep-img-1', 'active', combinedText));

    renderProtect();

    // Selecting image must NOT call provider yet!
    const fileInput = screen.getByTestId('protect-image-file-input') as HTMLInputElement;
    fireEvent.change(fileInput, { target: { files: [makeFakePng('scam-shot.png')] } });

    expect(screen.getByTestId('composer-image-preview')).toBeInTheDocument();
    expect(screen.getByText('scam-shot.png')).toBeInTheDocument();
    expect(extractSpy).not.toHaveBeenCalled();
    expect(submitSpy).not.toHaveBeenCalled();

    // Consent copy updates to explicit single-submit image authorization
    expect(screen.getByText(/đồng ý để AI đọc ảnh, phân tích nội dung được trích xuất/i)).toBeInTheDocument();

    // Submit without typing any text (Image-only)
    fireEvent.click(screen.getByRole('checkbox'));
    fireEvent.click(screen.getByTestId('composer-submit-button'));

    expect(await screen.findByText(/ScamGraph đang kiểm tra nội dung của bạn\.\.\./i)).toBeInTheDocument();
    expect(screen.getByTestId('protect-analyzing-stage')).toHaveTextContent('Đang đọc nội dung ảnh...');
    expect(screen.queryByTestId('extracted-text-review')).not.toBeInTheDocument();

    resolveExtract({
      sourceType: 'image',
      extractedText: extractedContent,
      requiresUserReview: true,
      warnings: ['REVIEW_EXTRACTED_TEXT'],
      truncated: false,
    });

    expect(await screen.findByRole('heading', { name: 'Khoan chuyển tiền!' })).toBeInTheDocument();
    expect(extractSpy).toHaveBeenCalledTimes(1);
    expect(submitSpy).toHaveBeenCalledTimes(1);
    expect(submitSpy).toHaveBeenCalledWith(combinedText, expect.any(String), expect.any(AbortSignal));
    expect(analyzeSpy).toHaveBeenCalledTimes(1);

    // Provenance wording distinguishes AI-read image evidence
    expect(screen.getByTestId('image-evidence-provenance-note')).toHaveTextContent(/AI tự động đọc từ ảnh/i);
    expect(screen.getAllByText(/AI đọc từ ảnh chụp màn hình/i).length).toBeGreaterThanOrEqual(1);

    // Details accordion must NOT display full raw extracted transcript
    fireEvent.click(screen.getByRole('button', { name: /Xem chi tiết phân tích/i }));
    expect(await screen.findByTestId('details-image-provenance')).toHaveTextContent(/không hiển thị toàn bộ văn bản trung gian/i);
    expect(document.body.textContent).not.toContain('DEMO_ACCOUNT_IMG_01');
  });

  it('supports Text + Image combined input preserving both user question and image content without overwriting', async () => {
    const userQuestion = 'Tin nhắn trong ảnh này có phải lừa đảo không?';
    const imageTranscript =
      'Tổng đài thông báo hoàn tiền đơn hàng và buộc nộp phí xác minh tới DEMO_ACCOUNT_IMG_02.';
    const expectedCombined = `${USER_CONTEXT_MARKER}\n${userQuestion}\n\n${IMAGE_CONTENT_MARKER}\n${imageTranscript}`;

    vi.spyOn(apiClient, 'extractImageText').mockResolvedValueOnce({
      sourceType: 'image',
      extractedText: imageTranscript,
      requiresUserReview: true,
      warnings: [],
      truncated: false,
    });
    const submitSpy = vi.spyOn(apiClient, 'submitReport').mockResolvedValueOnce({
      reportId: 'rep-comb-1',
      status: 'pending',
      sourceTextRedacted: expectedCombined,
      redactedPlaceholders: {},
      createdAt: new Date().toISOString(),
    });
    vi.spyOn(apiClient, 'analyzeReport').mockResolvedValueOnce(
      makeDetail('suspicious', 'analyzed', 'rep-comb-1', 'active', expectedCombined)
    );

    renderProtect();

    fireEvent.change(screen.getByRole('textbox'), { target: { value: userQuestion } });
    fireEvent.change(screen.getByTestId('protect-image-file-input'), {
      target: { files: [makeFakePng('combined.png')] },
    });
    fireEvent.click(screen.getByRole('checkbox'));
    fireEvent.click(screen.getByTestId('composer-submit-button'));

    expect(await screen.findByRole('heading', { name: 'Khoan chuyển tiền!' })).toBeInTheDocument();
    expect(submitSpy).toHaveBeenCalledWith(expectedCombined, expect.any(String), expect.any(AbortSignal));

    // Details accordion shows only user context, NOT full raw OCR transcript
    fireEvent.click(screen.getByRole('button', { name: /Xem chi tiết phân tích/i }));
    const detailsBox = await screen.findByTestId('details-combined-provenance');
    expect(detailsBox).toHaveTextContent(userQuestion);
    expect(detailsBox.textContent).not.toContain('DEMO_ACCOUNT_IMG_02');
  });

  it('rejects combined length > 4000 without silent truncation and creates zero reports', async () => {
    vi.spyOn(apiClient, 'extractImageText').mockResolvedValueOnce({
      sourceType: 'image',
      extractedText: 'B'.repeat(3950),
      requiresUserReview: true,
      warnings: [],
      truncated: false,
    });
    const submitSpy = vi.spyOn(apiClient, 'submitReport');

    renderProtect();
    fireEvent.change(screen.getByRole('textbox'), { target: { value: 'C'.repeat(100) } });
    fireEvent.change(screen.getByTestId('protect-image-file-input'), {
      target: { files: [makeFakePng('long.png')] },
    });
    fireEvent.click(screen.getByRole('checkbox'));
    fireEvent.click(screen.getByTestId('composer-submit-button'));

    expect(await screen.findByRole('alert')).toHaveTextContent(/vượt quá giới hạn 4\.000 ký tự/i);
    expect(submitSpy).not.toHaveBeenCalled();
    // Preserves valid input cleanly
    expect(screen.getByRole('textbox')).toHaveValue('C'.repeat(100));
    expect(screen.getByTestId('composer-image-preview')).toBeInTheDocument();
  });

  it('handles drag and drop, drag-over overlay, clipboard paste, unsupported files, replacement & remove with Object URL cleanup', async () => {
    renderProtect();
    const composer = screen.getByTestId('unified-protect-composer');

    // Drag-over shows visible overlay
    fireEvent.dragEnter(composer, { dataTransfer: { files: [makeFakePng('dragged.png')] } });
    expect(screen.getByTestId('composer-drag-overlay')).toBeInTheDocument();

    // Unsupported file type rejected before attaching
    const badSvg = new File(['<svg></svg>'], 'evil.svg', { type: 'image/svg+xml' });
    fireEvent.drop(composer, { dataTransfer: { files: [badSvg] } });
    expect(await screen.findByRole('alert')).toHaveTextContent(/PNG hoặc JPEG/i);
    expect(screen.queryByTestId('composer-image-preview')).not.toBeInTheDocument();

    // Oversized > 2 MiB rejected
    const oversized = new File([new Uint8Array(2 * 1024 * 1024 + 10)], 'huge.png', { type: 'image/png' });
    fireEvent.drop(composer, { dataTransfer: { files: [oversized] } });
    expect(await screen.findByRole('alert')).toHaveTextContent(/2 MB/i);

    // Valid PNG dropped -> attached inside composer
    fireEvent.drop(composer, { dataTransfer: { files: [makeFakePng('dropped.png')] } });
    expect(screen.getByTestId('composer-image-preview')).toBeInTheDocument();
    expect(screen.getByText('dropped.png')).toBeInTheDocument();
    expect(createObjectUrlSpy).toHaveBeenCalledTimes(1);

    // Clipboard paste replaces image and revokes previous Object URL
    const pastedFile = makeFakePng('pasted.png');
    fireEvent.paste(composer, {
      clipboardData: {
        items: [{ kind: 'file', type: 'image/png', getAsFile: () => pastedFile }],
        files: [pastedFile],
      },
    });
    expect(screen.getByText('pasted.png')).toBeInTheDocument();
    expect(revokeObjectUrlSpy).toHaveBeenCalledWith('blob:mock-preview-1');

    // Remove attachment revokes current Object URL
    fireEvent.click(screen.getByRole('button', { name: 'Xóa ảnh đính kèm' }));
    expect(screen.queryByTestId('composer-image-preview')).not.toBeInTheDocument();
    expect(revokeObjectUrlSpy).toHaveBeenCalledWith('blob:mock-preview-2');
  });

  it('handles unreadable image without creating a report or falling back to text-only, preserving user input', async () => {
    vi.spyOn(apiClient, 'extractImageText').mockRejectedValueOnce(
      new ApiClientError({
        title: 'Unreadable',
        status: 422,
        detail: 'Ảnh mờ không đọc được.',
        code: 'IMAGE_UNREADABLE',
      })
    );
    const submitSpy = vi.spyOn(apiClient, 'submitReport');

    renderProtect();
    fireEvent.change(screen.getByRole('textbox'), {
      target: { value: 'Nhờ kiểm tra giúp ảnh chụp màn hình này.' },
    });
    fireEvent.change(screen.getByTestId('protect-image-file-input'), {
      target: { files: [makeFakePng('blurry.png')] },
    });
    fireEvent.click(screen.getByRole('checkbox'));
    fireEvent.click(screen.getByTestId('composer-submit-button'));

    expect(await screen.findByRole('alert')).toHaveTextContent(/Không thể đọc rõ nội dung chữ trong ảnh/i);
    expect(submitSpy).not.toHaveBeenCalled();
    expect(screen.getByRole('textbox')).toHaveValue('Nhờ kiểm tra giúp ảnh chụp màn hình này.');
    expect(screen.getByTestId('composer-image-preview')).toBeInTheDocument();
  });

  it('rejects prohibited secrets (user text or extracted image text) without creating reports or echoing secret digits', async () => {
    const extractSpy = vi.spyOn(apiClient, 'extractImageText');
    const submitSpy = vi.spyOn(apiClient, 'submitReport');

    renderProtect();
    // 1. User text containing OTP with image attached -> blocked before Vision provider call
    fireEvent.change(screen.getByRole('textbox'), { target: { value: 'Mã OTP: 482910 nhờ kiểm tra.' } });
    fireEvent.change(screen.getByTestId('protect-image-file-input'), {
      target: { files: [makeFakePng('with-otp-text.png')] },
    });
    fireEvent.click(screen.getByRole('checkbox'));
    fireEvent.click(screen.getByTestId('composer-submit-button'));

    const otpAlert = await screen.findByRole('alert');
    expect(otpAlert).toHaveTextContent(/nhạy cảm/i);
    expect(otpAlert.textContent).not.toContain('482910');
    expect(extractSpy).not.toHaveBeenCalled();
    expect(submitSpy).not.toHaveBeenCalled();

    // 2. Backend rejects prohibited secret inside extracted image text -> 0 report created
    extractSpy.mockRejectedValueOnce(
      new ApiClientError({
        title: 'Secret',
        status: 422,
        detail: 'Ảnh chứa nội dung giống OTP hoặc mật khẩu. Vui lòng chỉ sử dụng ảnh giả lập.',
        code: 'SENSITIVE_SECRET_DETECTED',
      })
    );
    fireEvent.change(screen.getByRole('textbox'), { target: { value: '' } });
    fireEvent.click(screen.getByTestId('composer-submit-button'));

    expect(await screen.findByRole('alert')).toHaveTextContent(/OTP|nhạy cảm/i);
    expect(submitSpy).not.toHaveBeenCalled();
  });

  it('prevents duplicate submission and does not re-extract image or duplicate report when retrying failed analyze', async () => {
    const extractSpy = vi.spyOn(apiClient, 'extractImageText').mockResolvedValue({
      sourceType: 'image',
      extractedText: 'Hoàn tiền đơn hàng lỗi, vui lòng chuyển phí xác minh.',
      requiresUserReview: true,
      warnings: [],
      truncated: false,
    });
    const submitSpy = vi.spyOn(apiClient, 'submitReport').mockResolvedValue({
      reportId: 'rep-retry-1',
      status: 'pending',
      sourceTextRedacted: `${IMAGE_CONTENT_MARKER}\nHoàn tiền đơn hàng lỗi, vui lòng chuyển phí xác minh.`,
      redactedPlaceholders: {},
      createdAt: new Date().toISOString(),
    });
    const analyzeSpy = vi
      .spyOn(apiClient, 'analyzeReport')
      .mockRejectedValueOnce(
        new ApiClientError({ title: '503', status: 503, detail: 'Timeout', code: 'AI_PROVIDER_TIMEOUT' })
      )
      .mockResolvedValueOnce(
        makeDetail(
          'suspicious',
          'analyzed',
          'rep-retry-1',
          'active',
          `${IMAGE_CONTENT_MARKER}\nHoàn tiền đơn hàng lỗi, vui lòng chuyển phí xác minh.`
        )
      );

    renderProtect();
    fireEvent.change(screen.getByTestId('protect-image-file-input'), {
      target: { files: [makeFakePng('retry.png')] },
    });
    fireEvent.click(screen.getByRole('checkbox'));

    // Double-click submit rapidly
    const submitBtn = screen.getByTestId('composer-submit-button');
    fireEvent.click(submitBtn);
    fireEvent.click(submitBtn);

    expect(await screen.findByRole('heading', { name: 'Chưa thể kiểm tra' })).toBeInTheDocument();
    expect(extractSpy).toHaveBeenCalledTimes(1);
    expect(submitSpy).toHaveBeenCalledTimes(1);
    expect(analyzeSpy).toHaveBeenCalledTimes(1);

    // Retry must call ONLY analyzeReport on existing reportId (no second extract, no duplicate report!)
    fireEvent.click(screen.getByRole('button', { name: /Thử kiểm tra lại/i }));
    expect(await screen.findByRole('heading', { name: 'Khoan chuyển tiền!' })).toBeInTheDocument();
    expect(extractSpy).toHaveBeenCalledTimes(1);
    expect(submitSpy).toHaveBeenCalledTimes(1);
    expect(analyzeSpy).toHaveBeenCalledTimes(2);
    expect(analyzeSpy).toHaveBeenLastCalledWith('rep-retry-1', expect.any(AbortSignal));
  });

  it('transitions Input -> Analyzing -> Result, localizes jargon, hides PAT code into accordion & strips privacy leaks', async () => {
    let resolveAnalyze!: (val: ReporterReportDetail) => void;
    const analyzePromise = new Promise<ReporterReportDetail>((res) => {
      resolveAnalyze = res;
    });

    vi.spyOn(apiClient, 'submitReport').mockResolvedValue({
      reportId: 'rep-100',
      status: 'pending',
      sourceTextRedacted: '[DỮ LIỆU GIẢ LẬP] Chuyển phí xác minh hoàn tiền tới DEMO_ACCOUNT_REFUND_01.',
      redactedPlaceholders: {},
      createdAt: new Date().toISOString(),
    });
    vi.spyOn(apiClient, 'analyzeReport').mockReturnValue(analyzePromise);

    renderProtect();

    fireEvent.click(screen.getByRole('button', { name: 'Yêu cầu nộp phí hoàn tiền' }));
    fireEvent.click(screen.getByRole('checkbox'));
    fireEvent.click(screen.getByTestId('composer-submit-button'));

    expect(await screen.findByText(/ScamGraph đang kiểm tra nội dung của bạn\.\.\./i)).toBeInTheDocument();
    expect(screen.getByText(/Trong lúc này, bạn chưa nên thực hiện giao dịch\./i)).toBeInTheDocument();
    expect(screen.queryByRole('textbox')).not.toBeInTheDocument();

    resolveAnalyze({
      ...makeDetail(
        'suspicious',
        'analyzed',
        'rep-100',
        'active',
        '[DỮ LIỆU GIẢ LẬP] Chuyển phí xác minh hoàn tiền tới DEMO_ACCOUNT_REFUND_01.'
      ),
      extraction: { suspectedType: 'secret_internal_type' },
    } as unknown as ReporterReportDetail);

    expect(await screen.findByRole('heading', { name: 'Khoan chuyển tiền!' })).toBeInTheDocument();
    expect(screen.getByText('Có dấu hiệu lừa đảo')).toBeInTheDocument();
    expect(screen.getByText('Lời mời hoàn tiền')).toBeInTheDocument();
    expect(document.body.textContent).not.toContain('refund_lure');
    expect(document.body.textContent).not.toContain('secret_internal_type');
    expect(document.body.textContent).not.toMatch(/\d+\s*%/);

    const accordionBtn = screen.getByRole('button', { name: /Xem chi tiết phân tích/i });
    expect(accordionBtn).toHaveAttribute('aria-expanded', 'false');
    fireEvent.click(accordionBtn);
    expect(await screen.findByText(/PAT-REFUND-01 · v1 \(Đang hiệu lực\)/)).toBeInTheDocument();
  });

  it('renders active, superseded, revoked, and unknown pattern card statuses accurately in KnowledgeMatch & Details', () => {
    const statuses: Array<{ raw: string; expected: RegExp }> = [
      { raw: 'active', expected: /Đang hiệu lực/i },
      { raw: 'superseded', expected: /Đã được thay thế bởi phiên bản mới/i },
      { raw: 'revoked', expected: /Đã thu hồi/i },
      { raw: 'mystery_state', expected: /Chưa xác định trạng thái/i },
    ];

    for (const s of statuses) {
      const safe = toSafeProtectResult(makeDetail('suspicious', 'analyzed', `rep-${s.raw}`, s.raw));
      const { unmount } = render(
        <>
          <KnowledgeMatch result={safe} />
          <ProtectDetailsAccordion result={safe} />
        </>
      );
      expect(screen.getAllByText(s.expected).length).toBeGreaterThanOrEqual(1);
      if (s.raw !== 'active') {
        expect(screen.queryByText(/PAT-REFUND-01 · v1 \(Đang hiệu lực\)/)).not.toBeInTheDocument();
      }
      unmount();
    }
  });

  it('uses server-verified redacted text on 503 failure and hides raw input if redaction missing', async () => {
    vi.spyOn(apiClient, 'submitReport').mockResolvedValue({
      reportId: 'rep-red',
      status: 'pending',
      sourceTextRedacted: '[DỮ LIỆU GIẢ LẬP] Gọi tới [PHONE_REDACTED] ngay.',
      redactedPlaceholders: { phone: 1 },
      createdAt: new Date().toISOString(),
    });
    vi.spyOn(apiClient, 'analyzeReport').mockRejectedValueOnce(
      new ApiClientError({
        title: 'Timeout',
        status: 503,
        detail: 'Timeout',
        code: 'AI_PROVIDER_TIMEOUT',
      })
    );

    renderProtect();

    fireEvent.change(screen.getByRole('textbox'), {
      target: { value: '[DỮ LIỆU GIẢ LẬP] Gọi tới 0909123456 ngay.' },
    });
    fireEvent.click(screen.getByRole('checkbox'));
    fireEvent.click(screen.getByTestId('composer-submit-button'));

    expect(await screen.findByRole('heading', { name: 'Chưa thể kiểm tra' })).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /Xem chi tiết phân tích/i }));

    expect(await screen.findByText(/\[PHONE_REDACTED\]/)).toBeInTheDocument();
    expect(document.body.textContent).not.toContain('0909123456');

    render(
      <ProtectDetailsAccordion
        result={{
          reportId: 'rep-x',
          status: 'failed',
          sourceTextRedacted: '0909999888',
          hasVerifiedRedactedSource: false,
          createdAt: new Date().toISOString(),
          errorCode: 'ERR',
          errorMessage: 'Err',
          assessment: null,
        }}
      />
    );
    expect(screen.getByText(/Chưa có bản lưu đã ẩn thông tin nhạy cảm/i)).toBeInTheDocument();
    expect(document.body.textContent).not.toContain('0909999888');
  });

  it('separates neutral account/domain mentions into Thông tin được đề cập and notes missing behavioral quotes', () => {
    const safe = toSafeProtectResult({
      reportId: 'rep-d',
      status: 'analyzed',
      sourceTextRedacted: '[DỮ LIỆU GIẢ LẬP] Chuyển tới DEMO_ACCOUNT_REFUND_01 qua refund-check-01.invalid.',
      createdAt: new Date().toISOString(),
      errorCode: null,
      errorMessage: null,
      assessment: {
        riskLevel: 'suspicious',
        summary: 'Cảnh báo dựa trên ngữ cảnh yêu cầu chuyển khoản.',
        matchedIndicators: [
          {
            kind: 'account',
            quote: 'DEMO_ACCOUNT_REFUND_01',
            spanStart: 30,
            spanLength: 22,
            groundedInSource: true,
          },
          {
            kind: 'domain',
            quote: 'refund-check-01.invalid',
            spanStart: 57,
            spanLength: 23,
            groundedInSource: true,
          },
        ],
        exclusionChecks: [],
        unknowns: [],
        knowledgeStatus: 'no_match',
        patternCitations: [],
        advice: ['Kiểm tra lại trước khi chuyển tiền.'],
      },
    });

    const { unmount } = render(<EvidenceHighlights result={safe} />);
    expect(screen.getByRole('heading', { name: 'Vì sao AI cảnh báo?' })).toBeInTheDocument();
    expect(
      screen.getByText(/chưa trích xuất được một cụm từ hành vi đơn lẻ rõ rệt/i)
    ).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Thông tin được đề cập' })).toBeInTheDocument();
    expect(screen.getByText('Thông tin tài khoản được đề cập')).toBeInTheDocument();
    expect(screen.getByText('Đường dẫn được đề cập')).toBeInTheDocument();
    unmount();
  });

  it('isolates draft text & image from History view, retries target correct ID, ignores stale responses & clears attachment on workspace reset', async () => {
    const historyItem: ReportListItem = {
      reportId: 'rep-hist-fail',
      status: 'failed',
      previewText: '[DỮ LIỆU GIẢ LẬP] Lịch sử lỗi B.',
      latestRiskLevel: null,
      suspectedType: null,
      knowledgeStatus: null,
      createdAt: new Date().toISOString(),
    };
    vi.spyOn(apiClient, 'listReports').mockResolvedValue({
      items: [historyItem],
      page: 1,
      pageSize: 10,
      totalCount: 1,
    });

    let resolveHistory!: (v: ReporterReportDetail) => void;
    const getReportSpy = vi.spyOn(apiClient, 'getReportReporter').mockImplementationOnce(
      () => new Promise<ReporterReportDetail>((res) => { resolveHistory = res; })
    );

    const { rerender } = renderProtect();
    fireEvent.change(screen.getByRole('textbox'), { target: { value: '[DỮ LIỆU GIẢ LẬP] Nháp A chưa gửi.' } });
    fireEvent.change(screen.getByTestId('protect-image-file-input'), {
      target: { files: [makeFakePng('draft-keep.png')] },
    });

    fireEvent.click(await screen.findByRole('button', { name: /Lịch sử kiểm tra \(1\)/i }));
    fireEvent.click(await screen.findByText(/Lịch sử lỗi B/i));

    expect(await screen.findByText(/ScamGraph đang kiểm tra nội dung của bạn\.\.\./i)).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /Hủy kiểm tra/i }));
    resolveHistory(makeDetail('suspicious', 'analyzed', 'rep-hist-fail'));

    await waitFor(() => {
      expect(screen.getByRole('textbox')).toHaveValue('[DỮ LIỆU GIẢ LẬP] Nháp A chưa gửi.');
    });
    expect(screen.getByTestId('composer-image-preview')).toBeInTheDocument();

    // Workspace reset clears both draft text AND attached image + revokes object URL
    mockSessionValue = {
      ...mockSessionValue,
      sessionVersion: 2,
      session: { ...BASE_SESSION, workspaceGeneration: 2 },
    };
    rerender(
      <MemoryRouter initialEntries={['/protect']}>
        <ProtectLayout>
          <ProtectPage />
        </ProtectLayout>
      </MemoryRouter>
    );
    expect(await screen.findByRole('textbox')).toHaveValue('');
    expect(screen.queryByTestId('composer-image-preview')).not.toBeInTheDocument();
    expect(revokeObjectUrlSpy).toHaveBeenCalled();
    expect(getReportSpy).toHaveBeenCalledTimes(1);
  });

  it('validates composeMultimodalPayload unit edge cases cleanly', () => {
    const tOnly = composeMultimodalPayload('Xin chào', null);
    expect(tOnly).toEqual({ ok: true, payloadText: 'Xin chào', origin: 'user_text' });

    const imgOnly = composeMultimodalPayload('   ', 'Nội dung ảnh');
    expect(imgOnly.ok).toBe(true);
    if (imgOnly.ok) {
      expect(imgOnly.origin).toBe('image_extracted');
      expect(imgOnly.payloadText).toContain(IMAGE_CONTENT_MARKER);
    }

    const comb = composeMultimodalPayload('Có phải lừa đảo?', 'Chuyển phí ngay');
    expect(comb.ok).toBe(true);
    if (comb.ok) {
      expect(comb.origin).toBe('combined');
      expect(comb.payloadText).toContain(USER_CONTEXT_MARKER);
      expect(comb.payloadText).toContain('Có phải lừa đảo?');
      expect(comb.payloadText).toContain(IMAGE_CONTENT_MARKER);
      expect(comb.payloadText).toContain('Chuyển phí ngay');
    }
  });
});
