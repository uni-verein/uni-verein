import { createTheme } from '@mui/material';
import type { PaletteMode } from '@mui/material';
import type {} from '@mui/x-date-pickers/themeAugmentation';
import './paletteAugmentation';
import type { Branding } from './Branding';
import { DEFAULT_BRANDING } from './defaultBranding';
import { deriveBrandColors } from './deriveBrandColors';

export function createAppTheme(mode: PaletteMode, branding: Branding = DEFAULT_BRANDING) {
  const dark = mode === 'dark';
  const { primary, brand, sidebar } = deriveBrandColors(mode, branding);

  return createTheme({
    palette: {
      mode,
      primary,
      brand,
      sidebar,
      background: dark
        ? {
            default: '#121212',
            paper: '#1e1e1e',
          }
        : {
            default: '#f3f5fa',
          },
    },
    shape: {
      borderRadius: 8,
    },
    typography: {
      fontFamily: '"Inter", "Roboto", "Helvetica", "Arial", sans-serif',
    },
    components: {
      MuiOutlinedInput: {
        styleOverrides: {
          notchedOutline: {
            '@supports (-webkit-appearance: none)': {
              '& legend': {
                visibility: 'visible !important',
              },
            },
          },
        },
      },
      MuiPickersOutlinedInput: {
        styleOverrides: {
          notchedOutline: {
            '@supports (-webkit-appearance: none)': {
              '& legend': {
                visibility: 'visible !important',
              },
            },
          },
        },
      },
    },
  });
}
