import { ReactNode } from 'react';
import { Avatar, Box, Container, Paper, Typography, useMediaQuery, useTheme } from '@mui/material';
import { LanguageToggle } from './LanguageToggle';
import { PoweredBy } from './PoweredBy';

export function AuthCardLayout({
  icon,
  title,
  hint,
  children,
}: {
  icon: ReactNode;
  title: string;
  hint?: string;
  children: ReactNode;
}) {
  const theme = useTheme();
  const isMobile = useMediaQuery(theme.breakpoints.down('sm'), { noSsr: true });

  return (
    <Box
      sx={{
        position: 'relative',
        minHeight: '100vh',
        display: 'flex',
        alignItems: 'center',
        justifyContent: 'center',
        background: theme.palette.brand.authBackground,
      }}
    >
      <Box
        sx={{
          position: 'fixed',
          top: 16,
          right: 16,
          zIndex: (th) => th.zIndex.modal + 1,
        }}
      >
        <LanguageToggle isMobile={isMobile} floating />
      </Box>
      <Container maxWidth="xs">
        <Paper
          elevation={6}
          sx={{
            p: 4,
            display: 'flex',
            flexDirection: 'column',
            alignItems: 'center',
            borderRadius: 3,
          }}
        >
          <Avatar
            sx={{ m: 1, bgcolor: 'transparent', color: 'text.secondary', width: 72, height: 72 }}
          >
            {icon}
          </Avatar>
          <Typography
            component="h1"
            variant="h5"
            sx={{ fontWeight: 700, mt: 1, textAlign: 'center' }}
          >
            {title}
          </Typography>
          {hint && (
            <Typography
              variant="body2"
              color="text.secondary"
              sx={{ mt: 1, mb: 2, textAlign: 'center' }}
            >
              {hint}
            </Typography>
          )}
          {children}
        </Paper>
        <PoweredBy sx={{ mt: 2 }} />
      </Container>
    </Box>
  );
}
