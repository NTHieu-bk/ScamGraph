import { Box, Button, Chip, Container, Stack, Typography } from '@mui/material';
import HistoryRoundedIcon from '@mui/icons-material/HistoryRounded';
import TuneRoundedIcon from '@mui/icons-material/TuneRounded';
import { Link as RouterLink } from 'react-router-dom';
import { ProtectShieldIllustration } from './ProtectShieldIllustration';

interface ProtectHeaderProps {
  historyCount: number;
  onOpenHistory: () => void;
  onOpenDemoMenu: () => void;
}

export function ProtectHeader({
  historyCount,
  onOpenHistory,
  onOpenDemoMenu,
}: ProtectHeaderProps) {
  return (
    <Box
      component="header"
      sx={{
        bgcolor: '#FFFFFF',
        borderBottom: '1px solid #E5E7EB',
      }}
    >
      <Container maxWidth="lg">
        <Stack
          direction="row"
          alignItems="center"
          justifyContent="space-between"
          spacing={1}
          sx={{ minHeight: { xs: 58, sm: 64 } }}
        >
          <Stack
            component={RouterLink}
            to="/protect"
            direction="row"
            spacing={1}
            alignItems="center"
            sx={{ textDecoration: 'none', color: 'inherit', minWidth: 0, flexShrink: 1 }}
          >
            <ProtectShieldIllustration size={32} />
            <Stack direction="row" spacing={0.6} alignItems="center" sx={{ minWidth: 0 }}>
              <Typography
                variant="subtitle1"
                sx={{
                  fontWeight: 800,
                  color: '#0F172A',
                  fontSize: { xs: '0.95rem', sm: '1.08rem' },
                  letterSpacing: '-0.02em',
                  whiteSpace: 'nowrap',
                }}
              >
                ScamGraph
              </Typography>
              <Typography
                variant="subtitle1"
                sx={{
                  fontWeight: 700,
                  color: 'primary.main',
                  fontSize: { xs: '0.9rem', sm: '1.02rem' },
                  whiteSpace: 'nowrap',
                }}
              >
                Protect
              </Typography>
              <Chip
                size="small"
                label="Demo"
                sx={{
                  display: { xs: 'none', sm: 'inline-flex' },
                  height: 22,
                  fontSize: '0.72rem',
                  fontWeight: 700,
                  bgcolor: '#F5F3FF',
                  color: '#4C1D95',
                  border: '1px solid #DDD6FE',
                  '& .MuiChip-label': { px: 0.9 },
                }}
              />
            </Stack>
          </Stack>

          <Stack direction="row" spacing={{ xs: 0.5, sm: 0.75 }} alignItems="center" sx={{ flexShrink: 0 }}>
            <Button
              type="button"
              variant="text"
              color="inherit"
              onClick={onOpenHistory}
              aria-label={`Lịch sử kiểm tra${historyCount > 0 ? ` (${historyCount})` : ''}`}
              sx={{
                color: '#334155',
                px: { xs: 1, sm: 1.75 },
                minHeight: 44,
                minWidth: 44,
                fontWeight: 600,
                fontSize: { xs: '0.82rem', sm: '0.88rem' },
                whiteSpace: 'nowrap',
                gap: 0.6,
              }}
            >
              <HistoryRoundedIcon fontSize="small" />
              <Box component="span" sx={{ display: { xs: 'none', sm: 'inline' } }}>
                Lịch sử{historyCount > 0 ? ` (${historyCount})` : ''}
              </Box>
              {historyCount > 0 && (
                <Box component="span" sx={{ display: { xs: 'inline', sm: 'none' }, fontWeight: 700 }}>
                  {historyCount}
                </Box>
              )}
            </Button>

            <Button
              type="button"
              variant="outlined"
              onClick={onOpenDemoMenu}
              startIcon={<TuneRoundedIcon fontSize="small" />}
              aria-label="Mở menu chế độ Demo và chuyên viên"
              sx={{
                borderColor: '#E5E7EB',
                color: '#0F172A',
                px: { xs: 1.25, sm: 1.75 },
                minHeight: 44,
                fontWeight: 600,
                fontSize: { xs: '0.82rem', sm: '0.88rem' },
                whiteSpace: 'nowrap',
                '&:hover': { borderColor: '#C4B5FD', bgcolor: '#F5F3FF' },
              }}
            >
              Demo
            </Button>
          </Stack>
        </Stack>
      </Container>
    </Box>
  );
}
