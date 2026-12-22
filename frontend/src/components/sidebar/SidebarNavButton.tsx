import React from 'react';
import { ListItem, ListItemButton, ListItemIcon, ListItemText, Tooltip } from '@mui/material';
import ExpandLess from '@mui/icons-material/ExpandLess';
import ExpandMore from '@mui/icons-material/ExpandMore';

export function SidebarNavButton({
  label,
  icon,
  collapsedView,
  selected = false,
  emphasized = false,
  expanded,
  sub = false,
  href,
  onClick,
}: {
  label: string;
  icon?: React.ReactNode;
  collapsedView: boolean;
  selected?: boolean;
  emphasized?: boolean;
  expanded?: boolean;
  sub?: boolean;
  href?: string;
  onClick?: () => void;
}) {
  const sx = {
    height: sub ? 34 : 40,
    gap: 1.5,
    borderRadius: sub ? '8px' : '10px',
    px: collapsedView ? 0 : 1.5,
    justifyContent: collapsedView ? 'center' : 'flex-start',
    color: emphasized ? 'sidebar.strong' : 'sidebar.text',
    '& .MuiListItemIcon-root': {
      minWidth: 0,
      justifyContent: 'center',
      color: 'inherit',
    },
    '& .MuiListItemText-primary': {
      color: 'inherit',
      fontSize: sub ? '0.84rem' : '0.875rem',
      fontWeight: 500,
    },
    '&:hover': { bgcolor: 'sidebar.hover', color: 'sidebar.strong' },
    '&.Mui-focusVisible': {
      bgcolor: 'transparent',
      outline: '2px solid',
      outlineColor: 'sidebar.focus',
      outlineOffset: 2,
    },
    '&.Mui-selected, &.Mui-selected:hover': {
      bgcolor: 'sidebar.activeBackground',
      color: 'sidebar.activeText',
      '& .MuiListItemIcon-root': { color: 'sidebar.activeIcon' },
      '& .MuiListItemText-primary': { fontWeight: 600 },
    },
  } as const;

  const content = (
    <>
      {icon && <ListItemIcon>{icon}</ListItemIcon>}
      {!collapsedView && <ListItemText primary={label} />}
      {!collapsedView && expanded !== undefined && (expanded ? <ExpandLess /> : <ExpandMore />)}
    </>
  );

  return (
    <ListItem disablePadding sx={{ mb: 0.25 }}>
      <Tooltip title={collapsedView ? label : ''} placement="right" arrow>
        {href ? (
          <ListItemButton
            component="a"
            href={href}
            target="_blank"
            rel="noopener noreferrer"
            aria-label={collapsedView ? label : undefined}
            sx={sx}
          >
            {content}
          </ListItemButton>
        ) : (
          <ListItemButton
            onClick={onClick}
            selected={selected}
            aria-current={selected ? 'page' : undefined}
            aria-expanded={expanded}
            aria-label={collapsedView ? label : undefined}
            sx={sx}
          >
            {content}
          </ListItemButton>
        )}
      </Tooltip>
    </ListItem>
  );
}
