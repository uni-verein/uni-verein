import { Box, List } from '@mui/material';
import PeopleOutlinedIcon from '@mui/icons-material/PeopleOutlined';
import CalendarMonthOutlinedIcon from '@mui/icons-material/CalendarMonthOutlined';
import MailOutlinedIcon from '@mui/icons-material/MailOutlined';
import PublicIcon from '@mui/icons-material/Public';
import { useTranslation } from 'react-i18next';
import { SidebarBrand } from '../sidebar/SidebarBrand';
import { SidebarNavButton } from '../sidebar/SidebarNavButton';

export function PreviewSidebar({ clubName, logo }: { clubName: string; logo: string }) {
  const { t } = useTranslation();

  return (
    <Box
      sx={{
        bgcolor: 'sidebar.background',
        color: 'sidebar.text',
        borderRight: '1px solid',
        borderColor: 'sidebar.border',
        width: { xs: '100%', sm: 220 },
        flexShrink: 0,
        pb: 1.5,
        pointerEvents: 'none',
        userSelect: 'none',
      }}
      aria-hidden="true"
    >
      <SidebarBrand
        collapsedView={false}
        showToggle={false}
        displayName={clubName}
        logo={logo}
        onToggleCollapse={() => {}}
      />
      <List sx={{ px: 1.5, py: 0.5 }}>
        <SidebarNavButton
          label={t('pages.generalConfig.appearance.preview.menu.members')}
          icon={<PeopleOutlinedIcon fontSize="small" />}
          collapsedView={false}
        />
        <SidebarNavButton
          label={t('pages.generalConfig.appearance.preview.menu.calendar')}
          icon={<CalendarMonthOutlinedIcon fontSize="small" />}
          collapsedView={false}
        />
        <SidebarNavButton
          label={t('pages.generalConfig.appearance.preview.menu.mail')}
          icon={<MailOutlinedIcon fontSize="small" />}
          collapsedView={false}
        />
        <SidebarNavButton
          label={t('pages.generalConfig.appearance.preview.menu.website')}
          icon={<PublicIcon fontSize="small" />}
          collapsedView={false}
          selected
        />
      </List>
    </Box>
  );
}
