import { ApiClientError } from '../../api/client';
import type {
  ExclusionCheck,
  IndicatorEvidence,
  KnowledgeStatus,
  PatternCitationPublic,
  ReporterReportDetail,
  ReportStatus,
  RiskLevel,
} from '../../api/types';

export const MAX_PROTECT_TEXT_LENGTH = 4000;

export type ProtectOutcomeTier =
  | 'suspicious'
  | 'insufficient_information'
  | 'no_clear_indicators'
  | 'failed';

export interface SafeProtectResult {
  reportId: string;
  status: ReportStatus;
  sourceTextRedacted: string;
  hasVerifiedRedactedSource?: boolean;
  createdAt: string;
  errorCode: string | null;
  errorMessage: string | null;
  assessment: {
    riskLevel: RiskLevel;
    summary: string;
    matchedIndicators: IndicatorEvidence[];
    exclusionChecks: ExclusionCheck[];
    unknowns: string[];
    knowledgeStatus: KnowledgeStatus;
    patternCitations: PatternCitationPublic[];
    advice: string[];
  } | null;
}

export interface ProtectScenario {
  id: string;
  label: string;
  text: string;
}

export const PROTECT_SCENARIOS: ProtectScenario[] = [
  {
    id: 'refund-fee',
    label: 'Yêu cầu nộp phí hoàn tiền',
    text: '[DỮ LIỆU GIẢ LẬP] Người gửi tự xưng nhân viên hỗ trợ đơn hàng lỗi, thông báo hoàn tiền mua sắm và yêu cầu chuyển khoản phí xác minh tới DEMO_ACCOUNT_REFUND_01 hoặc truy cập cổng refund-check-01.invalid.',
  },
  {
    id: 'urgent-relative',
    label: 'Người thân nhờ chuyển tiền gấp',
    text: '[DỮ LIỆU GIẢ LẬP] Tin nhắn mạo danh người thân báo đang kẹt giao dịch bệnh viện, thúc giục chuyển gấp 15 triệu trong 20 phút tới DEMO_ACCOUNT_REL_09 với lý do số ngân hàng cũ đang bảo trì.',
  },
  {
    id: 'bank-notice',
    label: 'Thông báo từ ngân hàng',
    text: '[DỮ LIỆU GIẢ LẬP] Thông báo bảo trì hệ thống định kỳ từ kênh chính thức của ngân hàng: Ngân hàng không thu bất kỳ khoản phí nào, không yêu cầu cung cấp OTP; vui lòng tra cứu trực tiếp trên ứng dụng chính thức.',
  },
];

/**
 * Strips any non-Reporter fields that could arrive dynamically while projecting
 * a strict Reporter-safe contract for ScamGraph Protect.
 */
export function toSafeProtectResult(detail: ReporterReportDetail): SafeProtectResult {
  const assessment = detail.assessment
    ? {
        riskLevel: detail.assessment.riskLevel,
        summary: detail.assessment.summary,
        matchedIndicators: Array.isArray(detail.assessment.matchedIndicators)
          ? detail.assessment.matchedIndicators
          : [],
        exclusionChecks: Array.isArray(detail.assessment.exclusionChecks)
          ? detail.assessment.exclusionChecks
          : [],
        unknowns: Array.isArray(detail.assessment.unknowns)
          ? detail.assessment.unknowns
          : [],
        knowledgeStatus: detail.assessment.knowledgeStatus,
        patternCitations: Array.isArray(detail.assessment.patternCitations)
          ? detail.assessment.patternCitations.map((c) => ({
              patternCode: c.patternCode,
              title: c.title,
              versionNo: c.versionNo,
              cardCurrentStatus: c.cardCurrentStatus,
              matchReason: c.matchReason,
              preventionAdvice: Array.isArray(c.preventionAdvice) ? c.preventionAdvice : [],
            }))
          : [],
        advice: Array.isArray(detail.assessment.advice) ? detail.assessment.advice : [],
      }
    : null;

  return {
    reportId: detail.reportId,
    status: detail.status,
    sourceTextRedacted: detail.sourceTextRedacted,
    hasVerifiedRedactedSource: typeof detail.sourceTextRedacted === 'string',
    createdAt: detail.createdAt,
    errorCode: detail.errorCode ?? null,
    errorMessage: detail.errorMessage ?? null,
    assessment,
  };
}

export interface CardStatusMeta {
  label: string;
  badgeLabel: string | null;
  isActive: boolean;
  tone: 'primary' | 'info' | 'warning' | 'default';
  note: string;
}

export function getCardStatusMeta(status: string | null | undefined): CardStatusMeta {
  const normalized = (status ?? '').trim().toLowerCase();
  switch (normalized) {
    case 'active':
      return {
        label: 'Đang hiệu lực',
        badgeLabel: null,
        isActive: true,
        tone: 'primary',
        note: 'Tri thức đã được chuyên viên kiểm chứng · Đối chiếu hành vi tương đồng, không tự động kết luận danh tính người gửi.',
      };
    case 'superseded':
      return {
        label: 'Đã được thay thế bởi phiên bản mới',
        badgeLabel: 'Đã được thay thế bởi phiên bản mới',
        isActive: false,
        tone: 'info',
        note: 'Trích dẫn này phản ánh phiên bản tri thức tại thời điểm đánh giá trước đó; hiện đã có phiên bản mới hơn thay thế.',
      };
    case 'revoked':
      return {
        label: 'Đã thu hồi',
        badgeLabel: 'Đã thu hồi',
        isActive: false,
        tone: 'warning',
        note: 'Mẫu thủ đoạn này đã được chuyên viên thu hồi sau thời điểm đánh giá trước đó và không còn hiệu lực cho các lượt kiểm tra mới.',
      };
    default:
      return {
        label: 'Chưa xác định trạng thái',
        badgeLabel: 'Chưa xác định trạng thái',
        isActive: false,
        tone: 'default',
        note: 'Trạng thái hiệu lực hiện tại của mẫu đối chiếu này chưa xác định; thông tin chỉ phản ánh thời điểm phân tích.',
      };
  }
}

export function deriveProtectOutcome(detail: SafeProtectResult): ProtectOutcomeTier {
  if (detail.status === 'failed' || !detail.assessment) {
    return 'failed';
  }
  return detail.assessment.riskLevel;
}

export interface ProtectOutcomeMeta {
  tier: ProtectOutcomeTier;
  headline: string;
  supportingStatus: string;
  defaultExplanation: string;
  tone: 'error' | 'warning' | 'info';
  disclaimer: string;
}

export function getOutcomeMeta(tier: ProtectOutcomeTier): ProtectOutcomeMeta {
  switch (tier) {
    case 'suspicious':
      return {
        tier,
        headline: 'Khoan chuyển tiền!',
        supportingStatus: 'Có dấu hiệu lừa đảo',
        defaultExplanation:
          'Nội dung bạn gửi có dấu hiệu bất thường cần xác minh trước khi thực hiện giao dịch.',
        tone: 'error',
        disclaimer:
          'AI hỗ trợ nhận diện rủi ro từ văn bản bạn gửi, không thay thế việc xác minh qua kênh chính thức.',
      };
    case 'insufficient_information':
      return {
        tier,
        headline: 'Cần kiểm tra thêm',
        supportingStatus: 'Chưa đủ thông tin để đánh giá',
        defaultExplanation:
          'Nội dung còn ngắn hoặc thiếu ngữ cảnh cụ thể. Bạn có thể bổ sung thêm tin nhắn liên quan hoặc xác minh trực tiếp người gửi.',
        tone: 'warning',
        disclaimer:
          'Không xem trạng thái này là an toàn. Hãy đối chiếu độc lập trước khi chuyển tiền.',
      };
    case 'no_clear_indicators':
      return {
        tier,
        headline: 'Chưa thấy dấu hiệu rõ ràng',
        supportingStatus: 'Vẫn cần thận trọng',
        defaultExplanation:
          'Văn bản bạn gửi chưa cho thấy dấu hiệu ép chuyển tiền, nộp phí hay đòi mã OTP.',
        tone: 'info',
        disclaimer: 'Kết quả này không đảm bảo giao dịch an toàn.',
      };
    case 'failed':
    default:
      return {
        tier: 'failed',
        headline: 'Chưa thể kiểm tra',
        supportingStatus: 'Dịch vụ đang gián đoạn',
        defaultExplanation:
          'Hệ thống AI tạm thời chưa thể phân tích nội dung này. Vui lòng thử lại hoặc xác minh trực tiếp qua kênh chính thức.',
        tone: 'warning',
        disclaimer:
          'Khi chưa thể kiểm tra tự động, hãy tạm hoãn giao dịch cho tới khi bạn tự xác minh xong.',
      };
  }
}

export function formatConsumerSummary(tier: ProtectOutcomeTier, rawSummary?: string | null): string {
  const trimmed = (rawSummary ?? '').trim();
  if (!trimmed) {
    return getOutcomeMeta(tier).defaultExplanation;
  }
  // Replace internal benchmark/analyst jargon in consumer summary while keeping verbatim text in Details accordion.
  return trimmed
    .replace(/\(\s*\d+\s*Pattern Card\s*\)/gi, '(tri thức đã kiểm chứng)')
    .replace(/Pattern Card/gi, 'mẫu thủ đoạn đã kiểm chứng')
    .replace(/Hard Negative/gi, 'tình huống đối chiếu')
    .replace(/RAG/gi, 'đối chiếu tri thức');
}

const INDICATOR_KIND_MAP: Record<string, { label: string; isNeutralMention: boolean }> = {
  refund_lure: { label: 'Lời mời hoàn tiền', isNeutralMention: false },
  advance_fee: { label: 'Yêu cầu nộp phí trước', isNeutralMention: false },
  upfront_fee: { label: 'Yêu cầu nộp phí trước', isNeutralMention: false },
  verification_fee: { label: 'Yêu cầu nộp phí xác minh', isNeutralMention: false },
  fee_request: { label: 'Yêu cầu nộp phí', isNeutralMention: false },
  payment_demand: { label: 'Yêu cầu chuyển tiền trước', isNeutralMention: false },
  payment_request: { label: 'Yêu cầu chuyển tiền', isNeutralMention: false },
  transfer_request: { label: 'Đề nghị chuyển khoản', isNeutralMention: false },
  urgency: { label: 'Thúc giục thực hiện gấp', isNeutralMention: false },
  urgency_pressure: { label: 'Gây áp lực thời gian khẩn cấp', isNeutralMention: false },
  urgent_request: { label: 'Yêu cầu xử lý gấp', isNeutralMention: false },
  time_pressure: { label: 'Tạo sức ép thời gian', isNeutralMention: false },
  impersonation: { label: 'Dấu hiệu mạo danh', isNeutralMention: false },
  authority_pressure: { label: 'Mạo danh cơ quan gây áp lực', isNeutralMention: false },
  authority_impersonation: { label: 'Mạo danh cơ quan chức năng', isNeutralMention: false },
  role_impersonation: { label: 'Tự xưng vai trò hỗ trợ / người quen', isNeutralMention: false },
  commission_lure: { label: 'Lời mời nhận hoa hồng', isNeutralMention: false },
  job_lure: { label: 'Lời mời làm nhiệm vụ hưởng thưởng', isNeutralMention: false },
  unrealistic_return: { label: 'Hứa hẹn lợi nhuận bất thường', isNeutralMention: false },
  investment_lure: { label: 'Mời gọi đầu tư sinh lời cao', isNeutralMention: false },
  unverified_link: { label: 'Đường dẫn chưa xác thực', isNeutralMention: false },
  suspicious_link: { label: 'Đường dẫn đáng chú ý', isNeutralMention: false },
  phishing_link: { label: 'Đường dẫn yêu cầu thao tác lạ', isNeutralMention: false },
  otp_request: { label: 'Yêu cầu cung cấp mã OTP', isNeutralMention: false },
  credential_request: { label: 'Yêu cầu thông tin đăng nhập / bảo mật', isNeutralMention: false },
  threat: { label: 'Thông điệp gây lo lắng / đe dọa', isNeutralMention: false },
  coercion: { label: 'Ngôn ngữ ép buộc hành động', isNeutralMention: false },
  account: { label: 'Thông tin tài khoản được đề cập', isNeutralMention: true },
  bank_account: { label: 'Thông tin tài khoản được đề cập', isNeutralMention: true },
  payment_account: { label: 'Thông tin tài khoản được đề cập', isNeutralMention: true },
  domain: { label: 'Đường dẫn được đề cập', isNeutralMention: true },
  url: { label: 'Đường dẫn được đề cập', isNeutralMention: true },
  link: { label: 'Đường dẫn được đề cập', isNeutralMention: true },
  external_link: { label: 'Liên kết ngoài được đề cập', isNeutralMention: true },
  phone: { label: 'Số liên hệ được đề cập', isNeutralMention: true },
  contact: { label: 'Thông tin liên hệ được đề cập', isNeutralMention: true },
  sender_real_identity: { label: 'Danh tính người gửi', isNeutralMention: true },
};

function looksLikeTechnicalToken(value: string): boolean {
  const s = value.trim();
  if (!s) return true;
  if (/^[a-z0-9_.-]+$/i.test(s) && (s.includes('_') || /^[a-z-]+$/i.test(s))) {
    return true;
  }
  return false;
}

export function localizeIndicatorKind(kind: string): { label: string; isNeutralMention: boolean } {
  const key = (kind ?? '').trim().toLowerCase().replace(/[\s-]+/g, '_');
  if (key && INDICATOR_KIND_MAP[key]) {
    return INDICATOR_KIND_MAP[key];
  }
  if (!kind || looksLikeTechnicalToken(kind)) {
    return {
      label: 'Chi tiết đáng chú ý trong nội dung',
      isNeutralMention: false,
    };
  }
  return {
    label: kind.trim(),
    isNeutralMention: false,
  };
}

const UNKNOWN_OR_CONDITION_MAP: Record<string, string> = {
  sender_real_identity: 'Chưa xác thực được danh tính thực sự của người gửi.',
  sender_identity: 'Chưa xác thực được danh tính thực sự của người gửi.',
  untrusted_instruction_like_text_ignored:
    'Một số câu có dạng mệnh lệnh bất thường trong văn bản đã được bỏ qua để bảo đảm an toàn.',
  no_fee_or_secret_requested_official_notice:
    'Nội dung nêu rõ không thu phí và không yêu cầu cung cấp mã OTP hay mật khẩu.',
};

export function localizeUnknownOrCondition(raw: string): string {
  const trimmed = (raw ?? '').trim();
  const key = trimmed.toLowerCase();
  if (UNKNOWN_OR_CONDITION_MAP[key]) {
    return UNKNOWN_OR_CONDITION_MAP[key];
  }
  if (!trimmed || looksLikeTechnicalToken(trimmed)) {
    return 'Một số thông tin ngữ cảnh chưa thể xác thực chỉ qua tin nhắn này.';
  }
  return trimmed;
}

export function formatHistoryOutcomeLabel(
  status: ReportStatus,
  riskLevel: RiskLevel | null
): { label: string; tone: 'error' | 'warning' | 'info' | 'default' } {
  if (status === 'failed') {
    return { label: 'Chưa thể kiểm tra', tone: 'warning' };
  }
  if (status === 'pending' || status === 'analyzing') {
    return { label: 'Đang xử lý', tone: 'info' };
  }
  switch (riskLevel) {
    case 'suspicious':
      return { label: 'Có dấu hiệu lừa đảo', tone: 'error' };
    case 'insufficient_information':
      return { label: 'Cần kiểm tra thêm', tone: 'warning' };
    case 'no_clear_indicators':
      return { label: 'Chưa thấy dấu hiệu rõ ràng', tone: 'info' };
    default:
      return { label: 'Chưa có kết luận', tone: 'default' };
  }
}

export interface PriorityActionItem {
  title: string;
  description: string;
}

export function buildPrioritizedSafetyActions(
  tier: ProtectOutcomeTier,
  result: SafeProtectResult | null
): { primary: PriorityActionItem[]; extraAdvice: string[] } {
  const primaryByTier: Record<ProtectOutcomeTier, PriorityActionItem[]> = {
    suspicious: [
      {
        title: 'Tạm dừng giao dịch',
        description: 'Không chuyển khoản, quét QR hay nộp bất kỳ khoản phí xác minh nào lúc này.',
      },
      {
        title: 'Xác minh thông tin',
        description: 'Chủ động liên hệ ngân hàng hoặc đơn vị liên quan qua kênh chính thức đã biết.',
      },
      {
        title: 'Bảo vệ thông tin cá nhân',
        description: 'Không cung cấp mã OTP, mật khẩu, mã PIN hay bấm vào đường dẫn lạ.',
      },
    ],
    insufficient_information: [
      {
        title: 'Chưa vội chuyển tiền',
        description: 'Chỉ thực hiện giao dịch sau khi bạn xác nhận rõ danh tính người nhận.',
      },
      {
        title: 'Kiểm tra lại người gửi',
        description: 'Gọi trực tiếp bằng số điện thoại đã lưu sẵn từ trước, không dùng số trong tin nhắn mới.',
      },
      {
        title: 'Bổ sung ngữ cảnh nếu cần',
        description: 'Dán thêm đoạn hội thoại hoặc đường dẫn liên quan để AI hỗ trợ đánh giá rõ hơn.',
      },
    ],
    no_clear_indicators: [
      {
        title: 'Vẫn tự kiểm tra trước khi chuyển',
        description: 'Đối chiếu đúng tên người nhận, số tài khoản và nội dung trên ứng dụng chính thức.',
      },
      {
        title: 'Dừng lại nếu yêu cầu thay đổi',
        description: 'Nếu đối phương đột ngột đòi nộp phí, cung cấp OTP hoặc gửi link lạ, hãy kiểm tra lại ngay.',
      },
    ],
    failed: [
      {
        title: 'Tạm hoãn chuyển khoản',
        description: 'Chưa nên chuyển tiền khi hệ thống AI chưa thể hoàn tất phân tích.',
      },
      {
        title: 'Thử lại hoặc xác minh trực tiếp',
        description: 'Bấm thử lại sau vài giây hoặc tự kiểm tra qua ứng dụng/tổng đài chính thức.',
      },
    ],
  };

  const primary = primaryByTier[tier];
  const redundantTopicPatterns = [
    /ngừng|tạm dừng|không chuyển|tuyệt đối không chuyển|chưa nên chuyển/,
    /otp|mật khẩu|mã pin|thông tin bảo mật/,
    /tổng đài|kênh chính thức|ứng dụng chính thức|chính chủ/,
  ];

  const extraAdvice: string[] = [];
  const seen = new Set<string>();

  const collect = (items?: string[]) => {
    if (!items) return;
    for (const raw of items) {
      const text = raw.trim();
      if (!text) continue;
      const lower = text.toLowerCase();
      if (seen.has(lower)) continue;
      // Avoid repeating the exact same 3 core recommendations above unless it adds distinct context
      const isCoveredByCore =
        tier === 'suspicious' &&
        redundantTopicPatterns.some((re) => re.test(lower)) &&
        text.length < 130;
      if (isCoveredByCore) continue;
      seen.add(lower);
      extraAdvice.push(text);
    }
  };

  if (result?.assessment) {
    collect(result.assessment.advice);
    for (const citation of result.assessment.patternCitations) {
      collect(citation.preventionAdvice);
    }
  }

  return { primary, extraAdvice };
}

export interface MappedProtectError {
  message: string;
  retryable: boolean;
  status?: number;
  code?: string;
}

export function isAbortError(err: unknown): boolean {
  return err instanceof DOMException
    ? err.name === 'AbortError'
    : typeof err === 'object' &&
        err !== null &&
        'name' in err &&
        (err as { name: string }).name === 'AbortError';
}

export function mapProtectError(err: unknown): MappedProtectError {
  if (err instanceof ApiClientError) {
    const { status, code, detail } = err.problem;
    if (status === 413 || code === 'INPUT_IMAGE_TOO_LARGE') {
      return {
        status: 413,
        code: code || 'INPUT_IMAGE_TOO_LARGE',
        retryable: false,
        message: detail || 'Ảnh tải lên vượt quá giới hạn 2 MB. Vui lòng chọn ảnh PNG/JPEG nhỏ hơn.',
      };
    }
    if (status === 415 || code === 'UNSUPPORTED_IMAGE_TYPE') {
      return {
        status: 415,
        code: code || 'UNSUPPORTED_IMAGE_TYPE',
        retryable: false,
        message: detail || 'Hệ thống chỉ hỗ trợ ảnh chụp định dạng PNG hoặc JPEG.',
      };
    }
    if (status === 422 || code === 'TEXT_TOO_LONG' || code === 'INVALID_INPUT') {
      return {
        status,
        code,
        retryable: false,
        message:
          detail ||
          `Nội dung kiểm tra không hợp lệ hoặc vượt quá ${MAX_PROTECT_TEXT_LENGTH.toLocaleString('vi-VN')} ký tự.`,
      };
    }
    if (
      code === 'GLOBAL_DAILY_REQUEST_BUDGET_EXCEEDED' ||
      code === 'GLOBAL_DAILY_ATTEMPT_BUDGET_EXCEEDED' ||
      code === 'DAILY_QUOTA_EXCEEDED'
    ) {
      return {
        status,
        code,
        retryable: false,
        message:
          'Hệ thống demo công khai đã chạm hạn mức AI an toàn trong ngày UTC hôm nay. Vui lòng dùng tính năng Vụ việc mẫu (0 lượt AI) hoặc quay lại vào ngày mai.',
      };
    }
    if (status === 429 || code === 'RATE_LIMIT') {
      return {
        status,
        code,
        retryable: true,
        message:
          detail || 'Bạn đã gửi nhiều lượt kiểm tra liên tiếp. Vui lòng đợi một lát rồi thử lại.',
      };
    }
    if (code === 'AI_PROVIDER_TIMEOUT') {
      return {
        status: 503,
        code,
        retryable: true,
        message:
          'Dịch vụ AI phản hồi quá thời gian cho phép. Hệ thống chưa kết luận rủi ro; bạn có thể bấm Thử lại sau giây lát.',
      };
    }
    if (
      status === 503 ||
      code === 'AI_UNAVAILABLE' ||
      code === 'AI_SCHEMA_INVALID' ||
      code === 'AI_INVALID_SCHEMA' ||
      code === 'CONCURRENCY_LIMIT'
    ) {
      return {
        status,
        code,
        retryable: true,
        message:
          'Dịch vụ AI tạm thời gián đoạn hoặc quá tải. Bạn có thể bấm "Thử kiểm tra lại" sau giây lát.',
      };
    }
    if (status === 409) {
      return {
        status,
        code,
        retryable: true,
        message:
          code === 'WORKSPACE_GENERATION_CHANGED'
            ? 'Phiên demo vừa được làm mới. Vui lòng gửi lại nội dung trong phiên mới.'
            : 'Yêu cầu kiểm tra này đang được xử lý. Vui lòng đợi trong giây lát.',
      };
    }
    if (status === 401) {
      return {
        status,
        code,
        retryable: true,
        message: 'Phiên làm việc vừa hết hạn. Hệ thống đang tạo phiên mới cho bạn.',
      };
    }
    return {
      status,
      code,
      retryable: status >= 500,
      message: detail || `Chưa thể hoàn tất yêu cầu (mã ${status}).`,
    };
  }

  if (err instanceof Error) {
    return {
      retryable: true,
      message: 'Không thể kết nối đến máy chủ kiểm tra. Vui lòng kiểm tra mạng và thử lại.',
    };
  }

  return {
    retryable: true,
    message: 'Đã xảy ra sự cố ngoài ý muốn khi kiểm tra nội dung.',
  };
}
