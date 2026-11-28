import { Box, Button, Paper, Stack, Typography } from '@mui/material';
import CheckCircleOutlineRoundedIcon from '@mui/icons-material/CheckCircleOutlineRounded';
import RestartAltRoundedIcon from '@mui/icons-material/RestartAltRounded';
import {
  buildTailoredSafetyActions,
  deriveProtectOutcome,
  type SafeProtectResult,
} from './protectUtils';

interface SafetyActionListProps {
  result: SafeProtectResult;
  onCheckAnother: () => void;
}

export function SafetyActionList({ result, onCheckAnother }: SafetyActionListProps) {
  const tier = deriveProtectOutcome(result);
  const actions = buildTailoredSafetyActions(tier, result);

  return (
    <Paper
      elevation={0}
      sx={{
        p: { xs: 2, sm: 2.5 },
        borderRadius: 2.5,
        border: '1px solid',
        borderColor: 'divider',
        bgcolor: '#FFFFFF',
      }}
    >
      <Stack spacing={1.5}>
        <Typography variant="subtitle1" sx={{ fontWeight: 700 }}>
          Khuyến nghị hành động trước khi chuyển tiền
        </Typography>

        <Stack component="ul" spacing={1} sx={{ m: 0, p: 0, listStyle: 'none' }}>
          {actions.map((action, idx) => (
            <Stack
              key={idx}
              component="li"
              direction="row"
              spacing={1.25}
              alignItems="flex-start"
              sx={{
                p: 1.25,
                borderRadius: 1.5,
                bgcolor: '#F8FAFC',
              }}
            >
              <CheckCircleOutlineRoundedIcon
                fontSize="small"
                color={tier === 'suspicious' ? 'error' : 'primary'}
                sx={{ mt: 0.25, flexShrink: 0 }}
              />
              <Typography variant="body2" color="text.primary" sx={{ lineHeight: 1.6 }}>
                {action}
              </Typography>
            </Stack>
          ))}
        </Stack>

        <Box sx={{ pt: 0.5 }}>
          <Button
            type="button"
            variant="outlined"
            startIcon={<RestartAltRoundedIcon />}
            onClick={onCheckAnother}
            sx={{ minHeight: 44 }}
          >
            Kiểm tra nội dung khác
          </Button>
        </Box>
      </Stack>
    </Paper>
  );
}
