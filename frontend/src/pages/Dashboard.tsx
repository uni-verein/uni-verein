import React, { useCallback, useEffect, useState, lazy, Suspense } from 'react';
import {
  Box,
  Drawer,
  AppBar,
  Toolbar,
  Typography,
  Divider,
  Button,
  CssBaseline,
  Container,
  Paper,
  Tooltip,
  IconButton,
  useMediaQuery,
  useTheme,
  BottomNavigation,
  BottomNavigationAction,
  CircularProgress,
} from '@mui/material';
import PeopleIcon from '@mui/icons-material/People';
import EmailIcon from '@mui/icons-material/Email';
import AccountBalanceIcon from '@mui/icons-material/AccountBalance';
import EuroIcon from '@mui/icons-material/Euro';
import ReceiptLongIcon from '@mui/icons-material/ReceiptLong';
import QueryStatsIcon from '@mui/icons-material/QueryStats';
import CalendarMonthIcon from '@mui/icons-material/CalendarMonth';
import LogoutIcon from '@mui/icons-material/Logout';
import MenuIcon from '@mui/icons-material/Menu';
import Brightness7Icon from '@mui/icons-material/Brightness7';
import Brightness4Icon from '@mui/icons-material/Brightness4';
import SettingsBrightnessIcon from '@mui/icons-material/SettingsBrightness';

import { api, Session } from '../api';
import { usePageConfig } from '../hooks/usePageConfig';
import { CAPABILITY_BACKUP, CAPABILITY_VERSION_CHECK } from '../utils/capabilities';
import { Role } from '../types';
import { useTranslation } from 'react-i18next';
import { SidebarContent } from '../components/SidebarContent';
import { LanguageToggle } from '../components/LanguageToggle';
import ErrorBoundary from '../components/ErrorBoundary';
import { useThemeMode, ThemeMode } from '../hooks/useThemeMode';
import { NotificationBell } from '../components/NotificationBell';

const Members = lazy(() => import('./Members'));
const Mail = lazy(() => import('./Mail'));
const Sepa = lazy(() => import('./Sepa'));
const Income = lazy(() => import('./Income'));
const UserManagement = lazy(() => import('./UserManagement'));
const EmailConfig = lazy(() => import('./EmailConfig'));
const ContributionPlanConfig = lazy(() => import('./ContributionPlanConfig'));
const LinkConfig = lazy(() => import('./LinkConfig'));
const Backup = lazy(() => import('./Backup'));
const Audit = lazy(() => import('./Audit'));
const CreditorConfig = lazy(() => import('./CreditorConfig'));
const GeneralConfig = lazy(() => import('./GeneralConfig'));
const MemberCategoryConfig = lazy(() => import('./MemberCategoryConfig'));
const Receipts = lazy(() => import('./Receipts'));
const ReceiptCategoryConfig = lazy(() => import('./ReceiptCategoryConfig'));
const IncomeCategoryConfig = lazy(() => import('./IncomeCategoryConfig'));
const FinanceAnalytics = lazy(() => import('./FinanceAnalytics'));
const Calendar = lazy(() => import('./Calendar'));
const CalendarCategoryConfig = lazy(() => import('./CalendarCategoryConfig'));

const drawerWidthExpanded = 280;
const drawerWidthCollapsed = 72;
const bottomNavHeight = 56;

export default function Dashboard({
  user,
  onLogout,
  pageName,
  logo,
}: {
  user: Session;
  onLogout?: () => void;
  pageName: string;
  logo: string;
}) {
  const theme = useTheme();
  const isMobile = useMediaQuery(theme.breakpoints.down('sm'), { noSsr: true });
  const isNarrow = useMediaQuery(theme.breakpoints.down('md'), { noSsr: true });

  // Links in calendar mails point to /?page=calendar&event=<id>.
  const [deepLink] = useState(() => {
    const params = new URLSearchParams(window.location.search);
    return { page: params.get('page'), eventId: params.get('event') };
  });
  const [page, setPage] = useState(deepLink.page === 'calendar' ? 'calendar' : 'members');
  const [calendarEventRequest, setCalendarEventRequest] = useState<{
    id: string;
    nonce: number;
  } | null>(deepLink.eventId ? { id: deepLink.eventId, nonce: 0 } : null);
  const [openSettings, setOpenSettings] = useState(false);
  const [sideBarSettings, setSideBarSettings] = useState({
    showMail: false,
    showSepa: false,
    links: [],
  });
  const [collapsed, setCollapsed] = useState(isNarrow);
  const [mobileNavOpen, setMobileNavOpen] = useState(false);
  const [firmwareUpdate, setFirmwareUpdate] = useState<{
    newFirmwareAvailable: boolean;
    currentVersion?: string;
    latestVersion?: string;
  } | null>(null);
  const { t } = useTranslation();
  const { config } = usePageConfig();
  const { mode, setMode } = useThemeMode();

  const drawerWidth = collapsed ? drawerWidthCollapsed : drawerWidthExpanded;

  const cycleThemeMode = () => {
    const order: ThemeMode[] = ['system', 'light', 'dark'];
    const next = order[(order.indexOf(mode) + 1) % order.length];
    setMode(next);
  };

  const themeModeIcon =
    mode === 'system' ? (
      <SettingsBrightnessIcon />
    ) : mode === 'dark' ? (
      <Brightness4Icon />
    ) : (
      <Brightness7Icon />
    );

  const themeModeLabel = t(`pages.dashboard.themeMode.${mode}`);

  useEffect(() => {
    // eslint-disable-next-line react-hooks/set-state-in-effect
    setCollapsed(isNarrow);
  }, [isNarrow]);

  useEffect(() => {
    if (collapsed) {
      // eslint-disable-next-line react-hooks/set-state-in-effect
      setOpenSettings(false);
    }
  }, [collapsed]);

  useEffect(() => {
    if (isMobile) {
      // eslint-disable-next-line react-hooks/set-state-in-effect
      setMobileNavOpen(false);
    }
  }, [page, isMobile]);

  useEffect(() => {
    if (deepLink.page || deepLink.eventId) {
      window.history.replaceState(null, '', window.location.pathname);
    }
  }, [deepLink]);

  const openCalendarEvent = useCallback((eventId: string) => {
    setPage('calendar');
    setCalendarEventRequest({ id: eventId, nonce: Date.now() });
  }, []);

  const clearCalendarEventRequest = useCallback(() => setCalendarEventRequest(null), []);

  const loadSettings = useCallback(async () => {
    try {
      const settings = await api('/web-page-config/sidebar');
      if (settings) {
        setSideBarSettings(settings);
      }
    } catch {
      // best-effort: sidebar keeps its default settings if this fails
    }
  }, []);

  const loadFirmwareUpdate = useCallback(async () => {
    try {
      const result = await api('/notifications/firmware-update');
      if (result) {
        setFirmwareUpdate(result);
      }
    } catch {
      // best-effort: no firmware-update notification shown if this fails
    }
  }, []);

  useEffect(() => {
    // eslint-disable-next-line react-hooks/set-state-in-effect
    loadSettings();
  }, [loadSettings]);

  useEffect(() => {
    if (user.role === Role.ADMIN && config.capabilities.includes(CAPABILITY_VERSION_CHECK)) {
      // eslint-disable-next-line react-hooks/set-state-in-effect
      loadFirmwareUpdate();
    }
  }, [user.role, config.capabilities, loadFirmwareUpdate]);

  const navItems = [
    {
      id: 'members',
      group: 'club',
      label: t('pages.dashboard.pageNames.members'),
      shortLabel: t('pages.dashboard.pageNames.membersShort'),
      icon: <PeopleIcon />,
      roles: [Role.USER, Role.ADMIN, Role.FINANCIAL_MANAGER],
    },
    {
      id: 'calendar',
      group: 'club',
      label: t('pages.dashboard.pageNames.calendar'),
      shortLabel: t('pages.dashboard.pageNames.calendarShort'),
      icon: <CalendarMonthIcon />,
      roles: [Role.USER, Role.ADMIN, Role.FINANCIAL_MANAGER],
    },
    {
      id: 'mail',
      group: 'club',
      label: t('pages.dashboard.pageNames.broadcastEmail'),
      shortLabel: t('pages.dashboard.pageNames.broadcastEmailShort'),
      icon: <EmailIcon />,
      roles: [Role.USER, Role.ADMIN, Role.FINANCIAL_MANAGER],
    },
    {
      id: 'sepa',
      group: 'finance',
      label: t('pages.dashboard.pageNames.sepa'),
      shortLabel: t('pages.dashboard.pageNames.sepaShort'),
      icon: <AccountBalanceIcon />,
      roles: [Role.ADMIN, Role.FINANCIAL_MANAGER],
    },
    {
      id: 'income',
      group: 'finance',
      label: t('pages.dashboard.pageNames.income'),
      shortLabel: t('pages.dashboard.pageNames.incomeShort'),
      icon: <EuroIcon />,
      roles: [Role.ADMIN, Role.USER, Role.FINANCIAL_MANAGER],
    },
    {
      id: 'receipts',
      group: 'finance',
      label: t('pages.dashboard.pageNames.receipts'),
      shortLabel: t('pages.dashboard.pageNames.receiptsShort'),
      icon: <ReceiptLongIcon />,
      roles: [Role.USER, Role.ADMIN, Role.FINANCIAL_MANAGER],
    },
    {
      id: 'finance-analytics',
      group: 'finance',
      label: t('pages.dashboard.pageNames.financeAnalytics'),
      shortLabel: t('pages.dashboard.pageNames.financeAnalyticsShort'),
      icon: <QueryStatsIcon />,
      roles: [Role.ADMIN, Role.FINANCIAL_MANAGER],
      hideInBottomNav: true,
    },
  ];

  const handleSettingsClick = () => {
    if (collapsed) {
      setCollapsed(false);
      setOpenSettings(true);
    } else {
      setOpenSettings(!openSettings);
    }
  };

  const viewPage = (pageId: string) => {
    switch (pageId) {
      case 'mail':
        return sideBarSettings?.showMail ?? false;
      case 'sepa':
        return sideBarSettings?.showSepa ?? false;
      default:
        return true;
    }
  };

  const bottomNavItems = navItems.filter(
    (item) => item.roles.includes(user.role as Role) && viewPage(item.id) && !item.hideInBottomNav,
  );

  return (
    <Box sx={{ display: 'flex' }}>
      <CssBaseline />
      <AppBar
        position="fixed"
        elevation={0}
        sx={{
          width: isMobile ? '100%' : `calc(100% - ${drawerWidth}px)`,
          ml: isMobile ? 0 : `${drawerWidth}px`,
          bgcolor: 'background.paper',
          color: 'text.primary',
          borderBottom: '1px solid',
          borderColor: 'divider',
          transition: theme.transitions.create(['width', 'margin'], {
            easing: theme.transitions.easing.sharp,
            duration: theme.transitions.duration.enteringScreen,
          }),
        }}
      >
        <Toolbar sx={{ justifyContent: 'space-between' }}>
          <Box sx={{ display: 'flex', alignItems: 'center', gap: 1 }}>
            {isMobile && (
              <IconButton
                edge="start"
                onClick={() => setMobileNavOpen(true)}
                aria-label={t('pages.dashboard.openMenu')}
              >
                <MenuIcon />
              </IconButton>
            )}
            <Typography variant="h6" sx={{ fontWeight: 600 }}>
              {''}
            </Typography>
          </Box>

          <Box sx={{ display: 'flex', alignItems: 'center', gap: isNarrow ? 0.5 : 2 }}>
            <NotificationBell firmwareUpdate={firmwareUpdate} onOpenEvent={openCalendarEvent} />

            {isNarrow ? (
              <Tooltip title={themeModeLabel} arrow>
                <IconButton color="inherit" onClick={cycleThemeMode} aria-label={themeModeLabel}>
                  {themeModeIcon}
                </IconButton>
              </Tooltip>
            ) : (
              <Tooltip title={themeModeLabel} arrow>
                <Button onClick={cycleThemeMode} startIcon={themeModeIcon} color="inherit">
                  {themeModeLabel}
                </Button>
              </Tooltip>
            )}

            <LanguageToggle isMobile={isNarrow} />

            {!isNarrow && <Divider orientation="vertical" flexItem sx={{ mx: 1 }} />}

            {isNarrow ? (
              <Tooltip title={t('pages.dashboard.logout')} arrow>
                <IconButton
                  color="error"
                  onClick={onLogout}
                  aria-label={t('pages.dashboard.logout')}
                >
                  <LogoutIcon />
                </IconButton>
              </Tooltip>
            ) : (
              <Button
                variant="outlined"
                color="error"
                startIcon={<LogoutIcon />}
                onClick={onLogout}
                sx={{
                  borderRadius: 2,
                  textTransform: 'none',
                  '&:hover': { bgcolor: 'error.lighter' },
                }}
              >
                {t('pages.dashboard.logout')}
              </Button>
            )}
          </Box>
        </Toolbar>
      </AppBar>

      <Drawer
        variant={isMobile ? 'temporary' : 'permanent'}
        anchor="left"
        open={isMobile ? mobileNavOpen : true}
        onClose={() => setMobileNavOpen(false)}
        ModalProps={isMobile ? { keepMounted: true } : undefined}
        sx={{
          width: isMobile ? undefined : drawerWidth,
          flexShrink: 0,
          '& .MuiDrawer-paper': {
            width: isMobile ? drawerWidthExpanded : drawerWidth,
            boxSizing: 'border-box',
            bgcolor: 'sidebar.background',
            color: 'sidebar.text',
            border: 'none',
            borderRight: '1px solid',
            borderColor: 'sidebar.border',
            overflowX: 'hidden',
            transition: theme.transitions.create('width', {
              easing: theme.transitions.easing.sharp,
              duration: theme.transitions.duration.enteringScreen,
            }),
          },
        }}
      >
        <SidebarContent
          collapsedView={isMobile ? false : collapsed}
          showToggle={!isMobile}
          pageName={pageName}
          logo={logo}
          page={page}
          onPageChange={setPage}
          onToggleCollapse={() => setCollapsed(!collapsed)}
          navItems={navItems}
          sideBarSettings={sideBarSettings}
          user={user}
          openSettings={openSettings}
          onSettingsClick={handleSettingsClick}
        />
      </Drawer>

      <Box
        component="main"
        sx={{
          flexGrow: 1,
          minWidth: 0,
          bgcolor: 'background.default',
          p: { xs: 1.5, sm: 3 },
          pb: {
            xs: isMobile
              ? `calc(${bottomNavHeight}px + env(safe-area-inset-bottom, 0px) + 16px)`
              : 1.5,
            sm: 3,
          },
          minHeight: '100vh',
          transition: theme.transitions.create('margin', {
            easing: theme.transitions.easing.sharp,
            duration: theme.transitions.duration.enteringScreen,
          }),
        }}
      >
        <Toolbar />
        <Container maxWidth="xl" disableGutters={isMobile}>
          <Paper
            elevation={0}
            sx={{
              p: { xs: 1.5, sm: 4 },
              borderRadius: { xs: 2, sm: 3 },
              border: '1px solid',
              borderColor: 'divider',
              minHeight: { xs: 'auto', sm: '70vh' },
            }}
          >
            <ErrorBoundary resetKey={page}>
              <Suspense
                fallback={
                  <Box sx={{ display: 'flex', justifyContent: 'center', p: 4 }}>
                    <CircularProgress />
                  </Box>
                }
              >
                {page === 'members' && <Members role={user.role} />}
                {page === 'mail' && <Mail />}
                {page === 'sepa' && <Sepa />}
                {page === 'income' && <Income role={user.role} />}
                {page === 'receipts' && <Receipts role={user.role} userId={user.id} />}
                {page === 'finance-analytics' && <FinanceAnalytics />}
                {page === 'calendar' && (
                  <Calendar
                    userId={user.id}
                    openEventRequest={calendarEventRequest}
                    onOpenEventRequestHandled={clearCalendarEventRequest}
                  />
                )}
                {page === 'calendar-category-config' && <CalendarCategoryConfig />}
                {page === 'user' && (
                  <UserManagement accountView={true} userId={user.id} role={user.role} />
                )}
                {page === 'users' && <UserManagement accountView={false} userId={user.id} />}
                {page === 'email-config' && <EmailConfig />}
                {page === 'link-config' && <LinkConfig />}
                {page === 'contribution-plan-config' && <ContributionPlanConfig />}
                {page === 'audit' && <Audit />}
                {page === 'backup' && config.capabilities.includes(CAPABILITY_BACKUP) && <Backup />}
                {page === 'creditor-config' && <CreditorConfig />}
                {page === 'general-config' && <GeneralConfig />}
                {page === 'member-category-config' && <MemberCategoryConfig />}
                {page === 'receipt-category-config' && <ReceiptCategoryConfig />}
                {page === 'income-category-config' && <IncomeCategoryConfig />}
              </Suspense>
            </ErrorBoundary>
          </Paper>
        </Container>
      </Box>

      {isMobile && bottomNavItems.length > 0 && (
        <BottomNavigation
          showLabels
          value={page}
          onChange={(_, newValue) => setPage(newValue)}
          sx={{
            position: 'fixed',
            bottom: 0,
            left: 0,
            right: 0,
            height: `calc(${bottomNavHeight}px + env(safe-area-inset-bottom, 0px))`,
            paddingBottom: 'env(safe-area-inset-bottom, 0px)',
            boxSizing: 'border-box',
            zIndex: theme.zIndex.appBar,
            bgcolor: 'sidebar.background',
            borderTop: '1px solid',
            borderColor: 'sidebar.border',
          }}
        >
          {bottomNavItems.map((item) => (
            <BottomNavigationAction
              key={item.id}
              label={item.shortLabel ?? item.label}
              value={item.id}
              icon={item.icon}
              sx={{
                minWidth: 0,
                px: 0.5,
                color: 'sidebar.muted',
                '&.Mui-selected': { color: 'sidebar.strong' },
                '& .MuiSvgIcon-root': {
                  fontSize: 22,
                  boxSizing: 'content-box',
                  px: 1.75,
                  py: 0.375,
                  borderRadius: 4,
                },
                '&.Mui-selected .MuiSvgIcon-root': {
                  bgcolor: 'sidebar.activeBackground',
                  color: 'sidebar.activeIcon',
                },
                '& .MuiBottomNavigationAction-label, & .MuiBottomNavigationAction-label.Mui-selected':
                  {
                    fontSize: '0.6875rem',
                    whiteSpace: 'nowrap',
                    overflow: 'hidden',
                    textOverflow: 'ellipsis',
                    maxWidth: '100%',
                  },
              }}
            />
          ))}
        </BottomNavigation>
      )}
    </Box>
  );
}
