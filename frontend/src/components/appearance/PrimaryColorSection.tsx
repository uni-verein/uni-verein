import { Box, ButtonBase, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { contrastRatio } from '../../theme/colorMath';
import { MIN_TEXT_CONTRAST } from '../../theme/contrastLimits';
import { ColorField } from './ColorField';
import { ContrastStatus } from './ContrastStatus';
import { COLOR_PRESETS } from './colorPresets';
import { formatRatio } from './formatRatio';

export function PrimaryColorSection({
  value,
  onChange,
}: {
  value: string;
  onChange: (hex: string) => void;
}) {
  const { t, i18n } = useTranslation();
  const ratio = contrastRatio('#ffffff', value);

  return (
    <Box component="section" aria-labelledby="appearance-primary-title">
      <Typography id="appearance-primary-title" variant="subtitle1" sx={{ fontWeight: 700 }}>
        {t('pages.generalConfig.appearance.primary.title')}
      </Typography>
      <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
        {t('pages.generalConfig.appearance.primary.help')}
      </Typography>

      <Box
        role="group"
        aria-label={t('pages.generalConfig.appearance.primary.presets')}
        sx={{ display: 'flex', flexWrap: 'wrap', gap: 1.25, mt: 2.25 }}
      >
        {COLOR_PRESETS.map((preset) => {
          const selected = value === preset.hex;
          return (
            <ButtonBase
              key={preset.key}
              aria-pressed={selected}
              onClick={() => onChange(preset.hex)}
              sx={{
                display: 'flex',
                alignItems: 'center',
                gap: 1.25,
                height: 44,
                pl: 1,
                pr: 1.75,
                borderRadius: 1.5,
                border: '1.5px solid',
                borderColor: selected ? 'primary.main' : 'divider',
                bgcolor: selected ? 'action.selected' : 'background.paper',
                fontSize: '0.84rem',
                fontWeight: selected ? 600 : 500,
                '&.Mui-focusVisible': { outline: '3px solid', outlineColor: 'primary.light' },
              }}
            >
              <Box
                component="span"
                sx={{
                  width: 28,
                  height: 28,
                  borderRadius: '50%',
                  bgcolor: preset.hex,
                  boxShadow: 'inset 0 0 0 1px rgba(0,0,0,0.12)',
                }}
              />
              {t(`pages.generalConfig.appearance.primary.presetNames.${preset.key}`)}
            </ButtonBase>
          );
        })}
      </Box>

      <Box sx={{ mt: 3 }}>
        <ColorField
          id="appearance-primary-hex"
          label={t('pages.generalConfig.appearance.primary.hexLabel')}
          pickLabel={t('pages.generalConfig.appearance.primary.pickLabel')}
          invalidText={t('pages.generalConfig.appearance.invalidHex')}
          value={value}
          onChange={onChange}
        />
      </Box>

      <Box sx={{ mt: 2.25 }}>
        <ContrastStatus
          ok={ratio >= MIN_TEXT_CONTRAST}
          okLabel={t('pages.generalConfig.appearance.contrastGood')}
          warnLabel={t('pages.generalConfig.appearance.primary.tooLight')}
          description={t('pages.generalConfig.appearance.primary.contrast', {
            ratio: formatRatio(ratio, i18n.language),
          })}
        />
      </Box>
    </Box>
  );
}
