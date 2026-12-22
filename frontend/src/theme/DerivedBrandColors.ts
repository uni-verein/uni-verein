import type { BrandPalette } from './BrandPalette';
import type { SidebarPalette } from './SidebarPalette';

export interface DerivedBrandColors {
  primary: { main: string; light: string; dark: string; contrastText?: string };
  brand: BrandPalette;
  sidebar: SidebarPalette;
  tint: string;
}
