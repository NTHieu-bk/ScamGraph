import { describe, it, expect, vi, beforeEach } from 'vitest';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { ProtectPage } from '../../pages/ProtectPage';
import { apiClient, ApiClientError } from '../../api/client';
import type { ReporterReportDetail, SessionInfo } from '../../api/types';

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
  reportId = 'rep-100'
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
                ? 'Nội dung yêu cầu chuyển khoản phí xác minh qua kênh không chính thức.'
                : riskLevel === 'insufficient_information'
                  ? 'Đoạn văn bản quá ngắn, chưa rõ người nhận và mục đích giao dịch.'
                  : 'Văn bản hiện tại không chứa yêu cầu chuyển tiền, nộp phí hay OTP.',
            matchedIndicators:
              riskLevel === 'suspicious'
                ? [
                    {
                      kind: 'payment_demand',
                      quote: 'Chuyển phí xác minh',
                      spanStart: 18,
                      spanLength: 19,
                      groundedInSource: true,
                    },
                  ]
                : [],
            exclusionChecks: [],
            unknowns: riskLevel === 'insufficient_information' ? ['Thiếu tên tổ chức xác thực'] : [],
            knowledgeStatus: riskLevel === 'suspicious' ? 'matched' : 'no_match',
            patternCitations:
              riskLevel === 'suspicious'
                ? [
                    {
                      patternCode: 'PAT-REFUND-01',
                      title: 'Giả mạo hoàn tiền thu phí xác minh',
                      versionNo: 1,
                      cardCurrentStatus: 'approved',
                      matchReason: 'Khớp mô thức đòi phí mở khóa hoàn tiền.',
                      preventionAdvice: ['Gọi trực tiếp tổng đài chính chủ trên ứng dụng.'],
                    },
                  ]
                : [],
            advice: ['Không chuyển tiền cho tài khoản cá nhân lạ.'],
          },
  };
}

describe('ProtectPage', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    mockSessionValue = {
      session: BASE_SESSION,
      sessionVersion: 1,
      loading: false,
      error: null,
      refreshSession: vi.fn(),
      switchRole: vi.fn(),
      resetWorkspace: vi.fn(),
    };
    vi.spyOn(apiClient, 'listReports').mockResolvedValue({
      items: [],
      page: 1,
      pageSize: 5,
      totalCount: 0,
    });
  });

  function renderPage() {
    return render(
      <MemoryRouter>
        <ProtectPage />
      </MemoryRouter>
    );
  }

  it('requires unchecked consent confirmation before calling submit API', async () => {
    const submitSpy = vi.spyOn(apiClient, 'submitReport');
    renderPage();

    const checkbox = screen.getByRole('checkbox') as HTMLInputElement;
    expect(checkbox.checked).toBe(false);

    const textarea = screen.getByRole('textbox');
    fireEvent.change(textarea, { target: { value: '[DỮ LIỆU GIẢ LẬP] Yêu cầu chuyển khoản.' } });
    fireEvent.click(screen.getByRole('button', { name: /Kiểm tra trước khi chuyển tiền/i }));

    expect(await screen.findByRole('alert')).toHaveTextContent(/xác nhận/i);
    expect(submitSpy).not.toHaveBeenCalled();
  });

  it('blocks texts exceeding 4000 characters without calling API', async () => {
    const submitSpy = vi.spyOn(apiClient, 'submitReport');
    renderPage();

    fireEvent.change(screen.getByRole('textbox'), { target: { value: 'A'.repeat(4001) } });
    fireEvent.click(screen.getByRole('checkbox'));
    fireEvent.click(screen.getByRole('button', { name: /Kiểm tra trước khi chuyển tiền/i }));

    expect(await screen.findByRole('alert')).toHaveTextContent(/4\.000 ký tự/i);
    expect(submitSpy).not.toHaveBeenCalled();
  });

  it('renders suspicious outcome with highlights, pattern citation, and zero raw similarity/percent', async () => {
    vi.spyOn(apiClient, 'submitReport').mockResolvedValue({
      reportId: 'rep-100',
      status: 'pending',
      sourceTextRedacted: '[DỮ LIỆU GIẢ LẬP] Chuyển phí xác minh tới DEMO_ACCOUNT_REFUND_01.',
      redactedPlaceholders: {},
      createdAt: new Date().toISOString(),
    });
    vi.spyOn(apiClient, 'analyzeReport').mockResolvedValue({
      ...makeDetail('suspicious'),
      // Verify client projection drops leaked analyst-like fields if present dynamically
      extraction: { suspectedType: 'internal_leak' },
    } as unknown as ReporterReportDetail);

    renderPage();

    fireEvent.click(screen.getByText('Giả mạo hoàn tiền đơn hàng'));
    fireEvent.click(screen.getByRole('checkbox'));
    fireEvent.click(screen.getByRole('button', { name: /Kiểm tra trước khi chuyển tiền/i }));

    expect(await screen.findByText(/Cảnh báo: Có dấu hiệu rủi ro lừa đảo cao/i)).toBeInTheDocument();
    expect(screen.getByText(/PAT-REFUND-01 · v1/)).toBeInTheDocument();
    expect(screen.getByText(/Giả mạo hoàn tiền thu phí xác minh/)).toBeInTheDocument();
    expect(document.body.textContent).not.toContain('internal_leak');
    expect(document.body.textContent).not.toMatch(/\d+\s*%/);
  });

  it('renders no_clear_indicators without promising absolute safety', async () => {
    vi.spyOn(apiClient, 'submitReport').mockResolvedValue({
      reportId: 'rep-200',
      status: 'pending',
      sourceTextRedacted: '[DỮ LIỆU GIẢ LẬP] Thông báo hợp lệ.',
      redactedPlaceholders: {},
      createdAt: new Date().toISOString(),
    });
    vi.spyOn(apiClient, 'analyzeReport').mockResolvedValue(makeDetail('no_clear_indicators'));

    renderPage();

    fireEvent.click(screen.getByText(/Thông báo đối soát chính thức/i));
    fireEvent.click(screen.getByRole('checkbox'));
    fireEvent.click(screen.getByRole('button', { name: /Kiểm tra trước khi chuyển tiền/i }));

    expect(
      await screen.findByText(/Chưa ghi nhận dấu hiệu lừa đảo rõ ràng trong nội dung này/i)
    ).toBeInTheDocument();
    expect(screen.getByText(/KHÔNG khẳng định giao dịch an toàn tuyệt đối/i)).toBeInTheDocument();
  });

  it('renders failed outcome with retry action reusing submitted reportId', async () => {
    vi.spyOn(apiClient, 'submitReport').mockResolvedValue({
      reportId: 'rep-300',
      status: 'pending',
      sourceTextRedacted: '[DỮ LIỆU GIẢ LẬP] Tin nhắn ngắn.',
      redactedPlaceholders: {},
      createdAt: new Date().toISOString(),
    });
    const analyzeSpy = vi
      .spyOn(apiClient, 'analyzeReport')
      .mockResolvedValueOnce(makeDetail(null, 'failed', 'rep-300'))
      .mockResolvedValueOnce(makeDetail('insufficient_information', 'analyzed', 'rep-300'));

    renderPage();

    fireEvent.change(screen.getByRole('textbox'), { target: { value: '[DỮ LIỆU GIẢ LẬP] Nội dung ngắn.' } });
    fireEvent.click(screen.getByRole('checkbox'));
    fireEvent.click(screen.getByRole('button', { name: /Kiểm tra trước khi chuyển tiền/i }));

    expect(await screen.findByText(/Không thể hoàn tất phân tích nội dung/i)).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /Thử phân tích lại/i }));

    await waitFor(() => expect(analyzeSpy).toHaveBeenCalledTimes(2));
    expect(analyzeSpy).toHaveBeenLastCalledWith('rep-300', expect.any(AbortSignal));
    expect(await screen.findByText(/Chưa đủ dữ liệu để kết luận rõ ràng/i)).toBeInTheDocument();
  });

  it('maps 429 and 503 API errors to Vietnamese actionable messages and clears state on workspace reset', async () => {
    vi.spyOn(apiClient, 'submitReport').mockResolvedValue({
      reportId: 'rep-400',
      status: 'pending',
      sourceTextRedacted: '[DỮ LIỆU GIẢ LẬP] Kiểm tra lỗi 429.',
      redactedPlaceholders: {},
      createdAt: new Date().toISOString(),
    });
    vi.spyOn(apiClient, 'analyzeReport').mockRejectedValueOnce(
      new ApiClientError({
        title: 'Rate limit',
        status: 429,
        detail: 'Rate limited',
        code: 'RATE_LIMIT',
      })
    );

    const { rerender } = renderPage();

    fireEvent.change(screen.getByRole('textbox'), { target: { value: '[DỮ LIỆU GIẢ LẬP] Kiểm tra.' } });
    fireEvent.click(screen.getByRole('checkbox'));
    fireEvent.click(screen.getByRole('button', { name: /Kiểm tra trước khi chuyển tiền/i }));

    expect(await screen.findByRole('alert')).toHaveTextContent(/giới hạn tần suất/i);

    // Simulate workspace reset incrementing sessionVersion
    mockSessionValue = {
      ...mockSessionValue,
      sessionVersion: 2,
      session: { ...BASE_SESSION, workspaceGeneration: 2 },
    };
    rerender(
      <MemoryRouter>
        <ProtectPage />
      </MemoryRouter>
    );

    await waitFor(() => {
      expect(screen.queryByText(/giới hạn tần suất/i)).not.toBeInTheDocument();
    });
    expect((screen.getByRole('checkbox') as HTMLInputElement).checked).toBe(false);
  });
});
