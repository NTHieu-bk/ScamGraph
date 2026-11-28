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
