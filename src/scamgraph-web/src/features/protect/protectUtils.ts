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
  badge: string;
  text: string;
}

export const PROTECT_SCENARIOS: ProtectScenario[] = [
  {
    id: 'refund-fee',
    label: 'Giả mạo hoàn tiền đơn hàng',
    badge: 'Dữ liệu giả lập · Lừa đảo',
    text: '[DỮ LIỆU GIẢ LẬP] Người gửi tự xưng nhân viên hỗ trợ đơn hàng lỗi, thông báo hoàn tiền mua sắm và yêu cầu chuyển khoản phí xác minh tới DEMO_ACCOUNT_REFUND_01 hoặc truy cập cổng refund-check-01.invalid.',
  },
  {
    id: 'urgent-relative',
    label: 'Vay tiền gấp qua tài khoản lạ',
    badge: 'Dữ liệu giả lập · Mạo danh',
    text: '[DỮ LIỆU GIẢ LẬP] Tin nhắn mạo danh người thân báo đang kẹt giao dịch bệnh viện, thúc giục chuyển gấp 15 triệu trong 20 phút tới DEMO_ACCOUNT_REL_09 với lý do số ngân hàng cũ đang bảo trì.',
  },
  {
    id: 'official-hard-negative',
    label: 'Thông báo đối soát chính thức (Hard Negative)',
    badge: 'Dữ liệu giả lập · Hợp lệ',
    text: '[DỮ LIỆU GIẢ LẬP] Thông báo bảo trì hệ thống và đối soát sao kê định kỳ từ kênh chăm sóc chính thức: Ngân hàng KHÔNG thu bất kỳ khoản phí kích hoạt nào, không yêu cầu cung cấp OTP và không gửi đường dẫn đăng nhập qua tin nhắn.',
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
    createdAt: detail.createdAt,
    errorCode: detail.errorCode ?? null,
    errorMessage: detail.errorMessage ?? null,
    assessment,
  };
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
  subline: string;
  tone: 'error' | 'warning' | 'info';
  chipLabel: string;
  disclaimer: string;
}

export function getOutcomeMeta(tier: ProtectOutcomeTier): ProtectOutcomeMeta {
  switch (tier) {
    case 'suspicious':
      return {
        tier,
        headline: 'Cảnh báo: Có dấu hiệu rủi ro lừa đảo cao',
        subline: 'Không chuyển tiền hoặc cung cấp OTP/thông tin thẻ trước khi tự xác minh độc lập.',
        tone: 'error',
        chipLabel: 'Dừng giao dịch ngay',
        disclaimer:
          'Kết luận dựa trên đối chiếu hành vi trong văn bản bạn gửi và tri thức đã kiểm duyệt, không thay thế xác minh chính thức từ ngân hàng.',
      };
    case 'insufficient_information':
      return {
        tier,
        headline: 'Chưa đủ dữ liệu để kết luận rõ ràng',
        subline: 'Nội dung còn thiếu ngữ cảnh (tên đơn vị, đường dẫn, tài khoản hoặc yêu cầu cụ thể).',
        tone: 'warning',
        chipLabel: 'Cần kiểm tra thêm',
        disclaimer:
          'Không xem trạng thái này là an toàn. Hãy dán thêm đoạn hội thoại liên quan hoặc xác minh qua kênh chính thức.',
      };
    case 'no_clear_indicators':
      return {
        tier,
        headline: 'Chưa ghi nhận dấu hiệu lừa đảo rõ ràng trong nội dung này',
        subline: 'Văn bản hiện tại không cho thấy hành vi ép chuyển tiền, nộp phí hay đánh cắp xác thực.',
        tone: 'info',
        chipLabel: 'Chưa thấy dấu hiệu',
        disclaimer:
          'Lưu ý: Kết quả này KHÔNG khẳng định giao dịch an toàn tuyệt đối. Kẻ gian có thể dùng kịch bản mới hoặc kênh liên lạc ngoài đoạn văn bản đã gửi.',
      };
    case 'failed':
    default:
      return {
        tier: 'failed',
        headline: 'Không thể hoàn tất phân tích nội dung',
        subline: 'Hệ thống gặp gián đoạn khi kiểm tra AI. Hãy thử lại hoặc liên hệ kênh chính thức trước khi chuyển tiền.',
        tone: 'warning',
        chipLabel: 'Phân tích gián đoạn',
        disclaimer:
          'Khi AI không thể hoàn tất phân tích, luôn coi giao dịch cần xác minh thủ công trước khi chuyển khoản.',
      };
  }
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
    : typeof err === 'object' && err !== null && 'name' in err && (err as { name: string }).name === 'AbortError';
}

export function mapProtectError(err: unknown): MappedProtectError {
  if (err instanceof ApiClientError) {
    const { status, code, detail } = err.problem;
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
    if (status === 429 || code === 'RATE_LIMIT' || code === 'DAILY_QUOTA_EXCEEDED') {
      return {
        status,
        code,
        retryable: true,
        message:
          'Hệ thống đang giới hạn tần suất hoặc đạt hạn mức kiểm tra tạm thời. Vui lòng đợi một lát rồi thử lại.',
      };
    }
    if (
      status === 503 ||
      code === 'AI_UNAVAILABLE' ||
      code === 'AI_SCHEMA_INVALID' ||
      code === 'CONCURRENCY_LIMIT'
    ) {
      return {
        status,
        code,
        retryable: true,
        message:
          'Dịch vụ phân tích AI hiện đang bận hoặc tạm gián đoạn. Vui lòng bấm "Thử phân tích lại" sau giây lát.',
      };
    }
    if (status === 409) {
      return {
        status,
        code,
        retryable: true,
        message:
          code === 'WORKSPACE_GENERATION_CHANGED'
            ? 'Workspace đã được đặt lại. Vui lòng gửi kiểm tra lại trong phiên mới.'
            : 'Yêu cầu kiểm tra này đang được xử lý. Vui lòng đợi hoàn tất rồi thử lại.',
      };
    }
    if (status === 401) {
      return {
        status,
        code,
        retryable: true,
        message: 'Phiên làm việc vừa hết hạn. Hệ thống đang làm mới phiên trước khi bạn gửi lại.',
      };
    }
    return {
      status,
      code,
      retryable: status >= 500,
      message: detail || `Không thể hoàn tất yêu cầu (mã ${status}).`,
    };
  }

  if (err instanceof Error) {
    return {
      retryable: true,
      message: `Mất kết nối hoặc lỗi phản hồi từ máy chủ (${err.message}). Vui lòng thử lại.`,
    };
  }

  return {
    retryable: true,
    message: 'Đã xảy ra lỗi không xác định khi kiểm tra nội dung.',
  };
}

export function buildTailoredSafetyActions(
  tier: ProtectOutcomeTier,
  result: SafeProtectResult | null
): string[] {
  const baseByTier: Record<ProtectOutcomeTier, string[]> = {
    suspicious: [
      'Tạm dừng ngay việc chuyển tiền, quét QR hoặc chuyển khoản bất kỳ khoản "phí xác minh/kích hoạt" nào.',
      'Không cung cấp mã OTP, mật khẩu, mã PIN hay cài đặt ứng dụng từ đường dẫn lạ.',
      'Gọi trực tiếp đến số tổng đài chính thức in trên thẻ ngân hàng hoặc website chính chủ của đơn vị liên quan.',
    ],
    insufficient_information: [
      'Chưa chuyển tiền khi thông tin người yêu cầu hoặc nguồn liên hệ chưa được xác thực độc lập.',
      'Sao chép thêm đoạn tin nhắn yêu cầu chuyển khoản, đường dẫn hoặc lý do giao dịch để kiểm tra đầy đủ hơn.',
      'Liên hệ lại người thân/đối tác qua số điện thoại đã lưu sẵn từ trước, không gọi qua số do tin nhắn mới cung cấp.',
    ],
    no_clear_indicators: [
      'Vẫn kiểm tra kỹ tên người nhận, số tài khoản và nội dung chuyển khoản trên ứng dụng ngân hàng trước khi xác nhận.',
      'Nếu phát sinh yêu cầu nộp phí, cung cấp OTP hoặc thay đổi số tài khoản bất ngờ ở bước tiếp theo, hãy dừng lại và kiểm tra lại.',
    ],
    failed: [
      'Chưa thực hiện chuyển khoản khi hệ thống kiểm tra AI chưa thể phản hồi.',
      'Thử bấm "Thử phân tích lại" hoặc tự đối chiếu qua ứng dụng/tổng đài chính thức của ngân hàng.',
    ],
  };

  const merged: string[] = [...baseByTier[tier]];
  const seen = new Set(merged.map((s) => s.toLowerCase()));

  const addUnique = (items?: string[]) => {
    if (!items) return;
    for (const item of items) {
      const normalized = item.trim();
      if (!normalized) continue;
      const key = normalized.toLowerCase();
      if (!seen.has(key)) {
        seen.add(key);
        merged.push(normalized);
      }
    }
  };

  if (result?.assessment) {
    addUnique(result.assessment.advice);
    for (const citation of result.assessment.patternCitations) {
      addUnique(citation.preventionAdvice);
    }
  }

  return merged;
}
