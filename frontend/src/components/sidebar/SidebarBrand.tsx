import { Avatar, Box, IconButton, Tooltip, Typography } from '@mui/material';
import ChevronLeftIcon from '@mui/icons-material/ChevronLeft';
import ChevronRightIcon from '@mui/icons-material/ChevronRight';
import { useTranslation } from 'react-i18next';

function ClubBadge({ logo, displayName }: { logo: string; displayName: string }) {
  if (logo !== '') {
    return (
      <Avatar
        src={logo}
        alt={displayName}
        variant="rounded"
        sx={{
          width: 36,
          height: 36,
          flexShrink: 0,
          bgcolor: 'common.white',
          border: '1px solid',
          borderColor: 'sidebar.divider',
          p: 0.5,
        }}
        slotProps={{ img: { style: { objectFit: 'contain' } } }}
      />
    );
  }

  return (
    <Box
      component="span"
      sx={{
        width: 36,
        height: 36,
        flexShrink: 0,
        display: 'inline-flex',
        alignItems: 'center',
        justifyContent: 'center',
        borderRadius: '10px',
        bgcolor: 'brand.accent',
        color: 'common.white',
        fontWeight: 800,
        fontSize: '1.1rem',
      }}
    >
      {displayName.substring(0, 1)}
    </Box>
  );
}

export function SidebarBrand({
  collapsedView,
  showToggle,
  displayName,
  logo,
  onToggleCollapse,
}: {
  collapsedView: boolean;
  showToggle: boolean;
  displayName: string;
  logo: string;
  onToggleCollapse: () => void;
}) {
  const { t } = useTranslation();
  const toggleLabel = collapsedView
    ? t('pages.dashboard.menu.expand')
    : t('pages.dashboard.menu.collapse');

  return (
    <Box
      sx={{
        minHeight: 64,
        px: collapsedView ? 1 : 2.25,
        py: collapsedView ? 1.5 : 2.25,
        display: 'flex',
        flexDirection: collapsedView ? 'column' : 'row',
        alignItems: 'center',
        gap: 1.5,
      }}
    >
      <Tooltip title={collapsedView ? displayName : ''} placement="right" arrow>
        <Box
          sx={{ display: 'inline-flex', minWidth: 0, flex: collapsedView ? 'none' : 1, gap: 1.5 }}
        >
          <ClubBadge logo={logo} displayName={displayName} />
          {!collapsedView && (
            <Typography
              component="div"
              title={displayName}
              sx={{
                flex: 1,
                minWidth: 0,
                alignSelf: 'center',
                color: 'sidebar.strong',
                fontSize: '0.9375rem',
                fontWeight: 700,
                lineHeight: 1.25,
                letterSpacing: '-0.01em',
                overflow: 'hidden',
                overflowWrap: 'anywhere',
                hyphens: 'auto',
                display: '-webkit-box',
                WebkitBoxOrient: 'vertical',
                WebkitLineClamp: 3,
              }}
            >
              {displayName}
            </Typography>
          )}
        </Box>
      </Tooltip>

      {showToggle && (
        <Tooltip title={toggleLabel} placement="right" arrow>
          <IconButton
            onClick={onToggleCollapse}
            aria-label={toggleLabel}
            size="small"
            sx={{
              width: 36,
              height: 36,
              flexShrink: 0,
              border: '1px solid',
              borderColor: 'sidebar.divider',
              color: 'sidebar.text',
              '&:hover': { bgcolor: 'sidebar.hover', color: 'sidebar.strong' },
              '&.Mui-focusVisible': {
                outline: '2px solid',
                outlineColor: 'sidebar.focus',
                outlineOffset: 2,
              },
            }}
          >
            {collapsedView ? (
              <ChevronRightIcon fontSize="small" />
            ) : (
              <ChevronLeftIcon fontSize="small" />
            )}
          </IconButton>
        </Tooltip>
      )}
    </Box>
  );
}
