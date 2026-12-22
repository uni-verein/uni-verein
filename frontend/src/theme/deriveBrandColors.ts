import type { PaletteMode } from '@mui/material';
import type { Branding } from './Branding';
import type { DerivedBrandColors } from './DerivedBrandColors';
import type { SidebarPalette } from './SidebarPalette';
import {
  contrastRatio,
  hexToHsl,
  hslToHex,
  normalizeHexColor,
  relativeLuminance,
} from './colorMath';
import { DEFAULT_PRIMARY_COLOR } from './defaultBranding';

const INK = '#101c3b';
const DARK_SURFACE = '#1e1e1e';
const DARK_MODE_SIDEBAR_LIGHTNESS = 11;

export function resolvePrimaryColor(branding: Branding): string {
  return normalizeHexColor(branding.primaryColor) ?? DEFAULT_PRIMARY_COLOR;
}

export function sidebarColorFromPrimary(primary: string | null): string {
  const [hue, saturation] = hexToHsl(normalizeHexColor(primary) ?? DEFAULT_PRIMARY_COLOR);
  return hslToHex(hue, Math.min(60, Math.max(30, saturation)), 15);
}

export function darkenSidebarColor(color: string): string {
  const [hue, saturation, lightness] = hexToHsl(color);
  return hslToHex(hue, Math.min(saturation, 60), Math.min(lightness, DARK_MODE_SIDEBAR_LIGHTNESS));
}

export function resolveSidebarBackground(mode: PaletteMode, branding: Branding): string {
  const stored = normalizeHexColor(branding.sidebarColor);
  if (!stored) return mode === 'dark' ? DARK_SURFACE : '#ffffff';
  return mode === 'dark' ? darkenSidebarColor(stored) : stored;
}

export function prefersDarkText(background: string): boolean {
  const luminance = relativeLuminance(background);
  const againstInk = (luminance + 0.05) / (relativeLuminance(INK) + 0.05);
  const againstWhite = 1.05 / (luminance + 0.05);
  return againstInk > againstWhite;
}

export function sidebarTextContrast(background: string): number {
  return contrastRatio(prefersDarkText(background) ? INK : '#ffffff', background);
}

function buildSidebar(
  dark: boolean,
  background: string,
  primaryHue: number,
  main: string,
  primaryDark: string,
  tint: string,
  accent: string,
): SidebarPalette {
  if (prefersDarkText(background)) {
    const [backgroundHue, backgroundSaturation] = hexToHsl(background);
    const hue = backgroundSaturation >= 10 ? backgroundHue : primaryHue;
    return {
      background,
      border: 'rgba(16, 28, 59, 0.12)',
      text: hslToHex(hue, 30, 24),
      strong: INK,
      muted: hslToHex(hue, 14, 36),
      hover: 'rgba(16, 28, 59, 0.07)',
      divider: 'rgba(16, 28, 59, 0.12)',
      activeBackground: tint,
      activeText: primaryDark,
      activeIcon: main,
      focus: main,
    };
  }
  return {
    background,
    border: dark ? 'rgba(255, 255, 255, 0.12)' : 'transparent',
    text: '#c8d2ec',
    strong: '#ffffff',
    muted: '#a3b0d4',
    hover: 'rgba(255, 255, 255, 0.12)',
    divider: 'rgba(255, 255, 255, 0.12)',
    activeBackground: '#eef2ff',
    activeText: INK,
    activeIcon: accent,
    focus: '#9db8ff',
  };
}

export function deriveBrandColors(mode: PaletteMode, branding: Branding): DerivedBrandColors {
  const dark = mode === 'dark';
  const primary = resolvePrimaryColor(branding);
  const [hue, saturation, lightness] = hexToHsl(primary);
  const accent = hslToHex(hue, Math.min(saturation, 85), Math.max(lightness, 58));
  const tint = hslToHex(hue, Math.min(saturation, 90), 95);
  const primaryDark = hslToHex(hue, saturation, Math.max(8, lightness - 10));
  const main = dark ? hslToHex(hue, saturation, Math.max(lightness, 70)) : primary;

  const authBackground = dark
    ? `linear-gradient(135deg, ${hslToHex(hue, Math.min(saturation, 60), 6)} 0%, ${hslToHex(hue, Math.min(saturation, 57), 15)} 100%)`
    : `linear-gradient(135deg, ${hslToHex(hue, Math.min(saturation, 90), 96)} 0%, ${hslToHex(hue, Math.min(saturation, 70), 86)} 100%)`;

  return {
    primary: dark
      ? { main, light: accent, dark: primaryDark }
      : { main, light: accent, dark: primaryDark, contrastText: '#ffffff' },
    brand: { accent, authBackground },
    sidebar: buildSidebar(
      dark,
      resolveSidebarBackground(mode, branding),
      hue,
      main,
      primaryDark,
      tint,
      accent,
    ),
    tint,
  };
}
