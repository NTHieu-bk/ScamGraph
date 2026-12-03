import type {
  AnalystReportDetail,
  ApiProblem,
  CreateDraftFromCandidateResponse,
  DashboardOverviewResponse,
  DiscoveryCandidateDetail,
  DiscoveryCandidateListItem,
  DiscoveryScanResponse,
  EvidenceCandidate,
  ImageExtractResponse,
  LoadSampleCaseResponse,
  PagedResponse,
  PatternCardDetail,
  PatternCardListItem,
  PatternContent,
  ReportEvidenceResponse,
  ReporterReportDetail,
  ReportListItem,
  SessionInfo,
  SimilarMatchesResponse,
  SubmitReportResponse,
  UserRole,
} from './types';

export class ApiClientError extends Error {
  public readonly problem: ApiProblem;

  constructor(problem: ApiProblem) {
    super(problem.detail || problem.title);
    this.name = 'ApiClientError';
    this.problem = problem;
  }
}

let inMemoryCsrfToken = '';

export function setCsrfToken(token: string): void {
  if (token) {
    inMemoryCsrfToken = token;
  }
}

function readCookie(name: string): string {
  if (typeof document === 'undefined') return '';
  const match = document.cookie.match(new RegExp('(^| )' + name + '=([^;]+)'));
  return match ? decodeURIComponent(match[2]) : '';
}

async function request<T>(
  path: string,
  options: RequestInit & { idempotencyKey?: string } = {}
): Promise<T> {
  const headers = new Headers(options.headers);
  const isFormData = typeof FormData !== 'undefined' && options.body instanceof FormData;
  if (options.body && !isFormData && !headers.has('Content-Type')) {
    headers.set('Content-Type', 'application/json');
  }

  const method = (options.method || 'GET').toUpperCase();
  if (method !== 'GET' && method !== 'HEAD') {
    const csrf = readCookie('sg_csrf') || inMemoryCsrfToken;
    if (csrf) {
      headers.set('X-CSRF-Token', csrf);
    }
  }

  if (options.idempotencyKey) {
    headers.set('Idempotency-Key', options.idempotencyKey);
  }

  const response = await fetch(`/api/v1${path}`, {
    ...options,
    headers,
    credentials: 'same-origin',
  });

  if (!response.ok) {
    let problem: ApiProblem = {
      title: 'Yêu cầu không thành công',
      status: response.status,
      detail: `Máy chủ trả về mã HTTP ${response.status}.`,
      code: `HTTP_${response.status}`,
    };

    try {
      const parsed = await response.json();
      if (parsed && typeof parsed === 'object') {
        problem = {
          title: parsed.title || problem.title,
          status: parsed.status || response.status,
          detail: parsed.detail || problem.detail,
          code: parsed.code || problem.code,
          traceId: parsed.traceId,
        };
      }
    } catch {
      // Non-JSON error body; keep fallback problem object
    }

    if (response.status === 401 && path !== '/session' && typeof window !== 'undefined') {
      window.dispatchEvent(new CustomEvent('sg:session-expired'));
    }

    throw new ApiClientError(problem);
  }

  const data = (await response.json()) as T;
  return data;
}

export const apiClient = {
  async createWorkspace(): Promise<SessionInfo> {
    const res = await request<SessionInfo>('/demo/workspaces', { method: 'POST', body: '{}' });
    setCsrfToken(res.csrfToken);
    return res;
  },

  async getSession(): Promise<SessionInfo> {
    const res = await request<SessionInfo>('/session');
    if (res.csrfToken) setCsrfToken(res.csrfToken);
    return res;
  },

  async switchRole(role: UserRole): Promise<SessionInfo> {
    const res = await request<SessionInfo>('/demo/role', {
      method: 'POST',
      body: JSON.stringify({ role }),
    });
    setCsrfToken(res.csrfToken);
    return res;
  },

  async resetWorkspace(seedDemoFixtures: boolean): Promise<SessionInfo> {
    const res = await request<SessionInfo>('/demo/reset', {
      method: 'POST',
      body: JSON.stringify({ confirm: true, seedDemoFixtures }),
    });
    setCsrfToken(res.csrfToken);
    return res;
  },

  async submitReport(
    text: string,
    idempotencyKey: string,
    signal?: AbortSignal
  ): Promise<SubmitReportResponse> {
    return request<SubmitReportResponse>('/reports', {
      method: 'POST',
      idempotencyKey,
      body: JSON.stringify({ text }),
      signal,
    });
  },

  async analyzeReport<T = ReporterReportDetail | AnalystReportDetail>(
    reportId: string,
    signal?: AbortSignal
  ): Promise<T> {
    return request<T>(`/reports/${reportId}/analyze`, { method: 'POST', body: '{}', signal });
  },

  async listReports(
    status?: string,
    page = 1,
    pageSize = 20,
    signal?: AbortSignal
  ): Promise<PagedResponse<ReportListItem>> {
    const params = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    if (status) params.set('status', status);
    return request<PagedResponse<ReportListItem>>(`/reports?${params.toString()}`, { signal });
  },

  async getReportReporter(reportId: string, signal?: AbortSignal): Promise<ReporterReportDetail> {
    return request<ReporterReportDetail>(`/reports/${reportId}`, { signal });
  },

  async getReportAnalyst(reportId: string): Promise<AnalystReportDetail> {
    return request<AnalystReportDetail>(`/reports/${reportId}`);
  },

  async getSimilarMatches(reportId: string): Promise<SimilarMatchesResponse> {
    return request<SimilarMatchesResponse>(`/reports/${reportId}/similar`);
  },

  async getReportEvidence(reportId: string): Promise<ReportEvidenceResponse> {
    return request<ReportEvidenceResponse>(`/reports/${reportId}/evidence`);
  },

  async reviewEvidence(
    evidenceId: string,
    decision: 'accepted' | 'rejected',
    reason: string
  ): Promise<EvidenceCandidate> {
    return request<EvidenceCandidate>(`/evidence/${evidenceId}/review`, {
      method: 'POST',
      body: JSON.stringify({ decision, reason }),
    });
  },

  async createPatternDraft(sourceReportIds: string[]): Promise<PatternCardDetail> {
    return request<PatternCardDetail>('/patterns/drafts', {
      method: 'POST',
      body: JSON.stringify({ sourceReportIds }),
    });
  },

  async listPatterns(
    status?: string,
    search?: string,
    page = 1,
    pageSize = 20
  ): Promise<PagedResponse<PatternCardListItem>> {
    const params = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    if (status) params.set('status', status);
    if (search) params.set('search', search);
    return request<PagedResponse<PatternCardListItem>>(`/patterns?${params.toString()}`);
  },

  async getPatternDetail(patternId: string): Promise<PatternCardDetail> {
    return request<PatternCardDetail>(`/patterns/${patternId}`);
  },

  async updatePatternDraft(
    patternId: string,
    versionId: string,
    revisionToken: string,
    content: PatternContent
  ): Promise<PatternCardDetail> {
    return request<PatternCardDetail>(`/patterns/${patternId}/versions/${versionId}`, {
      method: 'PATCH',
      body: JSON.stringify({ revisionToken, content }),
    });
  },

  async approvePatternVersion(
    patternId: string,
    versionId: string,
    revisionToken: string,
    reviewConfirmed: boolean,
    reason: string
  ): Promise<PatternCardDetail> {
    return request<PatternCardDetail>(`/patterns/${patternId}/versions/${versionId}/approve`, {
      method: 'POST',
      body: JSON.stringify({ revisionToken, reviewConfirmed, reason }),
    });
  },

  async rejectPatternVersion(
    patternId: string,
    versionId: string,
    revisionToken: string,
    reason: string
  ): Promise<PatternCardDetail> {
    return request<PatternCardDetail>(`/patterns/${patternId}/versions/${versionId}/reject`, {
      method: 'POST',
      body: JSON.stringify({ revisionToken, reason }),
    });
  },

  async createPatternRevision(patternId: string, sourceReportIds: string[]): Promise<PatternCardDetail> {
    return request<PatternCardDetail>(`/patterns/${patternId}/revisions`, {
      method: 'POST',
      body: JSON.stringify({ sourceReportIds }),
    });
  },

  async revokePatternCard(
    patternId: string,
    activeVersionId: string,
    reason: string
  ): Promise<PatternCardDetail> {
    return request<PatternCardDetail>(`/patterns/${patternId}/revoke`, {
      method: 'POST',
      body: JSON.stringify({ activeVersionId, reason }),
    });
  },

  async scanDiscovery(lookbackDays?: number): Promise<DiscoveryScanResponse> {
    return request<DiscoveryScanResponse>('/discovery/scan', {
      method: 'POST',
      body: JSON.stringify(lookbackDays ? { lookbackDays } : {}),
    });
  },

  async listDiscoveryCandidates(
    status?: string,
    page = 1,
    pageSize = 20
  ): Promise<PagedResponse<DiscoveryCandidateListItem>> {
    const params = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    if (status) params.set('status', status);
    return request<PagedResponse<DiscoveryCandidateListItem>>(`/discovery/candidates?${params.toString()}`);
  },

  async getDiscoveryCandidateDetail(candidateId: string): Promise<DiscoveryCandidateDetail> {
    return request<DiscoveryCandidateDetail>(`/discovery/candidates/${candidateId}`);
  },

  async dismissDiscoveryCandidate(
    candidateId: string,
    revisionToken: string,
    reason: string
  ): Promise<DiscoveryCandidateDetail> {
    return request<DiscoveryCandidateDetail>(`/discovery/candidates/${candidateId}/dismiss`, {
      method: 'POST',
      body: JSON.stringify({ revisionToken, reason }),
    });
  },

  async createDraftFromDiscoveryCandidate(
    candidateId: string,
    revisionToken: string,
    reviewConfirmed: boolean,
    reason: string
  ): Promise<CreateDraftFromCandidateResponse> {
    return request<CreateDraftFromCandidateResponse>(`/discovery/candidates/${candidateId}/create-draft`, {
      method: 'POST',
      body: JSON.stringify({ revisionToken, reviewConfirmed, reason }),
    });
  },

  async getDashboardOverview(
    days = 7,
    signal?: AbortSignal
  ): Promise<DashboardOverviewResponse> {
    return request<DashboardOverviewResponse>(`/dashboard/overview?days=${days}`, {
      signal,
    });
  },

  async loadSampleCase(fixtureVersion = 'v5'): Promise<LoadSampleCaseResponse> {
    return request<LoadSampleCaseResponse>('/demo/workspaces/current/load-sample-case', {
      method: 'POST',
      body: JSON.stringify({ fixtureVersion }),
    });
  },

  async submitProtectMultimodal(opts: {
    text?: string;
    imageFile?: File | null;
    syntheticConfirmed: boolean;
    idempotencyKey: string;
    signal?: AbortSignal;
  }): Promise<ReporterReportDetail> {
    const form = new FormData();
    if (opts.text && opts.text.trim().length > 0) {
      form.append('text', opts.text);
    }
    if (opts.imageFile) {
      form.append('image', opts.imageFile);
    }
    form.append('syntheticConfirmed', opts.syntheticConfirmed ? 'true' : 'false');
    return request<ReporterReportDetail>('/protect/submit', {
      method: 'POST',
      idempotencyKey: opts.idempotencyKey,
      body: form,
      signal: opts.signal,
    });
  },

  async extractImageText(
    file: File,
    syntheticConfirmed: boolean,
    signal?: AbortSignal
  ): Promise<ImageExtractResponse> {
    const form = new FormData();
    form.append('image', file);
    form.append('syntheticConfirmed', syntheticConfirmed ? 'true' : 'false');
    return request<ImageExtractResponse>('/inputs/image/extract', {
      method: 'POST',
      body: form,
      signal,
    });
  },
};
