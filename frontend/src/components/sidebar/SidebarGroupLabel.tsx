import { Divider, ListSubheader } from '@mui/material';

export function SidebarGroupLabel({
  label,
  collapsedView,
  small = false,
  first = false,
}: {
  label: string;
  collapsedView: boolean;
  small?: boolean;
  first?: boolean;
}) {
  if (collapsedView) {
    if (first) return null;
    return <Divider component="li" sx={{ my: 1.75, mx: 1.5, borderColor: 'sidebar.divider' }} />;
  }

  return (
    <ListSubheader
      disableSticky
      sx={{
        bgcolor: 'transparent',
        color: 'sidebar.muted',
        fontSize: '0.6875rem',
        fontWeight: 600,
        letterSpacing: small ? '0.06em' : '0.08em',
        lineHeight: 1.5,
        textTransform: 'uppercase',
        px: 1.5,
        pt: small ? 1.25 : 2.5,
        pb: small ? 0.5 : 0.75,
      }}
    >
      {label}
    </ListSubheader>
  );
}
