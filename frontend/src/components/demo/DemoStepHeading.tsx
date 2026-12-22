import { Box, Typography } from '@mui/material';

export function DemoStepHeading({ step, label }: { step: number; label: string }) {
  return (
    <Box sx={{ display: 'flex', alignItems: 'center', gap: 1.25, width: '100%' }}>
      <Box
        component="span"
        sx={{
          flexShrink: 0,
          width: 24,
          height: 24,
          borderRadius: '50%',
          bgcolor: 'text.primary',
          color: 'background.paper',
          fontSize: '0.8125rem',
          fontWeight: 600,
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'center',
        }}
      >
        {step}
      </Box>
      <Typography component="h2" variant="subtitle1" sx={{ fontWeight: 600 }}>
        {label}
      </Typography>
    </Box>
  );
}
