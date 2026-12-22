import { Box, ButtonBase, Typography } from '@mui/material';
import { alpha } from '@mui/material/styles';
import AdminPanelSettingsOutlinedIcon from '@mui/icons-material/AdminPanelSettingsOutlined';
import PersonOutlinedIcon from '@mui/icons-material/PersonOutlined';
import EuroIcon from '@mui/icons-material/Euro';
import RadioButtonCheckedIcon from '@mui/icons-material/RadioButtonChecked';
import RadioButtonUncheckedIcon from '@mui/icons-material/RadioButtonUnchecked';
import { useTranslation } from 'react-i18next';
import type { DemoRole } from './DemoRole';
import { DEMO_ROLES } from './demoRoles';

const ROLE_ICONS = {
  admin: <AdminPanelSettingsOutlinedIcon />,
  user: <PersonOutlinedIcon />,
  finance: <EuroIcon />,
};

export function DemoRolePicker({
  selectedId,
  onSelect,
}: {
  selectedId: DemoRole['id'] | null;
  onSelect: (role: DemoRole) => void;
}) {
  const { t } = useTranslation();

  return (
    <Box
      role="group"
      aria-label={t('pages.login.demo.step1')}
      sx={{ display: 'flex', flexDirection: 'column', gap: 1.25, width: '100%', mt: 1.5 }}
    >
      {DEMO_ROLES.map((role) => {
        const selected = role.id === selectedId;
        return (
          <ButtonBase
            key={role.id}
            onClick={() => onSelect(role)}
            aria-pressed={selected}
            sx={(theme) => ({
              display: 'flex',
              alignItems: 'center',
              gap: 1.75,
              width: '100%',
              px: 1.75,
              py: 1.5,
              textAlign: 'left',
              borderRadius: 3.5,
              border: '1.5px solid',
              borderColor: selected ? 'primary.main' : 'divider',
              bgcolor: selected ? alpha(theme.palette.primary.main, 0.06) : 'transparent',
              '&:hover': {
                borderColor: selected ? 'primary.main' : alpha(theme.palette.primary.main, 0.45),
                bgcolor: alpha(theme.palette.primary.main, selected ? 0.06 : 0.03),
              },
              '&.Mui-focusVisible': {
                outline: '3px solid',
                outlineColor: alpha(theme.palette.primary.main, 0.45),
                outlineOffset: 2,
              },
            })}
          >
            <Box
              sx={(theme) => ({
                flexShrink: 0,
                width: 40,
                height: 40,
                borderRadius: 3,
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'center',
                color: 'primary.main',
                bgcolor: alpha(theme.palette.primary.main, 0.1),
              })}
            >
              {ROLE_ICONS[role.id]}
            </Box>
            <Box sx={{ flex: 1, minWidth: 0 }}>
              <Typography sx={{ fontWeight: 600, lineHeight: 1.3 }}>
                {t(`pages.login.demo.roles.${role.id}.name`)}
              </Typography>
              <Typography variant="body2" color="text.secondary" sx={{ lineHeight: 1.35 }}>
                {t(`pages.login.demo.roles.${role.id}.description`)}
              </Typography>
            </Box>
            {selected ? (
              <RadioButtonCheckedIcon sx={{ flexShrink: 0, color: 'primary.main' }} />
            ) : (
              <RadioButtonUncheckedIcon sx={{ flexShrink: 0, color: 'text.disabled' }} />
            )}
          </ButtonBase>
        );
      })}
    </Box>
  );
}
