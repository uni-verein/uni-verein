import { useMemo } from 'react';
import {
  Box,
  Button,
  Chip,
  Link,
  Paper,
  Switch,
  TextField,
  ThemeProvider,
  Typography,
} from '@mui/material';
import { useTranslation } from 'react-i18next';
import type { Branding } from '../../theme/Branding';
import { createAppTheme } from '../../theme/createAppTheme';
import { PreviewDarkTile } from './PreviewDarkTile';
import { PreviewLoginTile } from './PreviewLoginTile';
import { PreviewSidebar } from './PreviewSidebar';

export function AppearancePreview({
  branding,
  clubName,
  logo,
}: {
  branding: Branding;
  clubName: string;
  logo: string;
}) {
  const { t } = useTranslation();
  const theme = useMemo(() => createAppTheme('light', branding), [branding]);

  return (
    <Box
      sx={{ display: 'flex', flexDirection: 'column', gap: 2, flex: '1 1 360px', minWidth: 0 }}
      aria-label={t('pages.generalConfig.appearance.preview.title')}
      role="region"
    >
      <ThemeProvider theme={theme}>
        <Paper variant="outlined" sx={{ borderRadius: 3, overflow: 'hidden' }}>
          <Typography
            variant="overline"
            color="text.secondary"
            sx={{ display: 'block', px: 3, pt: 2.5 }}
          >
            {t('pages.generalConfig.appearance.preview.title')}
          </Typography>
          <Box sx={{ display: 'flex', flexDirection: { xs: 'column', sm: 'row' }, mt: 1.5 }}>
            <PreviewSidebar clubName={clubName} logo={logo} />
            <Box
              aria-hidden="true"
              sx={{
                flex: 1,
                minWidth: 0,
                p: 3,
                display: 'flex',
                flexDirection: 'column',
                gap: 2.5,
              }}
            >
              <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1.25 }}>
                <Button
                  variant="contained"
                  disableElevation
                  tabIndex={-1}
                  sx={{ textTransform: 'none' }}
                >
                  {t('pages.generalConfig.appearance.preview.save')}
                </Button>
                <Button variant="outlined" tabIndex={-1} sx={{ textTransform: 'none' }}>
                  {t('pages.generalConfig.appearance.preview.cancel')}
                </Button>
                <Button tabIndex={-1} sx={{ textTransform: 'none' }}>
                  {t('pages.generalConfig.appearance.preview.more')}
                </Button>
              </Box>
              <TextField
                size="small"
                label={t('pages.generalConfig.appearance.preview.field')}
                value={clubName}
                focused
                slotProps={{ htmlInput: { tabIndex: -1, readOnly: true } }}
              />
              <Box sx={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: 1.5 }}>
                <Chip
                  size="small"
                  label={t('pages.generalConfig.appearance.preview.chip')}
                  color="primary"
                  variant="outlined"
                />
                <Switch checked tabIndex={-1} />
                <Link component="span" underline="always" sx={{ fontWeight: 600 }}>
                  {t('pages.generalConfig.appearance.preview.link')}
                </Link>
              </Box>
            </Box>
          </Box>
        </Paper>
      </ThemeProvider>
      <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 2 }}>
        <PreviewDarkTile branding={branding} />
        <PreviewLoginTile branding={branding} />
      </Box>
    </Box>
  );
}
