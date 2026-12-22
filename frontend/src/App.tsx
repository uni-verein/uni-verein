import { useState, useMemo, useEffect, lazy, Suspense } from 'react';
import { ThemeProvider, CssBaseline, Typography, useMediaQuery } from '@mui/material';
import { createAppTheme } from './theme/createAppTheme';
import Login from './pages/Login';
import Dashboard from './pages/Dashboard';
import PublicEnrollmentPage from './pages/PublicEnrollmentPage';
import ConfirmEnrollmentPage from './pages/ConfirmEnrollmentPage';
import SetupPage from './pages/SetupPage';
import ForgotPasswordPage from './pages/ForgotPasswordPage';
import ResetPasswordPage from './pages/ResetPasswordPage';
import AcceptInvitationPage from './pages/AcceptInvitationPage';

const PublicCalendar = lazy(() => import('./pages/PublicCalendar'));
import { fetchSession, fetchSetupStatus, logout, Session } from './api';
import { usePageConfig } from './hooks/usePageConfig';
import { useThemeMode } from './hooks/useThemeMode';
import { hasCachedBranding } from './utils/brandingCache';

const CONFIG_WAIT_LIMIT_MS = 2_000;

export default function App() {
  const [session, setSession] = useState<Session | null | undefined>(undefined);
  const [needsSetup, setNeedsSetup] = useState<boolean | undefined>(undefined);
  const [configReady, setConfigReady] = useState(hasCachedBranding);
  const { config, reloadConfig } = usePageConfig();
  const { resolvedMode } = useThemeMode();

  // @ts-expect-error - injected at build time via Vite define, not part of ImportMetaEnv types
  const version = import.meta.env.VITE_APP_VERSION;
  const demo = config.demo;

  const { primaryColor, sidebarColor } = config;
  const theme = useMemo(
    () => createAppTheme(resolvedMode, { primaryColor, sidebarColor }),
    [resolvedMode, primaryColor, sidebarColor],
  );

  const isMobile = useMediaQuery(theme.breakpoints.down('sm'), { noSsr: true });

  useEffect(() => {
    let cancelled = false;

    try {
      localStorage.removeItem('token');
    } catch {
      // storage not available
    }

    fetchSession()
      .then((current) => {
        if (!cancelled) setSession(current);
      })
      .catch(() => {
        if (!cancelled) setSession(null);
      });
    fetchSetupStatus()
      .then((required) => {
        if (!cancelled) setNeedsSetup(required);
      })
      .catch(() => {
        if (!cancelled) setNeedsSetup(false);
      });
    const markConfigReady = () => {
      if (!cancelled) setConfigReady(true);
    };
    const configTimeout = setTimeout(markConfigReady, CONFIG_WAIT_LIMIT_MS);
    reloadConfig()
      .catch(() => {})
      .finally(markConfigReady);

    const interval = setInterval(() => {
      fetchSession()
        .then((current) => {
          if (!cancelled && !current) setSession(null);
        })
        .catch(() => {});
    }, 60_000);

    return () => {
      cancelled = true;
      clearTimeout(configTimeout);
      clearInterval(interval);
    };
  }, [reloadConfig]);

  const handleLogout = () => {
    logout()
      .catch(() => {})
      .finally(() => setSession(null));
  };

  const handleLoginSuccess = () => {
    fetchSession()
      .then(setSession)
      .catch(() => setSession(null));
  };

  const handleSetupDone = () => {
    setNeedsSetup(false);
    handleLoginSuccess();
  };

  return (
    <ThemeProvider theme={theme}>
      <CssBaseline />

      {!configReady ? null : window.location.pathname === '/calendar/public' ? (
        <Suspense fallback={null}>
          <PublicCalendar />
        </Suspense>
      ) : window.location.pathname === '/forgot-password' ? (
        <ForgotPasswordPage />
      ) : window.location.pathname === '/reset-password' ? (
        <ResetPasswordPage />
      ) : window.location.pathname === '/accept-invitation' ? (
        <AcceptInvitationPage />
      ) : window.location.pathname === '/enroll/confirm' ? (
        <ConfirmEnrollmentPage />
      ) : window.location.pathname === '/enroll' ? (
        <PublicEnrollmentPage />
      ) : window.location.pathname === '/embed/enroll' ? (
        <PublicEnrollmentPage embedded />
      ) : session === undefined || needsSetup === undefined ? null : needsSetup && !session ? (
        <SetupPage onDone={handleSetupDone} />
      ) : !session ? (
        <Login onLogin={handleLoginSuccess} demo={demo} />
      ) : (
        <Dashboard
          user={session}
          onLogout={handleLogout}
          pageName={config.pageName}
          logo={config.logo}
        />
      )}
      {!isMobile && window.location.pathname !== '/embed/enroll' && (
        <Typography
          variant="caption"
          sx={{
            position: 'fixed',
            bottom: 8,
            right: 12,
            color: 'text.disabled',
            pointerEvents: 'none',
            zIndex: 9999,
            userSelect: 'none',
          }}
        >
          v{version}
        </Typography>
      )}
    </ThemeProvider>
  );
}
