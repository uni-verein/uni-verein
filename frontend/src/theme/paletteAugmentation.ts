import type { BrandPalette } from './BrandPalette';
import type { SidebarPalette } from './SidebarPalette';

declare module '@mui/material/styles' {
  interface Palette {
    brand: BrandPalette;
    sidebar: SidebarPalette;
  }
  interface PaletteOptions {
    brand?: BrandPalette;
    sidebar?: SidebarPalette;
  }
}
