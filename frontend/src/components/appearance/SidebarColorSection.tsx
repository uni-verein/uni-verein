import { Box, ToggleButton, ToggleButtonGroup, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import type { Branding } from '../../theme/Branding';
import { MIN_TEXT_CONTRAST } from '../../theme/contrastLimits';
import {
  prefersDarkText,
  resolveSidebarBackground,
  sidebarTextContrast,
} from '../../theme/deriveBrandColors';
import { ColorField } from './ColorField';
import { ContrastStatus } from './ContrastStatus';
import { formatRatio } from './formatRatio';
import type { SidebarChoice } from './SidebarChoice';

export function SidebarColorSection({
  branding,
  choice,
  customColor,
  onChoiceChange,
  onCustomColorChange,
}: {
  branding: Branding;
  choice: SidebarChoice;
  customColor: string;
  onChoiceChange: (choice: SidebarChoice) => void;
  onCustomColorChange: (hex: string) => void;
}) {
  const { t, i18n } = useTranslation();
  const custom = choice === 'CUSTOM';
  const background = resolveSidebarBackground('light', branding);
  const ratio = sidebarTextContrast(background);

  return (
    <Box component="section" aria-labelledby="appearance-sidebar-title">
      <Typography id="appearance-sidebar-title" variant="subtitle1" sx={{ fontWeight: 700 }}>
        {t('pages.generalConfig.appearance.sidebar.title')}
      </Typography>
      <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
        {t('pages.generalConfig.appearance.sidebar.help')}
      </Typography>

      <ToggleButtonGroup
        exclusive
        fullWidth
        size="small"
        value={choice}
        aria-labelledby="appearance-sidebar-title"
        onChange={(_, value: SidebarChoice | null) => value && onChoiceChange(value)}
        sx={{ mt: 2, maxWidth: 580 }}
      >
        <ToggleButton value="AUTOMATIC" sx={{ textTransform: 'none', py: 1 }}>
          {t('pages.generalConfig.appearance.sidebar.modes.automatic')}
        </ToggleButton>
        <ToggleButton value="PRIMARY" sx={{ textTransform: 'none', py: 1 }}>
          {t('pages.generalConfig.appearance.sidebar.modes.primary')}
        </ToggleButton>
        <ToggleButton value="CUSTOM" sx={{ textTransform: 'none', py: 1 }}>
          {t('pages.generalConfig.appearance.sidebar.modes.custom')}
        </ToggleButton>
      </ToggleButtonGroup>

      {custom && (
        <Box sx={{ mt: 2 }}>
          <ColorField
            id="appearance-sidebar-hex"
            label={t('pages.generalConfig.appearance.sidebar.hexLabel')}
            pickLabel={t('pages.generalConfig.appearance.sidebar.pickLabel')}
            invalidText={t('pages.generalConfig.appearance.invalidHex')}
            value={customColor}
            onChange={onCustomColorChange}
          />
        </Box>
      )}

      {custom && (
        <Box sx={{ mt: 2 }}>
          <ContrastStatus
            ok={ratio >= MIN_TEXT_CONTRAST}
            okLabel={t('pages.generalConfig.appearance.contrastGood')}
            warnLabel={t('pages.generalConfig.appearance.sidebar.midtone')}
            description={t('pages.generalConfig.appearance.sidebar.contrast', {
              textMode: t(
                prefersDarkText(background)
                  ? 'pages.generalConfig.appearance.sidebar.textDark'
                  : 'pages.generalConfig.appearance.sidebar.textLight',
              ),
              ratio: formatRatio(ratio, i18n.language),
            })}
          />
        </Box>
      )}
    </Box>
  );
}
