import { Box, Link, Typography } from '@mui/material';
import EmailOutlinedIcon from '@mui/icons-material/EmailOutlined';
import { useTranslation } from 'react-i18next';

export function DemoMailHint() {
  const { t } = useTranslation();

  return (
    <Box
      sx={{
        display: 'flex',
        alignItems: 'flex-start',
        gap: 1.25,
        mt: 1,
        pt: 2.5,
        borderTop: '1px solid',
        borderColor: 'divider',
        color: 'text.secondary',
      }}
    >
      <EmailOutlinedIcon sx={{ fontSize: 20, mt: '1px' }} />
      <Typography variant="body2" sx={{ lineHeight: 1.45 }}>
        {t('pages.login.demo.mail')}{' '}
        <Link href="/mail/" target="_blank" rel="noopener noreferrer" sx={{ fontWeight: 600 }}>
          {t('pages.login.demo.mailLink')}
        </Link>
      </Typography>
    </Box>
  );
}
