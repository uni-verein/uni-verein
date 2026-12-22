import { Box, Typography } from '@mui/material';
import CheckIcon from '@mui/icons-material/Check';
import { useTranslation } from 'react-i18next';

export function DemoPrefilledHint() {
  const { t } = useTranslation();

  return (
    <Box
      sx={(theme) => ({
        display: 'flex',
        alignItems: 'center',
        gap: 0.75,
        width: '100%',
        mt: 0.75,
        color: theme.palette.mode === 'dark' ? 'success.light' : 'success.dark',
      })}
    >
      <CheckIcon sx={{ fontSize: 18 }} />
      <Typography variant="body2">{t('pages.login.demo.prefilled')}</Typography>
    </Box>
  );
}
