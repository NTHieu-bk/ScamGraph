import { useState } from 'react';
import { Box, Button, Collapse, Paper, Stack, Typography } from '@mui/material';
import ShieldOutlinedIcon from '@mui/icons-material/ShieldOutlined';
import ExpandMoreRoundedIcon from '@mui/icons-material/ExpandMoreRounded';
import ExpandLessRoundedIcon from '@mui/icons-material/ExpandLessRounded';
import {
  buildPrioritizedSafetyActions,
  deriveProtectOutcome,
  type SafeProtectResult,
} from './protectUtils';

interface SafetyActionListProps {
  result: SafeProtectResult;
}

export function SafetyActionList({ result }: SafetyActionListProps) {
  const [showMore, setShowMore] = useState(false);
  const tier = deriveProtectOutcome(result);
  const { primary, extraAdvice } = buildPrioritizedSafetyActions(tier, result);

  const accentColor =
    tier === 'suspicious'
      ? '#DC2626'
      : tier === 'no_clear_indicators'
        ? '#2563EB'
        : '#D97706';

  const numberBg =
    tier === 'suspicious'
      ? '#FEF2F2'
      : tier === 'no_clear_indicators'
        ? '#EFF6FF'
        : '#FFFBEB';

  return (
    <Paper sx={{ p: { xs: 2.25, sm: 3 } }}>
      <Stack spacing={2}>
        <Stack direction="row" spacing={1} alignItems="center">
          <ShieldOutlinedIcon sx={{ color: accentColor }} />
          <Typography variant="h2" component="h2" color="text.primary">
            Bạn nên làm gì ngay?
          </Typography>
        </Stack>

        <Stack component="ol" spacing={1.5} sx={{ m: 0, p: 0, listStyle: 'none' }}>
          {primary.map((item, idx) => (
            <Stack
              key={item.title}
              component="li"
              direction="row"
              spacing={1.5}
              alignItems="flex-start"
            >
              <Box
                aria-hidden="true"
                sx={{
                  width: 28,
                  height: 28,
                  borderRadius: '50%',
                  bgcolor: numberBg,
                  color: accentColor,
                  fontWeight: 800,
                  fontSize: '0.85rem',
                  display: 'flex',
                  alignItems: 'center',
                  justifyContent: 'center',
                  flexShrink: 0,
                  mt: 0.2,
                }}
              >
                {idx + 1}
              </Box>
              <Box>
                <Typography variant="subtitle1" sx={{ fontWeight: 700, color: 'text.primary' }}>
                  {item.title}
                </Typography>
                <Typography variant="body2" color="text.secondary" sx={{ mt: 0.25 }}>
                  {item.description}
                </Typography>
              </Box>
            </Stack>
          ))}
        </Stack>

        {extraAdvice.length > 0 && (
          <Box>
            <Button
              type="button"
              variant="text"
              size="small"
              onClick={() => setShowMore((prev) => !prev)}
              endIcon={showMore ? <ExpandLessRoundedIcon /> : <ExpandMoreRoundedIcon />}
              sx={{ px: 0.5, color: 'primary.main', minHeight: 44 }}
            >
              {showMore
                ? 'Thu gọn lưu ý bổ sung'
                : `Xem thêm ${extraAdvice.length} lưu ý an toàn`}
            </Button>

            <Collapse in={showMore}>
              <Stack component="ul" spacing={0.75} sx={{ mt: 1, mb: 0, pl: 2.5 }}>
                {extraAdvice.map((tip, i) => (
                  <Typography key={i} component="li" variant="body2" color="text.secondary">
                    {tip}
                  </Typography>
                ))}
              </Stack>
            </Collapse>
          </Box>
        )}
      </Stack>
    </Paper>
  );
}
