import { Box, Typography } from '@mui/material';
import { alpha } from '@mui/material/styles';
import InfoOutlinedIcon from '@mui/icons-material/InfoOutlined';
import { useTranslation } from 'react-i18next';

export function DemoNotice() {
  const { t } = useTranslation();

  return (
    <Box
      role="note"
      sx={(theme) => ({
        display: 'flex',
        alignItems: 'flex-start',
        gap: 1,
        mb: 3,
        px: 1.75,
        py: 1,
        borderRadius: 3,
        border: '1px solid',
        borderColor: alpha(theme.palette.warning.main, 0.6),
        bgcolor: alpha(theme.palette.warning.main, 0.14),
      })}
    >
      <InfoOutlinedIcon sx={{ fontSize: 20, mt: '1px', color: 'warning.dark' }} />
      <Typography variant="body2" sx={{ lineHeight: 1.4 }}>
        <strong>{t('pages.login.demo.header')}:</strong> {t('pages.login.demo.caption')}
      </Typography>
    </Box>
  );
}
