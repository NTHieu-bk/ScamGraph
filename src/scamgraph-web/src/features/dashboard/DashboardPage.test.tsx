import { describe, it, expect, vi, beforeEach } from 'vitest';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { DashboardPage } from '../../pages/DashboardPage';
import { App } from '../../App';
import { apiClient, ApiClientError } from '../../api/client';
import type { DashboardOverviewResponse, SessionInfo } from '../../api/types';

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
  SessionProvider: ({ children }: { children: React.ReactNode }) => children,
  useSession: () => mockSessionValue,
}));

const ANALYST_SESSION: SessionInfo = {
  sessionId: 'sess-w1',
  workspaceId: 'ws-w1',
  workspaceDisplayId: 'WS-WORK01',
  workspaceGeneration: 1,
  role: 'analyst',
  canSwitchToAnalyst: true,
  aiMode: 'mock',
  expiresAt: new Date(Date.now() + 3600_000).toISOString(),
  csrfToken: 'csrf-w1',
  features: {
    protectEnabled: true,
    discoveryEnabled: true,
    dashboardEnabled: true,
    imageInputEnabled: false,
  },
};

function makeOverview(overrides: Partial<DashboardOverviewResponse> = {}): DashboardOverviewResponse {
  return {
    asOf: new Date().toISOString(),
    windowDays: 7,
    period: {
      totalReports: 12,
      analyzedReports: 9,
      suspiciousReports: 5,
      insufficientInformationReports: 2,
      noClearIndicatorsReports: 2,
      unknownAssessmentReports: 0,
      pendingReports: 1,
      analyzingReports: 1,
      failedReports: 1,
    },
    knowledge: {
      activeCards: 2,
      draftVersions: 1,
    },
    queues: {
      pendingReports: 1,
      failedReports: 1,
      evidenceCandidates: 4,
      draftVersions: 1,
      discoveryPending: 2,
      discoveryStaleExcluded: 1,
    },
    trend: [
      { date: '2026-11-22', totalReports: 0, suspiciousReports: 0, isPartialDay: false },
      { date: '2026-11-23', totalReports: 2, suspiciousReports: 1, isPartialDay: false },
      { date: '2026-11-24', totalReports: 1, suspiciousReports: 0, isPartialDay: false },
      { date: '2026-11-25', totalReports: 3, suspiciousReports: 1, isPartialDay: false },
      { date: '2026-11-26', totalReports: 2, suspiciousReports: 1, isPartialDay: false },
      { date: '2026-11-27', totalReports: 1, suspiciousReports: 1, isPartialDay: false },
      { date: '2026-11-28', totalReports: 3, suspiciousReports: 1, isPartialDay: true },
    ],
    trendNote: 'Biểu đồ nhóm theo ngày tạo báo cáo (UTC) và phản ánh đánh giá mới nhất hiện tại.',
    briefing: [
      {
        kind: 'discovery_review',
        count: 2,
        route: '/discovery?status=pending_review',
        message: 'Có 2 nhóm hành vi mới cần rà soát.',
      },
      {
        kind: 'draft_approval',
        count: 1,
        route: '/patterns?status=draft',
        message: 'Có 1 bản nháp Pattern Card đang chờ phê duyệt.',
      },
    ],
    discoveryEnabled: true,
    ...overrides,
  };
}

describe('M4 Fraud Intelligence Workspace & Analyst Layout', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    mockSessionValue = {
      session: ANALYST_SESSION,
      sessionVersion: 1,
      loading: false,
      error: null,
      refreshSession: vi.fn().mockResolvedValue(undefined),
      switchRole: vi.fn().mockResolvedValue(ANALYST_SESSION),
      resetWorkspace: vi.fn().mockResolvedValue(ANALYST_SESSION),
    };
  });

  it('renders KPIs, briefing, trend chart with table fallback, and prioritized task queue links', async () => {
    vi.spyOn(apiClient, 'getDashboardOverview').mockResolvedValueOnce(makeOverview());

    render(
      <MemoryRouter>
        <DashboardPage />
      </MemoryRouter>
    );

    expect(await screen.findByText('Tổng quan chống gian lận')).toBeTruthy();
    expect(await screen.findByText('Có 2 nhóm hành vi mới cần rà soát.')).toBeTruthy();
    expect(screen.getByText('Báo cáo mới')).toBeTruthy();
    expect(screen.getByText('12')).toBeTruthy();
    expect(screen.getByText('Có dấu hiệu đáng ngờ')).toBeTruthy();
    expect(screen.getByText('Tri thức đang hiệu lực')).toBeTruthy();
    expect(screen.getByText('Nhóm cần rà soát')).toBeTruthy();
    expect(screen.getByRole('img', { name: /Biểu đồ xu hướng báo cáo trong 7 ngày/i })).toBeTruthy();

    // Accessible table toggle works cleanly
    fireEvent.click(screen.getByRole('button', { name: 'Xem bảng số liệu' }));
    expect(screen.getByRole('table', { name: /Bảng xu hướng báo cáo theo ngày UTC/i })).toBeTruthy();
    expect(screen.getByText('2026-11-28 (hiện tại)')).toBeTruthy();

    // Queue link points to Discovery filtered workflow
    const queueLink = screen.getByRole('link', { name: /Rà soát nhóm hành vi/i });
    expect(queueLink.getAttribute('href')).toBe('/discovery?status=pending_review');
  });

  it('supports period change, empty onboarding state, error retry, and stale AbortController cleanup', async () => {
    let abortObserved = false;
    const spy = vi
      .spyOn(apiClient, 'getDashboardOverview')
      .mockImplementationOnce(
        (_days, signal) =>
          new Promise((_, reject) => {
            signal?.addEventListener('abort', () => {
              abortObserved = true;
              reject(new DOMException('Aborted', 'AbortError'));
            });
          })
      )
      .mockRejectedValueOnce(
        new ApiClientError({
          title: 'Lỗi tải tổng quan',
          status: 503,
          code: 'SERVICE_UNAVAILABLE',
          detail: 'Không thể kết nối máy chủ tổng hợp.',
        })
      )
      .mockResolvedValueOnce(
        makeOverview({
          windowDays: 14,
          period: {
            totalReports: 0,
            analyzedReports: 0,
            suspiciousReports: 0,
            insufficientInformationReports: 0,
            noClearIndicatorsReports: 0,
            unknownAssessmentReports: 0,
            pendingReports: 0,
            analyzingReports: 0,
            failedReports: 0,
          },
          briefing: [
            {
              kind: 'onboarding',
              count: 0,
              route: '/report',
              message: 'Workspace hiện chưa có dữ liệu báo cáo giả lập.',
            },
          ],
        })
      );

    const { rerender } = render(
      <MemoryRouter>
        <DashboardPage />
      </MemoryRouter>
    );

    // Changing sessionVersion aborts prior in-flight dashboard call cleanly
    mockSessionValue = { ...mockSessionValue, sessionVersion: 2 };
    rerender(
      <MemoryRouter>
        <DashboardPage />
      </MemoryRouter>
    );
    await waitFor(() => expect(abortObserved).toBe(true));

    // Second mocked call rejected with 503 -> displays error & retry button
    expect(await screen.findByText(/Không thể kết nối máy chủ tổng hợp/)).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Thử lại' }));
    expect(await screen.findByText(/Workspace hiện chưa có dữ liệu báo cáo giả lập/)).toBeTruthy();
    expect(spy).toHaveBeenCalledTimes(3);
  });

  it('respects feature flags, Reporter role guard, and mobile Analyst drawer navigation', async () => {
    vi.spyOn(apiClient, 'getDashboardOverview').mockResolvedValue(
      makeOverview({ discoveryEnabled: false, queues: { ...makeOverview().queues, discoveryPending: 0 } })
    );

    // 1. Discovery disabled hides Discovery nav link in sidebar
    mockSessionValue = {
      ...mockSessionValue,
      session: {
        ...ANALYST_SESSION,
        features: { ...ANALYST_SESSION.features!, discoveryEnabled: false },
      },
    };
    window.history.pushState({}, '', '/workspace');
    const view = render(<App />);

    expect(await screen.findByText('Tổng quan chống gian lận')).toBeTruthy();
    expect(screen.queryByRole('link', { name: 'Khám phá thủ đoạn mới' })).toBeNull();

    // Mobile drawer opens cleanly
    const drawerBtn = screen.getByRole('button', { name: 'Mở menu điều hướng' });
    fireEvent.click(drawerBtn);
    expect(screen.getAllByRole('link', { name: 'Kho tri thức' }).length).toBeGreaterThanOrEqual(1);

    // 2. Reporter role receives access guard without querying dashboard API
    mockSessionValue = {
      ...mockSessionValue,
      session: { ...ANALYST_SESSION, role: 'reporter' },
    };
    view.rerender(<App />);
    expect(await screen.findByText(/Khu vực Tổng quan chống gian lận chỉ dành cho vai trò Chuyên viên/)).toBeTruthy();

    // 3. DashboardEnabled = false displays disabled notice
    mockSessionValue = {
      ...mockSessionValue,
      session: {
        ...ANALYST_SESSION,
        role: 'analyst',
        features: { ...ANALYST_SESSION.features!, dashboardEnabled: false },
      },
    };
    view.rerender(<App />);
    expect(await screen.findByText(/Tính năng Tổng quan chống gian lận hiện đang tạm tắt/)).toBeTruthy();
  });
});
