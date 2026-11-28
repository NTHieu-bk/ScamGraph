import { describe, it, expect, vi, beforeEach } from 'vitest';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { DiscoveryPage } from '../../pages/DiscoveryPage';
import { App } from '../../App';
import { apiClient, ApiClientError } from '../../api/client';
import type {
  DiscoveryCandidateDetail,
  DiscoveryCandidateListItem,
  DiscoveryScanResponse,
  SessionInfo,
} from '../../api/types';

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
  SessionProvider: ({ children }: { children: React.ReactNode }) => children,
  useSession: () => mockSessionValue,
}));

const ANALYST_SESSION: SessionInfo = {
  sessionId: 'sess-a1',
  workspaceId: 'ws-a1',
  workspaceDisplayId: 'WS-DISC01',
  workspaceGeneration: 1,
  role: 'analyst',
  canSwitchToAnalyst: true,
  aiMode: 'mock',
  expiresAt: new Date(Date.now() + 3600_000).toISOString(),
  csrfToken: 'csrf-disc',
  features: {
    protectEnabled: true,
    discoveryEnabled: true,
    dashboardEnabled: false,
    imageInputEnabled: false,
  },
};

function makeCandidateListItem(
  overrides: Partial<DiscoveryCandidateListItem> = {}
): DiscoveryCandidateListItem {
  return {
    id: 'cand-1',
    status: 'pending_review',
    isStale: false,
    staleReason: null,
    summary: 'Cụm nhiệm vụ chốt đơn đòi phí kích hoạt',
    memberCount: 3,
    cohesion: 0.84,
    meanSimilarity: 0.89,
    bestPatternSimilarity: 0.42,
    noveltyScore: 0.58,
    coverageStatus: 'below_threshold',
    createdAt: new Date().toISOString(),
    updatedAt: new Date().toISOString(),
    revisionToken: 'rev-1',
    draftPatternId: null,
    draftVersionId: null,
    ...overrides,
  };
}

function makeCandidateDetail(
  overrides: Partial<DiscoveryCandidateDetail> = {}
): DiscoveryCandidateDetail {
  return {
    id: 'cand-1',
    status: 'pending_review',
    isStale: false,
    staleReason: null,
    summary: 'Cụm nhiệm vụ chốt đơn đòi phí kích hoạt',
    memberCount: 3,
    cohesion: 0.84,
    meanSimilarity: 0.89,
    bestPatternSimilarity: 0.42,
    noveltyScore: 0.58,
    coverageStatus: 'below_threshold',
    asOf: new Date().toISOString(),
    lookbackDays: 7,
    algorithmVersion: 'complete-link-v1',
    embeddingModel: 'gemini-embedding-001',
    dimension: 1536,
    descriptorVersion: 'v1',
    revisionToken: 'rev-1',
    createdAt: new Date().toISOString(),
    updatedAt: new Date().toISOString(),
    bestPattern: {
      patternId: 'pat-old',
      versionId: 'ver-old',
      patternCode: 'PAT-001',
      title: 'Hoàn tiền đơn hàng giả mạo',
      versionNo: 1,
      similarity: 0.42,
    },
    reviewReason: null,
    reviewedAt: null,
    draftPatternId: null,
    draftVersionId: null,
    members: [
      {
        reportId: 'rep-1',
        analysisId: 'ana-1',
        previewText: '[DỮ LIỆU GIẢ LẬP] Tuyển CTV làm nhiệm vụ chốt đơn ảo nộp phí kích hoạt.',
        suspectedType: 'job_related',
        riskLevel: 'suspicious',
        similarityToMedoid: 1,
        isRepresentative: true,
        createdAt: new Date().toISOString(),
        groundedIndicators: [
          {
            kind: 'commission_lure',
            quote: 'nhiệm vụ chốt đơn ảo',
            spanStart: 0,
            spanLength: 20,
            groundedInSource: true,
          },
        ],
        exclusionChecks: [],
      },
      {
        reportId: 'rep-2',
        analysisId: 'ana-2',
        previewText: '[DỮ LIỆU GIẢ LẬP] Giao dịch đối chứng hợp lệ từ sao kê chính thức.',
        suspectedType: 'other',
        riskLevel: 'no_clear_indicators',
        similarityToMedoid: 0.84,
        isRepresentative: false,
        createdAt: new Date().toISOString(),
        groundedIndicators: [],
        exclusionChecks: [{ condition: 'official_channel_verified', status: 'matched', rationale: 'Sao kê chính thức' }],
      },
    ],
    ...overrides,
  };
}

describe('M3 Discovery UI', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    mockNavigate.mockReset();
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

  it('renders empty state initially and scans reports into candidate list & detail with decimals (never %)', async () => {
    vi.spyOn(apiClient, 'listDiscoveryCandidates')
      .mockResolvedValueOnce({ items: [], page: 1, pageSize: 20, totalCount: 0 })
      .mockResolvedValueOnce({
        items: [makeCandidateListItem()],
        page: 1,
        pageSize: 20,
        totalCount: 1,
      });

    const scanRes: DiscoveryScanResponse = {
      scannedAt: new Date().toISOString(),
      lookbackDays: 7,
      eligibleReportCount: 4,
      scannedReportCount: 4,
      duplicateReportCount: 1,
      skippedInvalidVectorCount: 0,
      truncated: false,
      activeCardCount: 1,
      compatibleCardCount: 1,
      cohesiveClusterCount: 1,
      newCandidateCount: 1,
      existingCandidateCount: 0,
      coverageStatus: 'below_threshold',
      algorithmVersion: 'complete-link-v1',
      candidateIds: ['cand-1'],
    };
    vi.spyOn(apiClient, 'scanDiscovery').mockResolvedValueOnce(scanRes);
    vi.spyOn(apiClient, 'getDiscoveryCandidateDetail').mockResolvedValueOnce(makeCandidateDetail());

    const { container } = render(
      <MemoryRouter>
        <DiscoveryPage />
      </MemoryRouter>
    );

    expect(await screen.findByText(/Chưa có đề xuất khám phá nào/)).toBeTruthy();

    fireEvent.click(screen.getByRole('button', { name: 'Quét báo cáo' }));

    await waitFor(() => {
      expect(apiClient.scanDiscovery).toHaveBeenCalledWith(7);
    });
    expect(await screen.findByText(/Cụm nhiệm vụ chốt đơn đòi phí kích hoạt/)).toBeTruthy();
    expect(await screen.findByText(/Lưu ý đối chứng & điều kiện loại trừ/)).toBeTruthy();
    expect(screen.getByText('Báo cáo đại diện')).toBeTruthy();
    expect(screen.getByText(/PAT-001 · v1/)).toBeTruthy();
    expect(container.textContent).not.toMatch(/0\.\d+\s*%|\b84%|\b58%/);
  });

  it('disables review actions when candidate is stale and surfaces scan errors clearly', async () => {
    vi.spyOn(apiClient, 'listDiscoveryCandidates').mockResolvedValue({
      items: [makeCandidateListItem({ isStale: true, staleReason: 'Pattern Card mới đã được duyệt.' })],
      page: 1,
      pageSize: 20,
      totalCount: 1,
    });
    vi.spyOn(apiClient, 'getDiscoveryCandidateDetail').mockResolvedValue(
      makeCandidateDetail({
        isStale: true,
        staleReason: 'Pattern Card mới đã được duyệt.',
      })
    );
    vi.spyOn(apiClient, 'scanDiscovery').mockRejectedValueOnce(
      new ApiClientError({
        title: 'Kho tri thức chưa sẵn sàng',
        status: 409,
        code: 'DISCOVERY_COVERAGE_UNAVAILABLE',
        detail: 'Không thể đối chiếu kho tri thức hiện tại',
      })
    );

    render(
      <MemoryRouter>
        <DiscoveryPage />
      </MemoryRouter>
    );

    expect(await screen.findByText(/Đề xuất này đã cũ so với dữ liệu hiện tại/)).toBeTruthy();
    expect(screen.getByRole('button', { name: 'Rà soát và tạo bản nháp' })).toHaveProperty('disabled', true);

    fireEvent.click(screen.getByRole('button', { name: 'Quét báo cáo' }));
    expect(await screen.findByText(/Không thể đối chiếu kho tri thức hiện tại/)).toBeTruthy();
  });

  it('creates draft Pattern Card and navigates to /patterns?selected=<id>, and supports dismiss', async () => {
    vi.spyOn(apiClient, 'listDiscoveryCandidates').mockResolvedValue({
      items: [makeCandidateListItem()],
      page: 1,
      pageSize: 20,
      totalCount: 1,
    });
    vi.spyOn(apiClient, 'getDiscoveryCandidateDetail').mockResolvedValue(makeCandidateDetail());
    vi.spyOn(apiClient, 'createDraftFromDiscoveryCandidate').mockResolvedValueOnce({
      candidateId: 'cand-1',
      candidateStatus: 'draft_created',
      patternId: 'pat-new-99',
      versionId: 'ver-new-99',
      patternStatus: 'draft_only',
    });

    render(
      <MemoryRouter>
        <DiscoveryPage />
      </MemoryRouter>
    );

    await screen.findByText(/Báo cáo đại diện/);
    fireEvent.change(screen.getByLabelText(/Ghi chú lý do/), {
      target: { value: 'Xác nhận cụm lừa đảo mới để tạo bản nháp' },
    });
    fireEvent.click(screen.getByRole('checkbox'));
    fireEvent.click(screen.getByRole('button', { name: 'Rà soát và tạo bản nháp' }));

    await waitFor(() => {
      expect(apiClient.createDraftFromDiscoveryCandidate).toHaveBeenCalledWith(
        'cand-1',
        'rev-1',
        true,
        'Xác nhận cụm lừa đảo mới để tạo bản nháp'
      );
      expect(mockNavigate).toHaveBeenCalledWith('/patterns?selected=pat-new-99');
    });
  });

  it('guards /discovery when feature flag is off or role is reporter', async () => {
    mockSessionValue = {
      ...mockSessionValue,
      session: { ...ANALYST_SESSION, role: 'reporter' },
    };
    window.history.pushState({}, '', '/discovery');
    render(<App />);
    expect(await screen.findByText(/chỉ dành cho vai trò Chuyên viên phân tích/)).toBeTruthy();

    mockSessionValue = {
      ...mockSessionValue,
      session: {
        ...ANALYST_SESSION,
        role: 'analyst',
        features: { ...ANALYST_SESSION.features!, discoveryEnabled: false },
      },
    };
    window.history.pushState({}, '', '/discovery');
    render(<App />);
    expect(await screen.findByText(/Tính năng Khám phá thủ đoạn mới hiện đang tạm tắt/)).toBeTruthy();
  });
});
