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
import { toSafeProtectResult } from './protectUtils';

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
    imageInputEnabled: false,
  },
};

function makeDetail(
  riskLevel: 'suspicious' | 'insufficient_information' | 'no_clear_indicators' | null,
  status: 'analyzed' | 'failed' = 'analyzed',
  reportId = 'rep-100',
  cardStatus: string = 'active'
): ReporterReportDetail {
  return {
    reportId,
    status,
    sourceTextRedacted: '[DỮ LIỆU GIẢ LẬP] Chuyển phí xác minh tới DEMO_ACCOUNT_REFUND_01.',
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
                      spanStart: 18,
                      spanLength: 9,
                      groundedInSource: true,
                    },
                    {
                      kind: 'advance_fee',
                      quote: 'Chuyển phí xác minh',
                      spanStart: 18,
                      spanLength: 19,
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

describe('ProtectPage & ProtectLayout (M2.1 & M2.1.1)', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    mockNavigate.mockReset();
    mockSessionValue = {
      session: BASE_SESSION,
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

  it('keeps consumer header minimal and moves Analyst/workspace controls into Demo menu', async () => {
    renderProtect();

    expect(screen.queryByText(/WS-TEST01/)).not.toBeInTheDocument();
    expect(screen.getByText(/An tâm trước mỗi giao dịch\./i)).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: /Mở menu chế độ Demo/i }));
    expect(await screen.findByText(/WS-TEST01/)).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: /Không gian chuyên viên \(Demo\)/i }));
    await waitFor(() => expect(mockSessionValue.switchRole).toHaveBeenCalledWith('analyst'));
    expect(mockNavigate).toHaveBeenCalledWith('/investigation');
  });

  it('enforces unchecked synthetic consent and 4000-character limit before calling API', async () => {
    const submitSpy = vi.spyOn(apiClient, 'submitReport');
    renderProtect();

    const checkbox = screen.getByRole('checkbox') as HTMLInputElement;
    expect(checkbox.checked).toBe(false);

    fireEvent.click(screen.getByRole('button', { name: 'Yêu cầu nộp phí hoàn tiền' }));
    expect(submitSpy).not.toHaveBeenCalled();

    fireEvent.click(screen.getByRole('button', { name: /Kiểm tra với AI/i }));
    expect(await screen.findByRole('alert')).toHaveTextContent(/xác nhận/i);
    expect(submitSpy).not.toHaveBeenCalled();

    fireEvent.change(screen.getByRole('textbox'), { target: { value: 'A'.repeat(4001) } });
    fireEvent.click(checkbox);
    fireEvent.click(screen.getByRole('button', { name: /Kiểm tra với AI/i }));
    expect(await screen.findByRole('alert')).toHaveTextContent(/4\.000 ký tự/i);
    expect(submitSpy).not.toHaveBeenCalled();
  });

  it('transitions Input -> Analyzing -> Result, localizes jargon, hides PAT code into accordion & strips privacy leaks', async () => {
    let resolveAnalyze!: (val: ReporterReportDetail) => void;
    const analyzePromise = new Promise<ReporterReportDetail>((res) => {
      resolveAnalyze = res;
    });

    vi.spyOn(apiClient, 'submitReport').mockResolvedValue({
      reportId: 'rep-100',
      status: 'pending',
      sourceTextRedacted: '[DỮ LIỆU GIẢ LẬP] Chuyển phí xác minh tới DEMO_ACCOUNT_REFUND_01.',
      redactedPlaceholders: {},
      createdAt: new Date().toISOString(),
    });
    vi.spyOn(apiClient, 'analyzeReport').mockReturnValue(analyzePromise);

    renderProtect();

    fireEvent.click(screen.getByRole('button', { name: 'Yêu cầu nộp phí hoàn tiền' }));
    fireEvent.click(screen.getByRole('checkbox'));
    fireEvent.click(screen.getByRole('button', { name: /Kiểm tra với AI/i }));

    expect(await screen.findByText(/AI đang kiểm tra nội dung/i)).toBeInTheDocument();
    expect(screen.getByText(/Trong lúc này, bạn chưa nên thực hiện giao dịch\./i)).toBeInTheDocument();
    expect(screen.queryByRole('textbox')).not.toBeInTheDocument();

    resolveAnalyze({
      ...makeDetail('suspicious'),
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

  // Fix A: active, superseded, revoked, and unknown pattern status rendering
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

  // Fix B: failed analysis never displays unredacted raw user input as redacted source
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
    fireEvent.click(screen.getByRole('button', { name: /Kiểm tra với AI/i }));

    expect(await screen.findByRole('heading', { name: 'Chưa thể kiểm tra' })).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /Xem chi tiết phân tích/i }));

    expect(await screen.findByText(/\[PHONE_REDACTED\]/)).toBeInTheDocument();
    expect(document.body.textContent).not.toContain('0909123456');

    // Direct accordion guard when hasVerifiedRedactedSource=false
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

  // Fix D: behavioral warning indicators vs neutral entity mentions + limitation explanation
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

  // Fix C: State isolation across Input A -> History B -> Cancel -> Failed A -> Retry B -> Aborted response -> Reset
  it('isolates draft input from History view, retries target correct ID, ignores stale responses & resets cleanly', async () => {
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

    // 1. Input A -> open history B -> cancel fetch -> returns to preserved Input A
    let resolveHistory!: (v: ReporterReportDetail) => void;
    const getReportSpy = vi.spyOn(apiClient, 'getReportReporter').mockImplementationOnce(
      () => new Promise<ReporterReportDetail>((res) => { resolveHistory = res; })
    );

    const { rerender } = renderProtect();
    fireEvent.change(screen.getByRole('textbox'), { target: { value: '[DỮ LIỆU GIẢ LẬP] Nháp A chưa gửi.' } });
    fireEvent.click(await screen.findByRole('button', { name: /Lịch sử kiểm tra \(1\)/i }));
    fireEvent.click(await screen.findByText(/Lịch sử lỗi B/i));

    expect(await screen.findByText(/AI đang kiểm tra nội dung/i)).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /Hủy kiểm tra/i }));
    // Late response after abort must be ignored
    resolveHistory(makeDetail('suspicious', 'analyzed', 'rep-hist-fail'));

    await waitFor(() => {
      expect(screen.getByRole('textbox')).toHaveValue('[DỮ LIỆU GIẢ LẬP] Nháp A chưa gửi.');
    });
    expect(screen.queryByRole('heading', { name: 'Khoan chuyển tiền!' })).not.toBeInTheDocument();

    // 2. Analyze A fails -> open failed history B -> Retry must target B (rep-hist-fail), NEVER A (rep-a-fail)
    vi.spyOn(apiClient, 'submitReport').mockResolvedValue({
      reportId: 'rep-a-fail',
      status: 'pending',
      sourceTextRedacted: '[DỮ LIỆU GIẢ LẬP] Đã che A.',
      redactedPlaceholders: {},
      createdAt: new Date().toISOString(),
    });
    const analyzeSpy = vi
      .spyOn(apiClient, 'analyzeReport')
      .mockRejectedValueOnce(new ApiClientError({ title: '503', status: 503, detail: '503', code: 'AI_UNAVAILABLE' }))
      .mockResolvedValueOnce(makeDetail('suspicious', 'analyzed', 'rep-hist-fail'));

    fireEvent.click(screen.getByRole('checkbox'));
    fireEvent.click(screen.getByRole('button', { name: /Kiểm tra với AI/i }));
    expect(await screen.findByRole('heading', { name: 'Chưa thể kiểm tra' })).toBeInTheDocument();

    getReportSpy.mockResolvedValueOnce(makeDetail(null, 'failed', 'rep-hist-fail'));
    fireEvent.click(screen.getByRole('button', { name: /Lịch sử kiểm tra/i }));
    fireEvent.click(await screen.findByText(/Lịch sử lỗi B/i));

    expect(await screen.findByText(/Đang xem lại kết quả từ lịch sử kiểm tra/i)).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /Thử kiểm tra lại/i }));

    await waitFor(() => expect(analyzeSpy).toHaveBeenCalledTimes(2));
    expect(analyzeSpy).toHaveBeenLastCalledWith('rep-hist-fail', expect.any(AbortSignal));
    expect(await screen.findByRole('heading', { name: 'Khoan chuyển tiền!' })).toBeInTheDocument();

    // 3. Cancel new analysis -> edit input -> submit new report uses fresh key & clears old state
    let resolveLate!: (v: ReporterReportDetail) => void;
    analyzeSpy.mockImplementationOnce(() => new Promise((res) => { resolveLate = res; }));
    fireEvent.click(screen.getByRole('button', { name: /Kiểm tra nội dung khác/i }));
    fireEvent.change(screen.getByRole('textbox'), { target: { value: '[DỮ LIỆU GIẢ LẬP] Tin C.' } });
    fireEvent.click(screen.getByRole('checkbox'));
    fireEvent.click(screen.getByRole('button', { name: /Kiểm tra với AI/i }));
    expect(await screen.findByText(/AI đang kiểm tra nội dung/i)).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /Hủy kiểm tra/i }));
    resolveLate(makeDetail('suspicious', 'analyzed', 'rep-c'));

    // 4. Workspace reset while in input clears draft & history cleanly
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
    expect((screen.getByRole('checkbox') as HTMLInputElement).checked).toBe(false);
  });
});
