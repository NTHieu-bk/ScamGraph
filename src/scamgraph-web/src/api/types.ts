export type UserRole = 'reporter' | 'analyst';

export type ReportStatus = 'pending' | 'analyzing' | 'analyzed' | 'failed';

export type RiskLevel = 'suspicious' | 'insufficient_information' | 'no_clear_indicators';

export type KnowledgeStatus = 'not_started' | 'matched' | 'no_match' | 'unavailable';

export interface ApiProblem {
  type?: string;
  title: string;
  status: number;
  detail: string;
  code: string;
  traceId?: string;
}

export interface FeatureCapabilities {
  protectEnabled: boolean;
  discoveryEnabled: boolean;
  dashboardEnabled: boolean;
  imageInputEnabled: boolean;
}

export interface SessionInfo {
  sessionId: string;
  workspaceId: string;
  workspaceDisplayId: string;
  workspaceGeneration: number;
  role: UserRole;
  canSwitchToAnalyst: boolean;
  aiMode: string;
  expiresAt: string;
  csrfToken: string;
  features?: FeatureCapabilities | null;
}

export interface SubmitReportResponse {
  reportId: string;
  status: ReportStatus;
  sourceTextRedacted: string;
  redactedPlaceholders: Record<string, number>;
  createdAt: string;
}

export interface IndicatorEvidence {
  kind: string;
  quote: string;
  spanStart: number | null;
  spanLength: number | null;
  groundedInSource: boolean;
  evidenceSource?: 'user_text' | 'image_text' | null;
}

export interface ExtractionSchema {
  schemaVersion: string;
  suspectedType: string;
  claimedRole: string | null;
  requestedAction: string | null;
  behaviorSteps: string[];
  indicators: IndicatorEvidence[];
  exclusions: string[];
  unknowns: string[];
  inputModality?: string | null;
  visualObservations?: string[] | null;
  imageUnreadable?: boolean | null;
  imagePartialRead?: boolean | null;
}

export interface ExclusionCheck {
  condition: string;
  status: 'matched' | 'not_matched' | 'unknown';
  rationale: string;
}

export interface PatternCitationPublic {
  patternCode: string;
  title: string;
  versionNo: number;
  cardCurrentStatus: string;
  matchReason: string;
  preventionAdvice: string[];
}

export interface PatternCitationAnalyst extends PatternCitationPublic {
  patternId: string;
  versionId: string;
  similarity: number;
}

export interface ReporterAssessment {
  riskLevel: RiskLevel;
  summary: string;
  matchedIndicators: IndicatorEvidence[];
  exclusionChecks: ExclusionCheck[];
  unknowns: string[];
  knowledgeStatus: KnowledgeStatus;
  patternCitations: PatternCitationPublic[];
  advice: string[];
  visualObservations?: string[] | null;
  inputModality?: string | null;
  imagePartialRead?: boolean | null;
}

export interface AnalystAssessment {
  analysisId: string;
  attemptNo: number;
  riskLevel: RiskLevel;
  summary: string;
  matchedIndicators: IndicatorEvidence[];
  exclusionChecks: ExclusionCheck[];
  unknowns: string[];
  knowledgeStatus: KnowledgeStatus;
  patternCitations: PatternCitationAnalyst[];
  advice: string[];
  llmModel: string | null;
  embeddingModel: string | null;
  durationMs: number | null;
  completedAt: string;
  visualObservations?: string[] | null;
  inputModality?: string | null;
  imagePartialRead?: boolean | null;
}

export interface VerifiedEntity {
  entityId: string;
  kind: string;
  displayMasked: string;
  spanStart: number;
  spanLength: number;
  isGenericExcluded: boolean;
}

export interface ReportListItem {
  reportId: string;
  status: ReportStatus;
  previewText: string;
  latestRiskLevel: RiskLevel | null;
  suspectedType: string | null;
  knowledgeStatus: KnowledgeStatus | null;
  createdAt: string;
}

export interface PagedResponse<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export interface ReporterReportDetail {
  reportId: string;
  status: ReportStatus;
  sourceTextRedacted: string;
  createdAt: string;
  errorCode: string | null;
  errorMessage: string | null;
  assessment: ReporterAssessment | null;
}

export interface AnalystReportDetail {
  reportId: string;
  status: ReportStatus;
  sourceTextRedacted: string;
  redactedPlaceholders: Record<string, number>;
  createdAt: string;
  errorCode: string | null;
  errorMessage: string | null;
  extraction: ExtractionSchema | null;
  entities: VerifiedEntity[];
  assessment: AnalystAssessment | null;
}

export interface SimilarReportCandidate {
  reportId: string;
  createdAt: string;
  similarityScore: number;
  suspectedType: string;
  claimedRole: string | null;
  requestedAction: string | null;
  sharedBehaviorSteps: string[];
  previewText: string;
}

export interface SimilarPatternCandidate {
  patternId: string;
  versionId: string;
  patternCode: string;
  title: string;
  versionNo: number;
  similarityScore: number;
  objective: string;
  indicators: string[];
}

export interface SimilarMatchesResponse {
  reportId: string;
  retrievalNote: string;
  similarReports: SimilarReportCandidate[];
  candidatePatterns: SimilarPatternCandidate[];
}

export interface EvidenceCandidate {
  evidenceLinkId: string;
  peerReportId: string;
  peerReportCreatedAt: string;
  peerPreviewText: string;
  entityKind: string;
  displayMasked: string;
  strength: string;
  currentSpanStart: number;
  currentSpanLength: number;
  peerSpanStart: number;
  peerSpanLength: number;
  state: 'candidate' | 'accepted' | 'rejected';
  reviewReason: string | null;
  reviewedAt: string | null;
}

export interface EvidenceGraphNode {
  id: string;
  nodeType: 'report' | 'identifier';
  label: string;
  isFocalReport: boolean;
}

export interface EvidenceGraphEdge {
  evidenceLinkId: string;
  source: string;
  target: string;
  state: string;
  label: string;
}

export interface ReportEvidenceResponse {
  reportId: string;
  disclaimer: string;
  evidenceLinks: EvidenceCandidate[];
  graphNodes: EvidenceGraphNode[];
  graphEdges: EvidenceGraphEdge[];
}

export interface PatternSourceRef {
  reportId: string;
  analysisId: string;
  note: string;
}

export interface PatternContent {
  title: string;
  suspectedType: string;
  objective: string;
  behaviorSteps: string[];
  indicators: string[];
  exclusionConditions: string[];
  variants: string[];
  preventionAdvice: string[];
  sourceRefs: PatternSourceRef[];
}

export interface PatternCardListItem {
  patternId: string;
  code: string;
  title: string;
  status: 'draft_only' | 'active' | 'revoked';
  activeVersionNo: number | null;
  latestVersionNo: number;
  hasDraftVersion: boolean;
  sourceCount: number;
  updatedAt: string;
}

export interface PatternVersionDetail {
  versionId: string;
  versionNo: number;
  state: 'draft' | 'approved' | 'rejected' | 'superseded' | 'revoked';
  revisionToken: string;
  reviewConfirmed: boolean;
  reviewReason: string | null;
  rejectionReason: string | null;
  revocationReason: string | null;
  createdAt: string;
  approvedAt: string | null;
  revokedAt: string | null;
  content: PatternContent;
}

export interface AuditEvent {
  id: string;
  actorRole: string;
  action: string;
  targetType: string;
  targetId: string;
  reason: string | null;
  createdAt: string;
}

export interface PatternCardDetail {
  patternId: string;
  code: string;
  title: string;
  status: 'draft_only' | 'active' | 'revoked';
  activeVersionId: string | null;
  versions: PatternVersionDetail[];
  auditTrail: AuditEvent[];
}

export type DiscoveryCandidateStatus =
  | 'pending_review'
  | 'dismissed'
  | 'draft_created'
  | 'stale';

export type DiscoveryCoverageStatus =
  | 'below_threshold'
  | 'no_active_cards'
  | 'available'
  | 'covered_by_existing_knowledge'
  | 'potential_novel_behavior';

export interface LoadSampleCaseResponse {
  alreadyLoaded: boolean;
  fixtureVersion: string;
  importedReportCount: number;
  activePatternCardCount: number;
  candidateEvidenceLinkCount: number;
  provenanceNotice: string;
  session: SessionInfo;
}

export interface ImageExtractResponse {
  sourceType: string;
  extractedText: string;
  requiresUserReview: boolean;
  warnings: string[];
  truncated: boolean;
}

export interface DiscoveryScanRequest {
  lookbackDays?: number;
}

export interface DiscoveryScanResponse {
  scannedAt: string;
  lookbackDays: number;
  eligibleReportCount: number;
  scannedReportCount: number;
  duplicateReportCount: number;
  skippedInvalidVectorCount: number;
  truncated: boolean;
  activeCardCount: number;
  compatibleCardCount: number;
  cohesiveClusterCount: number;
  newCandidateCount: number;
  existingCandidateCount: number;
  coverageStatus: DiscoveryCoverageStatus;
  algorithmVersion: string;
  candidateIds: string[];
}

export interface DiscoveryCandidateListItem {
  id: string;
  status: DiscoveryCandidateStatus;
  isStale: boolean;
  staleReason: string | null;
  summary: string;
  memberCount: number;
  cohesion: number;
  meanSimilarity: number;
  bestPatternSimilarity: number | null;
  noveltyScore: number | null;
  coverageStatus: DiscoveryCoverageStatus;
  createdAt: string;
  updatedAt: string;
  revisionToken: string;
  draftPatternId: string | null;
  draftVersionId: string | null;
}

export interface DiscoveryBestPattern {
  patternId: string;
  versionId: string;
  patternCode: string;
  title: string;
  versionNo: number;
  similarity: number;
}

export interface DiscoveryCandidateMember {
  reportId: string;
  analysisId: string;
  previewText: string;
  suspectedType: string;
  riskLevel: RiskLevel | string;
  similarityToMedoid: number;
  isRepresentative: boolean;
  createdAt: string;
  groundedIndicators: IndicatorEvidence[];
  exclusionChecks: ExclusionCheck[];
}

export interface DiscoveryCandidateDetail {
  id: string;
  status: DiscoveryCandidateStatus;
  isStale: boolean;
  staleReason: string | null;
  summary: string;
  memberCount: number;
  cohesion: number;
  meanSimilarity: number;
  bestPatternSimilarity: number | null;
  noveltyScore: number | null;
  coverageStatus: DiscoveryCoverageStatus;
  asOf: string;
  lookbackDays: number;
  algorithmVersion: string;
  embeddingModel: string;
  dimension: number;
  descriptorVersion: string;
  revisionToken: string;
  createdAt: string;
  updatedAt: string;
  bestPattern: DiscoveryBestPattern | null;
  reviewReason: string | null;
  reviewedAt: string | null;
  draftPatternId: string | null;
  draftVersionId: string | null;
  members: DiscoveryCandidateMember[];
}

export interface CreateDraftFromCandidateResponse {
  candidateId: string;
  candidateStatus: DiscoveryCandidateStatus;
  patternId: string;
  versionId: string;
  patternStatus: string;
}

export interface DashboardPeriodMetrics {
  totalReports: number;
  analyzedReports: number;
  suspiciousReports: number;
  insufficientInformationReports: number;
  noClearIndicatorsReports: number;
  unknownAssessmentReports: number;
  pendingReports: number;
  analyzingReports: number;
  failedReports: number;
}

export interface DashboardKnowledgeMetrics {
  activeCards: number;
  draftVersions: number;
}

export interface DashboardOperationalQueues {
  pendingReports: number;
  failedReports: number;
  evidenceCandidates: number;
  draftVersions: number;
  discoveryPending: number;
  discoveryStaleExcluded: number;
}

export interface DashboardTrendPoint {
  date: string;
  totalReports: number;
  suspiciousReports: number;
  isPartialDay: boolean;
}

export interface DashboardBriefingItem {
  kind: string;
  count: number;
  route: string;
  message: string;
}

export interface DashboardOverviewResponse {
  asOf: string;
  windowDays: number;
  period: DashboardPeriodMetrics;
  knowledge: DashboardKnowledgeMetrics;
  queues: DashboardOperationalQueues;
  trend: DashboardTrendPoint[];
  trendNote: string;
  briefing: DashboardBriefingItem[];
  discoveryEnabled: boolean;
}
