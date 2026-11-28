const SUSPECTED_TYPE_LABELS: Record<string, string> = {
  job_related: 'Việc làm / Cộng tác viên',
  refund_related: 'Hoàn tiền / Đơn hàng',
  impersonation: 'Giả mạo tổ chức / cá nhân',
  investment_related: 'Đầu tư tài chính',
  other: 'Kịch bản khác',
  unknown: 'Chưa phân loại',
};

export function localizeSuspectedType(raw: string | null | undefined): string {
  if (!raw) return SUSPECTED_TYPE_LABELS.unknown;
  return SUSPECTED_TYPE_LABELS[raw] ?? raw;
}

export function formatCandidateHeading(summary: string): string {
  const cleaned = summary.trim();
  const parenIdx = cleaned.indexOf('(');
  if (parenIdx > 16) {
    return cleaned.slice(0, parenIdx).trim();
  }
  return cleaned;
}
