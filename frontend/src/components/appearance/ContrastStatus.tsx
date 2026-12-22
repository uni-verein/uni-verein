import { Box, Chip, Typography } from '@mui/material';

export function ContrastStatus({
  ok,
  okLabel,
  warnLabel,
  description,
}: {
  ok: boolean;
  okLabel: string;
  warnLabel: string;
  description: string;
}) {
  return (
    <Box sx={{ display: 'flex', alignItems: 'center', gap: 1.25, flexWrap: 'wrap' }}>
      <Chip
        size="small"
        color={ok ? 'success' : 'warning'}
        variant="outlined"
        label={ok ? okLabel : warnLabel}
        sx={{ fontWeight: 600 }}
      />
      <Typography variant="body2" color="text.secondary">
        {description}
      </Typography>
    </Box>
  );
}
