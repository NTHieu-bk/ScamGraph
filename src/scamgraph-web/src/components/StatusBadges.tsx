import React from 'react';
import { Chip, Stack, Typography } from '@mui/material';
import WarningAmberRoundedIcon from '@mui/icons-material/WarningAmberRounded';
import HelpOutlineRoundedIcon from '@mui/icons-material/HelpOutlineRounded';
import InfoOutlinedIcon from '@mui/icons-material/InfoOutlined';
import VerifiedRoundedIcon from '@mui/icons-material/VerifiedRounded';
import EditNoteRoundedIcon from '@mui/icons-material/EditNoteRounded';
import BlockRoundedIcon from '@mui/icons-material/BlockRounded';
import type { KnowledgeStatus, ReportStatus, RiskLevel } from '../api/types';

export function RiskLevelBadge({ level }: { level: RiskLevel | null | undefined }) {
  if (!level) {
    return (
      <Chip
        size="small"
        variant="outlined"
        label="Chưa có kết luận"
        sx={{ color: '#475569', borderColor: '#CBD5E1', bgcolor: '#F8FAFC' }}
      />
    );
  }

  if (level === 'suspicious') {
    return (
      <Chip
        size="small"
        icon={<WarningAmberRoundedIcon sx={{ color: '#991B1B !important' }} />}
        label="Đáng ngờ — Cần xác minh độc lập"
        sx={{
          bgcolor: '#FEF2F2',
          color: '#991B1B',
          border: '1px solid #FECACA',
        }}
      />
    );
  }

  if (level === 'insufficient_information') {
    return (
      <Chip
        size="small"
        icon={<HelpOutlineRoundedIcon sx={{ color: '#92400E !important' }} />}
        label="Chưa đủ căn cứ kết luận"
        sx={{
          bgcolor: '#FFFBEB',
          color: '#92400E',
          border: '1px solid #FDE68A',
        }}
      />
    );
  }

  // Never display "an toàn tuyệt đối" per IMPLEMENT.md §3 & Invariant 6
  return (
    <Chip
      size="small"
      icon={<InfoOutlinedIcon sx={{ color: '#1E40AF !important' }} />}
      label="Chưa rõ dấu hiệu lừa đảo (Cần đối chiếu kênh chính thức)"
      sx={{
        bgcolor: '#EFF6FF',
        color: '#1E40AF',
        border: '1px solid #BFDBFE',
      }}
    />
  );
}

export function ReportStatusBadge({ status }: { status: ReportStatus }) {
  const map: Record<ReportStatus, { label: string; bg: string; fg: string; border: string }> = {
    pending: { label: 'Chờ phân tích', bg: '#F1F5F9', fg: '#334155', border: '#CBD5E1' },
    analyzing: { label: 'Đang phân tích AI…', bg: '#EFF6FF', fg: '#1D4ED8', border: '#BFDBFE' },
    analyzed: { label: 'Đã phân tích', bg: '#F0FDF4', fg: '#166534', border: '#BBF7D0' },
    failed: { label: 'Phân tích lỗi (Có thể thử lại)', bg: '#FEF2F2', fg: '#991B1B', border: '#FECACA' },
  };
  const cfg = map[status] ?? map.pending;
  return (
    <Chip
      size="small"
      label={cfg.label}
      sx={{ bgcolor: cfg.bg, color: cfg.fg, border: `1px solid ${cfg.border}` }}
    />
  );
}

export function KnowledgeStatusBadge({ status }: { status: KnowledgeStatus | null | undefined }) {
  if (!status || status === 'not_started') return null;
  if (status === 'matched') {
    return (
      <Chip
        size="small"
        icon={<VerifiedRoundedIcon sx={{ color: '#166534 !important' }} />}
        label="Đối chiếu: Có Pattern Card đã duyệt"
        sx={{ bgcolor: '#F0FDF4', color: '#166534', border: '1px solid #BBF7D0' }}
      />
    );
  }
  if (status === 'unavailable') {
    return (
      <Chip
        size="small"
        label="Đối chiếu tri thức: Tạm gián đoạn (Chỉ đánh giá nguồn)"
        sx={{ bgcolor: '#FFFBEB', color: '#92400E', border: '1px solid #FDE68A' }}
      />
    );
  }
  return (
    <Chip
      size="small"
      label="Đối chiếu: Chưa có Pattern Card khớp"
      sx={{ bgcolor: '#F8FAFC', color: '#475569', border: '1px solid #CBD5E1' }}
    />
  );
}

export function PatternStateBadge({ state }: { state: string }) {
  switch (state) {
    case 'active':
    case 'approved':
      return (
        <Chip
          size="small"
          icon={<VerifiedRoundedIcon sx={{ color: '#166534 !important' }} />}
          label="Đã duyệt · Đang hiệu lực"
          sx={{ bgcolor: '#F0FDF4', color: '#166534', border: '1px solid #BBF7D0' }}
        />
      );
    case 'draft':
    case 'draft_only':
      return (
        <Chip
          size="small"
          icon={<EditNoteRoundedIcon sx={{ color: '#92400E !important' }} />}
          label="Bản nháp · Chưa đưa vào RAG"
          sx={{ bgcolor: '#FFFBEB', color: '#92400E', border: '1px solid #FDE68A' }}
        />
      );
    case 'revoked':
      return (
        <Chip
          size="small"
          icon={<BlockRoundedIcon sx={{ color: '#991B1B !important' }} />}
          label="Đã thu hồi · Ngừng truy xuất mới"
          sx={{ bgcolor: '#FEF2F2', color: '#991B1B', border: '1px solid #FECACA' }}
        />
      );
    case 'superseded':
      return (
        <Chip
          size="small"
          label="Đã thay thế bởi phiên bản mới"
          sx={{ bgcolor: '#F1F5F9', color: '#475569', border: '1px solid #CBD5E1' }}
        />
      );
    case 'rejected':
      return (
        <Chip
          size="small"
          label="Bản nháp bị từ chối"
          sx={{ bgcolor: '#FEF2F2', color: '#991B1B', border: '1px solid #FECACA' }}
        />
      );
    default:
      return <Chip size="small" label={state} variant="outlined" />;
  }
}

export function HighlightedSourceText({
  text,
  highlights,
}: {
  text: string;
  highlights: Array<{ start: number; length: number; label: string; tone?: 'warn' | 'entity' | 'muted' }>;
}) {
  const valid = highlights
    .filter((h) => h.start >= 0 && h.length > 0 && h.start + h.length <= text.length)
    .sort((a, b) => a.start - b.start);

  if (valid.length === 0) {
    return (
      <Typography
        component="pre"
        sx={{
          m: 0,
          whiteSpace: 'pre-wrap',
          wordBreak: 'break-word',
          fontFamily: '"Be Vietnam Pro", sans-serif',
          fontSize: '0.92rem',
          lineHeight: 1.65,
          color: '#0F172A',
        }}
      >
        {text}
      </Typography>
    );
  }

  const segments: React.ReactNode[] = [];
  let cursor = 0;
  valid.forEach((h, idx) => {
    if (h.start < cursor) return; // skip overlapping
    if (h.start > cursor) {
      segments.push(<React.Fragment key={`t-${idx}`}>{text.slice(cursor, h.start)}</React.Fragment>);
    }
    const bg =
      h.tone === 'entity' ? '#DBEAFE' : h.tone === 'muted' ? '#E2E8F0' : '#FEF3C7';
    const fg =
      h.tone === 'entity' ? '#1E3A8A' : h.tone === 'muted' ? '#334155' : '#92400E';

    segments.push(
      <BoxSpan key={`h-${idx}`} bg={bg} fg={fg} title={h.label}>
        {text.slice(h.start, h.start + h.length)}
      </BoxSpan>
    );
    cursor = h.start + h.length;
  });

  if (cursor < text.length) {
    segments.push(<React.Fragment key="tail">{text.slice(cursor)}</React.Fragment>);
  }

  return (
    <Stack spacing={1}>
      <Typography
        component="div"
        sx={{
          whiteSpace: 'pre-wrap',
          wordBreak: 'break-word',
          fontSize: '0.92rem',
          lineHeight: 1.7,
          color: '#0F172A',
        }}
      >
        {segments}
      </Typography>
    </Stack>
  );
}

function BoxSpan({
  bg,
  fg,
  title,
  children,
}: {
  bg: string;
  fg: string;
  title: string;
  children: React.ReactNode;
}) {
  return (
    <mark
      title={title}
      style={{
        backgroundColor: bg,
        color: fg,
        padding: '1px 5px',
        borderRadius: 4,
        fontWeight: 600,
      }}
    >
      {children}
    </mark>
  );
}
