import React from 'react';
import { Avatar, Box, Collapse, Divider, List, Tooltip, Typography } from '@mui/material';
import SaveIcon from '@mui/icons-material/SaveOutlined';
import ArticleIcon from '@mui/icons-material/ArticleOutlined';
import MoreVertIcon from '@mui/icons-material/MoreVert';
import TuneIcon from '@mui/icons-material/Tune';
import { useTranslation } from 'react-i18next';
import { UUIDTypes } from 'uuid';
import { Role } from '../types';
import { DynamicIcon } from './MuiIcons';
import { usePageConfig } from '../hooks/usePageConfig';
import { CAPABILITY_BACKUP } from '../utils/capabilities';
import { SidebarBrand } from './sidebar/SidebarBrand';
import { SidebarGroupLabel } from './sidebar/SidebarGroupLabel';
import { SidebarNavButton } from './sidebar/SidebarNavButton';

export function SidebarContent({
  collapsedView,
  showToggle,
  pageName,
  logo,
  page,
  onPageChange,
  onToggleCollapse,
  navItems,
  sideBarSettings,
  user,
  openSettings,
  onSettingsClick,
}: {
  collapsedView: boolean;
  showToggle: boolean;
  pageName: string;
  logo: string;
  page: string;
  onPageChange: (pageId: string) => void;
  onToggleCollapse: () => void;
  navItems: { id: string; group: string; label: string; icon: React.ReactNode; roles: Role[] }[];
  sideBarSettings: {
    showMail: boolean;
    showSepa: boolean;
    links: { id: UUIDTypes; link: string; name: string; icon: string }[];
  };
  user: { id: UUIDTypes | undefined; name: string; role: string | Role };
  openSettings: boolean;
  onSettingsClick: () => void;
}) {
  const { t } = useTranslation();
  const { config } = usePageConfig();
  const displayName = pageName !== '' ? pageName : t('pages.dashboard.clubManagement');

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

  const navGroups = navItems
    .filter((item) => item.roles.includes(user.role as Role) && viewPage(item.id))
    .reduce<{ id: string; items: typeof navItems }[]>((groups, item) => {
      const group = groups.find((entry) => entry.id === item.group);
      if (group) {
        group.items.push(item);
      } else {
        groups.push({ id: item.group, items: [item] });
      }
      return groups;
    }, []);

  const links = sideBarSettings.links ?? [];

  const operationsItems = [
    {
      id: 'audit',
      icon: <ArticleIcon />,
      label: t('pages.dashboard.pageNames.audit'),
      visible: user.role === Role.ADMIN,
    },
    {
      id: 'backup',
      icon: <SaveIcon />,
      label: t('pages.dashboard.pageNames.backup'),
      visible: user.role === Role.ADMIN && config.capabilities.includes(CAPABILITY_BACKUP),
    },
  ].filter((item) => item.visible);

  const settingsItems = [
    {
      id: 'users',
      group: 'general',
      label: t('pages.dashboard.menu.settings.userManagement'),
      roles: [Role.ADMIN],
    },
    {
      id: 'email-config',
      group: 'general',
      label: t('pages.dashboard.menu.settings.emailConfig'),
      roles: [Role.ADMIN],
    },
    {
      id: 'link-config',
      group: 'general',
      label: t('pages.dashboard.menu.settings.linkConfig'),
      roles: [Role.ADMIN],
    },
    {
      id: 'creditor-config',
      group: 'general',
      label: t('pages.dashboard.menu.settings.creditorConfig'),
      roles: [Role.ADMIN],
    },
    {
      id: 'general-config',
      group: 'general',
      label: t('pages.dashboard.menu.settings.generalConfig'),
      roles: [Role.ADMIN],
    },
    {
      id: 'contribution-plan-config',
      group: 'categories',
      label: t('pages.dashboard.menu.settings.contributionPlanConfig'),
      roles: [Role.ADMIN, Role.FINANCIAL_MANAGER],
    },
    {
      id: 'member-category-config',
      group: 'categories',
      label: t('pages.dashboard.menu.settings.memberCategoryConfig'),
      roles: [Role.ADMIN],
    },
    {
      id: 'income-category-config',
      group: 'categories',
      label: t('pages.dashboard.menu.settings.incomeCategoryConfig'),
      roles: [Role.ADMIN, Role.FINANCIAL_MANAGER],
    },
    {
      id: 'receipt-category-config',
      group: 'categories',
      label: t('pages.dashboard.menu.settings.receiptCategoryConfig'),
      roles: [Role.ADMIN, Role.FINANCIAL_MANAGER],
    },
    {
      id: 'calendar-category-config',
      group: 'categories',
      label: t('pages.dashboard.menu.settings.calendarCategoryConfig'),
      roles: [Role.ADMIN],
    },
  ].filter((item) => item.roles.includes(user.role as Role));

  const settingsGroups = ['general', 'categories']
    .map((id) => ({ id, items: settingsItems.filter((item) => item.group === id) }))
    .filter((group) => group.items.length > 0);

  const settingsActive = settingsItems.some((item) => item.id === page);

  return (
    <>
      <SidebarBrand
        collapsedView={collapsedView}
        showToggle={showToggle}
        displayName={displayName}
        logo={logo}
        onToggleCollapse={onToggleCollapse}
      />

      <Divider sx={{ mx: collapsedView ? 1 : 2, borderColor: 'sidebar.divider' }} />

      <List sx={{ px: collapsedView ? 1 : 2, pt: 0 }}>
        {navGroups.map((group, index) => (
          <React.Fragment key={group.id}>
            <SidebarGroupLabel
              label={t(`pages.dashboard.menu.groups.${group.id}`)}
              collapsedView={collapsedView}
              first={index === 0}
            />
            {group.items.map((item) => (
              <SidebarNavButton
                key={item.id}
                label={item.label}
                icon={item.icon}
                collapsedView={collapsedView}
                selected={page === item.id}
                onClick={() => onPageChange(item.id)}
              />
            ))}
          </React.Fragment>
        ))}

        {links.length > 0 && (
          <>
            <SidebarGroupLabel
              label={t('pages.dashboard.menu.groups.links')}
              collapsedView={collapsedView}
            />
            {links.map((linkEntry) => (
              <SidebarNavButton
                key={linkEntry.name}
                label={linkEntry.name}
                icon={<DynamicIcon name={linkEntry.icon} />}
                collapsedView={collapsedView}
                href={
                  linkEntry.link.startsWith('http') ? linkEntry.link : `https://${linkEntry.link}`
                }
              />
            ))}
          </>
        )}

        {operationsItems.length > 0 && (
          <>
            <SidebarGroupLabel
              label={t('pages.dashboard.menu.groups.operations')}
              collapsedView={collapsedView}
            />
            {operationsItems.map((item) => (
              <SidebarNavButton
                key={item.id}
                label={item.label}
                icon={item.icon}
                collapsedView={collapsedView}
                selected={page === item.id}
                onClick={() => onPageChange(item.id)}
              />
            ))}
          </>
        )}

        {settingsItems.length > 0 && (
          <>
            <SidebarGroupLabel
              label={t('pages.dashboard.menu.groups.system')}
              collapsedView={collapsedView}
            />
            <SidebarNavButton
              label={t('pages.dashboard.settings.name')}
              icon={<TuneIcon />}
              collapsedView={collapsedView}
              emphasized={settingsActive}
              expanded={openSettings}
              onClick={onSettingsClick}
            />

            <Collapse in={openSettings && !collapsedView} timeout="auto" unmountOnExit>
              <List
                component="div"
                disablePadding
                sx={{
                  ml: 2.5,
                  pl: 1.25,
                  mb: 0.5,
                  borderLeft: '1px solid',
                  borderColor: 'sidebar.divider',
                }}
              >
                {settingsGroups.map((group) => (
                  <React.Fragment key={group.id}>
                    <SidebarGroupLabel
                      label={t(`pages.dashboard.menu.settingsGroups.${group.id}`)}
                      collapsedView={false}
                      small
                    />
                    {group.items.map((item) => (
                      <SidebarNavButton
                        key={item.id}
                        label={item.label}
                        collapsedView={false}
                        sub
                        selected={page === item.id}
                        onClick={() => onPageChange(item.id)}
                      />
                    ))}
                  </React.Fragment>
                ))}
              </List>
            </Collapse>
          </>
        )}
      </List>

      <Box
        sx={{
          mt: 'auto',
          p: collapsedView ? 1 : 2,
          borderTop: '1px solid',
          borderColor: 'sidebar.divider',
        }}
      >
        <Tooltip
          title={
            collapsedView
              ? `${user.name} (${user.role})`
              : t('pages.dashboard.settings.profileSettings')
          }
          placement="right"
          arrow
        >
          <Box
            onClick={() => onPageChange('user')}
            sx={{
              display: 'flex',
              alignItems: 'center',
              gap: collapsedView ? 0 : 1.5,
              px: 1,
              py: 0.75,
              borderRadius: '10px',
              cursor: 'pointer',
              justifyContent: collapsedView ? 'center' : 'flex-start',
              transition: 'background-color 0.2s',
              '&:hover': { bgcolor: 'sidebar.hover' },
            }}
          >
            <Avatar
              sx={{
                bgcolor: 'brand.accent',
                color: 'common.white',
                width: 36,
                height: 36,
                fontSize: '0.875rem',
                fontWeight: 600,
              }}
            >
              {user.name.charAt(0)}
            </Avatar>
            {!collapsedView && (
              <>
                <Box sx={{ flexGrow: 1, minWidth: 0 }}>
                  <Typography
                    variant="body2"
                    sx={{ fontWeight: 600, color: 'sidebar.strong' }}
                    noWrap
                  >
                    {user.name}
                  </Typography>
                  <Typography variant="caption" sx={{ color: 'sidebar.muted' }} noWrap>
                    {user.role}
                  </Typography>
                </Box>
                <MoreVertIcon sx={{ fontSize: 18, color: 'sidebar.muted', flexShrink: 0 }} />
              </>
            )}
          </Box>
        </Tooltip>
      </Box>
    </>
  );
}
