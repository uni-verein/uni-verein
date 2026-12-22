import { useMemo } from 'react';
import { Box, Button, ThemeProvider, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import type { Branding } from '../../theme/Branding';
import { createAppTheme } from '../../theme/createAppTheme';

export function PreviewLoginTile({ branding }: { branding: Branding }) {
  const { t } = useTranslation();
  const theme = useMemo(() => createAppTheme('light', branding), [branding]);

  return (
    <ThemeProvider theme={theme}>
      <Box
        sx={{
          flex: '1 1 200px',
          minWidth: 0,
          borderRadius: 2,
          p: 2.5,
          background: theme.palette.brand.authBackground,
        }}
      >
        <Typography variant="overline" color="text.secondary">
          {t('pages.generalConfig.appearance.preview.login')}
        </Typography>
        <Box
          aria-hidden="true"
          sx={{
            mt: 1.5,
            p: 1.75,
            borderRadius: 1.5,
            bgcolor: 'background.paper',
            display: 'flex',
            flexDirection: 'column',
            gap: 1,
            boxShadow: '0 6px 18px rgba(16, 28, 59, 0.12)',
          }}
        >
          <Box sx={{ height: 10, width: '60%', borderRadius: 1, bgcolor: 'action.hover' }} />
          <Box sx={{ height: 22, borderRadius: 1, border: '1px solid', borderColor: 'divider' }} />
          <Button
            variant="contained"
            size="small"
            disableElevation
            tabIndex={-1}
            sx={{ textTransform: 'none', pointerEvents: 'none' }}
          >
            {t('pages.generalConfig.appearance.preview.signIn')}
          </Button>
        </Box>
      </Box>
    </ThemeProvider>
  );
}
