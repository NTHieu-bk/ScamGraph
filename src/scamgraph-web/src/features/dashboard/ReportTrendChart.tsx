import { useState } from 'react';
import {
  Box,
  Button,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Typography,
} from '@mui/material';
import TableChartOutlinedIcon from '@mui/icons-material/TableChartOutlined';
import ShowChartRoundedIcon from '@mui/icons-material/ShowChartRounded';
import type { DashboardTrendPoint } from '../../api/types';

interface ReportTrendChartProps {
  trend: DashboardTrendPoint[];
  trendNote: string;
  windowDays: number;
}

export function ReportTrendChart({ trend, trendNote, windowDays }: ReportTrendChartProps) {
  const [showTable, setShowTable] = useState(false);

  const width = 680;
  const height = 220;
  const padLeft = 36;
  const padRight = 18;
  const padTop = 18;
  const padBottom = 34;

  const plotW = width - padLeft - padRight;
  const plotH = height - padTop - padBottom;
  const maxVal = Math.max(4, ...trend.map((t) => Math.max(t.totalReports, t.suspiciousReports)));

  const xForIndex = (idx: number) => {
    if (trend.length <= 1) return padLeft + plotW / 2;
    return padLeft + (idx / (trend.length - 1)) * plotW;
  };
  const yForValue = (val: number) => padTop + plotH - (val / maxVal) * plotH;

  const totalPoints = trend.map((p, idx) => `${xForIndex(idx)},${yForValue(p.totalReports)}`).join(' ');
  const suspPoints = trend.map((p, idx) => `${xForIndex(idx)},${yForValue(p.suspiciousReports)}`).join(' ');
  const areaPath =
    trend.length > 0
      ? `M ${xForIndex(0)},${yForValue(0)} L ${trend
          .map((p, idx) => `${xForIndex(idx)},${yForValue(p.totalReports)}`)
          .join(' L ')} L ${xForIndex(trend.length - 1)},${yForValue(0)} Z`
      : '';

  return (
    <Paper sx={{ p: 2.25, borderRadius: 3, height: '100%' }}>
      <Stack spacing={1.5}>
        <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1}>
          <Box>
            <Typography variant="subtitle1" sx={{ fontWeight: 700, color: '#0F172A' }}>
              Xu hướng báo cáo trong {windowDays} ngày (UTC)
            </Typography>
            <Typography variant="caption" color="text.secondary">
              {trendNote}
            </Typography>
          </Box>

          <Button
            size="small"
            variant="outlined"
            startIcon={showTable ? <ShowChartRoundedIcon fontSize="small" /> : <TableChartOutlinedIcon fontSize="small" />}
            onClick={() => setShowTable((prev) => !prev)}
            sx={{ borderColor: '#E2E8F0', color: '#334155' }}
          >
            {showTable ? 'Xem biểu đồ' : 'Xem bảng số liệu'}
          </Button>
        </Stack>

        {!showTable ? (
          <Box>
            <Box
              component="svg"
              viewBox={`0 0 ${width} ${height}`}
              role="img"
              aria-label={`Biểu đồ xu hướng báo cáo trong ${windowDays} ngày theo chuẩn UTC`}
              sx={{ width: '100%', height: 'auto', display: 'block', overflow: 'visible' }}
            >
              {[0, 0.25, 0.5, 0.75, 1].map((ratio) => {
                const y = padTop + plotH * (1 - ratio);
                const tickVal = Math.round(maxVal * ratio);
                return (
                  <g key={ratio}>
                    <line
                      x1={padLeft}
                      y1={y}
                      x2={width - padRight}
                      y2={y}
                      stroke="#E2E8F0"
                      strokeDasharray="4 4"
                      strokeWidth="1"
                    />
                    <text x={padLeft - 8} y={y + 4} textAnchor="end" fontSize="11" fill="#64748B">
                      {tickVal}
                    </text>
                  </g>
                );
              })}

              {areaPath && <path d={areaPath} fill="#EDE9FE" fillOpacity="0.45" />}

              {trend.length > 1 && (
                <>
                  <polyline
                    fill="none"
                    stroke="#6D28D9"
                    strokeWidth="2.75"
                    strokeLinecap="round"
                    strokeLinejoin="round"
                    points={totalPoints}
                  />
                  <polyline
                    fill="none"
                    stroke="#D97706"
                    strokeWidth="2.5"
                    strokeLinecap="round"
                    strokeLinejoin="round"
                    points={suspPoints}
                  />
                </>
              )}

              {trend.map((pt, idx) => {
                const x = xForIndex(idx);
                const stepLabel = trend.length > 14 ? idx % 3 === 0 || idx === trend.length - 1 : true;
                return (
                  <g key={pt.date}>
                    <circle cx={x} cy={yForValue(pt.totalReports)} r="3.5" fill="#6D28D9" />
                    <circle cx={x} cy={yForValue(pt.suspiciousReports)} r="3.5" fill="#D97706" />
                    {stepLabel && (
                      <text x={x} y={height - 10} textAnchor="middle" fontSize="11" fill="#475569">
                        {pt.date.slice(5)}
                        {pt.isPartialDay ? '*' : ''}
                      </text>
                    )}
                  </g>
                );
              })}
            </Box>

            <Stack direction="row" spacing={2.5} alignItems="center" sx={{ mt: 1 }}>
              <Stack direction="row" spacing={0.75} alignItems="center">
                <Box sx={{ width: 10, height: 10, borderRadius: '50%', bgcolor: '#6D28D9' }} />
                <Typography variant="caption" color="text.secondary">
                  Tổng báo cáo
                </Typography>
              </Stack>
              <Stack direction="row" spacing={0.75} alignItems="center">
                <Box sx={{ width: 10, height: 10, borderRadius: '50%', bgcolor: '#D97706' }} />
                <Typography variant="caption" color="text.secondary">
                  Đáng ngờ
                </Typography>
              </Stack>
              <Typography variant="caption" color="text.secondary" sx={{ ml: 'auto' }}>
                * Ngày UTC hiện tại (đang tiếp diễn)
              </Typography>
            </Stack>
          </Box>
        ) : (
          <Table size="small" aria-label="Bảng xu hướng báo cáo theo ngày UTC">
            <TableHead>
              <TableRow>
                <TableCell>Ngày (UTC)</TableCell>
                <TableCell align="right">Tổng báo cáo</TableCell>
                <TableCell align="right">Đáng ngờ</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {trend.map((row) => (
                <TableRow key={row.date}>
                  <TableCell className="sg-mono">
                    {row.date}
                    {row.isPartialDay ? ' (hiện tại)' : ''}
                  </TableCell>
                  <TableCell align="right">{row.totalReports}</TableCell>
                  <TableCell align="right">{row.suspiciousReports}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        )}
      </Stack>
    </Paper>
  );
}
