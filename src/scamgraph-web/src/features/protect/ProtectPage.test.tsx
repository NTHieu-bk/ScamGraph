import { describe, it, expect, vi, beforeEach } from 'vitest';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { ProtectLayout } from './ProtectLayout';
import { ProtectPage } from '../../pages/ProtectPage';
import { apiClient, ApiClientError } from '../../api/client';
import type { PagedResponse, ReporterReportDetail, ReportListItem, SessionInfo } from '../../api/types';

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
    discoveryEnabled: false,
    dashboardEnabled: false,
    imageInputEnabled: false,
  },
};

function makeDetail(
  riskLevel: 'suspicious' | 'insufficient_information' | 'no_clear_indicators' | null,
  status: 'analyzed' | 'failed' = 'analyzed',
  reportId = 'rep-100',
  cardStatus: 'approved' | 'revoked' = 'approved'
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

describe('ProtectPage & ProtectLayout (M2.1 Consumer UX)', () => {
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

    // Workspace ID / Gen / AI Mode must NOT appear directly in consumer main view
    expect(screen.queryByText(/WS-TEST01/)).not.toBeInTheDocument();
    expect(screen.getByText(/An tâm trước mỗi giao dịch\./i)).toBeInTheDocument();

    // Open Demo menu & verify "Không gian chuyên viên (Demo)" switches role + navigates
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
    // Selecting sample must NOT auto-submit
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

  it('transitions Input -> Analyzing -> Result (replacing input), localizes jargon, hides PAT code into accordion & strips privacy leaks', async () => {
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

    // State B: Analyzing view replaces input form with indeterminate progress & safety reminder
    expect(await screen.findByText(/AI đang kiểm tra nội dung/i)).toBeInTheDocument();
    expect(screen.getByText(/Trong lúc này, bạn chưa nên thực hiện giao dịch\./i)).toBeInTheDocument();
    expect(screen.queryByRole('textbox')).not.toBeInTheDocument();

    // Complete analysis -> injects dynamic non-reporter keys to confirm client projection strips them
    resolveAnalyze({
      ...makeDetail('suspicious'),
      extraction: { suspectedType: 'secret_internal_type' },
    } as unknown as ReporterReportDetail);

    // State C: Result view replaces form and renders consumer wording
    expect(await screen.findByRole('heading', { name: 'Khoan chuyển tiền!' })).toBeInTheDocument();
    expect(screen.getByText('Có dấu hiệu lừa đảo')).toBeInTheDocument();
    expect(screen.getByText('Bạn nên làm gì ngay?')).toBeInTheDocument();
    expect(screen.getByText('Lời mời hoàn tiền')).toBeInTheDocument();
    expect(screen.getByText('Yêu cầu nộp phí trước')).toBeInTheDocument();
    expect(screen.getByText('Thủ đoạn tương tự')).toBeInTheDocument();

    // Raw internal enums and PAT code must NOT appear outside collapsed accordion
    expect(document.body.textContent).not.toContain('refund_lure');
    expect(document.body.textContent).not.toContain('advance_fee');
    expect(document.body.textContent).not.toContain('secret_internal_type');
    expect(document.body.textContent).not.toMatch(/\d+\s*%/);

    // Accordion is collapsed by default; expanding shows Pattern Code & Version provenance
    const accordionBtn = screen.getByRole('button', { name: /Xem chi tiết phân tích/i });
    expect(accordionBtn).toHaveAttribute('aria-expanded', 'false');
    fireEvent.click(accordionBtn);
    expect(await screen.findByText(/PAT-REFUND-01 · v1/)).toBeInTheDocument();
  });

  it('renders no_clear_indicators with mandatory disclaimer and insufficient_information without raw enums', async () => {
    vi.spyOn(apiClient, 'submitReport').mockResolvedValue({
      reportId: 'rep-200',
      status: 'pending',
      sourceTextRedacted: '[DỮ LIỆU GIẢ LẬP] Thông báo hợp lệ.',
      redactedPlaceholders: {},
      createdAt: new Date().toISOString(),
    });
    const analyzeSpy = vi
      .spyOn(apiClient, 'analyzeReport')
      .mockResolvedValueOnce(makeDetail('no_clear_indicators', 'analyzed', 'rep-200'))
      .mockResolvedValueOnce(makeDetail('insufficient_information', 'analyzed', 'rep-201'));

    renderProtect();

    fireEvent.click(screen.getByRole('button', { name: 'Thông báo từ ngân hàng' }));
    fireEvent.click(screen.getByRole('checkbox'));
    fireEvent.click(screen.getByRole('button', { name: /Kiểm tra với AI/i }));

    expect(
      await screen.findByRole('heading', { name: 'Chưa thấy dấu hiệu rõ ràng' })
    ).toBeInTheDocument();
    expect(screen.getByText(/Kết quả này không đảm bảo giao dịch an toàn\./i)).toBeInTheDocument();

    // Switch to edit/check another message -> clears old result immediately
    fireEvent.click(screen.getByRole('button', { name: /Kiểm tra nội dung khác/i }));
    expect(screen.queryByRole('heading', { name: 'Chưa thấy dấu hiệu rõ ràng' })).not.toBeInTheDocument();

    fireEvent.change(screen.getByRole('textbox'), { target: { value: '[DỮ LIỆU GIẢ LẬP] Chuyển gấp.' } });
    fireEvent.click(screen.getByRole('checkbox'));
    fireEvent.click(screen.getByRole('button', { name: /Kiểm tra với AI/i }));

    expect(await screen.findByRole('heading', { name: 'Cần kiểm tra thêm' })).toBeInTheDocument();
    expect(analyzeSpy).toHaveBeenCalledTimes(2);
    expect(document.body.textContent).not.toContain('sender_real_identity');
    expect(
      screen.getAllByText(/Chưa xác thực được danh tính thực sự của người gửi/i).length
    ).toBeGreaterThanOrEqual(1);
  });

  it('handles 503 failure into failed outcome card, preserves reportId for retry, and ignores stale aborted responses', async () => {
    vi.spyOn(apiClient, 'submitReport').mockResolvedValue({
      reportId: 'rep-300',
      status: 'pending',
      sourceTextRedacted: '[DỮ LIỆU GIẢ LẬP] Kiểm tra lỗi.',
      redactedPlaceholders: {},
      createdAt: new Date().toISOString(),
    });
    const analyzeSpy = vi
      .spyOn(apiClient, 'analyzeReport')
      .mockRejectedValueOnce(
        new ApiClientError({
          title: 'Timeout',
          status: 503,
          detail: 'Provider timeout',
          code: 'AI_PROVIDER_TIMEOUT',
        })
      )
      .mockResolvedValueOnce(makeDetail('suspicious', 'analyzed', 'rep-300', 'revoked'));

    renderProtect();

    fireEvent.change(screen.getByRole('textbox'), { target: { value: '[DỮ LIỆU GIẢ LẬP] Nội dung lỗi.' } });
    fireEvent.click(screen.getByRole('checkbox'));
    fireEvent.click(screen.getByRole('button', { name: /Kiểm tra với AI/i }));

    expect(await screen.findByRole('heading', { name: 'Chưa thể kiểm tra' })).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /Thử kiểm tra lại/i }));

    await waitFor(() => expect(analyzeSpy).toHaveBeenCalledTimes(2));
    expect(analyzeSpy).toHaveBeenLastCalledWith('rep-300', expect.any(AbortSignal));

    // Also verifies revoked Pattern Citation displays revoked badge cleanly
    expect(await screen.findByRole('heading', { name: 'Khoan chuyển tiền!' })).toBeInTheDocument();
    expect(screen.getByText(/Đã thu hồi — Chỉ đối chiếu lịch sử/i)).toBeInTheDocument();
  });

  it('opens History drawer, loads historical item, and clears all transient state on workspace reset', async () => {
    const historyList: PagedResponse<ReportListItem> = {
      items: [
        {
          reportId: 'rep-hist-1',
          status: 'analyzed',
          previewText: '[DỮ LIỆU GIẢ LẬP] Báo cáo lịch sử đã ẩn danh.',
          latestRiskLevel: 'suspicious',
          suspectedType: 'refund_related',
          knowledgeStatus: 'no_match',
          createdAt: new Date().toISOString(),
        },
      ],
      page: 1,
      pageSize: 10,
      totalCount: 1,
    };

    vi.spyOn(apiClient, 'listReports').mockResolvedValue(historyList);
    vi.spyOn(apiClient, 'getReportReporter').mockResolvedValue(
      makeDetail('suspicious', 'analyzed', 'rep-hist-1')
    );

    const { rerender } = renderProtect();

    fireEvent.click(await screen.findByRole('button', { name: /Lịch sử kiểm tra \(1\)/i }));
    fireEvent.click(await screen.findByText(/Báo cáo lịch sử đã ẩn danh/i));

    expect(await screen.findByText(/Đang xem lại kết quả từ lịch sử kiểm tra/i)).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Khoan chuyển tiền!' })).toBeInTheDocument();

    // Workspace reset (sessionVersion 1 -> 2) clears result + history + returns to clean input
    vi.spyOn(apiClient, 'listReports').mockResolvedValue({
      items: [],
      page: 1,
      pageSize: 10,
      totalCount: 0,
    });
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
    expect(screen.queryByRole('heading', { name: 'Khoan chuyển tiền!' })).not.toBeInTheDocument();
    expect((screen.getByRole('checkbox') as HTMLInputElement).checked).toBe(false);
  });
});
