import { Box, Stack, Typography } from '@mui/material';
import type { EvidenceGraphEdge, EvidenceGraphNode } from '../api/types';

interface Props {
  nodes: EvidenceGraphNode[];
  edges: EvidenceGraphEdge[];
  onSelectPeerReport?: (reportId: string) => void;
}

export function EvidenceGraphSvg({ nodes, edges, onSelectPeerReport }: Props) {
  if (nodes.length <= 1 || edges.length === 0) {
    return (
      <Box sx={{ p: 3, textAlign: 'center', bgcolor: '#F8FAFC', borderRadius: 1, border: '1px dashed #CBD5E1' }}>
        <Typography variant="body2" color="text.secondary">
          Chưa có liên kết định danh trùng khớp để hiển thị đồ thị bằng chứng cho hồ sơ này.
        </Typography>
      </Box>
    );
  }

  const width = 760;
  const height = 340;
  const cx = width / 2;
  const cy = height / 2;

  const focal = nodes.find((n) => n.isFocalReport) ?? nodes[0];
  const identifiers = nodes.filter((n) => n.nodeType === 'identifier');
  const peers = nodes.filter((n) => n.nodeType === 'report' && !n.isFocalReport);

  const pos = new Map<string, { x: number; y: number }>();
  pos.set(focal.id, { x: 110, y: cy });

  identifiers.forEach((n, idx) => {
    const step = height / (identifiers.length + 1);
    pos.set(n.id, { x: cx, y: step * (idx + 1) });
  });

  peers.forEach((n, idx) => {
    const step = height / (peers.length + 1);
    pos.set(n.id, { x: width - 130, y: step * (idx + 1) });
  });

  const edgeStyle = (state: string) => {
    if (state === 'accepted') return { stroke: '#15803D', dash: undefined, tag: 'Đã chấp nhận' };
    if (state === 'rejected') return { stroke: '#94A3B8', dash: '3 3', tag: 'Đã bác bỏ' };
    return { stroke: '#B45309', dash: '6 4', tag: 'Ứng viên chờ duyệt' };
  };

  return (
    <Stack spacing={1}>
      <Box
        sx={{
          width: '100%',
          overflowX: 'auto',
          bgcolor: '#F8FAFC',
          border: '1px solid #CBD5E1',
          borderRadius: 1,
          p: 1,
        }}
      >
        <svg
          viewBox={`0 0 ${width} ${height}`}
          width="100%"
          height={height}
          role="img"
          aria-label="Đồ thị bằng chứng định danh trùng khớp giữa các báo cáo"
        >
          {edges.map((e, i) => {
            const s = pos.get(e.source);
            const t = pos.get(e.target);
            if (!s || !t) return null;
            const st = edgeStyle(e.state);
            const mx = (s.x + t.x) / 2;
            const my = (s.y + t.y) / 2 - 6;
            return (
              <g key={`${e.evidenceLinkId}-${i}`}>
                <line
                  x1={s.x}
                  y1={s.y}
                  x2={t.x}
                  y2={t.y}
                  stroke={st.stroke}
                  strokeWidth={2}
                  strokeDasharray={st.dash}
                />
                <text x={mx} y={my} textAnchor="middle" fontSize="10" fill="#334155" fontWeight={600}>
                  {st.tag}
                </text>
              </g>
            );
          })}

          {nodes.map((node) => {
            const p = pos.get(node.id);
            if (!p) return null;
            const isIdent = node.nodeType === 'identifier';
            const fill = node.isFocalReport ? '#1D4ED8' : isIdent ? '#FFFBEB' : '#FFFFFF';
            const stroke = node.isFocalReport ? '#1E3A8A' : isIdent ? '#D97706' : '#0F172A';
            const textFill = node.isFocalReport ? '#FFFFFF' : '#0F172A';
            const clickable = node.nodeType === 'report' && !node.isFocalReport && onSelectPeerReport;

            const handleNodeClick = () => {
              if (!clickable) return;
              const rawHex = node.id.replace('report:', '');
              if (rawHex.length === 32) {
                const uuid = `${rawHex.slice(0, 8)}-${rawHex.slice(8, 12)}-${rawHex.slice(12, 16)}-${rawHex.slice(16, 20)}-${rawHex.slice(20)}`;
                onSelectPeerReport(uuid);
              }
            };

            return (
              <g
                key={node.id}
                transform={`translate(${p.x}, ${p.y})`}
                onClick={handleNodeClick}
                style={{ cursor: clickable ? 'pointer' : 'default' }}
              >
                <rect
                  x={-84}
                  y={-20}
                  width={168}
                  height={40}
                  rx={isIdent ? 20 : 6}
                  fill={fill}
                  stroke={stroke}
                  strokeWidth={1.5}
                />
                <text
                  x={0}
                  y={4}
                  textAnchor="middle"
                  fontSize="11"
                  fontWeight={600}
                  fill={textFill}
                >
                  {node.label.length > 22 ? `${node.label.slice(0, 21)}…` : node.label}
                </text>
              </g>
            );
          })}
        </svg>
      </Box>
      <Typography variant="caption" color="text.secondary">
        Chú giải: Nút trái là hồ sơ đang xem · Nút giữa là định danh giả lập trùng khớp · Nút phải là hồ sơ đối ứng (bấm để mở). Nét đứt cam = Chờ chuyên viên duyệt; Nét liền xanh = Đã xác nhận liên kết; Nét xám = Đã bác bỏ.
      </Typography>
    </Stack>
  );
}
