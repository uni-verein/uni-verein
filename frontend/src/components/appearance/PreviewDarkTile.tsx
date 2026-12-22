import { useMemo } from 'react';
import { Box, Button, Link, ThemeProvider, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import type { Branding } from '../../theme/Branding';
import { createAppTheme } from '../../theme/createAppTheme';

export function PreviewDarkTile({ branding }: { branding: Branding }) {
  const { t } = useTranslation();
  const theme = useMemo(() => createAppTheme('dark', branding), [branding]);

  return (
    <ThemeProvider theme={theme}>
      <Box
        sx={{
          flex: '1 1 200px',
          minWidth: 0,
          borderRadius: 2,
          p: 2.5,
          bgcolor: 'background.default',
          color: 'text.primary',
        }}
      >
        <Typography variant="overline" color="text.secondary">
          {t('pages.generalConfig.appearance.preview.dark')}
        </Typography>
        <Box
          sx={{
            mt: 1.5,
            display: 'flex',
            flexDirection: 'column',
            gap: 1.25,
            alignItems: 'flex-start',
          }}
        >
          <Button variant="contained" disableElevation tabIndex={-1} sx={{ textTransform: 'none' }}>
            {t('pages.generalConfig.appearance.preview.save')}
          </Button>
          <Link component="span" underline="always" sx={{ fontWeight: 600 }}>
            {t('pages.generalConfig.appearance.preview.link')}
          </Link>
        </Box>
      </Box>
    </ThemeProvider>
  );
}
